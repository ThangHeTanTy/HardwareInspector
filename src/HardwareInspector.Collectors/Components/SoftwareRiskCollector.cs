using System.Diagnostics;
using System.Security.Cryptography.X509Certificates;
using HardwareInspector.Core.Abstractions;
using HardwareInspector.Core.Models;
using HardwareInspector.Core.Models.Components;
using Microsoft.Win32;
using static HardwareInspector.Core.Localization.Loc;

namespace HardwareInspector.Collectors.Components;

/// <summary>
/// Tìm phần mềm nguy hiểm người bán để lại trên máy.
///
/// Chiêu thường gặp: cài sẵn UltraViewer/TeamViewer/AnyDesk chạy ngầm cùng Windows "để hỗ trợ từ xa",
/// rồi chờ người mua đăng nhập ngân hàng. Hoặc sửa file hosts cho trang ngân hàng trỏ về máy chủ giả,
/// cài chứng chỉ gốc để đọc trộm HTTPS, tắt Defender để mã độc không bị bắt.
///
/// Chỉ đọc registry, danh sách tiến trình và vài file hệ thống — không quét virus,
/// không gửi gì ra ngoài. Mỗi nguồn bọc try riêng: thiếu quyền ở một chỗ không làm hỏng chỗ khác.
/// </summary>
public sealed class SoftwareRiskCollector : IInfoCollector
{
    public string Name => S("Phần mềm nguy hiểm để lại", "Risky leftover software");
    public int Order => 56;

    /// <summary>Tên sản phẩm, tên dịch vụ, tên tiến trình, chuỗi nhận diện trong danh sách cài đặt.</summary>
    private sealed record RemoteTool(string Name, string[] Services, string[] Processes, string[] Installed);

    private static readonly RemoteTool[] Tools =
    {
        new("TeamViewer", new[] { "TeamViewer" }, new[] { "TeamViewer", "TeamViewer_Service" }, new[] { "TeamViewer" }),
        new("AnyDesk", new[] { "AnyDesk" }, new[] { "AnyDesk" }, new[] { "AnyDesk" }),
        new("UltraViewer", new[] { "UltraViewService" }, new[] { "UltraViewer_Desktop", "UltraViewer_Service" }, new[] { "UltraViewer" }),
        new("RustDesk", new[] { "RustDesk" }, new[] { "rustdesk" }, new[] { "RustDesk" }),
        new("Chrome Remote Desktop", new[] { "chromoting" }, new[] { "remoting_host" }, new[] { "Chrome Remote Desktop" }),
        new("Splashtop", new[] { "SplashtopRemoteService" }, new[] { "SRService", "SRServer" }, new[] { "Splashtop Streamer" }),
        new("Radmin", new[] { "RServer3" }, new[] { "rserver3" }, new[] { "Radmin Server" }),
        new("VNC", new[] { "tvnserver", "uvnc_service", "vncserver", "winvnc" }, new[] { "tvnserver", "winvnc", "vncserver" }, new[] { "TightVNC", "UltraVNC", "RealVNC", "TigerVNC" }),
        new("LogMeIn", new[] { "LogMeIn" }, new[] { "LogMeIn", "LMIGuardianSvc" }, new[] { "LogMeIn" }),
        new("ScreenConnect / ConnectWise", new[] { "ScreenConnect Client" }, new[] { "ScreenConnect.ClientService" }, new[] { "ScreenConnect Client" }),
        new("AeroAdmin", Array.Empty<string>(), new[] { "AeroAdmin" }, new[] { "AeroAdmin" }),
        new("Ammyy Admin", Array.Empty<string>(), new[] { "AA_v3", "Ammyy" }, new[] { "Ammyy" }),
        new("DWAgent", new[] { "DWAgent" }, new[] { "dwagsvc", "dwagent" }, new[] { "DWAgent" }),
        new("MeshCentral Agent", new[] { "Mesh Agent" }, new[] { "MeshAgent" }, new[] { "Mesh Agent" }),
        new("NetSupport", new[] { "Client32" }, new[] { "client32" }, new[] { "NetSupport" }),
        new("Supremo", new[] { "SupremoService" }, new[] { "Supremo", "SupremoService" }, new[] { "Supremo" }),
        new("ToDesk", new[] { "ToDesk_Service" }, new[] { "ToDesk", "ToDesk_Service" }, new[] { "ToDesk" }),
        new("Sunlogin", new[] { "SunloginService" }, new[] { "SunloginClient" }, new[] { "Sunlogin" }),
        new("HopToDesk", Array.Empty<string>(), new[] { "HopToDesk" }, new[] { "HopToDesk" }),
        new("Atera", new[] { "AteraAgent" }, new[] { "AteraAgent" }, new[] { "AteraAgent" }),
        new("NinjaRMM", new[] { "NinjaRMMAgent" }, new[] { "NinjaRMMAgent" }, new[] { "NinjaRMMAgent" }),
    };

    public Task CollectAsync(SystemSnapshot snapshot, CancellationToken ct = default)
    {
        var info = snapshot.Software;

        var processes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Try(() => { foreach (var p in Process.GetProcesses()) using (p) processes.Add(p.ProcessName); });
        var installed = new List<string>();
        Try(() => installed.AddRange(InstalledPrograms()));

        Try(() => ReadRemoteTools(info, processes, installed));
        Try(() => ReadRdp(info));
        Try(() => ReadCrack(info, processes));
        Try(() => ReadHosts(info));
        Try(() => ReadProxy(info));
        Try(() => ReadRootCerts(info));
        Try(() => ReadDefender(info));
        Try(() => ReadWindowsUpdate(info));

        info.Collected = true;
        return Task.CompletedTask;
    }

    private static void Try(Action action)
    {
        try { action(); } catch { }
    }

    // ------------------------------------------------------------------

    private static void ReadRemoteTools(SoftwareRiskInfo info, HashSet<string> processes, List<string> installed)
    {
        foreach (var tool in Tools)
        {
            var evidence = new List<string>();
            var autoStart = false;
            foreach (var svc in tool.Services)
            {
                if (ServiceStart(svc) is not { } start) continue;
                evidence.Add(S($"dịch vụ {svc}", $"service {svc}"));
                autoStart |= start <= 2;
            }

            var running = tool.Processes.Any(processes.Contains);
            if (running) evidence.Add(S("đang chạy", "running"));

            var listed = installed.FirstOrDefault(n => tool.Installed.Any(k => n.Contains(k, StringComparison.OrdinalIgnoreCase)));
            if (listed is not null) evidence.Add(S($"đã cài ({listed})", $"installed ({listed})"));

            // Bản chạy tức thời không cần cài (AnyDesk, UltraViewer portable) đôi khi có trong Run.
            if (RunKeyMentions(tool.Processes.Concat(new[] { tool.Name.Split(' ')[0] })))
            {
                evidence.Add(S("tự chạy khi đăng nhập", "starts at sign-in"));
                autoStart = true;
            }

            if (evidence.Count > 0)
                info.RemoteTools.Add(new RemoteToolHit(tool.Name, string.Join(", ", evidence.Distinct()), running, autoStart));
        }
    }

    private static void ReadRdp(SoftwareRiskInfo info)
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Terminal Server");
        if (key?.GetValue("fDenyTSConnections") is int deny) info.RdpEnabled = deny == 0;
    }

    private static void ReadCrack(SoftwareRiskInfo info, HashSet<string> processes)
    {
        var t = info.CrackTraces;
        foreach (var svc in new[] { "Service_KMS", "KMSELDI", "KMSpico", "KMSAutoS" })
            if (ServiceStart(svc) is not null) t.Add(S($"dịch vụ {svc}", $"service {svc}"));

        foreach (var proc in new[] { "KMSpico", "KMSELDI", "AutoPico", "KMSAuto", "KMSAuto Net", "KMSSS", "AutoKMS" })
            if (processes.Contains(proc)) t.Add(S($"tiến trình {proc}", $"process {proc}"));

        var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var data = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var paths = new[]
        {
            Path.Combine(pf, "KMSpico"), Path.Combine(pf86, "KMSpico"),
            Path.Combine(win, "KMSAutoS"), Path.Combine(data, "KMSAutoS"), Path.Combine(data, "KMSAuto"),
            Path.Combine(win, "AutoKMS"), Path.Combine(win, "SECOH-QAD.exe"), Path.Combine(win, "SECOH-QAD.dll"),
            Path.Combine(win, "System32", "SECOH-QAD.exe"), Path.Combine(win, "System32", "SppExtComObjHook.dll"),
            Path.Combine(win, "System32", "SppExtComObjPatcher.exe")
        };
        foreach (var p in paths)
            if (File.Exists(p) || Directory.Exists(p)) t.Add(p);

        var tasks = Path.Combine(win, "System32", "Tasks");
        Try(() =>
        {
            foreach (var f in Directory.EnumerateFiles(tasks, "*", SearchOption.AllDirectories))
            {
                var name = Path.GetFileName(f);
                if (new[] { "AutoKMS", "KMSAuto", "AutoPico", "KMSpico", "KMS_VL", "Activation-Renewal", "KMSELDI" }
                    .Any(k => name.Contains(k, StringComparison.OrdinalIgnoreCase)))
                    t.Add(S($"tác vụ hẹn giờ {name}", $"scheduled task {name}"));
            }
        });

        using var spp = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SoftwareProtectionPlatform");
        if (spp?.GetValue("KeyManagementServiceName") is string kms && !string.IsNullOrWhiteSpace(kms))
        {
            info.KmsServer = kms.Trim();
            // KMS trỏ về chính máy là dấu hiệu chắc chắn của crack giả lập KMS.
            if (info.KmsServer.StartsWith("127.", StringComparison.Ordinal) || info.KmsServer.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
                info.KmsServer is "0.0.0.0" or "::1")
                t.Add(S($"máy chủ kích hoạt KMS giả lập trên chính máy ({info.KmsServer})", $"KMS activation emulated on the machine itself ({info.KmsServer})"));
        }

        var distinct = t.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        t.Clear();
        t.AddRange(distinct);
    }

    private static void ReadHosts(SoftwareRiskInfo info)
    {
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts");
        if (!File.Exists(path)) return;
        foreach (var raw in File.ReadLines(path).Take(20000))
        {
            var line = raw;
            var hash = line.IndexOf('#');
            if (hash >= 0) line = line[..hash];
            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;
            foreach (var host in parts.Skip(1))
            {
                if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
                    host.Equals("localhost.localdomain", StringComparison.OrdinalIgnoreCase) ||
                    host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) ||
                    !host.Contains('.')) continue;
                info.HostsEntries.Add(new HostsEntry(parts[0], host.ToLowerInvariant()));
                if (info.HostsEntries.Count >= 2000) return;
            }
        }
    }

    private static void ReadProxy(SoftwareRiskInfo info)
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings");
        if (key is null) return;
        if (key.GetValue("ProxyEnable") is int on && on == 1 && key.GetValue("ProxyServer") is string server && !string.IsNullOrWhiteSpace(server))
            info.ProxyServer = server.Trim();
        if (key.GetValue("AutoConfigURL") is string pac && !string.IsNullOrWhiteSpace(pac))
            info.ProxyAutoConfigUrl = pac.Trim();
    }

    private static readonly string[] MitmNames =
        { "Superfish", "eDellRoot", "DSDTestProvider", "Fiddler", "DO_NOT_TRUST", "mitmproxy", "Charles Proxy", "PortSwigger", "Komodia", "PrivDog", "Sendori" };

    private static void ReadRootCerts(SoftwareRiskInfo info)
    {
        foreach (var location in new[] { StoreLocation.LocalMachine, StoreLocation.CurrentUser })
        {
            Try(() =>
            {
                using var store = new X509Store(StoreName.Root, location);
                store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
                foreach (var cert in store.Certificates)
                {
                    using (cert)
                    {
                        var subject = cert.Subject;
                        var known = MitmNames.FirstOrDefault(n => subject.Contains(n, StringComparison.OrdinalIgnoreCase));
                        var hasKey = false;
                        try { hasKey = cert.HasPrivateKey; } catch { }

                        // Chứng chỉ phát triển của Visual Studio / dotnet (CN=localhost) hợp lệ và hay gặp.
                        var devCert = subject.Contains("CN=localhost", StringComparison.OrdinalIgnoreCase) ||
                                      subject.Contains("ASP.NET Core", StringComparison.OrdinalIgnoreCase) ||
                                      subject.Contains("IIS Express", StringComparison.OrdinalIgnoreCase);
                        if (known is not null || (hasKey && !devCert))
                            info.SuspiciousRootCerts.Add($"{cert.GetNameInfo(X509NameType.SimpleName, false)} ({(known is not null ? known : S("có khoá riêng", "has private key"))})");
                    }
                }
            });
        }
    }

    private static void ReadDefender(SoftwareRiskInfo info)
    {
        using (var pol = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows Defender"))
        {
            if (pol?.GetValue("DisableAntiSpyware") is int d && d == 1) info.DefenderDisabledByPolicy = true;
            using var rtp = pol?.OpenSubKey("Real-Time Protection");
            if (rtp?.GetValue("DisableRealtimeMonitoring") is int r && r == 1) info.DefenderRealtimeDisabledByPolicy = true;
        }

        foreach (var root in new[] { @"SOFTWARE\Microsoft\Windows Defender\Exclusions", @"SOFTWARE\Policies\Microsoft\Windows Defender\Exclusions" })
        foreach (var kind in new[] { "Paths", "Extensions", "Processes" })
        {
            Try(() =>
            {
                using var key = Registry.LocalMachine.OpenSubKey($@"{root}\{kind}");
                if (key is null) return;
                foreach (var name in key.GetValueNames())
                    if (!string.IsNullOrWhiteSpace(name) && !info.DefenderExclusions.Contains(name, StringComparer.OrdinalIgnoreCase))
                        info.DefenderExclusions.Add(name);
            });
        }
    }

    private static void ReadWindowsUpdate(SoftwareRiskInfo info)
    {
        using (var au = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU"))
            if (au?.GetValue("NoAutoUpdate") is int n && n == 1) info.WindowsUpdateDisabled = true;
        if (ServiceStart("wuauserv") == 4) info.WindowsUpdateDisabled = true;
    }

    // ------------------------------------------------------------------

    /// <summary>Giá trị Start của dịch vụ: 2 = tự động, 3 = thủ công, 4 = bị tắt. Null nếu không có dịch vụ.</summary>
    private static int? ServiceStart(string service)
    {
        using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{service}");
        if (key is null) return null;
        return key.GetValue("Start") is int start ? start : 3;
    }

    private static IEnumerable<string> InstalledPrograms()
    {
        var roots = new (RegistryKey Hive, string Path)[]
        {
            (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
            (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
            (Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Uninstall"),
        };
        var names = new List<string>();
        foreach (var (hive, path) in roots)
        {
            Try(() =>
            {
                using var root = hive.OpenSubKey(path);
                if (root is null) return;
                foreach (var sub in root.GetSubKeyNames())
                {
                    using var k = root.OpenSubKey(sub);
                    if (k?.GetValue("DisplayName") is string n && !string.IsNullOrWhiteSpace(n)) names.Add(n.Trim());
                }
            });
        }
        return names;
    }

    private static bool RunKeyMentions(IEnumerable<string> words)
    {
        var list = words.Where(w => w.Length >= 4).ToList();
        foreach (var (hive, path) in new[]
                 {
                     (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run"),
                     (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run"),
                     (Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run"),
                 })
        {
            try
            {
                using var key = hive.OpenSubKey(path);
                if (key is null) continue;
                foreach (var name in key.GetValueNames())
                {
                    var value = key.GetValue(name)?.ToString() ?? string.Empty;
                    if (list.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase) || value.Contains(w, StringComparison.OrdinalIgnoreCase)))
                        return true;
                }
            }
            catch { }
        }
        return false;
    }
}
