using System.IO;

namespace Scada.UI.Services;

/// <summary>Mở thư mục trong File Explorer.</summary>
public static class Folders
{
    public static void Open(string folder)
    {
        Directory.CreateDirectory(folder);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
    }
}
