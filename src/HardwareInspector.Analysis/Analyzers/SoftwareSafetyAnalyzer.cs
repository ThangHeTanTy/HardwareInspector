using HardwareInspector.Analysis.Scoring;
using HardwareInspector.Core.Abstractions;
using HardwareInspector.Core.Models;
using HardwareInspector.Core.Models.Assessment;
using HardwareInspector.Core.Models.Components;
using static HardwareInspector.Core.Localization.Loc;

namespace HardwareInspector.Analysis.Analyzers;

/// <summary>
/// Windows trên máy cũ có an toàn để dùng ngay không.
///
/// Điểm phần này không nói về giá trị phần cứng — cài lại Windows sạch là hết mọi thứ dưới đây.
/// Nhưng người mua thiếu kinh nghiệm hiếm khi cài lại: họ đăng nhập ngân hàng, Zalo, email ngay
/// trên Windows người bán để lại. Phần mềm điều khiển từ xa chạy ngầm hay file hosts trỏ trang
/// ngân hàng về máy chủ giả là cách mất tiền nhanh nhất, nhanh hơn mọi lỗi phần cứng.
/// </summary>
public sealed class SoftwareSafetyAnalyzer : IComponentAnalyzer
{
    public ComponentKind Kind => ComponentKind.OperatingSystem;

    public bool CanAnalyze(SystemSnapshot snapshot) => snapshot.Software.Collected;

    /// <summary>Tên miền hay bị làm giả để lừa đăng nhập: ngân hàng, ví điện tử, tài khoản lớn.</summary>
    private static readonly string[] Sensitive =
    {
        "vietcombank", "techcombank", "bidv", "vietinbank", "agribank", "mbbank", "acb.com", "tpb", "vpbank", "sacombank",
        "hdbank", "shb", "vib", "ocb", "msb", "seabank", "eximbank", "momo", "zalopay", "vnpay", "shopeepay", "viettelmoney",
        "paypal", "binance", "coinbase", "google", "gmail", "facebook", "zalo", "apple", "icloud", "microsoft", "live.com",
        "outlook", "steam", "garena", "bank"
    };

    /// <summary>Tên miền bị chặn để phần mềm diệt virus hay Windows không cập nhật được.</summary>
    private static readonly string[] Security =
    {
        "windowsupdate", "update.microsoft", "defender", "wdcp", "smartscreen", "kaspersky", "eset", "avast", "avg.com",
        "bitdefender", "mcafee", "norton", "symantec", "malwarebytes", "sophos", "trendmicro", "virustotal", "bkav"
    };

    public ComponentAssessment Analyze(SystemSnapshot snapshot)
    {
        var sw = snapshot.Software;
        var card = new ScoreCard(Kind, S("Phần mềm & an toàn", "Software & safety"));
        var none = S("Không thấy", "None found");

        var redirects = sw.HostsEntries.Where(h => !h.IsBlock).ToList();
        var sensitiveRedirects = redirects.Where(h => Sensitive.Any(k => h.Host.Contains(k))).ToList();
        var securityBlocks = sw.HostsEntries.Where(h => h.IsBlock && Security.Any(k => h.Host.Contains(k))).ToList();
        var otherBlocks = sw.HostsEntries.Count(h => h.IsBlock) - securityBlocks.Count;
        var broadExclusions = sw.DefenderExclusions.Where(IsBroadExclusion).ToList();

        card.Metric(S("Phần mềm điều khiển từ xa", "Remote-control software"),
                sw.RemoteTools.Count == 0 ? none : string.Join(", ", sw.RemoteTools.Select(t => t.Name)), null,
                sw.RemoteTools.Any(t => t.AutoStart || t.Running) ? Severity.Warning : sw.RemoteTools.Count > 0 ? Severity.Notice : Severity.Info)
            .Metric("Remote Desktop", sw.RdpEnabled switch { true => S("Đang mở", "Enabled"), false => S("Tắt", "Off"), _ => "—" }, null,
                sw.RdpEnabled == true ? Severity.Notice : Severity.Info)
            .Metric(S("Công cụ crack bản quyền", "Licence-crack tools"), sw.CrackTraces.Count == 0 ? none : $"{sw.CrackTraces.Count}", null,
                sw.CrackTraces.Count > 0 ? Severity.Warning : Severity.Info)
            .Metric(S("File hosts", "Hosts file"),
                sw.HostsEntries.Count == 0 ? S("Sạch", "Clean")
                : S($"{redirects.Count} chuyển hướng, {sw.HostsEntries.Count - redirects.Count} chặn", $"{redirects.Count} redirects, {sw.HostsEntries.Count - redirects.Count} blocks"), null,
                sensitiveRedirects.Count > 0 ? Severity.Critical : redirects.Count > 0 || securityBlocks.Count > 0 ? Severity.Warning : Severity.Info)
            .Metric("Proxy", sw.ProxyServer ?? sw.ProxyAutoConfigUrl ?? S("Không dùng", "Not used"), null,
                sw.ProxyServer is not null || sw.ProxyAutoConfigUrl is not null ? Severity.Warning : Severity.Info)
            .Metric(S("Chứng chỉ gốc lạ", "Unusual root certificates"), sw.SuspiciousRootCerts.Count == 0 ? none : string.Join(", ", sw.SuspiciousRootCerts), null,
                sw.SuspiciousRootCerts.Count > 0 ? Severity.Warning : Severity.Info)
            .Metric("Microsoft Defender",
                sw.DefenderDisabledByPolicy || sw.DefenderRealtimeDisabledByPolicy ? S("Bị tắt bằng chính sách", "Disabled by policy")
                : broadExclusions.Count > 0 ? S($"Bỏ qua {string.Join(", ", broadExclusions)}", $"Excludes {string.Join(", ", broadExclusions)}")
                : S("Bình thường", "Normal"), null,
                sw.DefenderDisabledByPolicy || sw.DefenderRealtimeDisabledByPolicy || broadExclusions.Count > 0 ? Severity.Warning : Severity.Info)
            .Metric("Windows Update", sw.WindowsUpdateDisabled ? S("Bị tắt", "Disabled") : S("Bình thường", "Normal"), null,
                sw.WindowsUpdateDisabled ? Severity.Notice : Severity.Info);

        // --- Điều khiển từ xa ---
        var persistent = sw.RemoteTools.Where(t => t.AutoStart || t.Running).ToList();
        if (persistent.Count > 0)
            card.Add("SW-RAT-001", Kind, Severity.Warning,
                S($"Phần mềm điều khiển từ xa đang chạy ngầm: {string.Join(", ", persistent.Select(t => t.Name))}",
                  $"Remote-control software running in the background: {string.Join(", ", persistent.Select(t => t.Name))}"),
                S($"{string.Join("; ", persistent.Select(t => $"{t.Name}: {t.Evidence}"))}. Phần mềm loại này cho người khác " +
                  "xem màn hình và điều khiển máy qua Internet. Chạy cùng Windows nghĩa là người đã cài (hoặc ai có mật khẩu truy cập " +
                  "cố định) có thể vào máy bất cứ lúc nào bạn bật mạng — chiêu quen thuộc để chờ người mua đăng nhập ngân hàng.",
                  $"{string.Join("; ", persistent.Select(t => $"{t.Name}: {t.Evidence}"))}. This kind of software lets someone else " +
                  "see the screen and control the machine over the Internet. Starting with Windows means whoever installed it (or anyone " +
                  "holding its fixed access password) can get in whenever you are online — a known trick to wait for the buyer to log in to their bank."),
                S("Sau khi mua: cài lại Windows sạch (xoá hết phân vùng) trước khi đăng nhập bất kỳ tài khoản nào. " +
                  "Tối thiểu phải gỡ các phần mềm trên ngay tại chỗ và đổi mật khẩu mọi tài khoản đã lỡ đăng nhập trên máy.",
                  "After buying: clean-install Windows (delete all partitions) before signing in to any account. " +
                  "At the very least uninstall the software above on the spot and change the password of every account already used on the machine."),
                penalty: 25, confidence: 0.85, source: EvidenceSource.Registry);
        else if (sw.RemoteTools.Count > 0)
            card.Add("SW-RAT-002", Kind, Severity.Notice,
                S($"Có cài phần mềm điều khiển từ xa: {string.Join(", ", sw.RemoteTools.Select(t => t.Name))}",
                  $"Remote-control software installed: {string.Join(", ", sw.RemoteTools.Select(t => t.Name))}"),
                S("Hiện không chạy và không tự khởi động, nhưng vẫn mở được bất cứ lúc nào.",
                  "It is not running and does not auto-start, but it can be launched at any time."),
                S("Gỡ đi nếu bạn không dùng, hoặc cài lại Windows sạch.", "Uninstall it if you do not use it, or clean-install Windows."),
                penalty: 6, confidence: 0.8, source: EvidenceSource.Registry);

        if (sw.RdpEnabled == true && !snapshot.Ownership.DomainJoined)
            card.Add("SW-RDP-001", Kind, Severity.Notice,
                S("Remote Desktop của Windows đang mở cho kết nối vào", "Windows Remote Desktop accepts incoming connections"),
                S("Máy cá nhân hiếm khi cần bật. Bật kèm mật khẩu yếu là đường vào quen thuộc của kẻ dò mật khẩu trên mạng.",
                  "Personal machines rarely need it. Enabled with a weak password it is a common way in for password-guessing attacks."),
                S("Tắt ở Cài đặt → Hệ thống → Màn hình nền từ xa nếu không dùng.", "Turn it off in Settings → System → Remote Desktop if you do not use it."),
                penalty: 4, confidence: 0.9, source: EvidenceSource.Registry);

        // --- Crack ---
        if (sw.CrackTraces.Count > 0)
            card.Add("SW-CRACK-001", Kind, Severity.Warning,
                S("Windows/Office được kích hoạt bằng công cụ crack", "Windows/Office activated with a crack tool"),
                S($"Dấu vết: {string.Join("; ", sw.CrackTraces.Take(6))}. Bản quyền \"kích hoạt sẵn\" kiểu này không hợp lệ, " +
                  "và các bản crack tải trên mạng là nguồn mã độc phổ biến nhất (đào coin, đánh cắp mật khẩu trình duyệt). " +
                  "Người bán quảng cáo \"Win bản quyền\" thì đây là nói sai.",
                  $"Traces: {string.Join("; ", sw.CrackTraces.Take(6))}. A \"pre-activated\" licence like this is not valid, " +
                  "and cracks downloaded from the web are the most common malware source (coin miners, browser-password stealers). " +
                  "If the seller advertised \"genuine Windows\", that claim is false."),
                S("Cài lại Windows sạch. Máy có bản quyền số theo bo mạch (máy hãng) sẽ tự kích hoạt lại khi có mạng; không có thì tính thêm tiền mua key.",
                  "Clean-install Windows. Branded machines with a digital licence tied to the board reactivate by themselves online; otherwise budget for a key."),
                penalty: 12, confidence: 0.85, source: EvidenceSource.FileSystem);

        // --- Hosts ---
        if (redirects.Count > 0)
        {
            var sample = string.Join(", ", (sensitiveRedirects.Count > 0 ? sensitiveRedirects : redirects).Take(5).Select(h => $"{h.Host} → {h.Address}"));
            card.Add("SW-HOSTS-001", Kind, sensitiveRedirects.Count > 0 ? Severity.Critical : Severity.Warning,
                sensitiveRedirects.Count > 0
                    ? S("File hosts chuyển hướng trang ngân hàng/tài khoản về địa chỉ lạ", "The hosts file redirects bank/account sites to unknown addresses")
                    : S("File hosts chuyển hướng tên miền về địa chỉ lạ", "The hosts file redirects domains to unknown addresses"),
                S($"{sample}. Gõ đúng địa chỉ trang web vẫn bị đưa tới máy chủ khác — trang giả trông y hệt thật để lấy mật khẩu và mã OTP.",
                  $"{sample}. Even typing the correct address sends you to a different server — a fake page that looks identical to steal passwords and OTP codes."),
                S("Không đăng nhập bất kỳ tài khoản nào trên Windows này. Cài lại Windows sạch sau khi mua.",
                  "Do not sign in to any account on this Windows. Clean-install Windows after buying."),
                penalty: sensitiveRedirects.Count > 0 ? 40 : 15, confidence: 0.9, source: EvidenceSource.FileSystem);
        }

        if (securityBlocks.Count > 0)
            card.Add("SW-HOSTS-002", Kind, Severity.Warning,
                S("File hosts chặn cập nhật Windows hoặc phần mềm diệt virus", "The hosts file blocks Windows Update or antivirus"),
                S($"Bị chặn: {string.Join(", ", securityBlocks.Take(6).Select(h => h.Host))}. Mã độc và crack hay làm vậy để không bị phát hiện.",
                  $"Blocked: {string.Join(", ", securityBlocks.Take(6).Select(h => h.Host))}. Malware and cracks do this to avoid detection."),
                S("Cài lại Windows sạch.", "Clean-install Windows."),
                penalty: 10, confidence: 0.85, source: EvidenceSource.FileSystem);
        else if (otherBlocks >= 20)
            card.Add("SW-HOSTS-003", Kind, Severity.Notice,
                S($"File hosts chặn {otherBlocks} tên miền", $"The hosts file blocks {otherBlocks} domains"),
                S("Thường do chặn quảng cáo hoặc crack phần mềm (Adobe...) để lại.", "Usually left by ad-blocking or software cracks (Adobe...)."),
                penalty: 2, confidence: 0.7, source: EvidenceSource.FileSystem);

        // --- Proxy, chứng chỉ ---
        if (sw.ProxyServer is not null || sw.ProxyAutoConfigUrl is not null)
            card.Add("SW-PROXY-001", Kind, Severity.Warning,
                S("Mọi truy cập web đang đi qua proxy", "All web traffic goes through a proxy"),
                S($"Proxy: {sw.ProxyServer ?? sw.ProxyAutoConfigUrl}. Máy cá nhân hầu như không cần. Proxy lạ có thể ghi lại hoặc sửa nội dung bạn duyệt web.",
                  $"Proxy: {sw.ProxyServer ?? sw.ProxyAutoConfigUrl}. Personal machines almost never need one. An unknown proxy can log or alter what you browse."),
                S("Tắt ở Cài đặt → Mạng & Internet → Proxy, hoặc cài lại Windows.", "Turn it off in Settings → Network & Internet → Proxy, or reinstall Windows."),
                penalty: 10, confidence: 0.8, source: EvidenceSource.Registry);

        if (sw.SuspiciousRootCerts.Count > 0)
            card.Add("SW-CERT-001", Kind, Severity.Warning,
                S("Có chứng chỉ gốc lạ — HTTPS có thể bị đọc trộm", "Unusual root certificate — HTTPS can be intercepted"),
                S($"{string.Join(", ", sw.SuspiciousRootCerts.Take(5))}. Ai giữ khoá riêng của chứng chỉ gốc có thể làm giả mọi trang web " +
                  "mà trình duyệt vẫn hiện ổ khoá xanh.",
                  $"{string.Join(", ", sw.SuspiciousRootCerts.Take(5))}. Whoever holds the private key of a root certificate can forge any website " +
                  "while the browser still shows a padlock."),
                S("Cài lại Windows sạch trước khi đăng nhập ngân hàng hay email.", "Clean-install Windows before signing in to banking or email."),
                penalty: 15, confidence: 0.75, source: EvidenceSource.Registry);

        // --- Defender, Windows Update ---
        if (sw.DefenderDisabledByPolicy || sw.DefenderRealtimeDisabledByPolicy || broadExclusions.Count > 0)
            card.Add("SW-DEF-001", Kind, Severity.Warning,
                S("Microsoft Defender bị tắt hoặc được dặn bỏ qua cả vùng lớn", "Microsoft Defender is disabled or told to skip large areas"),
                S((sw.DefenderDisabledByPolicy || sw.DefenderRealtimeDisabledByPolicy ? "Defender bị tắt bằng chính sách nhóm. " : string.Empty) +
                  (broadExclusions.Count > 0 ? $"Bỏ qua: {string.Join(", ", broadExclusions)}. " : string.Empty) +
                  "Tắt diệt virus là việc crack và mã độc làm đầu tiên để không bị xoá.",
                  (sw.DefenderDisabledByPolicy || sw.DefenderRealtimeDisabledByPolicy ? "Defender is disabled by group policy. " : string.Empty) +
                  (broadExclusions.Count > 0 ? $"Excluded: {string.Join(", ", broadExclusions)}. " : string.Empty) +
                  "Turning antivirus off is the first thing cracks and malware do to avoid removal."),
                S("Cài lại Windows sạch.", "Clean-install Windows."),
                penalty: 12, confidence: 0.85, source: EvidenceSource.Registry);

        if (sw.WindowsUpdateDisabled)
            card.Add("SW-WU-001", Kind, Severity.Notice,
                S("Windows Update bị tắt", "Windows Update is disabled"),
                S("Máy không nhận bản vá bảo mật. Có thể chủ cũ chỉ ngại cập nhật, nhưng crack cũng hay tắt.",
                  "The machine receives no security patches. The previous owner may simply have disliked updates, but cracks often turn it off too."),
                S("Bật lại hoặc cài lại Windows.", "Turn it back on or reinstall Windows."),
                penalty: 4, confidence: 0.9, source: EvidenceSource.Registry);

        card.Headline(card.HasFindingAtLeast(Severity.Warning)
            ? S("Windows người bán để lại không an toàn — cài lại sạch trước khi đăng nhập tài khoản", "The Windows left by the seller is not safe — clean-install before signing in to accounts")
            : S("Không thấy phần mềm nguy hiểm người bán để lại", "No risky leftover software found"));

        return card.Build();
    }

    /// <summary>Loại trừ rộng: cả ổ đĩa, thư mục hệ thống, thư mục người dùng, hoặc đuôi file chạy được.</summary>
    internal static bool IsBroadExclusion(string x)
    {
        var v = x.Trim().TrimEnd('\\', '/').ToLowerInvariant();
        if (v is "*" or "*.*") return true;
        if (v.Length <= 2 && v.EndsWith(':')) return true;                     // C:
        if (v is "exe" or ".exe" or "dll" or ".dll" or "ps1" or ".ps1" or "bat" or ".bat" or "scr" or ".scr") return true;
        return v is @"c:\windows" or @"c:\windows\system32" or @"c:\users" or @"c:\program files" or @"c:\program files (x86)" or @"c:\programdata"
               || v.StartsWith("%temp%") || v.EndsWith(@"\appdata\local\temp") || v.EndsWith(@"\appdata\roaming") || v is "%appdata%" or "%userprofile%";
    }
}
