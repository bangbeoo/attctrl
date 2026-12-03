namespace AttenuatorConsole.Core.Localization;

/// <summary>UI strings in English (default) and Vietnamese. Placeholders: {0}, {1}…</summary>
public static class Strings
{
    public const string English = "en";
    public const string Vietnamese = "vi";
    public static readonly IReadOnlyList<string> Languages = [English, Vietnamese];

    public static string Normalize(string? lang) => lang == Vietnamese ? Vietnamese : English;

    public static string Get(string lang, string key, params object?[] args)
    {
        var dict = lang == Vietnamese ? Vi : En;
        if (!dict.TryGetValue(key, out var s) && !En.TryGetValue(key, out s)) s = key;
        return args.Length == 0 ? s : string.Format(System.Globalization.CultureInfo.InvariantCulture, s, args);
    }

    public static readonly IReadOnlyDictionary<string, string> En = new Dictionary<string, string>
    {
        // top bar
        ["appTitle"] = "Attenuator Console",
        ["layout"] = "Layout", ["fullscreen"] = "Full screen",
        ["addDevice"] = "＋ Add device", ["demo"] = "Demo", ["demoTip"] = "Simulate attenuators — no COM port needed",
        ["language"] = "Language", ["notSaved"] = "Config not saved",
        ["protocol"] = "⌨ Protocol", ["protoTip"] = "Communication commands",
        ["openXml"] = "📂 Open XML", ["saveXml"] = "💾 Save XML", ["saveTip"] = "Save (Ctrl+S) — Shift+click: Save as…",
        ["connAll"] = "🔌 Connect all", ["discAll"] = "⏏ Disconnect all",
        // station panel
        ["nameTip"] = "Station name (click to edit)", ["settingsTip"] = "Settings / Maintenance",
        ["maxTip"] = "Maximize / restore", ["delTip"] = "Remove device",
        ["comPort"] = "COM port", ["refreshPorts"] = "Refresh COM port list", ["baud"] = "Baud rate",
        ["connect"] = "Connect", ["disconnect"] = "Disconnect",
        ["curPos"] = "CURRENT POSITION", ["trans"] = "TRANSMISSION", ["egy"] = "AVG. ENERGY", ["ref"] = "REFERENCE",
        ["sliderTip"] = "Drag to choose a position — release to send",
        ["p_max"] = "MAXIMUM", ["p_prod"] = "PRODUCTION", ["p_align"] = "ALIGNMENT",
        ["jogTip"] = "Step down / up", ["step"] = "STEP", ["setPos"] = "SET POSITION", ["go"] = "GO",
        ["manual"] = "✋ Manual", ["automatic"] = "⟳ Automatic",
        ["autoTip"] = "Requires energy measurement hardware", ["inDev"] = "In development",
        ["devinfoTip"] = "AVE? · CYC? · STATR? — click to re-read", ["log"] = "☰ Log", ["logTip"] = "Show / hide log",
        ["cmdPh"] = "Free command (Enter)", ["send"] = "Send", ["polling"] = "Polling",
        ["pollTip"] = "Show automatic STAT?/POS?/TRA? queries", ["clearTip"] = "Clear log", ["exportTip"] = "Export log (.txt)",
        ["limitLbl"] = "LIMITS {0} … {1}", ["steps"] = "steps", ["stepsUnit"] = "STEPS",
        ["addTile"] = "Add attenuator", ["demoPort"] = "(Demo — simulated)", ["choosePort"] = "— Select COM port —",
        // banner
        ["b_off"] = "OFFLINE", ["bs_off"] = "Not connected",
        ["b_sync"] = "SYNCING", ["bs_sync"] = "Reading status & position…",
        ["b_ready"] = "READY", ["bs_ready"] = "Control allowed",
        ["b_busy"] = "BUSY", ["bs_busy"] = "Manual control not possible",
        ["b_noresp"] = "NO RESPONSE", ["bs_noresp"] = "Check cable / baud rate",
        // position state
        ["dragSel"] = "⇕ Selected: {0} — release to send", ["moving"] = "➜ Moving to {0} …",
        ["arrived"] = "✔ Position reached: {0}", ["reached"] = "Position reached: {0}",
        // warnings / toasts
        ["w_noconn"] = "Device not connected.", ["w_busy"] = "Device is BUSY — manual control not possible.",
        ["w_notready"] = "Device not ready (waiting for READY).",
        ["autoToast"] = "Automatic mode is in development — requires energy measurement hardware.",
        // settings dialog
        ["settingsTitle"] = "Settings: {0}", ["dataBits"] = "Data bits", ["parity"] = "Parity", ["stopBits"] = "Stop bits",
        ["flow"] = "Flow control", ["parityNone"] = "None", ["parityEven"] = "Even", ["parityOdd"] = "Odd",
        ["flowNone"] = "None", ["flowHw"] = "RTS/CTS",
        ["portNote"] = "ACM standard: 9-pin D-sub (RXD, TXD, GND), 9600 bps, 8 data bits, 1 stop bit, parity OFF, no handshake. 1:1 cable.",
        ["limits"] = "SAFETY LIMITS (STEPS)", ["min"] = "Min", ["max"] = "Max",
        ["limitsNote"] = "Every POS= command is clamped to this range. Per the manual, the actual range is ≈ 425 … 8000 depending on the limit switches.",
        ["maint"] = "MAINTENANCE", ["homeBtn"] = "⌂ HOME (to 50% reference position)",
        ["homeNote"] = "Only use if the attenuator has lost its orientation. HOME runs automatically when the controller is switched on.",
        ["cancel"] = "Cancel", ["save"] = "Save",
        // protocol dialog
        ["protoTitle"] = "Command protocol",
        ["protoNote"] = "{v} = value in steps, {v4} = value zero-padded to 4 digits (e.g. 0425). Shared by all attenuators.",
        ["resetDef"] = "Restore defaults",
        ["pf_eol"] = "Line terminator", ["pf_pollMs"] = "Fast polling (ms): STAT/POS/TRA", ["pf_slowPollMs"] = "Slow polling (ms): EGY/REF",
        ["pf_timeoutMs"] = "Max reply wait (ms)", ["pf_statQ"] = "Status (BUSY/READY)", ["pf_posQ"] = "Position (steps)",
        ["pf_traQ"] = "Transmission (0.1% units)", ["pf_egyQ"] = "Average energy", ["pf_refQ"] = "Reference energy",
        ["pf_aveQ"] = "Average count", ["pf_cycQ"] = "Integration time", ["pf_statrQ"] = "Loop control (TRUE/FALSE)",
        ["pf_posSet"] = "Set position", ["pf_home"] = "HOME",
        // messages
        ["confirmDel"] = "Remove \"{0}\"?",
        ["homeConfirm"] = "Send HOME to \"{0}\"?\nThe attenuator will move to the reference position (50% transmission).\nOnly use if orientation is lost.",
        ["homeSent"] = "HOME sent", ["noRespStat"] = "Device not responding to STAT?", ["noPending"] = "(no pending command)",
        ["badStat"] = "Invalid STAT? reply: {0}", ["badPos"] = "Invalid POS? reply: {0}", ["status"] = "Status: {0}",
        ["synced"] = "Position synced: {0} steps", ["timeout30"] = "Not at {0} after 30 s (currently at {1})",
        ["t_noPort"] = "No COM port selected.", ["t_openFail"] = "Cannot open {0}: {1}", ["portInUse"] = "{0} is already used by \"{1}\".",
        ["connected"] = "Connected {0}", ["demoConn"] = "Demo: simulated device connected", ["disconnected"] = "Disconnected",
        ["maxGtMin"] = "Max must be greater than Min.", ["badXml"] = "Invalid XML file: {0}", ["portLost"] = "Connection lost: {0}",
        ["saved"] = "Saved {0}", ["xmlFilter"] = "XML configuration (*.xml)|*.xml|All files (*.*)|*.*",
        ["logFilter"] = "Text file (*.txt)|*.txt", ["invalidValue"] = "Invalid value: {0}",
    };

    public static readonly IReadOnlyDictionary<string, string> Vi = new Dictionary<string, string>
    {
        ["appTitle"] = "Attenuator Console",
        ["layout"] = "Bố cục", ["fullscreen"] = "Toàn màn hình",
        ["addDevice"] = "＋ Thêm thiết bị", ["demo"] = "Demo", ["demoTip"] = "Mô phỏng attenuator — không cần cổng COM",
        ["language"] = "Ngôn ngữ", ["notSaved"] = "Chưa lưu cấu hình",
        ["protocol"] = "⌨ Giao thức", ["protoTip"] = "Command giao tiếp",
        ["openXml"] = "📂 Mở XML", ["saveXml"] = "💾 Lưu XML", ["saveTip"] = "Lưu (Ctrl+S) — Shift+click: Lưu thành…",
        ["connAll"] = "🔌 Kết nối tất cả", ["discAll"] = "⏏ Ngắt tất cả",
        ["nameTip"] = "Tên trạm (bấm để sửa)", ["settingsTip"] = "Cài đặt / Bảo trì",
        ["maxTip"] = "Phóng to / thu nhỏ", ["delTip"] = "Xóa thiết bị",
        ["comPort"] = "Cổng COM", ["refreshPorts"] = "Làm mới danh sách cổng COM", ["baud"] = "Baud rate",
        ["connect"] = "Kết nối", ["disconnect"] = "Ngắt",
        ["curPos"] = "VỊ TRÍ HIỆN TẠI", ["trans"] = "TRUYỀN QUA", ["egy"] = "NĂNG LƯỢNG TB", ["ref"] = "THAM CHIẾU",
        ["sliderTip"] = "Kéo để chọn vị trí — thả chuột để gửi lệnh",
        ["p_max"] = "MAXIMUM", ["p_prod"] = "SẢN XUẤT", ["p_align"] = "CHỈNH TIA",
        ["jogTip"] = "Tăng / giảm theo bước", ["step"] = "BƯỚC", ["setPos"] = "ĐẶT VỊ TRÍ", ["go"] = "GO",
        ["manual"] = "✋ Manual", ["automatic"] = "⟳ Automatic",
        ["autoTip"] = "Cần phần cứng đo năng lượng", ["inDev"] = "Đang phát triển",
        ["devinfoTip"] = "AVE? · CYC? · STATR? — bấm để đọc lại", ["log"] = "☰ Log", ["logTip"] = "Ẩn / hiện log",
        ["cmdPh"] = "Lệnh tự do (Enter)", ["send"] = "Gửi", ["polling"] = "Polling",
        ["pollTip"] = "Hiện các lệnh STAT?/POS?/TRA? tự động", ["clearTip"] = "Xóa log", ["exportTip"] = "Xuất log (.txt)",
        ["limitLbl"] = "GIỚI HẠN {0} … {1}", ["steps"] = "steps", ["stepsUnit"] = "STEPS",
        ["addTile"] = "Thêm attenuator", ["demoPort"] = "(Demo — mô phỏng)", ["choosePort"] = "— Chọn cổng COM —",
        ["b_off"] = "OFFLINE", ["bs_off"] = "Chưa kết nối",
        ["b_sync"] = "ĐANG ĐỒNG BỘ", ["bs_sync"] = "Đọc trạng thái & vị trí…",
        ["b_ready"] = "READY", ["bs_ready"] = "Cho phép điều khiển",
        ["b_busy"] = "BUSY", ["bs_busy"] = "Không thể điều khiển thủ công",
        ["b_noresp"] = "KHÔNG PHẢN HỒI", ["bs_noresp"] = "Kiểm tra cáp / baud rate",
        ["dragSel"] = "⇕ Chọn: {0} — thả chuột để gửi", ["moving"] = "➜ Đang di chuyển tới {0} …",
        ["arrived"] = "✔ Đã đến vị trí {0}", ["reached"] = "Đã đến vị trí {0}",
        ["w_noconn"] = "Chưa kết nối thiết bị.", ["w_busy"] = "Thiết bị đang BUSY — không thể điều khiển thủ công.",
        ["w_notready"] = "Thiết bị chưa sẵn sàng (đang chờ READY).",
        ["autoToast"] = "Chế độ Automatic đang phát triển — cần phần cứng đo năng lượng.",
        ["settingsTitle"] = "Cài đặt: {0}", ["dataBits"] = "Data bits", ["parity"] = "Parity", ["stopBits"] = "Stop bits",
        ["flow"] = "Flow control", ["parityNone"] = "None", ["parityEven"] = "Even", ["parityOdd"] = "Odd",
        ["flowNone"] = "None", ["flowHw"] = "RTS/CTS",
        ["portNote"] = "Chuẩn ACM: D-sub 9 chân (RXD, TXD, GND), 9600 bps, 8 data bits, 1 stop bit, parity OFF, không handshake. Cáp 1:1.",
        ["limits"] = "GIỚI HẠN AN TOÀN (STEPS)", ["min"] = "Min", ["max"] = "Max",
        ["limitsNote"] = "Mọi lệnh POS= đều bị giới hạn trong khoảng này. Theo tài liệu, dải thực tế ≈ 425 … 8000 tùy công tắc hành trình.",
        ["maint"] = "BẢO TRÌ", ["homeBtn"] = "⌂ HOME (về vị trí tham chiếu 50%)",
        ["homeNote"] = "Chỉ dùng khi attenuator bị mất định vị. Bình thường HOME tự chạy khi bật bộ điều khiển.",
        ["cancel"] = "Hủy", ["save"] = "Lưu",
        ["protoTitle"] = "Giao thức command",
        ["protoNote"] = "{v} = giá trị steps, {v4} = giá trị đệm đủ 4 chữ số (VD 0425). Dùng chung cho mọi attenuator.",
        ["resetDef"] = "Khôi phục mặc định",
        ["pf_eol"] = "Ký tự kết thúc", ["pf_pollMs"] = "Polling nhanh (ms): STAT/POS/TRA", ["pf_slowPollMs"] = "Polling chậm (ms): EGY/REF",
        ["pf_timeoutMs"] = "Chờ phản hồi tối đa (ms)", ["pf_statQ"] = "Trạng thái (BUSY/READY)", ["pf_posQ"] = "Vị trí (steps)",
        ["pf_traQ"] = "Truyền qua (đơn vị 0.1%)", ["pf_egyQ"] = "Năng lượng trung bình", ["pf_refQ"] = "Năng lượng tham chiếu",
        ["pf_aveQ"] = "Số lần lấy trung bình", ["pf_cycQ"] = "Thời gian tích phân", ["pf_statrQ"] = "Loop-control (TRUE/FALSE)",
        ["pf_posSet"] = "Đặt vị trí", ["pf_home"] = "HOME",
        ["confirmDel"] = "Xóa \"{0}\"?",
        ["homeConfirm"] = "Gửi lệnh HOME tới \"{0}\"?\nAttenuator sẽ chạy về vị trí tham chiếu (50% truyền qua).\nChỉ dùng khi mất định vị.",
        ["homeSent"] = "Đã gửi HOME", ["noRespStat"] = "Thiết bị không phản hồi STAT?", ["noPending"] = "(không có lệnh chờ)",
        ["badStat"] = "STAT? trả về không hợp lệ: {0}", ["badPos"] = "POS? trả về không hợp lệ: {0}", ["status"] = "Trạng thái: {0}",
        ["synced"] = "Đồng bộ vị trí: {0} steps", ["timeout30"] = "Quá 30 s chưa đến {0} (đang ở {1})",
        ["t_noPort"] = "Chưa chọn cổng COM.", ["t_openFail"] = "Không mở được {0}: {1}", ["portInUse"] = "{0} đang được dùng bởi \"{1}\".",
        ["connected"] = "Kết nối {0}", ["demoConn"] = "Demo: kết nối thiết bị mô phỏng", ["disconnected"] = "Đã ngắt kết nối",
        ["maxGtMin"] = "Max phải lớn hơn Min.", ["badXml"] = "File XML không hợp lệ: {0}", ["portLost"] = "Mất kết nối: {0}",
        ["saved"] = "Đã lưu {0}", ["xmlFilter"] = "Cấu hình XML (*.xml)|*.xml|Tất cả (*.*)|*.*",
        ["logFilter"] = "File văn bản (*.txt)|*.txt", ["invalidValue"] = "Giá trị không hợp lệ: {0}",
    };
}
