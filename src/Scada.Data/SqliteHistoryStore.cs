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
            """).ConfigureAwait(false);
    }

    public Task SaveAlarmAsync(AlarmRecord alarm) => ExecuteAsync("""
        INSERT INTO alarms (id, tag, text, severity, time_on, time_off, ack_time)
        VALUES ($id, $tag, $text, $severity, $on, $off, $ack)
        ON CONFLICT(id) DO UPDATE SET time_off = excluded.time_off, ack_time = excluded.ack_time;
        """, cmd =>
    {
        cmd.Parameters.AddWithValue("$id", alarm.Id.ToString());
        cmd.Parameters.AddWithValue("$tag", alarm.TagName);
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
            SELECT id, tag, text, severity, time_on, time_off, ack_time FROM alarms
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

    public Task DeleteOlderThanAsync(DateTime time) => ExecuteAsync("""
        DELETE FROM alarms WHERE time_on < $t;
        DELETE FROM tag_log WHERE time < $t;
        """, cmd => cmd.Parameters.AddWithValue("$t", Format(time)));

    private async Task ExecuteAsync(string sql, Action<SqliteCommand>? setup = null)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            await using var conn = await OpenAsync().ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            setup?.Invoke(cmd);
            await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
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
