# Hướng dẫn cho Claude

## Quy trình git
- Chủ repo cho phép **push thẳng lên `main`** sau mỗi thay đổi đã build thành công, không cần hỏi lại.
- Trước khi push: `dotnet build -c Release` phải thành công (không lỗi, không warning mới),
  `./tools/check-safety.sh` phải đạt và `dotnet run --project tests/GtaMods.Tests` phải đạt.
- Mod KHÔNG được sửa / xóa file game. Chỉ ghi file của bộ mod trong `scripts\`. Code ghi file mới phải được duyệt và thêm vào danh sách trong `check-safety.sh`.
- Ngoại lệ (chủ repo đã đồng ý): bộ texture bản đồ / HUD của LeonidaHud được phép đóng gói để cài bằng OpenIV vào thư mục `mods\` (bản sao, không đụng file gốc). Không đưa texture / ảnh của mod người khác vào repo.
- Không xóa entity của nhiệm vụ / xe cá nhân; module tự dừng khi `ModUtil.ShouldPause()`.

## Chỉ thị hiệu năng (BẮT BUỘC)
- Đọc và tuân theo `docs/PERFORMANCE_GUIDELINES.md` cho mọi mod mới / sửa đổi.
- Lộ trình 152 hạng mục: `docs/CHECKLIST.md` – làm theo thứ tự giai đoạn, cập nhật trạng thái (✅/🟨/⬜) sau mỗi hạng mục.
- Đặc tả bộ mod tổng hợp: `docs/SPEC_NEXTGEN.md`. Không tự ý thêm tính năng ngoài phạm vi đặc tả.
- Module mới của đặc tả dùng `core/GtaMods.Core` (ProjectReference; DLL phải đi kèm gói). Kho đồ chỉ qua `GtaMods.Core.Inventory`, không tạo kho riêng. Không dùng entity handle làm khóa lưu vĩnh viễn.
- Dùng Core dùng chung trong `shared/`: `Perf` (preset, adaptive, đo thời gian tick, ngân sách spawn), `SharedScan` (quét NPC/xe dùng chung), `ModUtil.ShouldPause()` (nhiệm vụ/cutscene).
- Không LINQ / cấp phát trong đường chạy thường xuyên; không quét NPC/xe mỗi frame; không ghi đè task NPC liên tục.
- Mỗi mod mới: bọc tick bằng `Perf.Wrap("TenMod", OnTick)`, xin ngân sách spawn qua `Perf.TryReserveSpawn`, cập nhật `docs/PERFORMANCE_AUDIT.md` (mức LOW/MEDIUM/HIGH/EXTREME).

## Quy ước dự án
- Mỗi mod là một project riêng trong `mods/<TenMod>/` (DLL độc lập, cài riêng được). Thêm vào `GtaMods.sln`.
- Code dùng chung đặt ở `shared/` (tự biên dịch vào mọi mod). Các mod liên lạc với nhau qua `ModBus` (AppDomain data) và phải chạy được khi mod kia không được cài.
- Chữ hiển thị trong game viết **tiếng Việt không dấu** (font GTA V không hỗ trợ dấu). Comment và README viết tiếng Việt có dấu.
- Thông số và phím đặt trong `<TenMod>.ini`. Mod dùng LemonUI thì thêm PackageReference `LemonUI.SHVDN3`.
- Cập nhật README (bảng mod + mục riêng) khi thêm/đổi mod.
- Không thể chạy thử trong game trong môi trường này — luôn nói rõ là chưa test trong game.
