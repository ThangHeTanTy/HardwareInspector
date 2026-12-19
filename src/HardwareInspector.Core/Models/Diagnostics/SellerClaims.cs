using static HardwareInspector.Core.Localization.Loc;

namespace HardwareInspector.Core.Models.Diagnostics;

/// <summary>Tình trạng người bán rao.</summary>
public enum ClaimedCondition
{
    NotStated,
    /// <summary>"Mới 100%", "new seal", "chưa qua sử dụng".</summary>
    New,
    /// <summary>"Like new 99%", "lướt", "dùng rất ít".</summary>
    LikeNew,
    Used
}

/// <summary>
/// Những gì người bán rao về chiếc máy, người dùng chép lại từ tin đăng.
/// Để dạng chữ tự do vì tin rao mỗi người một kiểu ("i7 gen 8", "SSD 512 + HDD 1T",
/// "15.6 FHD 144Hz") — bộ đối chiếu tự bóc tách.
/// </summary>
public sealed class SellerClaims
{
    public string Cpu { get; set; } = string.Empty;
    public string Ram { get; set; } = string.Empty;
    public string Storage { get; set; } = string.Empty;
    public string Gpu { get; set; } = string.Empty;
    public string Screen { get; set; } = string.Empty;
    public string Battery { get; set; } = string.Empty;
    public ClaimedCondition Condition { get; set; }

    public bool Any =>
        !string.IsNullOrWhiteSpace(Cpu) || !string.IsNullOrWhiteSpace(Ram) || !string.IsNullOrWhiteSpace(Storage) ||
        !string.IsNullOrWhiteSpace(Gpu) || !string.IsNullOrWhiteSpace(Screen) || !string.IsNullOrWhiteSpace(Battery) ||
        Condition != ClaimedCondition.NotStated;

    public static string ConditionText(ClaimedCondition c) => c switch
    {
        ClaimedCondition.New => S("Mới 100%", "Brand new"),
        ClaimedCondition.LikeNew => S("Like new / dùng rất ít", "Like new / barely used"),
        ClaimedCondition.Used => S("Đã qua sử dụng", "Used"),
        _ => S("Không ghi", "Not stated")
    };
}

public enum ClaimStatus
{
    /// <summary>Đúng như lời rao.</summary>
    Match,
    /// <summary>Thực tế tốt hơn lời rao.</summary>
    Better,
    /// <summary>Thực tế kém hơn hoặc khác lời rao.</summary>
    Mismatch,
    /// <summary>Không bóc tách được lời rao, hoặc máy không cho đọc thông số tương ứng.</summary>
    Unverifiable
}

/// <summary>Một dòng đối chiếu: người bán nói gì, máy thật thế nào.</summary>
public sealed record ClaimCheck(string Item, string Claimed, string Actual, ClaimStatus Status, string Note)
{
    /// <summary>
    /// Lệch ở thứ quyết định giá trị máy (CPU, RAM, ổ, card, độ phân giải màn, "mới 100%").
    /// Đây là kiểu nói sai để bán đắt — khác với lệch vài phần trăm pin.
    /// </summary>
    public bool Serious { get; init; }

    public string StatusText => Status switch
    {
        ClaimStatus.Match => S("Khớp", "Matches"),
        ClaimStatus.Better => S("Tốt hơn lời rao", "Better than claimed"),
        ClaimStatus.Mismatch => Serious ? S("SAI LỜI RAO", "DOES NOT MATCH") : S("Lệch", "Differs"),
        _ => S("Không tự kiểm được", "Cannot verify automatically")
    };

    public string ColorHex => Status switch
    {
        ClaimStatus.Match or ClaimStatus.Better => "#2FBF71",
        ClaimStatus.Mismatch => Serious ? "#E5544B" : "#F4A259",
        _ => "#8A8F98"
    };
}
