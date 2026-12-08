using System.Globalization;
using Microsoft.Data.Sqlite;
using Scada.Core.Alarms;
using Scada.Core.History;
using Scada.Core.Tags;

namespace Scada.Data;

/// <summary>Lưu lịch sử alarm và giá trị tag vào một file SQLite (không cần cài server).</summary>
public sealed class SqliteHistoryStore : IHistoryStore
{
    private const string TimeFormat = "yyyy-MM-dd HH:mm:ss.fff";
    private readonly string _connectionString;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public SqliteHistoryStore(string databasePath)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(databasePath));
        if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            DefaultTimeout = 10,
            Pooling = true,
        }.ToString();
        DatabasePath = databasePath;
    }

    public string DatabasePath { get; }

    /// <summary>Lỗi ghi gần nhất (alarm PC-03). Null = lần ghi gần nhất thành công.</summary>
    public string? WriteError { get; private set; }

    public async Task InitializeAsync()
    {
        await ExecuteAsync("""
            PRAGMA journal_mode = WAL;
            CREATE TABLE IF NOT EXISTS alarms (
                id TEXT PRIMARY KEY,
                tag TEXT NOT NULL,
                text TEXT NOT NULL,
                severity TEXT NOT NULL,
                time_on TEXT NOT NULL,
                time_off TEXT NULL,
                ack_time TEXT NULL);
            CREATE INDEX IF NOT EXISTS ix_alarms_time_on ON alarms(time_on);
            CREATE TABLE IF NOT EXISTS tag_log (
                time TEXT NOT NULL,
                tag TEXT NOT NULL,
                value REAL NOT NULL);
            CREATE INDEX IF NOT EXISTS ix_tag_log_time ON tag_log(time);
            CREATE TABLE IF NOT EXISTS audit (
                time TEXT NOT NULL,
                user TEXT NOT NULL,
                level TEXT NOT NULL,
                action TEXT NOT NULL,
                detail TEXT NOT NULL);
            CREATE INDEX IF NOT EXISTS ix_audit_time ON audit(time);
            """).ConfigureAwait(false);

        // Nâng cấp cơ sở dữ liệu cũ (v0.1): thêm cột mới nếu chưa có
        foreach (var (table, column, type) in new[]
        {
            ("alarms", "source", "TEXT NOT NULL DEFAULT ''"),
            ("alarms", "ack_user", "TEXT NOT NULL DEFAULT ''"),
            ("audit", "name", "TEXT NOT NULL DEFAULT ''"), // v0.9.6: tên hiển thị lúc thao tác
        })
        {
            if (!await ColumnExistsAsync(table, column).ConfigureAwait(false))
                await ExecuteAsync($"ALTER TABLE {table} ADD COLUMN {column} {type};").ConfigureAwait(false);
        }
    }

    private async Task<bool> ColumnExistsAsync(string table, string column)
    {
        await using var conn = await OpenAsync().ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT COUNT(*) FROM pragma_table_info('{table}') WHERE name = $c;";
        cmd.Parameters.AddWithValue("$c", column);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync().ConfigureAwait(false)) > 0;
    }

    public Task SaveAuditAsync(AuditEntry entry) => ExecuteAsync(
        "INSERT INTO audit (time, user, level, action, detail, name) VALUES ($t, $u, $l, $a, $d, $n);", cmd =>
    {
        cmd.Parameters.AddWithValue("$t", Format(entry.Time));
        cmd.Parameters.AddWithValue("$u", entry.User);
        cmd.Parameters.AddWithValue("$l", entry.Level);
        cmd.Parameters.AddWithValue("$a", entry.Action);
        cmd.Parameters.AddWithValue("$d", entry.Detail);
        cmd.Parameters.AddWithValue("$n", entry.Name);
    });

    public async Task<IReadOnlyList<AuditEntry>> GetAuditAsync(DateTime from, DateTime to)
    {
        var result = new List<AuditEntry>();
        await using var conn = await OpenAsync().ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT time, user, level, action, detail, name FROM audit WHERE time >= $from AND time < $to ORDER BY time DESC LIMIT 100000;";
        cmd.Parameters.AddWithValue("$from", Format(from));
        cmd.Parameters.AddWithValue("$to", Format(to));
        await using var reader = await cmd.ExecuteReaderAsync().ConfigureAwait(false);
        while (await reader.ReadAsync().ConfigureAwait(false))
            result.Add(new AuditEntry(Parse(reader.GetString(0)), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetString(5)));
        return result;
    }

    public Task SaveAlarmAsync(AlarmRecord alarm) => ExecuteAsync("""
        INSERT INTO alarms (id, tag, source, text, severity, time_on, time_off, ack_time, ack_user)
        VALUES ($id, $tag, $source, $text, $severity, $on, $off, $ack, $ackUser)
        ON CONFLICT(id) DO UPDATE SET time_off = excluded.time_off, ack_time = excluded.ack_time, ack_user = excluded.ack_user;
        """, cmd =>
    {
        cmd.Parameters.AddWithValue("$id", alarm.Id.ToString());
        cmd.Parameters.AddWithValue("$tag", alarm.TagName);
        cmd.Parameters.AddWithValue("$source", alarm.Source);
        cmd.Parameters.AddWithValue("$ackUser", alarm.AckUser);
        cmd.Parameters.AddWithValue("$text", alarm.Text);
        cmd.Parameters.AddWithValue("$severity", alarm.Severity.ToString());
        cmd.Parameters.AddWithValue("$on", Format(alarm.TimeOn));
        cmd.Parameters.AddWithValue("$off", (object?)Format(alarm.TimeOff) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$ack", (object?)Format(alarm.AckTime) ?? DBNull.Value);
    });

    public async Task SaveTagSnapshotAsync(DateTime time, IReadOnlyList<(string TagName, double Value)> values)
    {
        if (values.Count == 0) return;
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            await using var conn = await OpenAsync().ConfigureAwait(false);
            await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync().ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "INSERT INTO tag_log (time, tag, value) VALUES ($time, $tag, $value);";
            var pTime = cmd.Parameters.Add("$time", SqliteType.Text);
            var pTag = cmd.Parameters.Add("$tag", SqliteType.Text);
            var pValue = cmd.Parameters.Add("$value", SqliteType.Real);
            pTime.Value = Format(time);
            foreach (var (tag, value) in values)
            {
                pTag.Value = tag;
                pValue.Value = value;
                await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
            }
            await tx.CommitAsync().ConfigureAwait(false);
            WriteError = null;
        }
        catch (Exception ex)
        {
            WriteError = ex.Message;
            throw;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<AlarmRecord>> GetAlarmsAsync(DateTime from, DateTime to)
    {
        var result = new List<AlarmRecord>();
        await using var conn = await OpenAsync().ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, tag, text, severity, time_on, time_off, ack_time, source, ack_user FROM alarms
            WHERE time_on >= $from AND time_on < $to ORDER BY time_on DESC LIMIT 100000;
            """;
        cmd.Parameters.AddWithValue("$from", Format(from));
        cmd.Parameters.AddWithValue("$to", Format(to));
        await using var reader = await cmd.ExecuteReaderAsync().ConfigureAwait(false);
        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            result.Add(new AlarmRecord
            {
                Id = Guid.Parse(reader.GetString(0)),
                TagName = reader.GetString(1),
                Text = reader.GetString(2),
                Severity = Enum.TryParse<AlarmSeverity>(reader.GetString(3), out var s) ? s : AlarmSeverity.Error,
                TimeOn = Parse(reader.GetString(4)),
                TimeOff = reader.IsDBNull(5) ? null : Parse(reader.GetString(5)),
                AckTime = reader.IsDBNull(6) ? null : Parse(reader.GetString(6)),
                Source = reader.GetString(7),
                AckUser = reader.GetString(8),
            });
        }
        return result;
    }

    public async Task<IReadOnlyList<TagLogRow>> GetTagLogAsync(DateTime from, DateTime to)
    {
        var result = new List<TagLogRow>();
        await using var conn = await OpenAsync().ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT time, tag, value FROM tag_log
            WHERE time >= $from AND time < $to ORDER BY time, tag LIMIT 1000000;
            """;
        cmd.Parameters.AddWithValue("$from", Format(from));
        cmd.Parameters.AddWithValue("$to", Format(to));
        await using var reader = await cmd.ExecuteReaderAsync().ConfigureAwait(false);
        while (await reader.ReadAsync().ConfigureAwait(false))
            result.Add(new TagLogRow(Parse(reader.GetString(0)), reader.GetString(1), reader.GetDouble(2)));
        return result;
    }

    public Task<int> CloseOpenAlarmsAsync(DateTime time) => ExecuteAsync(
        "UPDATE alarms SET time_off = $t WHERE time_off IS NULL AND time_on <= $t;",
        cmd => cmd.Parameters.AddWithValue("$t", Format(time)));

    public Task DeleteOlderThanAsync(DateTime time) => ExecuteAsync("""
        DELETE FROM alarms WHERE time_on < $t;
        DELETE FROM tag_log WHERE time < $t;
        DELETE FROM audit WHERE time < $t;
        """, cmd => cmd.Parameters.AddWithValue("$t", Format(time)));

    private async Task<int> ExecuteAsync(string sql, Action<SqliteCommand>? setup = null)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            await using var conn = await OpenAsync().ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            setup?.Invoke(cmd);
            int n = await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
            WriteError = null;
            return n;
        }
        catch (Exception ex)
        {
            WriteError = ex.Message;
            throw;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<SqliteConnection> OpenAsync()
    {
        var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync().ConfigureAwait(false);
        return conn;
    }

    private static string Format(DateTime time) => time.ToString(TimeFormat, CultureInfo.InvariantCulture);
    private static string? Format(DateTime? time) => time?.ToString(TimeFormat, CultureInfo.InvariantCulture);
    private static DateTime Parse(string text) => DateTime.ParseExact(text, TimeFormat, CultureInfo.InvariantCulture);
}
