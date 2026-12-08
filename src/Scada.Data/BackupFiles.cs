namespace Scada.Data;

/// <summary>Dọn bản sao lưu cũ.</summary>
public static class BackupFiles
{
    /// <summary>Chỉ giữ keep file mới nhất khớp pattern (tên chứa ngày giờ yyyyMMdd_HHmmss nên sắp theo tên = theo thời gian).</summary>
    public static int Prune(string folder, string pattern, int keep)
    {
        if (!Directory.Exists(folder)) return 0;
        var old = Directory.GetFiles(folder, pattern)
            .OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal)
            .Skip(Math.Max(0, keep)).ToList();
        foreach (var f in old) File.Delete(f);
        return old.Count;
    }
}
