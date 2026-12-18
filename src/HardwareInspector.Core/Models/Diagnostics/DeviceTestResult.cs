namespace HardwareInspector.Core.Models.Diagnostics;

/// <summary>
/// Kết quả các bài thử thiết bị vào ra làm ngay trong ứng dụng: bàn phím, touchpad/chuột,
/// loa, micro, webcam. Phần mềm đo được một phần (phím nào đã nhận, phím nào dội, micro
/// thu được bao nhiêu), phần còn lại người dùng tự đánh giá Đạt / Không đạt.
/// Null ở các trường Ok nghĩa là chưa thử.
/// </summary>
public sealed class DeviceTestResult
{
    // --- Bàn phím ---
    public int KeysTotal { get; set; }
    public int KeysPressed { get; set; }
    public List<string> UntestedKeys { get; } = new();

    /// <summary>Phím dội: một lần bấm mà máy nhận hai lần.</summary>
    public List<string> ChatterKeys { get; } = new();

    /// <summary>Phím bị giữ quá lâu mà không nhả — nghi kẹt.</summary>
    public List<string> StuckKeys { get; } = new();

    /// <summary>Số phím nhận được cùng lúc nhiều nhất.</summary>
    public int MaxSimultaneousKeys { get; set; }

    public bool? KeyboardOk { get; set; }

    // --- Touchpad / chuột ---
    public double TouchpadCoveragePercent { get; set; }
    public bool LeftClickSeen { get; set; }
    public bool RightClickSeen { get; set; }
    public bool ScrollSeen { get; set; }
    public bool? TouchpadOk { get; set; }

    // --- Loa ---
    public bool? SpeakerLeftOk { get; set; }
    public bool? SpeakerRightOk { get; set; }

    // --- Micro ---
    /// <summary>Mức đỉnh thu được, dBFS (0 là to nhất). Null khi chưa thu.</summary>
    public double? MicPeakDb { get; set; }
    public bool? MicOk { get; set; }

    // --- Wi-Fi, Bluetooth, màn hình ---
    public string? WifiAdapter { get; set; }
    public bool? WifiOk { get; set; }
    public bool? BluetoothOk { get; set; }

    /// <summary>Kết quả bài soi điểm chết, hở sáng, ám màu do người dùng chấm.</summary>
    public bool? ScreenOk { get; set; }

    /// <summary>Các điểm ảnh lỗi người dùng đánh dấu bằng chuột phải trong bài kiểm tra màn hình.</summary>
    public List<PixelDefectMark> PixelDefects { get; } = new();

    // --- Cổng USB ---
    /// <summary>Các vị trí cổng đã nhận thiết bị trong bài thử.</summary>
    public List<string> UsbPortsSeen { get; } = new();

    /// <summary>Số cổng USB người dùng đếm được trên vỏ máy.</summary>
    public int? UsbPortsExpected { get; set; }

    public bool? UsbOk { get; set; }

    // --- Pin: đo xả thật khi rút sạc ---
    public double? BatteryTestMinutes { get; set; }

    /// <summary>Công suất xả trung bình đo được, W.</summary>
    public double? BatteryDrainWatts { get; set; }

    /// <summary>Thời lượng dùng ước tính từ đầy tới cạn ở mức tải lúc đo, giờ.</summary>
    public double? BatteryRuntimeHours { get; set; }

    // --- Webcam ---
    /// <summary>Các lần kiểm dung lượng thật đã chạy, mỗi ổ giữ lần gần nhất.</summary>
    public List<CapacityTestResult> CapacityTests { get; } = new();

    public List<string> Cameras { get; } = new();
    public bool? CameraOk { get; set; }

    public bool Any =>
        KeyboardOk.HasValue || TouchpadOk.HasValue || SpeakerLeftOk.HasValue || SpeakerRightOk.HasValue ||
        MicOk.HasValue || CameraOk.HasValue || BatteryRuntimeHours.HasValue || UsbOk.HasValue ||
        WifiOk.HasValue || BluetoothOk.HasValue || ScreenOk.HasValue || PixelDefects.Count > 0 || CapacityTests.Count > 0;
}
