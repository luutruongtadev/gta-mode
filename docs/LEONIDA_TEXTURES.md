# LeonidaHud: texture bản đồ (radar bo góc / tròn, nhà màu hồng, icon pastel)

Radar bo góc, màu nhà trên radar và hình icon bản đồ đều nằm trong **texture của game**, script không đổi được.
Bộ mod không chứa texture của Rockstar hay của mod người khác. Bạn tự xuất texture gốc trên máy mình bằng OpenIV,
dùng `LeonidaMapTool.exe` để tạo bản mới, rồi nhập lại vào **bản sao trong thư mục `mods\`**. File gốc của game không bị đụng tới.

> **Chưa kiểm chứng trong game.** Tên texture và đường dẫn bên dưới lấy theo tài liệu cộng đồng và theo cách gói của các mod HUD khác.
> Bạn nên sao lưu trước, và làm từng bước một, vào game kiểm tra rồi mới làm bước tiếp theo.

## Chuẩn bị

1. **OpenIV** đã cài **ASI Loader + OpenIV.ASI**: Tools → ASI Manager. Trong `asiloader.log` của bạn đã có `OpenIV.asi`.
2. Bật **Edit mode** trong OpenIV (nút trên thanh công cụ).
3. Đưa `update.rpf` vào thư mục mods: trong OpenIV mở `update\update.rpf`, chuột phải → **Copy to "mods" folder**.
   - Game vừa cập nhật lên 1.0.3889 thì **phải chép bản mới**. Bản `mods\update\update.rpf` cũ từ phiên bản trước có thể làm game crash.
4. Lấy `LeonidaMapTool.exe` + `LeonidaMap.ini` (gói build `LeonidaMapTool`, hoặc `dist\Release\LeonidaMapTool\`).
   Đặt vào một thư mục làm việc, ví dụ `C:\LeonidaWork\`. Mở **Command Prompt** tại thư mục đó.

Chạy `LeonidaMapTool` không tham số để xem hướng dẫn. Công cụ **không bao giờ ghi đè file đầu vào**: thư mục ra phải khác thư mục vào.
Thêm `--preview` để có thêm file `.png` xem trước.

## 1. Radar bo góc hoặc tròn

Texture mặt nạ radar: `mods\update\update.rpf\x64\textures\graphics.ytd` → **`radarmasksm`** (radar nhỏ).
`radarmask1g` là radar lớn, không bắt buộc.

1. Mở `graphics.ytd` trong OpenIV, chọn `radarmasksm` → **Export** → DDS, lưu vào `C:\LeonidaWork\goc\`.
2. Tạo mặt nạ mới cùng kích thước:
   ```
   LeonidaMapTool mask C:\LeonidaWork\moi\radarmasksm.dds --like C:\LeonidaWork\goc\radarmasksm.dds --shape rounded --radius 0.12 --preview
   ```
   - Với `--like`, công cụ tìm **vùng trắng** trong mặt nạ gốc (radarmasksm 512x256 chỉ có hình radar ở góc trên-trái)
     và vẽ hình mới đúng vào vùng đó, cùng số mip với file gốc. Dòng `Vung radar trong mat na goc: x=.. y=..` cho biết vùng đã tìm thấy.
   - `--shape rounded`: chữ nhật bo góc (khuyên dùng). `--radius`: độ bo, 0.05–0.3.
   - `--shape circle`: radar tròn. Icon ở mép radar có thể vẫn nằm ở góc vuông, vì game không cắt icon theo hình tròn.
3. Trong OpenIV (Edit mode), mở `graphics.ytd` → chọn `radarmasksm` → **Replace** → chọn file mới → **Save**.

## 2. Nhà màu hồng trên radar

Ô bản đồ 2D: `mods\update\update.rpf\x64\data\cdimages\scaleform_generic.rpf\` → `minimap_0_0.ytd` … `minimap_2_1.ytd` (6 file).
Các file `minimap_sea_*.ytd` là biển, không cần đổi nếu chỉ muốn nhà màu hồng.

1. Mở từng file `minimap_X_Y.ytd` → **Export all** → DDS vào `C:\LeonidaWork\goc\`.
2. Xem phân bố độ sáng để chọn ngưỡng:
   ```
   LeonidaMapTool analyze C:\LeonidaWork\goc
   ```
   Chỉnh `LandMax` / `BuildingMax` trong `LeonidaMap.ini` sao cho nhà nằm giữa hai ngưỡng. Mặc định 0.235 / 0.34 (đo trên bản đồ GTA V Legacy: nền đen ~0.12, nhà xám ~0.25–0.33, đường ≥ 0.60).
3. Đổi màu và xem trước:
   ```
   LeonidaMapTool recolor C:\LeonidaWork\goc C:\LeonidaWork\moi --preview
   ```
   Mở các file `.png` trong `moi\`:
   - Viền đường bị hồng → **giảm** `BuildingMax`. Đường mòn bị hồng → **tăng** `LandMax`.
   - Bờ biển / nước nông bị hồng → **giảm** `WaterBlueMargin`.
   - Nhà chưa hồng → **tăng** `BuildingMax`, hoặc giảm `LandMax`.
   - Muốn đổi cả đường / đất / nước thì đặt màu cho `Road=` / `Land=` / `Water=`.
4. Trong OpenIV, mở từng `minimap_X_Y.ytd` → **Replace** từng texture bằng file cùng tên trong `moi\` → **Save**.

**Nếu nhà trên radar vẫn không đổi màu:** radar có thể đang vẽ từ bản đồ 3D (vector) chứ không phải từ ô 2D.
Các mod HUD khác xóa *trong bản sao ở `mods\`* hai file `x64\levels\gta5\minimap.rpf` và `x64\data\tune\minimap.ymt`
(nằm trong `mods\update\update.rpf`) để game dùng ô 2D. Bước này **chưa kiểm chứng**. Chỉ làm trong bản sao ở `mods\`, không bao giờ trong file gốc.

## 3. Icon bản đồ kiểu pastel

Icon (blip): `mods\update\update.rpf\x64\patch\data\cdimages\scaleform_minimap.rpf\minimap.ytd`.

```
LeonidaMapTool pastel C:\LeonidaWork\blip_goc C:\LeonidaWork\blip_moi --amount 0.5 --preview
```
`--amount` từ 0 đến 1: càng lớn càng nhạt. Phần đen / trắng của icon (viền, ký hiệu) giữ nguyên.

## 4. Điện thoại (iFruit): hình nền, icon app (đang làm)

Giao diện điện thoại là Scaleform (`cellphone_ifruit.gfx`). Phần ảnh (hình nền, có thể cả icon) nằm trong các file `.ytd`
liên quan tới `cellphone` trong `mods\update\update.rpf`. Tên chính xác **chưa kiểm chứng**: tìm bằng OpenIV (Search "cellphone").

```
LeonidaMapTool topng phone_goc phone_xem                                  (xem texture gốc dạng .png)
LeonidaMapTool image hinh_nen_cua_ban.png phone_moi\ten.dds --like phone_goc\ten.dds
```
`image` đổi ảnh của bạn sang DDS cùng kích thước, định dạng nén và số mip với texture gốc. Chỉ dùng ảnh bạn có quyền dùng.
Icon vẽ bằng vector bên trong file `.gfx` thì không đổi được bằng cách này.

## Lỗi "Failed zlib call" khi vào game

Do `mods\update\update.rpf` bị hỏng hoặc chứa texture sai định dạng (thường là bản không nén của công cụ cũ).
1. Xóa `mods\update\update.rpf` (hoặc chép đè bằng bản sao lưu) → game dùng lại bản gốc và vào được.
   Không cần Verify game: Steam không kiểm tra thư mục `mods\`.
2. Chép lại `update.rpf` gốc vào `mods\` (OpenIV → Copy to "mods" folder).
3. Tạo lại texture bằng công cụ bản mới (ghi DXT như bản gốc), rồi nhập **từng nhóm một**: mặt nạ radar → vào game thử → ô bản đồ.

## Gỡ bỏ / làm lại

- Xóa `mods\update\update.rpf` → game dùng lại bản gốc. Không ảnh hưởng save game.
- Sau mỗi lần game cập nhật: chép lại `update.rpf` mới vào `mods\` rồi làm lại các bước (giữ thư mục `moi\` để nhập lại nhanh).

## Ghi chú kỹ thuật

- Công cụ đọc DDS dạng DXT1 / DXT3 / DXT5, không nén (32 / 24 / 8 bit) và dạng DX10 của các định dạng đó.
  Chưa đọc được BC7: nếu báo lỗi BC7 thì xuất lại từ OpenIV sang định dạng khác.
- `recolor` bỏ qua file bắt đầu bằng `radarmask`. Nếu log không có dòng `bo qua radarmasksm.dds` thì bạn đang dùng exe cũ: lấy bản build mới.
- File ghi ra **cùng định dạng nén với file gốc** (DXT1 / DXT5, DXT3 ghi thành DXT5), cùng kích thước và số mip.
  Bản cũ của công cụ ghi A8R8G8B8 không nén (lớn gấp 4-8 lần). Nhập các file đó vào game đã gây lỗi **`Failed zlib call`**.
  `--rgba` vẫn ghi được dạng không nén nhưng không nên dùng.
- Mặt nạ ghi RGB = alpha nên đúng dù game đọc kênh màu hay kênh alpha.
