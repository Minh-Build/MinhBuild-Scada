namespace Scada.Core.Vision;

/// <summary>Kết quả một lần kiểm tra vision.</summary>
public sealed record VisionResult(
    bool IsOk,
    IReadOnlyDictionary<string, double> Values,
    string? ImagePath,
    DateTime Time,
    string Message = "");

/// <summary>
/// Giao tiếp chung với thiết bị vision (camera thông minh Cognex/Keyence, hoặc camera + xử lý ảnh trên PC).
/// Hãng camera chưa chốt: khi chốt, chỉ cần thêm một lớp cài đặt interface này.
/// </summary>
public interface IVisionDevice : IAsyncDisposable
{
    string Name { get; }
    bool IsConnected { get; }
    Task ConnectAsync(CancellationToken ct);
    Task DisconnectAsync();

    /// <summary>Chụp + xử lý, trả kết quả OK/NG.</summary>
    Task<VisionResult> TriggerAsync(CancellationToken ct);

    /// <summary>Đổi chương trình kiểm tra (job/recipe) theo model sản phẩm.</summary>
    Task LoadJobAsync(string jobName, CancellationToken ct);
}
