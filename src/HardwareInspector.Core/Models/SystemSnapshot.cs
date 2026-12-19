using HardwareInspector.Core.Models.Components;
using HardwareInspector.Core.Models.Sensors;

namespace HardwareInspector.Core.Models;

/// <summary>
/// Ảnh chụp toàn bộ trạng thái phần cứng tại một thời điểm.
/// Mọi lớp phân tích chỉ đọc từ đây — không gọi WMI trực tiếp.
/// </summary>
public sealed class SystemSnapshot
{
    public DateTime CapturedAtLocal { get; set; } = DateTime.Now;

    public List<ProcessorInfo> Processors { get; } = new();
    public List<GraphicsInfo> GraphicsAdapters { get; } = new();
    public MemorySubsystemInfo Memory { get; set; } = new();
    public List<StorageDeviceInfo> StorageDevices { get; } = new();
    public List<BatteryInfo> Batteries { get; } = new();
    public List<DisplayInfo> Displays { get; } = new();
    public BaseboardInfo Baseboard { get; set; } = new();
    public BiosInfo Bios { get; set; } = new();
    public OperatingSystemInfo OperatingSystem { get; set; } = new();

    /// <summary>Dấu hiệu máy thuộc tổ chức khác hoặc bị khoá: Autopilot, MDM, domain, BitLocker, mật khẩu BIOS.</summary>
    public OwnershipInfo Ownership { get; set; } = new();

    /// <summary>Phần mềm nguy hiểm người bán để lại: điều khiển từ xa, crack, hosts, proxy, chứng chỉ lạ.</summary>
    public SoftwareRiskInfo Software { get; set; } = new();

    /// <summary>Khả năng nâng cấp RAM và ổ cứng, đọc từ bảng SMBIOS.</summary>
    public UpgradeCapability Upgrade { get; set; } = new();

    /// <summary>
    /// Kết quả bài kiểm tra GPU (tải nặng + VRAM) nếu người dùng đã chạy.
    /// Null nghĩa là chưa chạy — số liệu nhiệt GPU khi đó chỉ phản ánh lúc nghỉ.
    /// </summary>
    public Diagnostics.GpuTestResult? GpuTest { get; set; }

    /// <summary>Kết quả thử bàn phím, touchpad, loa, micro, webcam người dùng đã làm trong ứng dụng.</summary>
    public Diagnostics.DeviceTestResult DeviceTests { get; set; } = new();

    /// <summary>Lời rao của người bán do người dùng chép lại, để đối chiếu với máy thật.</summary>
    public Diagnostics.SellerClaims Claims { get; set; } = new();

    /// <summary>Kết quả đo cảm biến min/max/avg của phiên chạy.</summary>
    public List<SensorStats> SensorSnapshot { get; } = new();

    /// <summary>Sự cố phần cứng trích từ Event Log (WHEA, disk, bugcheck).</summary>
    public List<Finding> ReliabilityFindings { get; } = new();

    /// <summary>Phát hiện về linh kiện bị khai man hoặc dán nhãn lại.</summary>
    public List<Finding> AuthenticityFindings { get; } = new();

    /// <summary>Đầu mối tra bảo hành cho từng linh kiện có serial.</summary>
    public List<Assessment.WarrantyLookup> WarrantyLookups { get; } = new();

    public ProcessorInfo? PrimaryCpu => Processors.FirstOrDefault();
    public GraphicsInfo? PrimaryGpu =>
        GraphicsAdapters.FirstOrDefault(g => g.IsDiscrete) ?? GraphicsAdapters.FirstOrDefault();
    public BatteryInfo? PrimaryBattery => Batteries.FirstOrDefault(b => b.IsPresent);
    public bool IsLaptop => Batteries.Any(b => b.IsPresent) ||
                            Baseboard.ChassisType.Contains("Notebook", StringComparison.OrdinalIgnoreCase) ||
                            Baseboard.ChassisType.Contains("Laptop", StringComparison.OrdinalIgnoreCase);
}
