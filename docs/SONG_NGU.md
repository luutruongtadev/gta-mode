# Phụ đề song ngữ Anh / Việt cho GTA V (BilingualText)

Mỗi câu thoại / chữ nhiệm vụ hiện **tiếng Anh ở trên, tiếng Việt (màu xám) ở dưới**, để vừa chơi vừa học tiếng Anh:

```
You need to calm down, man.
Mày cần bình tĩnh lại đi.
```

- Công cụ chạy trên **PC (Windows)**, không phải mod trong game. Nó chỉ xử lý file có sẵn trên máy bạn: chữ gốc của game và chữ của gói Việt hóa bạn đã tải. Repo không chứa chữ của Rockstar hay của nhóm dịch.
- Chỉ ghép **câu dài từ 3 từ trở lên** (thoại, mục tiêu nhiệm vụ, chữ hướng dẫn). Tên người, nhãn menu ngắn giữ nguyên tiếng Anh để không tràn khung.
- Mặc định **không đụng `global.gxt2`** (phần lớn chữ menu, cài đặt nằm ở đây).
- **Chưa test trong game.** Định dạng file chữ `.gxt2` viết theo tài liệu cộng đồng; đã có test tự động đọc / ghi, nhưng chưa thử với file thật của bản game 1.0.3889.

## Cần có

1. **OpenIV** (đã bật chế độ `mods\`, như khi cài texture LeonidaHud).
2. **Gói Việt hóa** "GTA V - Vietnamese Language Pack (Việt Hóa)" đã cài xong theo hướng dẫn của họ (gồm font tiếng Việt và 2 file ASI). **Font của gói Việt hóa là bắt buộc**: không có thì dòng tiếng Việt hiện ô vuông / sai dấu.
3. `BilingualText.exe` (trong gói `BilingualText.zip` hoặc `dist\Release\BilingualText\`).

## Các bước

### 1. Sao lưu

Chép thư mục `GTA V\mods\update\` ra chỗ khác. Hỏng thì chép lại là về như cũ.

### 2. Lấy chữ tiếng Anh GỐC (thư mục EN)

Chữ gốc nằm trong file game, **ngoài** thư mục `mods\`. Gói Việt hóa đã thay bản trong `mods\`, nên phải lấy từ bản ngoài.

1. Mở OpenIV, đi tới `GTA V\update\update.rpf\x64\data\lang\` (không phải `mods\update\...`).
2. Mở file `americanrel.rpf` (chữ tiếng Anh của game).
3. Chọn tất cả file `.gxt2`, chuột phải, **Export**, lưu vào thư mục mới, ví dụ `D:\songngu\EN\`.
4. (Tùy chọn) Chữ của các bản DLC (heist, nhiệm vụ mới…) nằm trong `update\x64\dlcpacks\<ten goi>\dlc.rpf\x64\data\lang\american*.rpf`. Muốn song ngữ cả phần đó thì export thêm vào thư mục con, ví dụ `D:\songngu\EN\dlc_heist\`.

### 3. Lấy chữ tiếng Việt (thư mục VI)

1. Trong OpenIV, đi tới **`mods\update\update.rpf\x64\data\lang\`**, mở `americanrel.rpf` (bản gói Việt hóa đã thay).
2. Export tất cả `.gxt2` vào `D:\songngu\VI\`.
3. Nếu gói Việt hóa có file chữ ở chỗ khác (DLC), export thêm vào `VI\` (thư mục con nào cũng được: công cụ tự tìm câu dịch theo mã nhãn, không cần cùng tên file).

### 4. Ghép

Mở **Command Prompt** trong thư mục chứa `BilingualText.exe`, chạy:

```bat
BilingualText.exe check D:\songngu\VI
```

Phải thấy nhiều câu "co ky tu ngoai ASCII" (tức là có tiếng Việt). Nếu báo "Khong phai file .gxt2" thì gói Việt hóa dùng cách khác (xem mục Lỗi thường gặp).

```bat
BilingualText.exe merge D:\songngu\EN D:\songngu\VI D:\songngu\OUT
```

Kết quả nằm trong `D:\songngu\OUT\`, giữ nguyên tên file và thư mục con như `EN\`. File `BAO_CAO.txt` cho biết mỗi file ghép được bao nhiêu câu.

Tùy chọn:

| Tùy chọn | Tác dụng |
|---|---|
| `--color c` | Màu dòng tiếng Việt: `c` xám (mặc định), `b` xanh, `y` vàng, `g` xanh lá, `none` = cùng màu tiếng Anh |
| `--vi-first` | Tiếng Việt ở trên, tiếng Anh ở dưới |
| `--min-words 3` | Chỉ ghép câu có ít nhất N từ. Tăng lên 5 nếu thấy menu / bảng bị tràn chữ |
| `--skip a.gxt2,b.gxt2` | Bỏ qua các file này (mặc định `global.gxt2`) |
| `--all-files` | Ghép cả `global.gxt2` (có thể làm menu dài gấp đôi) |

### 5. Đưa vào game

1. OpenIV: bật **Edit mode**.
2. Đi tới `mods\update\update.rpf\x64\data\lang\americanrel.rpf`.
3. Kéo các file `.gxt2` từ `D:\songngu\OUT\` (phần lấy từ `americanrel.rpf`) vào, chọn **Replace** khi hỏi.
4. Phần DLC (nếu có): kéo vào đúng file `american*.rpf` của DLC đó trong `mods\update\x64\dlcpacks\...`.
5. Vào game, **Cài đặt → Hiển thị → Phụ đề: Bật**. Ngôn ngữ game để **English** như khi cài gói Việt hóa.

## Muốn đổi lại

- **Về Việt hóa thường**: kéo lại các file `.gxt2` trong `D:\songngu\VI\` vào `mods\...\americanrel.rpf`.
- **Về tiếng Anh gốc**: chép lại bản sao lưu ở bước 1 (hoặc gỡ gói Việt hóa).
- Đổi màu / thứ tự: chạy lại bước 4 với tùy chọn khác vào thư mục `OUT` mới, rồi làm lại bước 5.

## Lỗi thường gặp

| Hiện tượng | Cách xử lý |
|---|---|
| Dòng tiếng Việt là ô vuông / mất dấu | Font của gói Việt hóa chưa cài hoặc 2 file ASI chưa bật (OpenIV → ASI Manager) |
| Vẫn chỉ có tiếng Anh | Chưa kéo file `OUT` vào đúng `mods\...\americanrel.rpf`; hoặc `BAO_CAO.txt` cho thấy "chua co ban dich" nhiều (gói Việt hóa không dịch phần đó / khác bản game) |
| Chỉ có tiếng Việt | Thư mục EN lấy nhầm từ `mods\` (đã là tiếng Việt). Lấy lại từ `update\update.rpf` NGOÀI `mods\` |
| Menu / bảng chữ bị tràn | Chạy lại với `--min-words 5`, hoặc thêm file đó vào `--skip` |
| `check` báo "Khong phai file .gxt2" | Gói Việt hóa có thể đổi chữ lúc chạy (qua ASI) thay vì sửa file `.gxt2`. Khi đó công cụ không đọc được bản dịch; gửi ảnh cấu trúc thư mục của gói để xem cách khác |
| Game cập nhật | Chữ gốc có thể đổi: làm lại từ bước 2 |
