using System.IO;
using System.Collections.Concurrent;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting.Display;

namespace Scada.UI.Services;

public sealed record LogLine(long Seq, DateTime Time, LogEventLevel Level, string Text);

/// <summary>Giữ các dòng log gần nhất trong bộ nhớ để hiển thị trên trang Log.</summary>
public sealed class InMemoryLogSink : ILogEventSink
{
    private const int Capacity = 1000;
    private readonly ConcurrentQueue<LogLine> _lines = new();
    private readonly MessageTemplateTextFormatter _formatter = new("{Message:lj}");
    private long _seq;

    public long LastSeq => Interlocked.Read(ref _seq);

    public void Emit(LogEvent logEvent)
    {
        using var writer = new StringWriter();
        _formatter.Format(logEvent, writer);
        var text = writer.ToString();
        if (logEvent.Exception is not null) text += " | " + logEvent.Exception.Message;
        var line = new LogLine(Interlocked.Increment(ref _seq), logEvent.Timestamp.LocalDateTime, logEvent.Level, text);
        _lines.Enqueue(line);
        while (_lines.Count > Capacity && _lines.TryDequeue(out _)) { }
    }

    public IReadOnlyList<LogLine> GetAfter(long seq) => _lines.Where(l => l.Seq > seq).ToList();
}
