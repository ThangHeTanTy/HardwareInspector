using static HardwareInspector.Core.Localization.Loc;

namespace HardwareInspector.Core.Models.Diagnostics;

/// <summary>
/// Kết quả ghi rồi đọc lại để kiểm dung lượng thật của một ổ (kiểu H2testw).
///
/// Ổ nhái khai 1–2 TB nhưng chỉ có vài chục GB chip nhớ: Windows vẫn hiện đủ dung lượng,
/// format được, chép file được — chỉ tới lúc mở lại mới thấy file hỏng. Cách duy nhất để
/// bắt là ghi dữ liệu có đánh số vào khắp vùng trống rồi đọc lại xem còn đúng không.
/// </summary>
public sealed class CapacityTestResult
{
    public string DriveRoot { get; set; } = string.Empty;
    public string? VolumeLabel { get; set; }
    /// <summary>Số đĩa vật lý (\\.\PhysicalDriveN) chứa phân vùng, nếu tra được.</summary>
    public int? DiskIndex { get; set; }
    public string? DiskModel { get; set; }
    public bool IsRemovable { get; set; }

    public long VolumeSizeBytes { get; set; }
    public long TestedBytes { get; set; }
    /// <summary>Đọc lại sai nội dung.</summary>
    public long BadBytes { get; set; }
    /// <summary>Đọc lại ra dữ liệu của khối khác — đặc trưng của ổ "quay vòng" địa chỉ.</summary>
    public long AliasedBytes { get; set; }
    /// <summary>Vị trí (tính từ đầu vùng thử) của khối hỏng đầu tiên: xấp xỉ dung lượng thật còn trống.</summary>
    public long? FirstBadOffsetBytes { get; set; }

    public double WriteMBps { get; set; }
    public double ReadMBps { get; set; }
    /// <summary>Đã ghi/đọc thẳng xuống ổ, bỏ qua bộ đệm của Windows. False thì kết quả kém tin cậy hơn.</summary>
    public bool CacheBypassed { get; set; }
    /// <summary>Thử hết vùng trống (true) hay chỉ thử nhanh một phần.</summary>
    public bool FullTest { get; set; }
    public bool Completed { get; set; }
    public string? Error { get; set; }
    public DateTime FinishedAt { get; set; } = DateTime.Now;

    public bool Passed => Completed && BadBytes == 0 && AliasedBytes == 0;
    public bool Failed => BadBytes > 0 || AliasedBytes > 0;

    public string Summary => Failed
        ? S($"HỎNG: {Gb(BadBytes + AliasedBytes)} trong {Gb(TestedBytes)} đọc lại sai" +
            (FirstBadOffsetBytes is { } f ? $", hỏng từ khoảng {Gb(f)}" : string.Empty),
            $"FAILED: {Gb(BadBytes + AliasedBytes)} of {Gb(TestedBytes)} read back wrong" +
            (FirstBadOffsetBytes is { } f2 ? $", bad from about {Gb(f2)}" : string.Empty))
        : Completed
            ? S($"Đạt: ghi và đọc lại đúng {Gb(TestedBytes)} ({(FullTest ? "toàn bộ vùng trống" : "thử nhanh")}), ghi {WriteMBps:0} MB/s, đọc {ReadMBps:0} MB/s",
                $"Passed: {Gb(TestedBytes)} written and read back correctly ({(FullTest ? "all free space" : "quick test")}), write {WriteMBps:0} MB/s, read {ReadMBps:0} MB/s")
            : S($"Chưa xong{(Error is null ? string.Empty : $": {Error}")} — đã thử {Gb(TestedBytes)}",
                $"Not finished{(Error is null ? string.Empty : $": {Error}")} — {Gb(TestedBytes)} tested");

    private static string Gb(long bytes) => bytes >= 1L << 30 ? $"{bytes / 1073741824d:0.#} GB" : $"{bytes / 1048576d:0} MB";
}
