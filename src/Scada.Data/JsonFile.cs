using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Scada.Data;

/// <summary>Đọc/ghi file JSON (cấu hình, danh sách tag). Giữ nguyên tiếng Việt, enum dạng chữ.</summary>
public static class JsonFile
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    public static T Load<T>(string path) where T : new()
    {
        if (!File.Exists(path)) return new T();
        var json = File.ReadAllText(path, Encoding.UTF8);
        try
        {
            return JsonSerializer.Deserialize<T>(json, Options) ?? new T();
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"File '{Path.GetFileName(path)}' sai định dạng (dòng {ex.LineNumber + 1}): {ex.Message}", ex);
        }
    }

    /// <summary>Ghi an toàn: ghi ra file tạm rồi thay thế, tránh hỏng file khi mất điện.</summary>
    public static void Save<T>(string path, T value)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(value, Options), new UTF8Encoding(false));
        File.Move(temp, path, overwrite: true);
    }

    public static T Clone<T>(T value) where T : new() =>
        JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, Options), Options) ?? new T();
}
