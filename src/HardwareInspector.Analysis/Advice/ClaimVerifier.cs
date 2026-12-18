using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using HardwareInspector.Core.Models;
using HardwareInspector.Core.Models.Assessment;
using HardwareInspector.Core.Models.Components;
using HardwareInspector.Core.Models.Diagnostics;
using static HardwareInspector.Core.Localization.Loc;

namespace HardwareInspector.Analysis.Advice;

/// <summary>
/// Đối chiếu lời rao của người bán với thông số máy đọc được.
///
/// Chiêu phổ biến nhất của người bán gian không phải là làm giả linh kiện mà là nói sai:
/// rao "i7" cho máy i5, "16 GB" cho máy 8 GB, "SSD 512" cho ổ cơ, "màn 144 Hz" cho màn 60 Hz,
/// "mới 100%" cho máy đã chạy vài nghìn giờ. Người mua thiếu kinh nghiệm không biết soi
/// thông số ở đâu, nên chỉ cần chép lại tin rao — phần đối chiếu để máy làm.
///
/// Tin rao viết tự do, nên mọi thứ đều đọc theo kiểu chịu lỗi: chữ hoa thường, có dấu hay không dấu,
/// "gen 8", "thế hệ 8", "8th" đều hiểu như nhau. Không bóc tách được thì báo "không tự kiểm được"
/// kèm giá trị thật để người dùng tự so, chứ không đoán.
/// </summary>
public static class ClaimVerifier
{
    public static List<ClaimCheck> Verify(SystemSnapshot s, MachineAssessment a)
    {
        var claims = s.Claims;
        var list = new List<ClaimCheck>();
        if (!claims.Any) return list;

        var codes = a.Components.SelectMany(c => c.Findings).Select(f => f.Code)
            .Concat(s.AuthenticityFindings.Select(f => f.Code)).ToHashSet(StringComparer.Ordinal);

        if (!string.IsNullOrWhiteSpace(claims.Cpu)) list.Add(CheckCpu(claims.Cpu, s, codes));
        if (!string.IsNullOrWhiteSpace(claims.Ram)) list.Add(CheckRam(claims.Ram, s));
        if (!string.IsNullOrWhiteSpace(claims.Storage)) list.Add(CheckStorage(claims.Storage, s, codes));
        if (!string.IsNullOrWhiteSpace(claims.Gpu)) list.Add(CheckGpu(claims.Gpu, s, codes));
        if (!string.IsNullOrWhiteSpace(claims.Screen)) list.Add(CheckScreen(claims.Screen, s));
        if (!string.IsNullOrWhiteSpace(claims.Battery) && s.IsLaptop) list.Add(CheckBattery(claims.Battery, s));
        if (claims.Condition != ClaimedCondition.NotStated) list.Add(CheckCondition(claims.Condition, s));
        return list;
    }

    // ==================================================================
    // CPU
    // ==================================================================

    private sealed record CpuId(string Brand, string Family, int? Tier, int? Number, string Suffix, int? Generation);

    private static ClaimCheck CheckCpu(string claimed, SystemSnapshot s, HashSet<string> codes)
    {
        var item = "CPU";
        var cpu = s.PrimaryCpu;
        var actualName = cpu is null ? string.Empty
            : !string.IsNullOrWhiteSpace(cpu.CpuId.BrandString) ? cpu.CpuId.BrandString : cpu.Name;
        var actualText = CleanCpuName(actualName);
        if (cpu is null || string.IsNullOrWhiteSpace(actualName))
            return new(item, claimed, "—", ClaimStatus.Unverifiable, S("Không đọc được tên CPU.", "Could not read the CPU name."));

        var renamed = codes.Contains("AUTH-CPU-001")
            ? S(" Lưu ý: tên CPU trong Windows không khớp mã nhận dạng của chip — tên có thể đã bị sửa.",
                " Note: the CPU name in Windows does not match the chip's own ID — the name may have been edited.")
            : string.Empty;

        var c = ParseCpu(Fold(claimed), fromClaim: true);
        var act = ParseCpu(Fold(actualName), fromClaim: false);

        if (c is null || act is null)
            return new(item, claimed, actualText, ClaimStatus.Unverifiable,
                S("Không nhận ra tên CPU trong lời rao — hãy tự so với dòng bên phải.",
                  "Could not recognise the CPU in the listing — compare it with the value on the right yourself.") + renamed);

        if (c.Brand != act.Brand)
            return new(item, claimed, actualText, ClaimStatus.Mismatch,
                S($"Lời rao là CPU {c.Brand}, máy thật dùng CPU {act.Brand}.", $"The listing says a {c.Brand} CPU; the machine has a {act.Brand} CPU.") + renamed)
            { Serious = true };

        // Có số model đầy đủ: phải trùng số.
        if (c.Number is { } cn && act.Number is { } an)
        {
            if (cn == an && c.Tier == act.Tier && c.Family == act.Family)
            {
                if (c.Suffix.Length > 0 && act.Suffix.Length > 0 && c.Suffix != act.Suffix)
                    return new(item, claimed, actualText, ClaimStatus.Mismatch,
                        S($"Cùng số model nhưng khác hậu tố ({c.Suffix} so với {act.Suffix}) — hậu tố quyết định công suất và hiệu năng.",
                          $"Same model number but a different suffix ({c.Suffix} vs {act.Suffix}) — the suffix sets power and performance.") + renamed)
                    { Serious = true };
                return new(item, claimed, actualText, ClaimStatus.Match, renamed.Trim());
            }

            var better = Compare(act, c) > 0;
            return new(item, claimed, actualText, better ? ClaimStatus.Better : ClaimStatus.Mismatch,
                (better
                    ? S("Máy thật dùng CPU khác nhưng không thấp hơn lời rao.", "The machine has a different CPU, but not a lower one than claimed.")
                    : S("Máy thật dùng CPU thấp hơn lời rao.", "The machine has a lower CPU than claimed.")) + renamed)
            { Serious = !better };
        }

        // Chỉ ghi cấp (i5, i7, Ryzen 5...) và có thể có đời.
        if (c.Tier is { } ct && act.Tier is { } at && c.Family == act.Family)
        {
            if (at < ct)
                return new(item, claimed, actualText, ClaimStatus.Mismatch,
                    S($"Lời rao là dòng {ct}, máy thật là dòng {at}.", $"The listing says tier {ct}; the machine is tier {at}.") + renamed)
                { Serious = true };
            if (c.Generation is { } cg && act.Generation is { } ag && ag != cg)
                return new(item, claimed, actualText, ag > cg ? ClaimStatus.Better : ClaimStatus.Mismatch,
                    (ag > cg
                        ? S($"Đời CPU thật ({ag}) mới hơn lời rao ({cg}).", $"The real CPU generation ({ag}) is newer than claimed ({cg}).")
                        : S($"Lời rao là đời {cg}, máy thật là đời {ag} — chênh nhau nhiều về hiệu năng và giá.",
                            $"The listing says generation {cg}; the machine is generation {ag} — a big gap in performance and price.")) + renamed)
                { Serious = ag < cg };
            if (at > ct)
                return new(item, claimed, actualText, ClaimStatus.Better, renamed.Trim());
            var note = c.Generation is null
                ? S("Lời rao không ghi đời CPU. Cùng là \"i7\" nhưng đời 4 và đời 12 chênh nhau rất xa — luôn hỏi rõ số model.",
                    "The listing does not give the CPU generation. An \"i7\" from gen 4 and one from gen 12 are worlds apart — always ask for the model number.")
                : string.Empty;
            return new(item, claimed, actualText, ClaimStatus.Match, (note + renamed).Trim());
        }

        return new(item, claimed, actualText, ClaimStatus.Unverifiable,
            S("Lời rao không đủ chi tiết để so — hãy tự so với dòng bên phải.", "The listing is not detailed enough to compare — check the value on the right yourself.") + renamed);
    }

    /// <summary>So sánh thô hai CPU cùng hãng: cấp, rồi đời, rồi số model. Dương nghĩa là <paramref name="x"/> cao hơn.</summary>
    private static int Compare(CpuId x, CpuId y)
    {
        if (x.Family != y.Family) return 0;
        if (x.Tier != y.Tier) return (x.Tier ?? 0).CompareTo(y.Tier ?? 0);
        if (x.Generation != y.Generation) return (x.Generation ?? 0).CompareTo(y.Generation ?? 0);
        return (x.Number ?? 0).CompareTo(y.Number ?? 0);
    }

    private static readonly Regex IntelCore = new(@"\bI\s?([3579])\s*-?\s*(\d{3,5})\s*([A-Z]{0,3}\d?)\b", RegexOptions.Compiled);
    private static readonly Regex IntelUltra = new(@"ULTRA\s*([3579])\s*-?\s*(\d{3})\s*([A-Z]{0,2})\b", RegexOptions.Compiled);
    private static readonly Regex Ryzen = new(@"RYZEN\s*([3579])\s*(?:PRO\s*)?(\d{4})\s*([A-Z]{0,3})\b", RegexOptions.Compiled);
    private static readonly Regex IntelTier = new(@"\b(?:CORE\s*)?I\s?([3579])\b", RegexOptions.Compiled);
    private static readonly Regex UltraTier = new(@"ULTRA\s*([3579])\b", RegexOptions.Compiled);
    private static readonly Regex RyzenTier = new(@"RYZEN\s*([3579])\b", RegexOptions.Compiled);
    private static readonly Regex Generation = new(@"(?:GEN|THE\s*HE|DOI|THEHE)\s*(\d{1,2})\b|\b(\d{1,2})\s*(?:TH|ND|RD|ST)\b", RegexOptions.Compiled);
    private static readonly Regex OtherCpu = new(@"\b(XEON|PENTIUM|CELERON|ATHLON)\b[^\d]*(\d{3,5})?", RegexOptions.Compiled);

    private static CpuId? ParseCpu(string f, bool fromClaim)
    {
        var amdHint = f.Contains("RYZEN") || f.Contains("AMD") || f.Contains("ATHLON");
        var intelHint = f.Contains("INTEL") || f.Contains("CORE") || IntelTier.IsMatch(f) || f.Contains("ULTRA") ||
                        f.Contains("XEON") || f.Contains("PENTIUM") || f.Contains("CELERON");

        Match m;
        if ((m = IntelUltra.Match(f)).Success)
        {
            var n = int.Parse(m.Groups[2].Value);
            return new("Intel", "Ultra", int.Parse(m.Groups[1].Value), n, m.Groups[3].Value, n / 100);
        }
        if ((m = IntelCore.Match(f)).Success)
        {
            var digits = m.Groups[2].Value;
            var n = int.Parse(digits);
            return new("Intel", "Core", int.Parse(m.Groups[1].Value), n, m.Groups[3].Value, IntelGeneration(digits));
        }
        if ((m = Ryzen.Match(f)).Success)
        {
            var n = int.Parse(m.Groups[2].Value);
            return new("AMD", "Ryzen", int.Parse(m.Groups[1].Value), n, m.Groups[3].Value, n / 1000);
        }

        int? gen = null;
        if (fromClaim && Generation.Match(f) is { Success: true } g)
            gen = int.Parse(g.Groups[1].Success ? g.Groups[1].Value : g.Groups[2].Value);

        if ((m = UltraTier.Match(f)).Success) return new("Intel", "Ultra", int.Parse(m.Groups[1].Value), null, string.Empty, gen);
        if ((m = RyzenTier.Match(f)).Success) return new("AMD", "Ryzen", int.Parse(m.Groups[1].Value), null, string.Empty, gen);
        if ((m = IntelTier.Match(f)).Success) return new("Intel", "Core", int.Parse(m.Groups[1].Value), null, string.Empty, gen);

        if ((m = OtherCpu.Match(f)).Success)
        {
            var family = m.Groups[1].Value;
            int? n = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : null;
            return new(family == "ATHLON" ? "AMD" : "Intel", family, 0, n, string.Empty, null);
        }

        if (amdHint) return new("AMD", "?", null, null, string.Empty, gen);
        if (intelHint) return new("Intel", "?", null, null, string.Empty, gen);
        return null;
    }

    /// <summary>
    /// Đời CPU Intel Core theo số model: i7-920 là đời 1, i7-8650U đời 8, i5-1135G7 đời 11,
    /// i5-1235U đời 12 (bốn chữ số bắt đầu bằng 1 là đời 10–13 bản tiết kiệm điện), i7-12700H đời 12.
    /// </summary>
    private static int? IntelGeneration(string digits) => digits.Length switch
    {
        3 => 1,
        4 when digits[0] == '1' => int.Parse(digits[..2]),
        4 => digits[0] - '0',
        5 => int.Parse(digits[..2]),
        _ => null
    };

    private static string CleanCpuName(string name) =>
        Regex.Replace(name.Replace("(R)", "").Replace("(TM)", "").Replace(" CPU", ""), @"\s+", " ").Trim();

    // ==================================================================
    // RAM
    // ==================================================================

    private static ClaimCheck CheckRam(string claimed, SystemSnapshot s)
    {
        const string item = "RAM";
        var f = Fold(claimed);
        var installed = s.Memory.Modules.Sum(m => m.CapacityBytes);
        if (installed <= 0) installed = s.Memory.TotalPhysicalBytes;
        if (installed <= 0)
            return new(item, claimed, "—", ClaimStatus.Unverifiable, S("Không đọc được dung lượng RAM.", "Could not read the RAM size."));

        var actualGb = installed / 1073741824d;
        var actualType = s.Memory.Modules.Select(m => m.MemoryType).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)) ?? string.Empty;
        var actualText = $"{Math.Round(actualGb):0} GB {actualType}".Trim();

        var m = Regex.Match(f, @"(\d{1,3})\s*(?:GB|G)?\b");
        if (!m.Success)
            return new(item, claimed, actualText, ClaimStatus.Unverifiable, S("Không thấy dung lượng trong lời rao.", "No size found in the listing."));
        var claimedGb = int.Parse(m.Groups[1].Value);

        var typeNote = string.Empty;
        var dm = Regex.Match(f, @"DDR\s?([345])");
        var at = Regex.Match(Fold(actualType), @"DDR\s?([345])");
        var typeWrong = dm.Success && at.Success && dm.Groups[1].Value != at.Groups[1].Value;
        if (typeWrong)
            typeNote = S($" Lời rao là DDR{dm.Groups[1].Value}, máy thật dùng DDR{at.Groups[1].Value}.",
                         $" The listing says DDR{dm.Groups[1].Value}; the machine uses DDR{at.Groups[1].Value}.");

        if (actualGb + 0.6 < claimedGb)
            return new(item, claimed, actualText, ClaimStatus.Mismatch,
                S($"Máy thật chỉ có {Math.Round(actualGb):0} GB, ít hơn lời rao {claimedGb} GB.",
                  $"The machine has only {Math.Round(actualGb):0} GB, less than the {claimedGb} GB claimed.") + typeNote)
            { Serious = true };
        if (actualGb > claimedGb + 0.6)
            return new(item, claimed, actualText, ClaimStatus.Better, typeNote.Trim());
        return new(item, claimed, actualText, typeWrong ? ClaimStatus.Mismatch : ClaimStatus.Match, typeNote.Trim());
    }

    // ==================================================================
    // Ổ lưu trữ
    // ==================================================================

    private static ClaimCheck CheckStorage(string claimed, SystemSnapshot s, HashSet<string> codes)
    {
        var item = S("Ổ lưu trữ", "Storage");
        var f = Fold(claimed);
        var drives = s.StorageDevices.Where(d => !d.BusType.Contains("USB", StringComparison.OrdinalIgnoreCase) && d.CapacityBytes > 0).ToList();
        if (drives.Count == 0)
            return new(item, claimed, "—", ClaimStatus.Unverifiable, S("Không đọc được ổ nào.", "No drives could be read."));

        var actualGb = drives.Sum(d => d.CapacityBytes) / 1e9;
        var actualText = string.Join(" + ", drives.Select(d =>
            $"{FormatGb(d.CapacityBytes / 1e9)} {(d.BusType.Contains("NVMe", StringComparison.OrdinalIgnoreCase) ? "NVMe SSD" : d.IsSsd ? "SATA SSD" : "HDD")}"));

        double claimedGb = 0;
        foreach (Match m in Regex.Matches(f, @"(?<![\d.])(\d+(?:[.,]\d+)?)\s*(TB|T|GB|G)?\b"))
        {
            var value = double.Parse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
            var unit = m.Groups[2].Value;
            if (unit.StartsWith('T')) claimedGb += value * 1000;
            else if (unit.StartsWith('G')) claimedGb += value;
            else if (value >= 64) claimedGb += value;          // "512", "256": hiểu là GB
            else if (value is >= 1 and <= 8 && value == Math.Floor(value) && !f.Contains("M.2") && !f.Contains("M2")) claimedGb += value * 1000;
        }

        var claimsSsd = f.Contains("SSD") || f.Contains("NVME") || f.Contains("M.2") || f.Contains("M2");
        var claimsNvme = f.Contains("NVME") || f.Contains("PCIE");
        var hasSsd = drives.Any(d => d.IsSsd);
        var hasNvme = drives.Any(d => d.BusType.Contains("NVMe", StringComparison.OrdinalIgnoreCase));

        var notes = new List<string>();
        var status = ClaimStatus.Match;
        var serious = false;

        if (claimedGb <= 0)
        {
            status = ClaimStatus.Unverifiable;
            notes.Add(S("Không thấy dung lượng trong lời rao.", "No capacity found in the listing."));
        }
        else if (actualGb < claimedGb * 0.93)
        {
            status = ClaimStatus.Mismatch; serious = true;
            notes.Add(S($"Tổng dung lượng thật {FormatGb(actualGb)}, ít hơn lời rao {FormatGb(claimedGb)}.",
                        $"Real total capacity is {FormatGb(actualGb)}, less than the {FormatGb(claimedGb)} claimed."));
        }
        else if (actualGb > claimedGb * 1.1)
        {
            status = ClaimStatus.Better;
        }

        if (claimsSsd && !hasSsd)
        {
            status = ClaimStatus.Mismatch; serious = true;
            notes.Add(S("Lời rao có SSD nhưng máy chỉ có ổ cơ (HDD) — chậm hơn hàng chục lần.",
                        "The listing says SSD but the machine only has a hard disk (HDD) — dozens of times slower."));
        }
        else if (claimsNvme && !hasNvme)
        {
            if (status != ClaimStatus.Mismatch) status = ClaimStatus.Mismatch;
            notes.Add(S("Lời rao là SSD NVMe nhưng máy dùng SSD SATA — chậm hơn khoảng 3–6 lần khi chép file lớn.",
                        "The listing says NVMe SSD but the machine uses a SATA SSD — about 3–6 times slower for large copies."));
        }

        if (codes.Contains("AUTH-SSD-001") || codes.Contains("AUTH-SSD-003") || codes.Contains("SSD-FAKE-001"))
            notes.Add(S("Có dấu hiệu ổ giả — xem phần Ổ lưu trữ và chạy bài Kiểm tra dung lượng thật.",
                        "There are signs of a fake drive — see the Storage section and run the real-capacity test."));

        return new(item, claimed, actualText, status, string.Join(" ", notes)) { Serious = serious };
    }

    private static string FormatGb(double gb) =>
        gb >= 1000 ? $"{gb / 1000:0.#} TB" : $"{gb:0} GB";

    // ==================================================================
    // Card đồ hoạ
    // ==================================================================

    private sealed record GpuId(string Vendor, string Family, int Number, string Suffix);

    private static readonly Regex GpuModel = new(
        @"\b(RTX|GTX|GT|MX|RX|ARC\s*[AB]?)\s*-?\s*(\d{3,4})\s*(TI|SUPER|XTX|XT|S)?\b|\b(?:QUADRO\s*|RTX\s*)?([TPA])(\d{3,4})\b",
        RegexOptions.Compiled);

    private static ClaimCheck CheckGpu(string claimed, SystemSnapshot s, HashSet<string> codes)
    {
        var item = S("Card đồ hoạ", "Graphics card");
        var f = Fold(claimed);
        var dgpu = s.GraphicsAdapters.FirstOrDefault(g => g.IsDiscrete);
        var vramGb = dgpu is null ? 0 : (int)Math.Round(dgpu.VideoMemoryBytes / 1073741824d);
        var actualText = dgpu is null
            ? S("Chỉ có card tích hợp", "Integrated graphics only") +
              (s.GraphicsAdapters.FirstOrDefault() is { } ig ? $" ({ig.Name})" : string.Empty)
            : $"{dgpu.Name}{(vramGb > 0 ? $" {vramGb} GB" : string.Empty)}";

        var renamed = codes.Contains("AUTH-GPU-001") || codes.Contains("AUTH-GPU-002") || codes.Contains("GPU-SPEC-001");
        var renamedNote = renamed
            ? S(" Card có dấu hiệu bị đổi tên/nạp vBIOS khác — tên hiển thị không đáng tin, xem phần Card đồ hoạ.",
                " The card shows signs of being renamed/flashed — its displayed name cannot be trusted; see the Graphics section.")
            : string.Empty;

        var claimId = ParseGpu(f);
        var claimsIntegrated = claimId is null &&
            Regex.IsMatch(f, @"ONBOARD|TICH HOP|INTEL|IRIS|UHD|VEGA|RADEON GRAPHICS|APU|KHONG CARD|KHONG CO CARD");

        if (claimsIntegrated)
            return new(item, claimed, actualText, dgpu is null ? ClaimStatus.Match : ClaimStatus.Better, string.Empty);

        if (claimId is null)
            return new(item, claimed, actualText, ClaimStatus.Unverifiable,
                S("Không nhận ra tên card trong lời rao — hãy tự so với dòng bên phải.", "Could not recognise the card in the listing — compare it with the value on the right yourself.") + renamedNote);

        if (dgpu is null)
            return new(item, claimed, actualText, ClaimStatus.Mismatch,
                S("Lời rao có card rời nhưng máy chỉ có card tích hợp.", "The listing says a dedicated card but the machine only has integrated graphics."))
            { Serious = true };

        var actId = ParseGpu(Fold(dgpu.Name));
        var notes = new List<string>();
        var status = ClaimStatus.Match;
        var serious = renamed;

        if (actId is null)
        {
            status = ClaimStatus.Unverifiable;
            notes.Add(S("Không nhận ra tên card của máy — hãy tự so.", "Could not recognise the machine's card name — compare yourself."));
        }
        else if (actId.Vendor != claimId.Vendor)
        {
            status = ClaimStatus.Mismatch; serious = true;
            notes.Add(S($"Lời rao là card {claimId.Vendor}, máy thật dùng card {actId.Vendor}.", $"The listing says a {claimId.Vendor} card; the machine has a {actId.Vendor} card."));
        }
        else if (actId.Family == claimId.Family && actId.Number == claimId.Number)
        {
            if (actId.Suffix != claimId.Suffix && claimId.Suffix.Length > 0)
            {
                status = ClaimStatus.Mismatch; serious = true;
                notes.Add(S($"Lời rao là bản {claimId.Suffix}, máy thật không phải bản {claimId.Suffix} — yếu hơn rõ rệt.",
                            $"The listing says the {claimId.Suffix} version; the machine does not have it — noticeably slower."));
            }
            else if (actId.Suffix.Length > 0 && claimId.Suffix.Length == 0)
                status = ClaimStatus.Better;
        }
        else
        {
            var higher = GpuRank(actId) > GpuRank(claimId);
            status = higher ? ClaimStatus.Better : ClaimStatus.Mismatch;
            serious |= !higher;
            notes.Add(higher
                ? S("Card khác lời rao nhưng có vẻ không thấp hơn — hãy chạy bài tải GPU để chắc chắn.",
                    "A different card from the listing but apparently not a lower one — run the GPU stress test to be sure.")
                : S("Máy thật dùng card thấp hơn lời rao.", "The machine has a lower card than claimed."));
        }

        var vm = Regex.Match(f, @"(\d{1,2})\s*G(?:B)?\b");
        if (vm.Success && vramGb > 0 && int.Parse(vm.Groups[1].Value) > vramGb + 0.5)
        {
            status = ClaimStatus.Mismatch; serious = true;
            notes.Add(S($"Lời rao {vm.Groups[1].Value} GB VRAM, card thật có {vramGb} GB.", $"The listing says {vm.Groups[1].Value} GB VRAM; the real card has {vramGb} GB."));
        }

        if (renamed && status == ClaimStatus.Match) status = ClaimStatus.Mismatch;
        return new(item, claimed, actualText, status, (string.Join(" ", notes) + renamedNote).Trim()) { Serious = serious && status == ClaimStatus.Mismatch };
    }

    private static GpuId? ParseGpu(string f)
    {
        var m = GpuModel.Match(f);
        if (!m.Success) return null;
        if (m.Groups[1].Success)
        {
            var family = Regex.Replace(m.Groups[1].Value, @"\s+", "");
            var vendor = family is "RX" ? "AMD" : family.StartsWith("ARC") ? "Intel" : "NVIDIA";
            return new(vendor, family.StartsWith("ARC") ? "ARC" : family, int.Parse(m.Groups[2].Value), m.Groups[3].Value);
        }
        return new("NVIDIA", "PRO-" + m.Groups[4].Value, int.Parse(m.Groups[5].Value), string.Empty);
    }

    /// <summary>
    /// Xếp hạng thô để biết card thật "cao hơn" hay "thấp hơn" lời rao. Chỉ dùng khi hai tên khác nhau,
    /// và chỉ để chọn chữ Tốt hơn / Thấp hơn — kết luận cuối vẫn dựa vào bài tải GPU.
    /// </summary>
    private static double GpuRank(GpuId g)
    {
        var tier = g.Number % 100;                      // 3060 → 60, 1650 → 50
        var gen = g.Number / 100;                       // 3060 → 30, 1650 → 16
        var family = g.Family switch { "RTX" => 3, "GTX" => 2, "RX" => 2.5, "ARC" => 2.5, "MX" or "GT" => 1, _ => 2 };
        var suffix = g.Suffix is "TI" or "SUPER" or "XT" or "XTX" ? 5 : 0;
        return family * 1000 + tier * 10 + gen + suffix;
    }

    // ==================================================================
    // Màn hình
    // ==================================================================

    private static ClaimCheck CheckScreen(string claimed, SystemSnapshot s)
    {
        var item = S("Màn hình", "Screen");
        var f = Fold(claimed);
        var d = s.IsLaptop
            ? s.Displays.FirstOrDefault(x => x.IsInternal) ?? s.Displays.FirstOrDefault(x => x.IsPrimary)
            : s.Displays.FirstOrDefault(x => x.IsPrimary) ?? s.Displays.FirstOrDefault();
        if (d is null)
            return new(item, claimed, "—", ClaimStatus.Unverifiable, S("Không đọc được màn hình.", "Could not read the display."));

        var nativeW = d.NativeWidthPx ?? d.WidthPx;
        var nativeH = d.NativeHeightPx ?? d.HeightPx;
        var maxHz = Math.Max(d.MaxRefreshHz ?? 0, d.RefreshHz ?? 0);
        var actualText = string.Join(" · ", new[]
        {
            d.DiagonalInches is { } diag ? $"~{diag}\"" : null,
            nativeW > 0 ? $"{nativeW}x{nativeH}" : null,
            maxHz > 0 ? $"{maxHz} Hz" : null
        }.Where(x => x is not null));

        var notes = new List<string>();
        var status = ClaimStatus.Match;
        var serious = false;
        var parsedAny = false;

        // Độ phân giải: so bề ngang, vì "2K" có thể là 2560x1440 hay 2560x1600.
        var claimedW = ClaimedWidth(f);
        if (claimedW is { } cw && nativeW > 0)
        {
            parsedAny = true;
            if (nativeW < cw * 0.95)
            {
                status = ClaimStatus.Mismatch; serious = true;
                notes.Add(S($"Độ phân giải gốc của tấm nền là {nativeW}x{nativeH}, thấp hơn lời rao — có thể màn đã bị thay tấm nền rẻ hơn.",
                            $"The panel's native resolution is {nativeW}x{nativeH}, lower than claimed — the panel may have been swapped for a cheaper one."));
            }
            else if (nativeW > cw * 1.05) status = Worse(status, ClaimStatus.Better);
        }

        var hz = Regex.Match(f, @"(\d{2,3})\s*HZ");
        if (hz.Success && maxHz > 0)
        {
            parsedAny = true;
            var claimedHz = int.Parse(hz.Groups[1].Value);
            if (maxHz + 3 < claimedHz)
            {
                status = ClaimStatus.Mismatch;
                notes.Add(S($"Lời rao {claimedHz} Hz nhưng tấm nền khai tối đa {maxHz} Hz. Mở Cài đặt → Hiển thị → Hiển thị nâng cao xem có tuỳ chọn {claimedHz} Hz không; không có thì lời rao sai.",
                            $"The listing says {claimedHz} Hz but the panel declares at most {maxHz} Hz. Open Settings → Display → Advanced display and look for a {claimedHz} Hz option; if there is none, the listing is wrong."));
            }
        }

        var inch = Regex.Match(f, @"(\d{2}(?:[.,]\d)?)\s*(?:INCH|INCHES|IN\b|""|'')|\b(1[0-9]|2[0-9]|3[0-4])[.,](\d)\b");
        if (inch.Success && d.DiagonalInches is { } actualInch)
        {
            parsedAny = true;
            var text = inch.Groups[1].Success ? inch.Groups[1].Value : $"{inch.Groups[2].Value}.{inch.Groups[3].Value}";
            var claimedInch = double.Parse(text.Replace(',', '.'), CultureInfo.InvariantCulture);
            if (Math.Abs(claimedInch - actualInch) > 1.2)
            {
                status = ClaimStatus.Mismatch;
                notes.Add(S($"Kích thước tấm nền khai khoảng {actualInch}\", lời rao {claimedInch}\".", $"The panel declares about {actualInch}\"; the listing says {claimedInch}\"."));
            }
        }

        if (!parsedAny)
        {
            status = ClaimStatus.Unverifiable;
            notes.Add(S("Không thấy kích thước, độ phân giải hay tần số quét trong lời rao.", "No size, resolution or refresh rate found in the listing."));
        }
        return new(item, claimed, actualText, status, string.Join(" ", notes)) { Serious = serious };
    }

    private static ClaimStatus Worse(ClaimStatus current, ClaimStatus next) =>
        current == ClaimStatus.Mismatch ? current : next;

    private static int? ClaimedWidth(string f)
    {
        var m = Regex.Match(f, @"(\d{3,4})\s*[X×*]\s*(\d{3,4})");
        if (m.Success) return int.Parse(m.Groups[1].Value);
        if (Regex.IsMatch(f, @"\b4K\b|UHD|2160P")) return 3840;
        if (Regex.IsMatch(f, @"\b3K\b|2880")) return 2880;
        if (Regex.IsMatch(f, @"2[.,]5K|QHD\+|1600P|\b2K\b|\bQHD\b|1440P|WQHD")) return 2560;
        if (Regex.IsMatch(f, @"FHD|FULL\s*HD|1080P|1200P|WUXGA")) return 1920;
        if (Regex.IsMatch(f, @"HD\+|900P")) return 1600;
        if (Regex.IsMatch(f, @"\bHD\b|768P")) return 1366;
        return null;
    }

    // ==================================================================
    // Pin
    // ==================================================================

    private static ClaimCheck CheckBattery(string claimed, SystemSnapshot s)
    {
        var item = S("Pin", "Battery");
        var b = s.PrimaryBattery;
        if (b?.HealthPercent is not { } health)
            return new(item, claimed, "—", ClaimStatus.Unverifiable, S("Không đọc được độ chai pin.", "Could not read battery wear."));

        var actualText = S($"Sức khoẻ {health:0}%", $"Health {health:0}%") +
                         (b.CycleCount is { } cycles ? S($", {cycles} chu kỳ sạc", $", {cycles} charge cycles") : string.Empty);
        var m = Regex.Match(Fold(claimed), @"(\d{2,3})");
        if (!m.Success)
            return new(item, claimed, actualText, ClaimStatus.Unverifiable, S("Không thấy phần trăm trong lời rao.", "No percentage found in the listing."));

        var claimedPct = int.Parse(m.Groups[1].Value);
        if (health + 5 < claimedPct)
            return new(item, claimed, actualText, ClaimStatus.Mismatch,
                S($"Pin thật còn {health:0}%, thấp hơn lời rao {claimedPct}%.", $"The battery is really at {health:0}%, below the {claimedPct}% claimed."))
            { Serious = health + 15 < claimedPct };
        return new(item, claimed, actualText, health > claimedPct + 5 ? ClaimStatus.Better : ClaimStatus.Match, string.Empty);
    }

    // ==================================================================
    // Tình trạng: "mới 100%", "like new"
    // ==================================================================

    private static ClaimCheck CheckCondition(ClaimedCondition condition, SystemSnapshot s)
    {
        var item = S("Tình trạng", "Condition");
        var claimed = SellerClaims.ConditionText(condition);

        var drives = s.StorageDevices.Where(d => !d.BusType.Contains("USB", StringComparison.OrdinalIgnoreCase)).ToList();
        var hours = drives.Select(d => d.PowerOnHours).Where(h => h.HasValue).Select(h => h!.Value).DefaultIfEmpty(-1).Max();
        var powerCycles = drives.Select(d => d.PowerCycleCount).Where(h => h.HasValue).Select(h => h!.Value).DefaultIfEmpty(-1).Max();
        var writtenTb = drives.Select(d => d.TeraBytesWritten).Where(h => h.HasValue).Select(h => h!.Value).DefaultIfEmpty(-1).Max();
        var battery = s.PrimaryBattery;
        var batteryCycles = battery?.CycleCount ?? -1;
        var health = battery?.HealthPercent;

        var facts = new List<string>();
        if (hours >= 0) facts.Add(S($"ổ đã chạy {hours:N0} giờ", $"drive powered on for {hours:N0} h"));
        if (powerCycles >= 0) facts.Add(S($"{powerCycles:N0} lần bật máy", $"{powerCycles:N0} power-ons"));
        if (writtenTb >= 0) facts.Add(S($"đã ghi {writtenTb:0.##} TB", $"{writtenTb:0.##} TB written"));
        if (batteryCycles >= 0) facts.Add(S($"pin {batteryCycles} chu kỳ", $"battery {batteryCycles} cycles"));
        var actualText = facts.Count > 0 ? string.Join(", ", facts) : "—";

        if (facts.Count == 0)
            return new(item, claimed, actualText, ClaimStatus.Unverifiable,
                S("Không đọc được bộ đếm giờ của ổ hay chu kỳ pin (cần quyền Administrator).",
                  "Could not read drive hours or battery cycles (needs Administrator rights)."));

        switch (condition)
        {
            case ClaimedCondition.New:
            {
                var used = hours > 30 || powerCycles > 60 || batteryCycles > 5 || writtenTb > 0.5;
                return used
                    ? new(item, claimed, actualText, ClaimStatus.Mismatch,
                        S("Máy mới thật chỉ có vài chục giờ chạy ổ và dưới 5 chu kỳ pin. Máy này đã qua sử dụng — không trả giá máy mới.",
                          "A genuinely new machine has a few dozen drive hours and under 5 battery cycles. This one has been used — do not pay a new-machine price."))
                      { Serious = true }
                    : new(item, claimed, actualText, ClaimStatus.Match,
                        S("Bộ đếm khớp với máy mới. Vẫn kiểm tra tem, seal hộp và ngày kích hoạt bảo hành.",
                          "The counters fit a new machine. Still check the seals, box and warranty activation date."));
            }
            case ClaimedCondition.LikeNew:
            {
                var heavy = hours > 2000 || batteryCycles > 150 || health < 85;
                var veryHeavy = hours > 5000 || batteryCycles > 300 || health < 70;
                return heavy
                    ? new(item, claimed, actualText, ClaimStatus.Mismatch,
                        S("Mức sử dụng vượt xa kiểu \"like new\" — đây là máy đã dùng nhiều, nên trả giá như máy cũ thường.",
                          "Usage is far beyond \"like new\" — this machine has seen real use; pay an ordinary used price."))
                      { Serious = veryHeavy }
                    : new(item, claimed, actualText, ClaimStatus.Match, string.Empty);
            }
            default:
                return new(item, claimed, actualText, ClaimStatus.Match, string.Empty);
        }
    }

    // ==================================================================

    /// <summary>Chữ hoa, bỏ dấu tiếng Việt (đ → D) để "thế hệ" và "the he" so như nhau.</summary>
    internal static string Fold(string text)
    {
        var normalized = text.Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalized.Length);
        foreach (var ch in normalized)
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch);
        return sb.ToString().Normalize(NormalizationForm.FormC).ToUpperInvariant();
    }
}
