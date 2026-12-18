namespace HardwareInspector.Core.Models.Components;

/// <summary>Một phần mềm điều khiển từ xa tìm thấy trên máy.</summary>
/// <param name="Name">Tên sản phẩm (TeamViewer, UltraViewer...).</param>
/// <param name="Evidence">Thấy ở đâu: dịch vụ, tiến trình, danh sách cài đặt.</param>
/// <param name="Running">Đang chạy ngay lúc quét.</param>
/// <param name="AutoStart">Tự chạy cùng Windows (dịch vụ khởi động tự động) — người bán vào lại được bất cứ lúc nào.</param>
public sealed record RemoteToolHit(string Name, string Evidence, bool Running, bool AutoStart);

/// <summary>Một dòng trong file hosts chuyển hướng hoặc chặn một tên miền.</summary>
public sealed record HostsEntry(string Address, string Host)
{
    public bool IsBlock => Address is "0.0.0.0" or "::" or "::1" || Address.StartsWith("127.", StringComparison.Ordinal);
}

/// <summary>
/// Dấu vết phần mềm nguy hiểm người bán (hoặc chủ cũ) để lại trên máy:
/// công cụ điều khiển từ xa, crack bản quyền, file hosts bị sửa, proxy, chứng chỉ gốc lạ,
/// Defender hay Windows Update bị tắt bằng chính sách.
///
/// Phần cứng tốt mà Windows bị cài sẵn "cửa hậu" thì người mua vẫn mất tiền —
/// qua tài khoản ngân hàng, ví điện tử, email đăng nhập trên máy đó.
/// </summary>
public sealed class SoftwareRiskInfo
{
    public bool Collected { get; set; }

    public List<RemoteToolHit> RemoteTools { get; } = new();

    /// <summary>Remote Desktop của Windows đang mở cho kết nối vào.</summary>
    public bool? RdpEnabled { get; set; }

    /// <summary>Dấu vết công cụ crack bản quyền Windows/Office (KMSpico, KMSAuto, AutoPico...).</summary>
    public List<string> CrackTraces { get; } = new();

    /// <summary>Máy chủ KMS Windows đang trỏ tới (nếu có).</summary>
    public string? KmsServer { get; set; }

    public List<HostsEntry> HostsEntries { get; } = new();

    public string? ProxyServer { get; set; }
    public string? ProxyAutoConfigUrl { get; set; }

    /// <summary>Chứng chỉ gốc đáng ngờ: có khoá riêng nằm ngay trên máy, hoặc trùng tên công cụ nghe lén HTTPS.</summary>
    public List<string> SuspiciousRootCerts { get; } = new();

    public bool DefenderDisabledByPolicy { get; set; }
    public bool DefenderRealtimeDisabledByPolicy { get; set; }

    /// <summary>Đường dẫn/đuôi file mà Defender được dặn bỏ qua — loại rộng (cả ổ C, *.exe) là dấu hiệu giấu mã độc.</summary>
    public List<string> DefenderExclusions { get; } = new();

    public bool WindowsUpdateDisabled { get; set; }
}
