# Việc cần làm sau (đã ghi lại theo yêu cầu chủ repo)

Danh sách việc **chưa làm**, chờ chủ repo nói "làm". Làm xong thì đánh dấu ✅ và ghi commit.

## 1. Vòng chọn vũ khí kiểu GTA 6: chuyển hẳn sang màn hình menu mới (giữ TAB)

**Vấn đề:** vòng súng của LeonidaHud trông như vẽ đè lên game. ViceInterface trông như chuyển hẳn sang một màn hình menu riêng.

**Cách làm** (suy ra từ hành vi trong game và các native GTA V; không xem code ViceInterface). Mỗi frame khi giữ TAB:

1. Chặn hẳn vòng súng gốc: `DISABLE_CONTROL_ACTION` cho phím chọn vũ khí (37) và các phím di chuột trong vòng (12, 13, 16, 17). Vòng gốc không mở thì không bị chồng. *(LeonidaHud đã có)*
2. Ẩn **toàn bộ** HUD: `HIDE_HUD_AND_RADAR_THIS_FRAME`, thêm ẩn thành phần vòng súng (19, 20). *(LeonidaHud mới ẩn riêng vòng súng)*
3. **Làm mờ + tối nền:** hiệu ứng mờ của game (`ANIMPOSTFX_PLAY` hoặc `TRIGGER_SCREENBLUR_FADE_IN` / `_OUT`), phủ thêm một lớp `DRAW_RECT` màu tối toàn màn hình. *(CHƯA CÓ, đây là phần chính)*
4. Làm chậm thời gian (`SET_TIME_SCALE`). *(đã có)*
5. Tự vẽ menu: khung và chữ bằng `DRAW_RECT` / `DRAW_TEXT`; đọc chuột / cần analog để chọn ô. *(đã có)*
6. Thả TAB: `SET_CURRENT_PED_WEAPON`, tắt hiệu ứng mờ (luôn tắt cả khi lỗi, chết, cutscene, `Aborted`), trả tốc độ thời gian và HUD. *(một phần đã có, cần thêm tắt hiệu ứng mờ)*

**Lưu ý:**
- Không cần texture cho bước 3.
- Dùng chung với ViceInterface thì phải tắt vòng của một bên (`ViceInterface.ini` → `[Modules] WeaponWheel=false`), nếu không sẽ có hai menu.
- Nếu đưa vào gói gộp `Leonida.dll`, quyết định cách xử lý icon (xem mục 2), vì icon PNG cần thư mục ảnh riêng.

## 2. Icon mượt như ViceInterface: gói texture DLC `leonidahud`

**Vấn đề:** icon PNG vẽ qua lớp riêng của ScriptHookV (`CustomSprite`) nên có thể trễ / lệch so với chữ và khung. ViceInterface dùng gói DLC trong `mods\` và vẽ bằng `DRAW_SPRITE`, cùng lớp với game.

**Cách làm:**

| Bước | Ai làm |
|---|---|
| Đổi 24 icon tự vẽ (`tools/icons/make_leonida_icons.py`) sang DDS, tên khớp code (dùng DxtEncoder của LeonidaMapTool) | Claude |
| Viết sẵn `content.xml`, `setup2.xml` cho gói DLC `leonidahud` | Claude |
| Code: `REQUEST_STREAMED_TEXTURE_DICT("leonidahud")`; đã nạp thì vẽ `DRAW_SPRITE`, chưa có thì dùng PNG như cũ | Claude |
| OpenIV: tạo `.ytd` từ các DDS, đóng `dlc.rpf` vào `mods\update\x64\dlcpacks\leonidahud\`, thêm dòng vào `dlclist.xml` (trong `mods\`) | Chủ repo, theo hướng dẫn từng bước |

**Lưu ý:**
- Chỉ ghi vào `mods\` (bản sao), không đụng file gốc. Đã được chủ repo đồng ý cho texture của LeonidaHud.
- Không dùng ảnh của ViceInterface hay Rockstar. Chỉ dùng icon tự vẽ.
- Có thể thử thêm bộ ảnh có sẵn của game (vd. `commonmenu`) bằng `DRAW_SPRITE`, không cần gói. Phải kiểm tra tên texture trong game trước.
