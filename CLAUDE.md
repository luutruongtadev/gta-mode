# Hướng dẫn cho Claude

## Quy trình git
- Chủ repo cho phép **push thẳng lên `main`** sau mỗi thay đổi đã build thành công, không cần hỏi lại.
- Trước khi push: `dotnet build -c Release` phải thành công (không lỗi, không warning mới).

## Quy ước dự án
- Mỗi mod là một project riêng trong `mods/<TenMod>/` (DLL độc lập, cài riêng được). Thêm vào `GtaMods.sln`.
- Code dùng chung đặt ở `shared/` (tự biên dịch vào mọi mod). Các mod liên lạc với nhau qua `ModBus` (AppDomain data) và phải chạy được khi mod kia không được cài.
- Chữ hiển thị trong game viết **tiếng Việt không dấu** (font GTA V không hỗ trợ dấu). Comment và README viết tiếng Việt có dấu.
- Thông số và phím đặt trong `<TenMod>.ini`. Mod dùng LemonUI thì thêm PackageReference `LemonUI.SHVDN3`.
- Cập nhật README (bảng mod + mục riêng) khi thêm/đổi mod.
- Không thể chạy thử trong game trong môi trường này — luôn nói rõ là chưa test trong game.
