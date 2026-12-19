using System.ComponentModel;
using HardwareInspector.Core.Localization;

namespace HardwareInspector.App.Localization;

/// <summary>
/// Chuỗi giao diện, tra theo khoá.
///
/// Khác với câu chữ trong phần phân tích (dùng Loc.S ngay tại chỗ), chuỗi giao diện
/// phải tra theo khoá vì XAML chỉ gọi được indexer chứ không gọi được hàm hai tham số.
/// Lớp này phát PropertyChanged cho chỉ mục rỗng khi đổi ngôn ngữ, nhờ đó mọi binding
/// trong cửa sổ tự cập nhật mà không cần dựng lại giao diện.
///
/// Cách dùng trong XAML:
///   Text="{Binding [Btn.Scan], Source={StaticResource Ui}}"
/// </summary>
public sealed class UiStrings : INotifyPropertyChanged
{
    public static UiStrings Instance { get; } = new();

    /// <summary>
    /// Constructor để public có chủ đích: XAML tự tạo một thực thể riêng trong
    /// từ điển tài nguyên, còn code dùng Instance. Hai thực thể không cần biết nhau
    /// vì cả hai đều tự lắng nghe Loc.Changed, nên chỉ cần đổi Loc.Current là
    /// cả giao diện lẫn code cùng cập nhật.
    /// </summary>
    public UiStrings()
    {
        Loc.Changed += (_, _) => Refresh();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Chuỗi rỗng báo cho WPF rằng mọi chỉ mục đều đã thay đổi.</summary>
    public void Refresh() =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));

    public string this[string key] =>
        Table.TryGetValue(key, out var pair)
            ? Loc.S(pair.Vi, pair.En)
            : key;

    private readonly record struct Pair(string Vi, string En);

    private static readonly Dictionary<string, Pair> Table = new(StringComparer.Ordinal)
    {
        // --- Thanh lệnh ---
        ["App.Eyebrow"] = new("THẨM ĐỊNH PHẦN CỨNG", "HARDWARE INSPECTION"),
        ["Btn.Scan"] = new("Bắt đầu kiểm tra", "Start inspection"),
        ["Btn.Guided"] = new("Kiểm tra từng bước", "Step-by-step check"),
        ["Btn.Guided.Tip"] = new("Dẫn bạn đi qua mọi bài kiểm tra theo thứ tự, không bỏ sót bước nào. Hợp với người lần đầu đi xem máy cũ.",
                                 "Walks you through every check in order so nothing is missed. Ideal the first time you inspect a used machine."),
        ["Btn.Stress"] = new("Chạy tải nặng", "Run stress test"),
        ["Btn.Stress.Tip"] = new("Ép CPU, RAM, ổ đĩa rồi GPU chạy hết công suất, kiểm tra VRAM khi card còn nóng, sau đó đo lại nhiệt độ (khoảng 9 phút)",
                                "Push CPU, RAM, disk and then the GPU to full load, test VRAM while the card is still hot, then re-measure temperatures (about 9 minutes)"),
        ["Btn.ScreenTest"] = new("Kiểm tra màn hình", "Test display"),
        ["Btn.DeviceTest"] = new("Thử bàn phím & thiết bị", "Test keyboard & devices"),
        ["Btn.DeviceTest.Tip"] = new("Thử từng phím, touchpad, loa trái/phải, micro và webcam. Kết quả được tính vào kết luận mua.",
                                     "Test every key, the touchpad, left/right speakers, microphone and webcam. Results count towards the buying verdict."),
        ["Btn.ExportHtml"] = new("Xuất biên bản", "Export report"),
        ["Btn.ExportJson"] = new("Xuất JSON", "Export JSON"),
        ["Btn.Cancel"] = new("Dừng", "Stop"),
        ["Btn.CopyAll"] = new("Sao chép tất cả", "Copy all"),
        ["Btn.CopyAll.Tip"] = new("Chép toàn bộ thông số và phát hiện của linh kiện này ra clipboard",
                                  "Copy every metric and finding for this component to the clipboard"),
        ["Btn.OpenWarranty"] = new("Mở trang tra cứu", "Open lookup page"),
        ["Combo.Display.Tip"] = new("Chọn màn hình sẽ chạy bài kiểm tra màu",
                                    "Pick the display that the colour test will run on"),
        ["Combo.Language.Tip"] = new("Đổi ngôn ngữ hiển thị", "Change display language"),

        // --- Thẻ kết luận ---
        ["Verdict.Trust"] = new("MỨC TIN CẬY KHI MUA LẠI", "SECOND-HAND TRUST LEVEL"),
        ["Verdict.Overview.Tip"] = new(
            "Mô hình tổng thể các linh kiện đọc được và cách chúng nối với nhau. Màu cột mốc trên mỗi linh kiện là mức đánh giá của linh kiện đó.",
            "Overview of every detected component and how they connect. The marker colour on each part is that part's rating."),

        // --- Tên các thẻ ---
        ["Tab.Components"] = new("Linh kiện", "Components"),
        ["Tab.Advice"] = new("Mua hay không", "Buy or not"),
        ["Tab.Compare"] = new("So sánh máy", "Compare machines"),
        ["Tab.Claims"] = new("Lời người bán", "Seller's claims"),
        ["Claims.Eyebrow"] = new("ĐỐI CHIẾU LỜI RAO VỚI MÁY THẬT", "CHECK THE LISTING AGAINST THE REAL MACHINE"),
        ["Claims.Intro"] = new(
            "Chép lại những gì người bán rao (tin đăng, tin nhắn, lời nói) vào các ô dưới, ô nào không rao thì để trống, rồi bấm Đối chiếu. Ứng dụng so với thông số đọc trực tiếp từ phần cứng: nói sai CPU, RAM, ổ, card, độ phân giải hay \"mới 100%\" là dấu hiệu người bán không trung thực — đừng tin các lời hứa khác của họ.",
            "Copy what the seller claims (the listing, messages, what they said) into the boxes below, leave the rest empty, then press Check. The app compares it with specs read directly from the hardware: a wrong CPU, RAM, drive, card, resolution or \"brand new\" claim shows the seller is not honest — do not trust their other promises either."),
        ["Claims.Cpu"] = new("CPU", "CPU"),
        ["Claims.Cpu.Tip"] = new("Ví dụ: i7-8650U, i5 gen 10, Ryzen 5 5600H", "e.g. i7-8650U, i5 10th gen, Ryzen 5 5600H"),
        ["Claims.Ram"] = new("RAM", "RAM"),
        ["Claims.Ram.Tip"] = new("Ví dụ: 16GB DDR4", "e.g. 16GB DDR4"),
        ["Claims.Storage"] = new("Ổ lưu trữ", "Storage"),
        ["Claims.Storage.Tip"] = new("Ví dụ: SSD NVMe 512GB + HDD 1TB", "e.g. NVMe SSD 512GB + HDD 1TB"),
        ["Claims.Gpu"] = new("Card đồ hoạ", "Graphics card"),
        ["Claims.Gpu.Tip"] = new("Ví dụ: RTX 3060 6GB, hoặc \"onboard\" nếu không có card rời", "e.g. RTX 3060 6GB, or \"onboard\" if there is no dedicated card"),
        ["Claims.Screen"] = new("Màn hình", "Screen"),
        ["Claims.Screen.Tip"] = new("Ví dụ: 15.6 inch FHD 144Hz, 14\" 2.5K", "e.g. 15.6 inch FHD 144Hz, 14\" 2.5K"),
        ["Claims.Battery"] = new("Pin (%)", "Battery (%)"),
        ["Claims.Battery.Tip"] = new("Ví dụ: pin 90%", "e.g. battery 90%"),
        ["Claims.Condition"] = new("Tình trạng", "Condition"),
        ["Claims.Cond.NotStated"] = new("Không ghi", "Not stated"),
        ["Claims.Cond.New"] = new("Mới 100% / nguyên seal", "Brand new / sealed"),
        ["Claims.Cond.LikeNew"] = new("Like new / lướt / dùng rất ít", "Like new / barely used"),
        ["Claims.Cond.Used"] = new("Đã qua sử dụng", "Used"),
        ["Claims.Check"] = new("Đối chiếu", "Check"),
        ["Claims.Clear"] = new("Xoá lời rao", "Clear"),
        ["Claims.Said"] = new("Người bán nói:", "Seller says:"),
        ["Claims.Real"] = new("Máy thật:", "Machine has:"),
        ["Claims.None"] = new("Chưa đối chiếu. Quét máy, nhập lời rao rồi bấm Đối chiếu.", "Not checked yet. Scan the machine, enter the claims, then press Check."),
        ["Claims.SummaryLie"] = new("⚠ {0} điểm SAI LỜI RAO — người bán đã nói sai thông số quan trọng.", "⚠ {0} claim(s) DO NOT MATCH — the seller misstated key specs."),
        ["Claims.SummaryMinor"] = new("{0} điểm lệch nhỏ so với lời rao — dùng để trả giá.", "{0} minor difference(s) from the listing — use them to negotiate."),
        ["Claims.SummaryOk"] = new("Máy khớp với những gì người bán rao.", "The machine matches what the seller claimed."),
        ["Compare.Eyebrow"] = new("SO SÁNH CÁC MÁY ĐÃ XEM", "COMPARE THE MACHINES YOU HAVE SEEN"),
        ["Compare.Intro"] = new(
            "Mỗi máy được tính tổng tiền thật phải bỏ ra = giá người bán + chi phí sửa ước tính. Máy đáng tiền nhất là máy có điểm cao nhất trên mỗi triệu đồng bỏ ra. Máy thuộc diện \"Không nên mua\" bị loại khỏi xếp hạng.",
            "Each machine's real cost = the seller's price + the estimated repair cost. The best value is the highest score per million dong spent. \"Do not buy\" machines are excluded from the ranking."),
        ["Compare.SaveHeader"] = new("Lưu máy này để so sánh", "Save this machine for comparison"),
        ["Compare.Nickname"] = new("Tên gợi nhớ", "Nickname"),
        ["Compare.Price"] = new("Giá người bán (vd 12,5tr)", "Seller's price (e.g. 12.5tr)"),
        ["Compare.Save"] = new("Lưu vào danh sách so sánh", "Save to comparison list"),
        ["Compare.Saved"] = new("Đã lưu \"{0}\" vào danh sách so sánh.", "Saved \"{0}\" to the comparison list."),
        ["Compare.Score"] = new("Điểm", "Score"),
        ["Compare.Repairs"] = new("Chi phí sửa", "Repairs"),
        ["Compare.Price.Short"] = new("Giá bán", "Price"),
        ["Compare.Total"] = new("Tổng thực", "Real total"),
        ["Compare.Best"] = new("ĐÁNG TIỀN NHẤT", "BEST VALUE"),
        ["Compare.Remove"] = new("Xoá", "Remove"),
        ["Advice.Eyebrow"] = new("KẾT LUẬN CHO NGƯỜI MUA", "VERDICT FOR THE BUYER"),
        ["Advice.Blockers"] = new("Vì sao không nên mua", "Why not to buy"),
        ["Advice.Conditions"] = new("Người bán phải làm xong trước khi bạn trả tiền", "The seller must do these before you pay"),
        ["Advice.Repairs"] = new("Chi phí khắc phục ước tính", "Estimated repair costs"),
        ["Advice.Upgrades"] = new("Nâng cấp nên cân nhắc (không bắt buộc)", "Upgrades worth considering (optional)"),
        ["Advice.Total"] = new("Tổng chi phí khắc phục: ", "Total repair cost: "),
        ["Advice.Tip"] = new("Gợi ý trả giá", "Negotiation tip"),
        ["Advice.None"] = new("Không có khoản nào.", "Nothing here."),
        ["Advice.PriceNote"] = new(
            "Giá là mức tham khảo thị trường Việt Nam cho linh kiện phổ thông kèm công thay, để khoảng rộng có chủ đích. Hỏi thêm cửa hàng quen trước khi chốt.",
            "Prices are Vietnamese market references for common parts including labour, kept deliberately wide. Check with a shop you trust before deciding."),
        ["Tab.CrossCheck"] = new("Đối chiếu chéo", "Cross-checks"),
        ["Tab.Benchmark"] = new("Kiểm tra tải", "Stress test"),
        ["Tab.Warranty"] = new("Bảo hành", "Warranty"),
        ["Tab.Manual"] = new("Kiểm tra tay", "Manual checks"),

        // --- Khối chi tiết linh kiện ---
        ["Detail.Specs"] = new("Thông số kỹ thuật", "Specifications"),
        ["Detail.Sensors"] = new("Cảm biến (min / trung bình / max)", "Sensors (min / average / max)"),
        ["Detail.Findings"] = new("Phát hiện và khuyến nghị", "Findings and recommendations"),
        ["Detail.Score"] = new("Điểm ", "Score "),
        ["Display.Port.Header"] = new("Cổng thật của màn hình", "Actual display port"),
        ["Display.Port.Hint"] = new(
            "Bộ chuyển đổi (adapter, hoặc chip chuyển sau cổng VGA trên bo) có thể làm phần mềm nhận sai cổng. Nếu khác dây cắm thực tế, chọn lại ở đây — kết quả được tính lại ngay và ghi nhớ cho lần sau.",
            "Converters (adapters, or the converter chip behind a motherboard VGA port) can hide the real port. If this differs from the actual cable, pick it here — the result is recalculated and remembered."),
        ["Display.Port.Screen"] = new("Màn {0}", "Display {0}"),
        ["Display.Port.Auto"] = new("Tự nhận diện ({0})", "Auto-detect ({0})"),
        ["Detail.Action"] = new("Nên làm: ", "What to do: "),

        // --- Thẻ đối chiếu chéo ---
        ["Cross.Eyebrow"] = new("ĐỐI CHIẾU GIỮA CÁC NGUỒN DỮ LIỆU ĐỘC LẬP",
                                "CROSS-CHECKS BETWEEN INDEPENDENT DATA SOURCES"),
        ["Cross.Intro"] = new(
            "Mỗi linh kiện mang một loại đồng hồ riêng: số giờ chạy của ổ cứng, số chu kỳ của pin, năm sản xuất tấm nền, ngày sản xuất pin. Trên một máy nguyên bản và được mô tả trung thực, tất cả kể cùng một câu chuyện. Phần này tìm chỗ chúng mâu thuẫn.",
            "Every component carries its own clock: drive power-on hours, battery cycle count, panel manufacture year, battery manufacture date. On an untouched machine described honestly, they all tell the same story. This section looks for where they contradict each other."),

        // --- Thẻ kiểm tra tải ---
        ["Bench.Eyebrow"] = new("KẾT QUẢ CHẠY TẢI", "STRESS TEST RESULTS"),
        ["Bench.Intro"] = new(
            "Các con số dưới đây không nhằm so sánh hiệu năng với máy khác. Mục đích của bài chạy tải là dựng lên tình huống nóng thật sự, để nhiệt độ và xung nhịp bộc lộ vấn đề tản nhiệt mà lúc máy nghỉ không thể thấy. Hãy xem lại tab Linh kiện sau khi chạy xong.",
            "These numbers are not for comparing against other machines. The point of the stress run is to create genuine heat, so that temperatures and clock speeds expose cooling problems that stay hidden at idle. Revisit the Components tab once it finishes."),

        // --- Thẻ bảo hành ---
        ["War.Eyebrow"] = new("TRA BẢO HÀNH THEO SERIAL", "WARRANTY LOOKUP BY SERIAL"),
        ["War.Intro"] = new(
            "Ứng dụng không tự gửi serial của bạn đi đâu cả. Bấm vào một dòng sẽ chép serial vào clipboard và mở trang tra cứu của hãng để bạn tự đối chiếu. Điều cần nhìn không chỉ là còn hạn hay không, mà là model mà trang bảo hành trả về có trùng với máy đang cầm hay không — lệch model nghĩa là serial không thuộc máy này.",
            "The app never sends your serial anywhere. Clicking a row copies the serial to your clipboard and opens the vendor's lookup page so you can check it yourself. What matters is not only whether coverage is still active, but whether the model the page returns matches the machine in your hands — a mismatch means the serial does not belong to this machine."),
        ["War.Vendor"] = new("Hãng: ", "Vendor: "),
        ["War.Serial"] = new("   Serial: ", "   Serial: "),
        ["War.NoSerial"] = new("không đọc được", "not readable"),

        // --- Thẻ kiểm tra tay ---
        ["Man.Eyebrow"] = new("PHẦN MỀM KHÔNG THAY THẾ ĐƯỢC", "WHAT SOFTWARE CANNOT REPLACE"),
        ["Man.Intro"] = new(
            "Danh sách này thay đổi theo những gì vừa phát hiện được trên máy. Hãy làm đủ trước khi trả tiền. Nút bên dưới mỗi mục mở trang chính thức của công cụ chuyên dụng — đừng tải từ trang trung gian, đó là nguồn mã độc quen thuộc.",
            "This list adapts to what was just found on this machine. Work through all of it before you hand over money. The buttons under each item open the official page of a specialist tool — avoid third-party download sites, a common source of malware."),

        // --- Trạng thái ---
        ["Admin.Banner"] = new(
            "Đang chạy không có quyền Administrator: không đọc được S.M.A.R.T. ổ cứng, nhiệt độ/quạt và một phần kiểm tra khoá máy. Các phần còn lại vẫn dùng bình thường.",
            "Running without Administrator rights: drive S.M.A.R.T., temperatures/fans and part of the lock checks are unavailable. Everything else works normally."),
        ["Admin.Relaunch"] = new("Chạy lại với quyền Admin", "Restart as Admin"),
        ["Admin.Declined"] = new("Chưa cấp quyền Administrator — tiếp tục chạy với quyền hiện tại.",
                                 "Administrator rights not granted — continuing with current rights."),
        ["Status.Ready"] = new("Sẵn sàng. Nhấn \"Bắt đầu kiểm tra\" để quét toàn bộ máy.",
                              "Ready. Press \"Start inspection\" to scan the whole machine."),
        ["Status.Portable"] = new("Chạy từ USB — biên bản lưu trong thư mục BienBan cạnh file .exe",
                                  "Running from USB — reports are saved in the BienBan folder next to the .exe"),
        ["Status.Cancelled"] = new("Đã huỷ giữa chừng.", "Cancelled part-way through."),
        ["Status.StressStopped"] = new("Đã dừng bài kiểm tra tải.", "Stress test stopped."),
        ["Status.Starting"] = new("Đang khởi động", "Starting up"),
        ["Status.StressPrep"] = new("Chuẩn bị chạy tải", "Preparing stress run"),
        ["Status.Rescan"] = new("Chạy tải xong. Đang quét lại để cập nhật nhiệt độ và xung nhịp dưới tải…",
                               "Stress run finished. Re-scanning to capture temperatures and clocks under load…"),
        ["Status.StressDone"] = new("Hoàn tất bài kiểm tra tải. Số liệu nhiệt độ giờ đã phản ánh trạng thái tải nặng.",
                                   "Stress test complete. Temperature figures now reflect the machine under load."),
        ["Status.NoWarrantyLink"] = new("Hãng này chưa có liên kết tra cứu sẵn — xem ghi chú bên cạnh.",
                                       "No ready-made lookup link for this vendor — see the note beside it."),
        ["Msg.ScanFailed"] = new("Kiểm tra thất bại: {0}", "Inspection failed: {0}"),
        ["Msg.StressFailed"] = new("Bài kiểm tra tải gặp lỗi: {0}", "Stress test failed: {0}"),
        ["Msg.Saved"] = new("Đã lưu báo cáo {0}: {1}", "Saved {0} report: {1}"),
        ["Msg.ExportFailed"] = new("Không xuất được báo cáo: {0}", "Could not export the report: {0}"),
        ["Msg.SerialCopied"] = new("Đã sao serial {0} vào clipboard.", "Copied serial {0} to the clipboard."),
        ["Msg.CopyFailed"] = new("Không chép được: {0}", "Copy failed: {0}"),
        ["Msg.DetailCopied"] = new("Đã chép chi tiết \"{0}\" vào clipboard.",
                                  "Copied the details of \"{0}\" to the clipboard."),
        ["Msg.ToolOpened"] = new("Đã mở trang {0}: {1}", "Opened the {0} page: {1}"),
        ["Msg.LookupFailed"] = new("Không mở được trang tra cứu: {0}", "Could not open the lookup page: {0}"),

        // --- Nhãn dùng khi chép ra văn bản ---
        ["Copy.Specs"] = new("THÔNG SỐ", "SPECIFICATIONS"),
        ["Copy.Sensors"] = new("CẢM BIẾN (min / trung bình / max)", "SENSORS (min / average / max)"),
        ["Copy.Findings"] = new("PHÁT HIỆN", "FINDINGS"),
        ["Copy.Action"] = new("Nên làm", "What to do"),

        // --- Cửa sổ ---
        ["Menu.Copy"] = new("Sao chép", "Copy"),
        ["Menu.SelectAll"] = new("Chọn tất cả", "Select all"),
        ["Window.Title"] = new("Hardware Inspector — Thẩm định phần cứng", "Hardware Inspector — Hardware inspection"),
        ["Verdict.NotChecked"] = new("Chưa kiểm tra", "Not checked"),
        ["Msg.Unexpected"] = new(
            "Đã xảy ra lỗi ngoài dự kiến:\n\n{0}\n\nỨng dụng vẫn tiếp tục chạy, nhưng kết quả của bước vừa rồi có thể không đầy đủ.",
            "An unexpected error occurred:\n\n{0}\n\nThe app keeps running, but the results of the last step may be incomplete."),
        ["Msg.VmInitFailed"] = new("Không khởi tạo được ViewModel.\n\n", "Could not initialise the ViewModel.\n\n"),

        // --- Kiểm tra màn hình ---
        ["Screen.Title"] = new("Kiểm tra màn hình", "Display test"),
        ["Screen.Intro"] = new(
            "Tắt bớt đèn phòng trước khi bắt đầu. Nhìn sát màn hình khoảng 30 cm và quét mắt theo từng vùng.",
            "Dim the room lights before you start. Look at the screen from about 30 cm and scan it area by area."),
        ["Screen.Keys"] = new(
            "Chuột trái hoặc phím Cách: bài kế tiếp · Backspace: bài trước · Chuột phải: đánh dấu/xoá điểm lỗi · M: ẩn/hiện vòng đánh dấu · " +
            "F: nháy màu chữa điểm kẹt tại con trỏ · G: lưới soi vùng · H: ẩn bảng này · Esc: thoát",
            "Left click or Space: next test · Backspace: previous · Right click: mark/unmark a defect · M: show/hide marks · " +
            "F: flash colours at the cursor to revive a stuck pixel · G: inspection grid · H: hide this panel · Esc: exit"),
        ["Screen.MarkHelp"] = new(
            "Thấy chấm lạ thì chuột phải đúng vào đó để đánh dấu. Loại lỗi tự suy theo nền đang hiện: chấm sáng trên nền đen là điểm sáng, " +
            "chấm đen trên nền trắng là điểm chết, chấm lệch màu trên nền đỏ/lục/lam là lỗi kênh màu. Kết quả được tính vào kết luận mua. " +
            "Bụi thường mờ, to hơn một điểm ảnh và đổi hình khi nhìn nghiêng; điểm chết sắc nét đúng một chấm — soi bằng camera điện thoại zoom sát nếu chưa chắc.",
            "When you see an odd dot, right-click exactly on it. The defect type follows the background: a bright dot on black is a bright pixel, " +
            "a black dot on white is a dead pixel, an off-colour dot on red/green/blue is a subpixel defect. Results feed into the buying verdict. " +
            "Dust is usually blurry, larger than one pixel and changes when viewed at an angle; a dead pixel is one sharp dot — zoom in with a phone camera if unsure."),
        ["Screen.Marked"] = new("Đã đánh dấu {0} ({1}). Chuột phải lần nữa vào đúng chỗ để xoá.", "Marked a {0} ({1}). Right-click the same spot again to remove it."),
        ["Screen.Removed"] = new("Đã xoá đánh dấu {0}.", "Removed the {0} mark."),
        ["Screen.CenterZone"] = new("vùng giữa màn", "centre zone"),
        ["Screen.EdgeZone"] = new("vùng rìa", "edge zone"),
        ["Screen.Summary"] = new("Đã đánh dấu: {0}", "Marked: {0}"),
        ["Screen.OverIso"] = new(" — vượt ngưỡng ISO 9241-307", " — exceeds ISO 9241-307"),
        ["Screen.Flashing"] = new(
            "Đang nháy màu quanh con trỏ để chữa điểm kẹt. Để chạy 5–10 phút rồi kiểm tra lại. Nhấn F hoặc Esc để dừng. " +
            "Không nhìn chằm chằm nếu bạn nhạy cảm với ánh sáng nhấp nháy.",
            "Flashing colours around the cursor to revive a stuck pixel. Leave it 5–10 minutes, then check again. Press F or Esc to stop. " +
            "Do not stare at it if you are sensitive to flashing light."),
        ["Screen.Target"] = new("Đang kiểm tra: {0}", "Testing: {0}"),
        ["Screen.TargetPrimary"] = new("Đang kiểm tra màn hình chính", "Testing the primary display"),
        ["Screen.Counter"] = new("Bài {0}/{1}", "Test {0}/{1}")
    };
}
