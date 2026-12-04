# gta-mode

Repo để viết **mod script cho GTA V (chế độ chơi đơn)** bằng C# với
[ScriptHookVDotNet v3](https://github.com/scripthookvdotnet/scripthookvdotnet).

> ⚠️ Chỉ dùng cho **Story Mode**. Dùng mod trong GTA Online có thể bị ban tài khoản.

> Quy ước giao diện: mọi tiến trình (cạy khóa, câu điện, phá két, khoan két, lột da, bảo dưỡng súng, lục soát, nhân chứng gọi 911, cắt đuôi...) hiện bằng **thanh tiến độ** hoặc **vòng tiến độ**, không ghi chữ "%" hay đếm giây.

## Cấu trúc

```
GtaMods.sln                     solution chứa mọi mod
Directory.Build.props           cấu hình chung (net48, x64, ScriptHookVDotNet3 từ NuGet)
Directory.Build.targets         sau build: copy DLL + .ini vào dist/ và GTA V\scripts
Directory.Build.user.props.example   mẫu cấu hình đường dẫn GTA V (cá nhân)
mods/
  HelloWorld/                   mod mẫu: F5 spawn xe, F6 bất tử, F7 hồi máu + xoá truy nã
  RealisticWanted/              hệ thống truy nã kiểu "thực tế" (nhân chứng, hồ sơ + vùng đỏ, camera, 6 sao, đầu hàng)
  Trainer/                      menu trainer (LemonUI), mở bằng F3
  StoreRobbery/                 cướp cửa hàng thực tế
  LivelyNPC/                    NPC sống động (xúm xem, quay phim, road rage...)
  WildAnimals/                  thú hoang nguy hiểm, cá mập, chó hoang
  CarryInteract/                vác người, cướp người đi đường, ngồi thụp
  Economy/                      ví tiền mặt + ngân hàng + ATM
  SmartPolice/                  cảnh sát thông minh: chốt chặn, dải đinh, bộ đàm
  SmartPhone/                   điện thoại: taxi, đồng bọn, xe cá nhân, việc làm
  WeaponLimit/                  (CŨ - đã được thay bởi WeaponSystem + TrunkInventory)
  WeaponSystem/                 quản lý vũ khí: giới hạn, trọng lượng, độ bền, kẹt súng, độ giật, đổi súng
  TrunkInventory/               kho đồ cốp xe & tủ ở nhà: vũ khí, đạn, tiền, vật phẩm
core/GtaMods.Core/              thư viện Core dùng chung (Inventory, EventBus, SaveManager, NpcControl...)
  HuntingFishing/               săn bắn, lột da, câu cá, bán lấy tiền
  VehicleTheft/                 trộm xe kiểu GTA 6: 3 mức bảo mật, Slim Jim, sao chép chìa, app CarScan, xưởng đăng ký / bán xe
  QuickMask/                    mặt nạ đeo thật + vòng phụ kiện (giữ O), nối với hệ thống nhận diện
  PerfMonitor/                  bảng hiệu năng + benchmark (F10 / F11)
  ModManager/                   menu bật / tắt bộ mod trong game (F8)
  Backpack/                     túi đeo, vòng xem túi đồ (giữ I), nhặt / vứt đồ trong thế giới
  Valuables/                    đồ quý & chợ đen: lục soát, cướp Vangelico, đột nhập nhà giàu, bán đồ
  Focus/                        kỹ năng tập trung: chậm thời gian, "đọc" thế giới, đánh dấu & bắn liên tiếp (giữ X)
  Business/                     kinh doanh: cửa hàng, nhà hàng, bar, cho thuê nhà, xưởng xe (F9)
  BankRobbery/                  cướp ngân hàng Fleeca
  Pets/                         thú cưng chó / mèo (F5)
  XeOm/                         chạy xe ôm công nghệ: chở khách, giao đồ ăn (F6 / app Grab)
  Social/                       mạng xã hội giả lập (app MXH trong điện thoại)
  Jobs/                         phi vụ ngẫu nhiên qua tin nhắn (app Phi vu)
  LeonidaHud/                   HUD phong cách GTA 6: sao, súng, vòng súng, radio, banner rẽ
tools/LeonidaMapTool/           công cụ PC: tô màu texture bản đồ, mặt nạ radar bo góc / tròn, icon pastel
shared/Perf.cs, SharedScan.cs   Core hiệu năng dùng chung (preset, adaptive, ngân sách NPC, quét chung)
config/GtaMods.ini              cấu hình chung: preset hiệu năng, giới hạn, bật/tắt module
docs/                           chỉ thị hiệu năng + báo cáo rà soát từng mod
shared/                         code dùng chung, biên dịch vào từng mod (không cần copy)
templates/ModTemplate/          khung để tạo mod mới
tools/new-mod.ps1 | new-mod.sh  script tạo mod mới
.github/workflows/build.yml     CI build, xuất DLL thành artifact
```

## 1. Chuẩn bị máy chơi game (Windows)

1. GTA V bản PC (Steam / Epic / Rockstar), bản mới nhất.
2. Cài [Script Hook V](http://www.dev-c.com/gtav/scripthookv/): copy `ScriptHookV.dll` và `dinput8.dll` vào thư mục GTA V.
3. Cài [ScriptHookVDotNet v3](https://github.com/scripthookvdotnet/scripthookvdotnet/releases): copy `ScriptHookVDotNet.asi`, `ScriptHookVDotNet2.dll`, `ScriptHookVDotNet3.dll` vào thư mục GTA V.
4. Cài [.NET Framework 4.8](https://dotnet.microsoft.com/download/dotnet-framework/net48) và Visual C++ Redistributable x64.
5. Tạo thư mục `scripts` trong thư mục GTA V.

## 2. Chuẩn bị máy dev

- [.NET SDK 8](https://dotnet.microsoft.com/download) (build được trên Windows/Linux/macOS).
- IDE: Visual Studio 2022, Rider, hoặc VS Code + C# Dev Kit.

```bash
git clone <repo-url> && cd gta-mode
dotnet build -c Release
```

DLL nằm ở `dist/Release/`. Copy tất cả `*.dll` + `*.ini` (gồm cả thư viện phụ thuộc như `LemonUI.SHVDN3.dll`) vào `GTA V\scripts`.

### Tự copy vào game sau mỗi lần build

Copy `Directory.Build.user.props.example` thành `Directory.Build.user.props`,
sửa `GTA5Dir` cho đúng. File này đã được gitignore.

## 3. Tạo mod mới

Windows (PowerShell):

```powershell
.\tools\new-mod.ps1 TenMod
```

Linux/macOS/Git Bash:

```bash
./tools/new-mod.sh TenMod
```

Lệnh trên tạo `mods/TenMod/` (gồm `Main.cs`, `TenMod.csproj`, `TenMod.ini`) và thêm vào solution.

## 4. Test trong game

- Vào Story Mode, mod tự load từ thư mục `scripts`.
- Nhấn **Insert** để reload toàn bộ script sau khi build lại (không cần thoát game).
- Lỗi được ghi vào `ScriptHookVDotNet.log` trong thư mục GTA V.
- Có thể bật console của SHVDN bằng phím **F4** (chạy lệnh C# trực tiếp).

**Sửa lỗi: mọi mod đều báo `Could not load type 'GTA.Script' from assembly 'ScriptHookVDotNet, Version=3.x...'`**
- Lỗi do bản cài ScriptHookVDotNet trong thư mục GTA V, không phải do mod: có một file **`ScriptHookVDotNet.dll`** không đúng. Thường là file `.asi` bị đổi đuôi, hoặc bản rất cũ do mod khác chép vào. SHVDN coi nó là thư viện v3, nên mọi mod (kể cả LemonUI) không tìm thấy `GTA.Script`.
- Cách sửa:
  1. Thoát game. Chuyển `ScriptHookVDotNet.dll` ra khỏi thư mục GTA V (để sang thư mục sao lưu, đừng xóa hẳn).
  2. Tải lại ScriptHookVDotNet bản mới nhất từ trang GitHub chính thức, chép đè **`ScriptHookVDotNet.asi`, `ScriptHookVDotNet2.dll`, `ScriptHookVDotNet3.dll`, `ScriptHookVDotNet.ini`**.
  3. Kiểm tra có `ScriptHookV.dll` và `dinput8.dll` (Script Hook V của Alexander Blade, đúng bản game).
- Log báo thiếu `ScriptHookVDotNet.ini` thì chỉ cần chép file đó vào; nó chứa phím reload (Insert) và phím console (F4).

## Danh sách mod & file cần cài

Mỗi mod là **một bản riêng**, cần mod nào thì copy file của mod đó vào `GTA V\scripts`. Cài nhiều mod thì chúng tự phối hợp với nhau (ví dụ cướp cửa hàng sẽ báo vào hệ thống nhân chứng của RealisticWanted).

| Mod | File cần copy | Phím |
|---|---|---|
| Trainer | `Trainer.dll`, `Trainer.ini`, `LemonUI.SHVDN3.dll` | F3 |
| RealisticWanted | `RealisticWanted.dll`, `RealisticWanted.ini`, `GtaMods.Core.dll` | H (đầu hàng) |
| StoreRobbery | `StoreRobbery.dll`, `StoreRobbery.ini` | chĩa súng vào thu ngân |
| LivelyNPC | `LivelyNPC.dll`, `LivelyNPC.ini` | Y (nói chuyện) |
| WildAnimals | `WildAnimals.dll`, `WildAnimals.ini` | — |
| CarryInteract | `CarryInteract.dll`, `CarryInteract.ini` | J vác · K cướp · L bắt quỳ · Ctrl ngồi thụp |
| Economy | `Economy.dll`, `Economy.ini`, `LemonUI.SHVDN3.dll` | E ở ATM · B khi cầm iFruit: mở BuckUp · ô app iFruit (cần iFruit Jailbreak) |
| SmartPolice | `SmartPolice.dll`, `SmartPolice.ini` | — |
| SmartPhone | `SmartPhone.dll`, `SmartPhone.ini` | F2 mở điện thoại · mũi tên · Enter · Backspace |
| Social | `Social.dll`, `Social.ini`, `GtaMods.Core.dll` | app MXH trong điện thoại · Home quay clip / kết thúc live |
| Jobs | `Jobs.dll`, `Jobs.ini`, `GtaMods.Core.dll` | app Phi vu (hoặc End) · giữ E lấy tiền |
| **Leonida** (gói gộp) | `Leonida.dll`, `Leonida.ini`, `LemonUI.SHVDN3.dll` | F7 túi · giữ I vòng túi đồ · E cốp xe · J vác người · Ctrl ngồi thụp |
| LeonidaHud | `LeonidaHud.dll`, `LeonidaHud.ini`, thư mục `LeonidaHud\` (icon) | giữ TAB vòng súng · giữ Q radio · Delete bật/tắt |
| ~~WeaponLimit~~ (cũ) | thay bằng WeaponSystem + TrunkInventory | — |
| WeaponSystem | `WeaponSystem.dll`, `WeaponSystem.ini`, `GtaMods.Core.dll` | T bảo dưỡng (ở cốp / nhà) |
| TrunkInventory | `TrunkInventory.dll`, `TrunkInventory.ini`, `GtaMods.Core.dll`, `LemonUI.SHVDN3.dll`, thư mục `GtaModsItems\` | E sau đuôi xe · G tủ đồ ở nhà |
| HuntingFishing | `HuntingFishing.dll`, `HuntingFishing.ini`, `GtaMods.Core.dll`, `LemonUI.SHVDN3.dll` | E lột da · U câu cá · B còi gọi thú · I túi đồ |
| VehicleTheft | `VehicleTheft.dll`, `VehicleTheft.ini`, `GtaMods.Core.dll`, `LemonUI.SHVDN3.dll` | E ở cửa lái xe khóa · N đập kính · M cạy khóa · app CarScan · xưởng cửa cuốn: đăng ký / bán xe |
| QuickMask | `QuickMask.dll`, `QuickMask.ini` | O đeo/tháo · giữ O vòng phụ kiện · Shift+O đổi mặt nạ |
| PerfMonitor | `PerfMonitor.dll`, `PerfMonitor.ini` | F10 bảng hiệu năng · F11 benchmark · Shift+F11 benchmark đối chứng |
| BankRobbery | `BankRobbery.dll`, `BankRobbery.ini`, `GtaMods.Core.dll` | chĩa súng trong Fleeca · giữ E ở quầy / két · PageUp đặt vị trí |
| XeOm | `XeOm.dll`, `XeOm.ini`, `GtaMods.Core.dll` | F6 bật app · Y nhận / N bỏ cuốc · E giao đồ ăn |
| Pets | `Pets.dll`, `Pets.ini`, `GtaMods.Core.dll`, `LemonUI.SHVDN3.dll` | F5 ra lệnh · E vuốt ve |
| Business | `Business.dll`, `Business.ini`, `GtaMods.Core.dll`, `LemonUI.SHVDN3.dll` | F9 quản lý · E tại cơ sở |
| ModManager | `ModManager.dll`, `ModManager.ini`, `LemonUI.SHVDN3.dll` | F8 menu bật / tắt |
| Backpack | `Backpack.dll`, `Backpack.ini`, `GtaMods.Core.dll`, `LemonUI.SHVDN3.dll`, thư mục `GtaModsItems\` | giữ I vòng túi đồ · F7 đeo / đổi / tháo túi · E nhặt đồ |
| Focus | `Focus.dll`, `Focus.ini`, `GtaMods.Core.dll` | giữ X tập trung · ngắm để đánh dấu · bóp cò bắn liên tiếp |
| Valuables | `Valuables.dll`, `Valuables.ini`, `GtaMods.Core.dll`, `LemonUI.SHVDN3.dll` | E lục soát / đập tủ kính / bán đồ · giữ E phá két · app Chợ đen |
| *(cấu hình chung, khuyên dùng)* | `GtaMods.ini` | — |

Mọi phím và thông số đều đổi được trong file `.ini` của từng mod.

**Tải sẵn:** vào tab **Actions** của repo, mở lần build mới nhất:
- `gta-mods-separate`: mỗi mod một file zip riêng. Giải nén thẳng vào thư mục GTA V là xong, vì trong zip đã có sẵn thư mục `scripts\`.
- `gta-mods-all`: tất cả mod trong một gói.

Tự đóng gói trên máy: `dotnet build -c Release` rồi chạy `./tools/package.sh`. Các file zip nằm trong `dist/packages/`.

## An toàn cho file game và save game

- **Mod không bao giờ sửa, xóa hay ghi đè file của GTA V.** Mọi file mod ghi ra đều nằm trong `GTA V\scripts\` và là file riêng của bộ mod:
  - `GtaMods.ini`: cấu hình.
  - `GtaMods.save.ini`, `Economy.data.ini`, `QuickMask.data.ini`: dữ liệu kho đồ, ngân hàng, mặt nạ.
  - `GtaMods.log`: nhật ký lỗi.
  - `GtaMods-benchmark-*.txt`: báo cáo benchmark.
- **Không đụng file save game.** Game tự lưu khi *bạn* lưu, kèm những gì mod đã thay đổi trong lúc chơi: tiền, vũ khí, trang phục.
- **Không đụng nhiệm vụ.** Các mod tự dừng khi làm nhiệm vụ, xem cutscene hoặc đổi nhân vật. Không xóa xe cá nhân, xe hay thú của nhiệm vụ.
- **Gỡ mod an toàn** (menu **F8 → "Chuan bi go mod an toan"**, bấm 2 lần để xác nhận):
  - Rút hết tiền ngân hàng của Economy về ví.
  - Trả mọi vũ khí, đạn, tiền trong cốp xe và tủ ở nhà về nhân vật.
  - Tắt các mod giữ đồ.

  Sau đó **lưu game** rồi xóa DLL, không mất gì. Làm lần lượt cho Michael, Franklin, Trevor. Thịt, da, cá không có trong game gốc, nên hãy bán trước khi gỡ.
- **Kiểm tra tự động** chạy mỗi lần build trên GitHub:
  - `tools/check-safety.sh`: chặn mọi code xóa hoặc di chuyển file, ghi file ngoài danh sách đã duyệt, dùng đường dẫn tuyệt đối, đụng registry.
  - `tests/GtaMods.Tests`: test phần đọc/ghi `GtaMods.ini` và dữ liệu kho đồ, gồm giữ nguyên chú thích, ký tự đặc biệt, dữ liệu hỏng, số thập phân trên máy dùng dấu phẩy.
- Ghi `GtaMods.ini` từ menu F8 dùng cách **ghi file tạm rồi thay thế**, nên game crash giữa chừng cũng không làm hỏng file.
- **Nên sao lưu save game** trước khi cài mod lần đầu. Save game nằm ở `Documents\Rockstar Games\GTA V\Profiles\`.

> Giới hạn: các kiểm tra trên chạy ngoài game. Hành vi trong game (Abort module, trả đồ khi gỡ mod...) **chưa test trên máy thật**.

## Hiệu năng

Toàn bộ mod tuân theo [chỉ thị hiệu năng](docs/PERFORMANCE_GUIDELINES.md). Kết quả rà soát từng mod nằm ở [docs/PERFORMANCE_AUDIT.md](docs/PERFORMANCE_AUDIT.md).

- **`GtaMods.ini`** (cấu hình chung cho mọi mod):
  - Chọn preset **Potato / Low / Balanced / High** (mặc định Balanced).
  - Đặt FPS mục tiêu.
  - Chỉnh các giới hạn: NPC do mod tạo (mặc định 6), đồng đội (2), sự kiện cùng lúc (2).
  - Tắt bất kỳ mod nào mà không cần xóa DLL.
  - Không có file này thì các mod dùng mặc định Balanced.
- **Menu trong game – ModManager (F8)**:
  - Trang chủ hiện số mod đang chạy, preset đang dùng, và nhắc bấm Insert khi có thay đổi chưa áp dụng.
  - Các mục: **Mod đang cài** (chia nhóm: cảnh sát & tội phạm, kinh tế & kinh doanh, thế giới sống động, nhân vật & đồ đạc, tiện ích; mod chưa cài hiện màu xám), **Cách chơi** (độ khó truy nã, tính năng), **Hiệu năng**, **Phím tắt** (bảng tra phím của mọi mod), **Hệ thống** (tự kiểm tra, gỡ mod an toàn).
  - Bật/tắt từng mod, từng tính năng. Đổi preset hiệu năng và FPS mục tiêu.
  - Lựa chọn được ghi thẳng vào `GtaMods.ini`, giữ nguyên các dòng chú thích.
  - **Tắt mod** có hiệu lực ngay: mod tự dừng và dọn dẹp như khi gỡ.
  - **Bật lại mod, đổi preset hoặc đổi tính năng**: cần bấm **Insert** (tải lại script) mới có hiệu lực.
- **Tự giảm tải**: khi frame time trung bình hoặc tổng thời gian xử lý của các mod vượt ngưỡng, bộ mod chuyển sang mức *Stressed* rồi *Critical*. Lúc đó các mod cập nhật thưa hơn, thu nhỏ bán kính xử lý, ngừng sinh thú/sự kiện/chốt chặn mới và tắt đám đông "trang trí". Khi game mượt trở lại, các chức năng được bật lại từ từ.
- **Quét dùng chung**: các mod dùng chung một lần quét NPC/xe xung quanh, thay vì mỗi mod tự quét.
- **Tự tạm dừng** khi làm nhiệm vụ, xem cutscene hoặc đổi nhân vật.
- **Lỗi**: mod nào gặp lỗi thì lỗi được ghi vào `scripts\GtaMods.log`. Lỗi lặp lại liên tục thì mod đó tự tạm tắt, các mod khác vẫn chạy.
- **PerfMonitor**:
  - **F10**: xem FPS, 1% low, mức tải và số ms/frame của từng mod.
  - **Shift+F11**: benchmark đối chứng, đo 30 giây khi tắt mọi mod rồi 30 giây khi bật lại, và tính ra **% FPS giảm do mod**. Báo cáo ghi vào `scripts\GtaMods-benchmark-*.txt`.

> Các con số hiệu năng trong tài liệu là ước lượng từ code, **chưa đo trên máy thật**. Hãy chạy Shift+F11 trên máy bạn để có số liệu thật.

## Mod: XeOm (xe ôm công nghệ) 🇻🇳

- Ngồi trên **xe máy**, bấm **F6** để **bật app**. Không có xe thì app cho thuê một chiếc **Faggio** ($30). Bấm F6 lần nữa để tắt.
- **Cuốc mới** hiện thông báo kèm khoảng cách và giá. Bấm **Y** để nhận, **N** để bỏ qua (cuốc tự hết hạn sau 12 giây).
  - **Chở khách** (70%): tới điểm đón (đường chỉ dẫn màu vàng), dừng xe thì khách tự leo lên ngồi sau. Chở tới nơi rồi dừng xe, khách xuống và trả **tiền mặt**.
  - **Giao đồ ăn** (30%): tới quán lấy đồ, chở tới địa chỉ, **xuống xe và giữ E** để giao tận tay. Tiền được app chuyển **vào ngân hàng** (nếu cài Economy).
- **Cước**: chở khách $15 + $12/km, giao đồ ăn $10 + $10/km. Giá tăng theo giờ:

  | Khung giờ | Giá |
  |---|---|
  | Cao điểm 7–9h, 17–19h | ×1,5 |
  | Trưa 11–13h | ×1,3 |
  | Khuya | ×1,2 |

- **Đánh giá sao**:
  - Mỗi lần va chạm trừ 1 sao. Chạy quá ~120 km/h bị trừ sao.
  - Trễ giờ có 30 giây ân hạn, sau đó mỗi phút trừ 1 sao.
  - 5 sao được boa 20%, 4 sao được boa 5%.
  - Sao trung bình dưới 3,5 thì ít cuốc hơn.
- **Khách hủy cuốc** khi bạn bị truy nã. **Khách bỏ đi, không trả tiền** khi té khỏi xe.
- Số chuyến, sao trung bình và tổng thu nhập được lưu theo từng nhân vật.
- Phím F6 trùng với mod mẫu HelloWorld. Nên xóa `HelloWorld.dll`, hoặc đổi phím trong `XeOm.ini`.

## Mod: BankRobbery (cướp ngân hàng Fleeca)

6 chi nhánh: Legion Square, Hawick/Alta, Burton, Del Perro, Great Ocean Hwy, Route 68.
1. **Khống chế**: vào ngân hàng chĩa súng, con tin giơ tay hoặc nằm xuống. Thanh **kiểm soát** giảm khi bạn không chĩa súng, xuống dưới 30% thì có con tin chạy ra bấm báo động. Có 40% khả năng ngân hàng đã bấm **báo động im lặng** từ đầu.
2. **Tiền quầy**: đứng ở quầy **giữ E 4 giây**, được $8k–15k.
3. **Két**: đứng ở cửa két **giữ E để khoan** (60 giây, tiến độ được giữ nếu bị gián đoạn). **Khoan quá 15 giây chắc chắn hú báo động** (4 sao). Khoan xong cửa két mở, mỗi lần **giữ E 5 giây** lấy được 1 túi $15k–30k (4–6 túi).
4. **Túi tiền nặng 4kg mỗi túi**, nằm trong kho đồ chung. Mang nặng thì không chạy nước rút được, có thể cất cốp xe.
5. **Đếm tiền**: túi tiền **chỉ thành tiền mặt khi đã thoát truy nã và ra xa mọi ngân hàng 150m** trong 10 giây. **Chết hoặc bị bắt khi đang mang túi thì mất hết.**
6. Mỗi chi nhánh **3 ngày trong game** mới cướp lại được.
- Đeo **mặt nạ** (QuickMask) trước khi vào để RealisticWanted không có mô tả về bạn.
- **Vị trí quầy và két là ước lượng.** Nếu đứng đúng chỗ mà không hiện gợi ý, đứng ở quầy bấm **PageUp**, đứng ở cửa két bấm **Shift+PageUp** để đặt lại.
- Cửa két được xoay mở rồi trả về chỗ cũ. Mod không xóa vật thể nào của game.

## Mod: Pets (thú cưng)

- **Nhận nuôi**: gặp chó hoặc mèo ngoài đường (khu dân cư, công viên), bấm **E** để vuốt ve, hoặc bấm **F5** để cho ăn (thịt, cá trong túi). Thân thiết đạt 50 thì chọn **F5 → Nhan nuoi**. Không nhận nuôi được Chop, vì Chop là chó cốt truyện của Franklin.
- **F5 – ra lệnh**:
  - Đi theo (tự **lao vào kẻ đang đánh bạn**).
  - Ngồi chờ.
  - Tấn công mục tiêu đang ngắm.
  - Gọi tới.
  - Về nhà.
  - Cho ăn.
  - Thả đi.
- **Đói theo ngày**. Đói lâu thì bớt thân thiết. Thân thiết thấp hoặc đang đói thì **có lúc không nghe lời**.
- **Lên xe**: thú cưng tạm ẩn, xuống xe thì xuất hiện bên cạnh. Game không có animation cho thú ngồi trong xe.
- **Bị thương nặng**: hôm sau bác sĩ thú y cứu về, tốn $500.
- Mỗi nhân vật nuôi 1 con, hồ sơ lưu qua các lần chơi.

## Mod: Business (bạn là ông chủ)

Gồm 5 ngành, toàn bộ tính theo **từng ngày trong game** (không tạo NPC, trừ người thuê nhà và thợ ở xưởng):

| Ngành | Cách chơi |
|---|---|
| **Cửa hàng tiện lợi** (19 cửa hàng) | Nhập hàng (giá sỉ dao động theo tuần, hàng về hôm sau, có thể tự động nhập), chọn mức giá, thuê nhân viên (mỗi người phục vụ 300 khách/ngày), thuê bảo vệ (giảm nguy cơ bị cướp còn 1/4). Bạn không cướp được cửa hàng của mình. |
| **Nhà hàng** | Giống cửa hàng, nhưng **giao thịt hoặc cá săn và câu được** (HuntingFishing) làm nguyên liệu, 1 kg = 4 suất, không tốn tiền mua sỉ. |
| **Bar / club** | Cuối tuần đông khách gấp 1,5 lần. Hay có ẩu đả nên cần bảo vệ. |
| **Cho thuê nhà** | Người thuê là **NPC có hồ sơ** (tên, tiền thuê, uy tín, độ hài lòng). Tới tòa nhà thì họ hiện ra trước cửa, bấm E để nói chuyện: duyệt người xin thuê, đòi nợ hoặc dọa để đòi nợ, sửa chữa, đuổi. Người nợ quá 3 tuần hoặc quá bực thì bỏ đi. |
| **Xưởng xe ăn cắp** | Đỗ xe trộm vào xưởng rồi xuống xe: **thợ cả (NPC) đi tới kiểm tra và báo giá** theo loại xe và tình trạng. Mua xưởng thì được giá 100% (chưa mua chỉ 60%), có **3 mẫu xe đặt hàng mỗi ngày (+50%)**, nhưng có **độ nóng**. Nóng quá thì cảnh sát đột kích, mất tiền và đóng cửa 3 ngày. Hối lộ để giảm nhiệt. Không nhận xe đang bị truy nã, xe cá nhân, xe nhiệm vụ. |

- **Mua tận nơi** (bấm E): biểu tượng $ xanh lá trên bản đồ là cơ sở đang rao bán, xanh dương là của bạn. Giá $150k–$700k.
- **F9 – Trung tâm điều khiển "Doanh nghiep"**. Mỗi menu tự cập nhật số liệu khi mở; Backspace để quay lại.

  | Mục | Nội dung |
  |---|---|
  | Tổng quan | Kinh tế thành phố, lãi hôm qua / 7 ngày, **danh sách việc cần xử lý** (đình công, thiết bị hỏng, đối thủ, thanh tra, nợ quá hạn, sắp hết hàng, két đầy…). Chọn một việc để mở thẳng cơ sở đó. |
  | Cơ sở của tôi | Chia nhóm theo ngành; cơ sở có việc cần xử lý được đánh dấu **!**. Mỗi cơ sở có các mục **Vận hành / Chiến lược / Kho hàng / Nâng cấp / Tài chính / Xe chở hàng / Báo cáo**. |
  | Chuỗi cung ứng | Kho các cơ sở sản xuất, **tuyến xe tự động**, chỉ đường tới chợ đầu mối |
  | Hợp đồng sỉ | Lời mời và hợp đồng đang thực hiện |
  | Thị trường | Giá từng mặt hàng hôm nay, có mũi tên lên / xuống |
  | Mua cơ sở mới | Mọi cơ sở đang rao bán, kèm giá và khoảng cách; chọn để chỉ đường |
  | Thu tiền | Chuyển tất cả két về ngân hàng (phí 3%), chỉ đường tới két đầy nhất. Tới tận nơi lấy tiền mặt thì miễn phí. |
  | Công cụ | Hướng dẫn nhanh, đặt lại vị trí cơ sở |
- **Báo cáo cuối ngày**: doanh thu, chi phí, lãi/lỗ, sự kiện (hết hàng, bị cướp, người thuê bỏ đi…). Ngủ hoặc tua nhiều ngày thì được tính bù tối đa 7 ngày.
- Mục tiêu: cơ sở vận hành tốt lãi khoảng **$2k–6k/ngày trong game**. Đã kiểm bằng test tự động: cửa hàng ~$2,4k, nhà hàng ~$5,2k, bar ~$3k. Chỉnh được bằng `IncomeMultiplier` và `PriceMultiplier` trong `Business.ini`.
- **Vị trí nhà hàng, bar, chung cư, xưởng là ước lượng.** Nếu sai, đứng tại chỗ đúng rồi vào **F9 → "Dat lai vi tri co so"**.
- **Gỡ mod an toàn** (F8): tiền trong két được gom về ví. Bản thân cơ sở kinh doanh sẽ mất khi gỡ mod.

### Chuỗi cung ứng: từ nông trại tới quầy hàng

```
Trang trai / trai chan nuoi --xe--> Nha may che bien --xe--> Kho phan phoi --> Cua hang / nha hang / bar --> NPC mua
```

| Cơ sở mới | Sản xuất |
|---|---|
| **Trang trại** (Grapeseed, Sandy Shores) | Mỗi ruộng chọn **rau (3 ngày) / trái cây (5 ngày) / lúa mì (4 ngày)**. Mùa mưa được mùa; có thể bị sâu bệnh. Thiếu công nhân thì cây lớn chậm. |
| **Trại chăn nuôi** (Grapeseed, Paleto) | Bò cho thịt bò và sữa; gà cho thịt gà và trứng. Tốn thức ăn; có thể có dịch bệnh (gọi thú y). |
| **Nhà máy chế biến thịt** (Paleto) | Thịt bò → xúc xích, thịt gà → gà đóng gói, sữa → phô mai. Bật/tắt từng công thức. |
| **Xưởng bánh & nước ép** (Cypress Flats) | Lúa mì → bánh mì, trái cây → nước ép, rau → rau sạch đóng gói |
| **Kho phân phối** (cảng Los Santos) | Chứa hàng, cấp hàng cho hợp đồng sỉ. Nên có kho lạnh. |

- **Giá thị trường theo cung cầu**: bán ồ ạt một mặt hàng thì giá rớt (tối đa −40%) và hồi lại sau vài tuần. Thêm chu kỳ kinh tế và sự kiện tuần (giá thực phẩm tăng, khủng hoảng nguồn cung). **Chế biến làm tăng giá trị** (rau → rau đóng gói ×2,3; thịt bò → xúc xích ×1,5).
- **Hàng tươi hư dần** (rau 10%/ngày, thịt 8%…), kho lạnh giữ lại được. Lúa mì không hư.
- **Vận chuyển**:
  - **Tuyến xe tự động** (F9 → Chuỗi cung ứng): chọn nơi lấy, nơi giao, mặt hàng, số lượng mỗi ngày. Xe tốn phí theo quãng đường. Khu nghèo dễ bị cướp xe hàng; bảo vệ và camera giúp giảm rủi ro. Bạn ở gần thì thấy xe tải tới giao thật.
  - **Tự chở**: đậu xe van / xe tải cạnh cơ sở → E → "Xe cho hang cua ban" để chất hàng lên hoặc dỡ xuống. Sức chở: xe tải công nghiệp 5 tấn, xe tải 3 tấn, xe van 800 kg, SUV 300 kg, xe con 80 kg. Lái tới **chợ đầu mối ở cảng** rồi bấm E để bán cả xe với **giá +10%**.
- **Giao hàng cho cửa hàng của bạn**: hàng tự chuyển thành món bán được, ví dụ 1 gói xúc xích = 1 món ở cửa hàng; 1 kg thịt = 4 suất ở nhà hàng; 1 chai nước ép = 4 ly ở bar. Rẻ hơn mua sỉ.
- **Hợp đồng sỉ**: Burger Shot, Cluckin' Bell, khách sạn… nhắn tin đặt hàng hằng ngày với giá cao hơn thị trường 15–30%. Giao thiếu thì bị phạt; thiếu 3 lần thì bị hủy hợp đồng.
- **NPC mua hàng thật**: khi bạn ở gần, mỗi khách bạn thấy đi ra là một lần bán thật. Kho giảm, tiền vào két ngay, màn hình hiện `+$...`. Hết hàng thì khách về tay không. Cuối ngày phần này được tính vào doanh thu, không tính trùng.
- **Ở cơ sở sản xuất bạn thấy**: máy cày, công nhân trồng cây, bò, gà đi lại, xe nâng, công nhân hàn, đóng hàng.

### Kinh tế có chiều sâu

**Thị trường thành phố** (bạn không điều khiển được, tin tức gửi về điện thoại F2 từ "Weazel News"):
- **Chu kỳ kinh tế**, đổi 2 tuần một lần: *Tăng trưởng* (khách +15%), *Bình thường*, *Suy thoái* (khách −15%).
- **Sự kiện tuần**: lễ hội ẩm thực, mùa giải thể thao, giá thực phẩm tăng, khủng hoảng nguồn cung (xe hàng hay trễ), du lịch bùng nổ, mùa mưa.
- **Đối thủ** thỉnh thoảng mở quầy gần cơ sở của bạn và giành 25% khách (hạ giá xuống "Thấp" thì chỉ mất 10%). Mua lại đối thủ để chấm dứt ngay.
- Hai cơ sở **cùng ngành** của bạn ở gần nhau (dưới 800m) thì **chia khách** của nhau. Có từ 3 cơ sở cùng ngành thì hàng sỉ −10%. Có cửa hàng tiện lợi thì nhà hàng và bar nhập hàng −10%.

**Chiến lược** (F9, chọn từng cơ sở):

| Quyết định | Đánh đổi |
|---|---|
| Định vị Bình dân / Tiêu chuẩn / **Cao cấp** | Cao cấp: giá ×1,5 nhưng hàng nhập đắt hơn, ít khách hơn, cần danh tiếng ≥60, dễ bị cướp hơn. Hợp với khu giàu và cơ sở lúc nào cũng quá tải. Bình dân hợp với khu nghèo. |
| Mức lương nhân viên | Lương thấp: tinh thần giảm, phục vụ chậm, có thể **đình công**. Lương cao: phục vụ nhanh hơn. |
| Quảng cáo | Tờ rơi $500 (+10%, 5 ngày) · Biển quảng cáo $3k (+25%, 7 ngày) · Quảng cáo MXH $5k (+40%, 7 ngày, hiện trên app MXH) |
| Thuê quản lý ($800/ngày) | Tự chọn mức giá có lãi nhất, tự nhập hàng, tự gọi thợ sửa thiết bị. |

**Chi phí & rủi ro:**
- Thiết bị xuống cấp dần; dưới 40% thì dễ hỏng, khi hỏng chỉ phục vụ được một nửa.
- Nguyên liệu nhà hàng và bar hư 5% mỗi ngày nếu không có kho lạnh.
- **Thuế** 10% lợi nhuận mỗi tuần. Khai gian chỉ nộp 3% nhưng 35% bị thanh tra: phạt gấp 3 phần trốn thuế.
- **Bảo hiểm**: bồi thường 80% thiệt hại.
- **Vay ngân hàng**: tối đa 60% giá trị cơ sở, lãi 0,2%/ngày.

**Nâng cấp theo ngành**: camera, trang trí, mở rộng quầy/bếp, kho lạnh, quầy vé số, giao đồ ăn, sân khấu DJ, sửa sang căn hộ, bảo vệ tòa nhà, xưởng sơn, giấy tờ giả.

**Báo cáo 7 ngày** cho từng cơ sở: lãi theo ngày, tinh thần nhân viên, tình trạng thiết bị, nợ vay.

### Kinh tế hiện ra trong thành phố

Khi bạn ở gần cơ sở của mình (dưới khoảng 150m), các con số hiện ra thành cảnh thật. Ở xa thì chỉ có tin nhắn.
- **Khách ra vào** nhiều hay ít theo lượng khách tính được. Ngày đông thì khách xếp hàng trước cửa. Khách ở cửa hàng tiện lợi đi ra cầm túi đồ. Cơ sở cao cấp có khách ăn mặc sang và xe sang đỗ trước cửa. Mod ưu tiên mượn người đi đường có sẵn.
- **Xe hàng tới giao**: xe tải chạy tới, công nhân bê thùng vào. Hàng vào kho ngay khi xe giao xong, không cần chờ hôm sau.
- **Thợ sửa thiết bị**: khi bạn gọi sửa ở gần cơ sở, xe thợ tới và thợ hàn sửa trước cửa.

**Sự kiện tuần & chu kỳ kinh tế:**

| Sự kiện | Bạn thấy gì trước cơ sở |
|---|---|
| Lễ hội ẩm thực | Bàn ghế, bếp nướng, xe bán taco, đám đông ăn uống trước nhà hàng |
| Mùa giải thể thao | Dân hâm mộ cổ vũ, uống bia trước bar (buổi tối) |
| Du lịch bùng nổ | Xe buýt du lịch đỗ cạnh cơ sở, khách du lịch xem bản đồ, quay phim |
| Khủng hoảng nguồn cung | Xe hàng không tới, nhân viên đứng ngoài gọi điện giục |
| Mùa mưa | Thỉnh thoảng trời mưa thật (tắt được: `RainWeather`) |
| Suy thoái | Người vô gia cư ngồi gần cơ sở, khách thưa hẳn |
| Tăng trưởng | Khách đông, xe sang đỗ trước cửa |

**Đối thủ & rủi ro thành tình huống thật:**

| Tình huống | Cách xử lý |
|---|---|
| **Đối thủ** mở xe bán hàng cạnh cơ sở (biểu tượng đỏ trên bản đồ) | Tới nói chuyện với chủ quầy: **mua lại**, **dọa** (cần vũ khí; có nhân chứng thì bị báo cảnh sát), hoặc **phá quầy** (đập/đốt xe hàng: phạm tội, có thể bị truy nã và bị camera ghi hình). |
| **Cướp** (khi bạn ở gần) | Hai tên cướp chạy tới, có chấm đỏ trên bản đồ. Hạ gục hoặc chĩa súng dọa chúng chạy thì không mất gì, còn được nhân viên cảm ơn. Không kịp ngăn thì mất một phần tiền trong két. **Chống trả kẻ cướp là tự vệ**: mod truy nã không báo tội. |
| **Ẩu đả trước bar** (ban đêm) | Có bảo vệ thì bảo vệ ra can. Bạn tự dẹp loạn thì danh tiếng tăng (cũng tính là tự vệ). |
| Sau vụ cướp / ẩu đả | Có bảo hiểm: người giám định tới chụp ảnh rồi chi tiền. Không có bảo hiểm: cảnh sát tới lập biên bản. |
| **Thanh tra thuế** (khi bị phát hiện khai gian) | Xe công vụ tới, thanh tra đứng đợi ở cửa. Bạn chọn: nộp phạt, **hối lộ** (60% thành công; thất bại thì bị phạt gấp đôi và bị báo cảnh sát), hoặc từ chối (sau 3 ngày bị cưỡng chế trừ gấp đôi). |
| **Người đòi nợ** (két âm 3 ngày khi đang vay) | Hai người của ngân hàng tới. Bạn chọn: trả một phần nợ, xin gia hạn (nợ +5%), hoặc đuổi họ đi (đánh nhau, phạm tội). |

**Nhân viên, thiết bị, nâng cấp:**
- **Đình công**: nhân viên cầm biển đứng trước cửa, la hét. Nói chuyện với họ: tăng lương, hứa hẹn (50% họ tin), hoặc đuổi hết và tuyển người mới.
- **Thiết bị hỏng**: khói bốc ra trước cửa; gọi thợ thì xe thợ tới hàn sửa.
- **Nâng cấp hiện ra ngoài đời**:
  - Camera: cột camera trước cửa. Mod truy nã nhận ra cột camera này, nên kẻ cướp bị ghi hình.
  - Trang trí: cây cảnh, bàn ghế ngoài trời.
  - Sân khấu DJ: loa và đèn trước bar.
  - Quầy vé số: người bán vé số đứng trước cửa hàng (vé $20, có thể trúng tới $5.000).
- **Quản lý** (nếu thuê) đứng ở cơ sở, bấm E để nghe báo cáo. **Tờ rơi**: một người mặc đồ linh vật đứng vẫy chào khách.

**Cutscene** (bấm SPACE để bỏ qua; tắt trong `Business.ini` mục `[Scenes] Cutscenes`): mua cơ sở (chủ cũ trao chìa khóa), có đủ 3 cơ sở cùng ngành (máy quay lướt qua cả chuỗi), lễ hội, mùa giải, du lịch, khủng hoảng nguồn cung, đối thủ mở quầy, đình công, thanh tra thuế, người đòi nợ. Mỗi loại chiếu đầy đủ một lần; những lần sau chỉ còn cảnh trong game.

Mỗi lúc chỉ có **một cảnh** quanh bạn, tối đa 3–4 NPC mới cộng 1 xe, nằm trong ngân sách NPC chung. Đi xa thì cảnh tự dọn. Không chạy khi đang làm nhiệm vụ cốt truyện.

## Mod: Backpack (túi đeo)

Đeo túi thì mang được nhiều đồ hơn: thịt, da, cá, đồ cướp, túi tiền, vũ khí…

| Túi | Sức chứa thêm | Giá |
|---|---|---|
| Túi đeo chéo | +8 kg | $150 |
| Balo | +15 kg | $400 |
| Túi xách lớn (kiểu đi cướp) | +30 kg | $1.200 |

- **Mua**: tới cửa tiệm quần áo (Binco, Discount Store, Suburban, Ponsonbys), bấm **E**. Hoặc đặt online trong app **"Tui do"** (F2), thêm $50 phí giao và giao ngay.
- **F7**: đeo, đổi, tháo túi. Menu hiện số kg đang mang trên sức chứa. Túi đã mua thì giữ mãi; mỗi nhân vật có túi riêng.
- Đang mang nặng hơn sức chứa của túi mới (hoặc của lúc không đeo túi) thì không đổi/tháo được. Cất bớt đồ vào cốp xe hoặc tủ ở nhà trước.
- Túi **hiện trên người** nhân vật (ẩn khi ngồi xe). Túi lệch hoặc xuyên vào người thì chỉnh ngay trong game: **F7 → "Chinh vi tri tui"**.
  - **↑ ↓** chọn trục (X, Y, Z, xoay X/Y/Z), **← →** đổi giá trị (bước 1 cm / 5°; giữ **Shift** để chỉnh tinh 2 mm / 1°).
  - **R** về mặc định, **Enter** lưu, **Backspace** hủy. Túi đổi vị trí ngay khi bấm, xoay camera ra sau lưng để nhìn.
  - Lưu **riêng cho từng nhân vật và từng loại túi** (Michael, Franklin, Trevor dáng người khác nhau) trong `GtaMods.save.ini`, mục `BackpackFit`.
  - Không cần texture. Vị trí mặc định vẫn nằm trong `Backpack.ini` (`X Y Z`, `RotX RotY RotZ`).
- Sức chứa mới tự áp dụng cho mọi mod dùng kho đồ chung: săn bắn & câu cá, cốp xe, cướp ngân hàng, phi vụ…
- **Cất túi vào cốp xe hoặc tủ ở nhà** (menu TrunkInventory): túi được tháo ra và nằm trong kho. Chọn túi trong kho để lấy ra đeo lại.
- **Giữ I: vòng túi đồ** kiểu vòng đổi súng: các món trong túi xếp quanh vòng, có trọng lượng, giá trị, đánh dấu đồ "nóng". Thả I để chọn một món, rồi chọn **Vứt xuống** (món đồ rơi xuống đất thành vật thể thật) hoặc **Xem**.
- **Bấm nhanh I: túi đồ dạng ô lưới** (giữ I vẫn là vòng túi đồ): bên trái là túi, bên phải là **Mat dat** (đồ trong 3m quanh bạn).
  - Kéo món đồ ra Mat dat hoặc ra **ngoài cửa sổ** để vứt xuống đường; kéo đồ dưới đất vào túi để nhặt.
  - **Shift** khi thả: một nửa chồng. **Ctrl**: 1 cái. Thả vào ô khác để tự sắp xếp (được lưu lại).
- **Nhặt đồ**: đồ nằm dưới đất có **mũi tên vàng** phía trên. Đứng cạnh, bấm **E** để cúi nhặt vào túi. Túi đầy thì không nhặt được. Đồ rơi tồn tại khoảng 10 phút.

## Mod: Focus (kỹ năng tập trung)

**Giữ X** để tập trung. Dùng được cho mọi nhân vật, khi đi bộ, lái xe hay đánh nhau. Phím này không trùng với kỹ năng đặc biệt Caps Lock của game.
- **Thời gian chậm lại**, màn hình đổi tông kèm hiệu ứng "focus" của game.
- **Thanh năng lượng** ở dưới màn hình: dùng thì cạn, thả phím 2 giây thì hồi dần.
- **"Đọc" thế giới**: dấu màu trên đầu người và vật, ở gần thì có thêm chữ:

| Màu | Là gì |
|---|---|
| Vàng | Người **đang nhìn bạn** (nhân chứng tiềm năng), người **đang gọi 911** (RealisticWanted) |
| Xanh dương / đỏ | **Cảnh sát**; chuyển đỏ khi họ **đang thấy bạn** |
| Đỏ | **Kẻ địch** có vũ khí, chủ nhà đang thức (đột nhập) |
| Xanh lá | **Người giàu**, lục soát được đồ giá trị (Valuables) |
| Tím | **Camera an ninh**, kèm vạch chỉ hướng camera quay |
| Cam | **Đồ rơi**, **tủ kính** Vangelico, **két sắt** nhà giàu |

- **Đánh dấu mục tiêu**: đang tập trung thì ngắm vào kẻ địch khoảng 0,35 giây để đánh dấu (chữ **X** đỏ trên đầu). Bóp cò (hoặc thả X) thì nhân vật **bắn lần lượt từng mục tiêu** vào đầu.
- **Lên cấp** (tối đa cấp 5, lưu riêng từng nhân vật): mỗi giây tập trung được 1 XP, mỗi mục tiêu đánh dấu bị hạ được 5 XP.

| Cấp | Năng lượng | Tốc độ thời gian | Thấy xa | Đánh dấu tối đa |
|---|---|---|---|---|
| 1 | 100 (~8 giây) | ×0,45 | 40m | 2 |
| 3 | 150 | ×0,35 | 70m | 3 |
| 5 | 200 (~33 giây) | ×0,25 | 100m | 4 |

Tắt từng phần trong `Focus.ini`: đánh dấu mục tiêu, dấu màu, hiệu ứng màn hình.

## Mod: Valuables (đồ quý & chợ đen)

**Đồ quý**: kim cương, nhẫn vàng, dây chuyền, đồng hồ đắt tiền, thỏi vàng, ví tiền, điện thoại, laptop, tranh nghệ thuật, tượng cổ. Mỗi món có giá trị riêng và nằm trong kho đồ chung, nên cất được vào túi, cốp xe, tủ ở nhà. Tranh và tượng nặng 6–8 kg, cần túi to hoặc xe. **Mọi đồ rơi ra đều là vật thể thật dưới đất**; bấm E để nhặt.

**Kiếm đồ ở đâu:**

| Nguồn | Cách làm |
|---|---|
| **Lục soát người** | Chĩa súng vào ai đó rồi bấm **E**: họ giơ tay, bạn lục soát, đồ rơi xuống chân họ. Hoặc đứng cạnh xác người rồi bấm E (quỳ xuống lục). Người ăn mặc sang (Vinewood, doanh nhân, golf) có đồ giá trị hơn nhiều. Lục soát người sống là phạm tội. |
| **Cướp tiệm trang sức Vangelico** (Rockford Hills) | Cầm vũ khí, đứng cạnh tủ kính bấm **E**: đập kính (động tác và mảnh kính vỡ), trang sức rơi ra trên mặt tủ. Tủ đầu tiên vỡ thì **chuông báo động hú**, nhân viên và khách ngồi thụp; khoảng 25 giây sau cảnh sát biết (3 sao). Cướp xong phải chờ 2 ngày trong game tiệm mới có hàng lại. |
| **Đột nhập nhà giàu** (22h–5h) | Trong sân có **két sắt**, laptop trên bàn, tranh hoặc tượng. **Giữ E khoảng 8 giây** để phá két; két mở thì vàng, kim cương, đồng hồ rơi ra. **Thanh tiếng ồn**: chạy, nổ súng, phá két làm chủ nhà thức dậy, cầm súng ra và gọi cảnh sát. 30% nhà có chuông báo động. |
| **Két ngân hàng** (BankRobbery) | Mở két xong, ngoài túi tiền còn có thỏi vàng và kim cương nằm trong két. |
| **Phi vụ đòi nợ** (Jobs) | Con nợ nộp thêm đồng hồ hoặc nhẫn. |

**Bán ở đâu** (app **"Cho den"** trên điện thoại F2 chỉ đường):

| Nơi | Giá | Ghi chú |
|---|---|---|
| **Tiệm cầm đồ** (4 tiệm, biểu tượng vàng trên bản đồ, chủ tiệm đứng ở cửa) | 45% | Đồ nóng chỉ được 70% của mức đó, và 50% chủ tiệm báo cảnh sát |
| **Tay buôn chợ đen** (hẹn qua app, chỉ ban đêm 20h–5h, điểm hẹn đổi mỗi lần) | 68% | Tới nơi thấy xe tải mở cửa sau, tay buôn và vệ sĩ. Nhận đồ nóng. **10% là cảnh sát chìm** (mất hàng, bị truy nã 2 sao), **7% là bẫy cướp** (vệ sĩ nổ súng; chống trả là tự vệ). |
| **Tiệm vàng Vangelico** (nói chuyện với nhân viên, cất vũ khí đi) | 90% | Chỉ nhận trang sức, vàng, kim cương, đồng hồ **sạch** |

- **Đồ "nóng"**: đồ vừa cướp bị đánh dấu nóng trong 2 ngày trong game (vòng túi đồ hiện chữ đỏ). Đợi hết nóng rồi bán thì an toàn hơn.
- **Giá vàng và kim cương** tăng 15% khi kinh tế suy thoái.
- Camera an ninh (RealisticWanted) ghi hình bạn khi cướp tiệm trang sức, đột nhập, bán đồ ở tiệm cầm đồ.
- **Vị trí tiệm cầm đồ, điểm hẹn, nhà giàu, tủ kính là ước lượng.** Đứng đúng chỗ rồi vào app "Cho den" → "Dat lai vi tri dia diem gan nhat".

## Mod: StoreRobbery (cướp cửa hàng)

- Chĩa súng vào thu ngân ở 24/7, LTD, Rob's Liquor để bắt đầu. Phải **giữ súng chĩa vào họ** khoảng 20 giây trong lúc họ bỏ tiền vào túi.
- Lơ là quá 2,5 giây thì thu ngân **bấm chuông báo động** (cảnh sát tới ngay) hoặc **rút shotgun** dưới quầy.
- 25% trường hợp thu ngân đã bấm **báo động im lặng** từ đầu.
- Khách trong tiệm ngồi thụp xuống, và họ là nhân chứng nếu có RealisticWanted.
- Bỏ chạy giữa chừng hoặc thu ngân chết thì không lấy được gì. Mỗi cửa hàng phải chờ 15 phút mới cướp lại được.

> Story Mode vốn đã có kiểu cướp cửa hàng mặc định. Mod này giành quyền điều khiển thu ngân khi bạn chĩa súng; nếu thấy hai cơ chế chồng lên nhau trong game, báo lại để chỉnh.

## Mod: LivelyNPC (NPC sống động)

- Có tai nạn, xác người hay cháy nổ thì người đi đường **xúm lại và giơ điện thoại quay phim**. Đang đấu súng thì họ bỏ chạy.
- Xác người nằm lâu thì có người **gọi xe cứu thương**.
- **Tông xe** người khác: tài xế xuống xe chửi, đôi khi lao vào đánh.
- **Va vào người đi bộ**: họ chửi lại, đôi khi đánh.
- **Đánh người** giữa phố: người qua đường có thể can thiệp.
- Phím **Y**: chào hoặc nói chuyện với người gần bạn. Họ phản ứng khác nhau khi bạn cầm súng hoặc đang bị truy nã.

## Mod: WildAnimals (thú hoang)

- Núi, rừng: **báo sư tử**, **bầy sói đồng cỏ**, **lợn rừng** rình và tấn công khi bạn tới gần (hươu thì bỏ chạy). Ban đêm thú xuất hiện nhiều gấp đôi.
- Sa mạc: bầy sói đồng cỏ. Đầm lầy: lợn rừng. Đảo Cayo Perico: **báo đen**.
- Khu nghèo ban đêm: **bầy chó hoang**.
- Bơi ra vùng nước sâu: **cá mập** tới.
- Thú đang tấn công hiện chấm đỏ trên bản đồ. Thú tự biến mất khi bạn đi xa.

## Mod: CarryInteract (mang vác & tương tác)

- **J**: vác người lên vai. Áp dụng cho xác người, người bị thương, người đang quỳ, hoặc đồng đội. Đứng gần xe bấm **J** để đặt họ lên ghế sau; ở chỗ khác bấm **J** để thả xuống. Tới **cốp xe** bấm E → **CAT XAC** để cất người đang vác vào cốp (cần TrunkInventory).
- Chĩa súng vào người đi đường thì họ **giơ tay**. Bấm **K** để **cướp ví** ($20–400), bấm **L** để bắt họ **quỳ xuống** (sau đó vác đi được).
- **Ctrl**: ngồi thụp / đi khom, thay cho chế độ lén lút mặc định (tắt được trong `.ini`).

## Mod: Economy (kinh tế & ví tiền)

- **Tìm ATM**:
  - Các cây ATM trong khoảng 150m quanh bạn tự hiện biểu tượng **$ xanh** trên bản đồ thu nhỏ.
  - App **BuckUp** (F2 → "Tien mat & ATM") có mục **"Tim ATM gan nhat"**: dò trong 500m và chỉ đường tới cây gần nhất.
  - Rút tiền **qua app** cũng được, không cần tới ATM: mất 2% phí, tối thiểu $10. Tắt được trong `Economy.ini`.
- Góc phải màn hình chỉ còn **một dòng `BuckUp $...`**: số dư tài khoản BuckUp (ngân hàng). Số tiền mặt của HUD gốc bị ẩn (`[General] HideCashHud=false` để hiện lại); tiền mặt xem trong app BuckUp.
- Lần đầu cài mod, tiền vượt quá $500 sẽ được chuyển vào ngân hàng. Mua đồ chỉ trừ tiền mặt, nên bạn phải **ra ATM** (bấm E) để rút tiền. Mỗi lần rút mất $5.
- Chết thì **rơi 50% tiền mặt** tại chỗ. Bạn có 5 phút để quay lại nhặt.
- Mỗi ngày trong game: trừ **chi phí sinh hoạt** và cộng **lãi tiết kiệm** (chỉ tiền trong mục Tiết kiệm của BuckUp mới có lãi).
- **App BuckUp** (điện thoại F2) – ví điện tử / ngân hàng di động, kiểu app chuyển tiền của GTA 6:
  - Màn hình chính: **tài khoản chính** (dùng thanh toán), **tiết kiệm**, tiền mặt, 3 giao dịch gần nhất.
  - **Tiết kiệm**: chuyển qua lại miễn phí. Có lãi mỗi ngày (`InterestPercentPerDay`, mặc định 0,1%). Mod khác không trừ được tiền tiết kiệm.
  - **Lịch sử**: 30 giao dịch gần nhất (nạp / rút ATM, rút qua app, thanh toán của mod khác, tiền nhận, chuyển khoản, lãi, sinh hoạt phí).
  - **Gửi tiền / Nhận tiền** giữa Michael, Franklin và Trevor (chuyển thật giữa các tài khoản). Phí chuyển chỉnh ở `[BuckUp] TransferFeePercent` (mặc định 0).
  - Tiền do mod khác chuyển vào (kinh doanh, giao đồ ăn, tài trợ MXH...) được ghi lịch sử và báo bằng tin nhắn điện thoại (`NotifyIncoming`).
  - **Từ điện thoại iFruit của game**: đang cầm iFruit thì bấm **B** (`[BuckUp] IFruitKey`). iFruit được cất đi và BuckUp mở ra: có mod SmartPhone thì vào thẳng app BuckUp trong điện thoại F2, không có thì hiện menu BuckUp.
  - **Ô app BuckUp trên màn hình chính iFruit** (tùy chọn, `[BuckUp] IFruitHomeApp=true`): cần cài thêm thư viện **iFruit Jailbreak** (tác giả sruckstar, tải từ GitHub `sruckstar/iFruitJailbreak` hoặc GTA5-Mods, chép thư mục `scripts` của họ vào GTA V). Economy gọi thư viện lúc chạy, không cần build kèm; không cài thì tự bỏ qua và dùng phím B như trên.
    - Bấm ô BuckUp: mở danh sách vẽ bằng giao diện của chính điện thoại. Lên / xuống để chọn, chọn để làm, Back để về trang chính BuckUp, Back lần nữa để thoát app.
    - Mỗi dòng chỉ có một chuỗi: dòng số dư ghi dạng "Tiet kiem: $500" và không chọn được; tiêu đề nhóm hiện dạng "[ Chuc nang ]".
    - Icon của ô: `IFruitAppIcon` (tên trong `PhoneIcon` của thư viện, mặc định `Save`).
    - Chỉ chạy với bản game thư viện hỗ trợ ô app (hiện là **GTA V Legacy 1.73 / b3889**). Bản khác: ghi chú vào `GtaMods.log` và dùng phím B.
    - Thư viện tự ghi biến trong bộ nhớ của script điện thoại (không sửa file game) và tự tải file vị trí biến `ifruit_globals` vào `scripts\` lần đầu. Đây là việc của thư viện, không phải của bộ mod.
  - Cài LeonidaHud thì giao dịch hiện thành thông báo kiểu GTA 6 (xem mục LeonidaHud).
  - Không có "khóa tiền nóng" kiểu GTA 6.
- Mang trên $5000 tiền mặt đi khu nguy hiểm ban đêm thì dễ bị **trấn lột**.
- Michael, Franklin và Trevor mỗi người có tài khoản riêng. Dữ liệu lưu ở `scripts\Economy.data.ini`.

> ⚠️ **Trước khi gỡ mod Economy, hãy ra ATM rút hết tiền ngân hàng về ví** (công cụ gỡ mod trả cả tiền tiết kiệm về ví). Nếu không, số tiền đó chỉ còn nằm trong file dữ liệu.

## Mod: SmartPolice (cảnh sát thông minh hơn)

Chạy được với truy nã mặc định lẫn RealisticWanted.
- **Bộ đàm điều phối**: thông báo mô tả xe, màu, hướng chạy và khu vực của bạn.
- Từ **3 sao**: **chốt chặn** gồm 2 xe cảnh sát chặn đường phía trước kèm **dải đinh**. Từ 4 sao thì là FIB/SWAT.
- **Khi mất dấu** bạn: lập chốt quanh vị trí cuối cùng bạn bị nhìn thấy.
- Cảnh sát đi bộ **bắn thủng lốp** xe bạn. **Trực thăng bật đèn rọi** ban đêm.
- Cảnh sát dùng chỗ nấp, áp sát, và bắn chính xác hơn khi số sao tăng.

## Mod: SmartPhone (điện thoại F2)

Bấm **F2** để mở một **chiếc điện thoại thật** ở góc phải màn hình.
- **Điều khiển**: phím mũi tên chọn, **Enter** mở/chạy, **Backspace** quay lại, **F2** cất máy. Có âm thanh bấm phím như điện thoại gốc.
- **Màn hình chính**: thanh trạng thái (giờ, sóng, pin), đồng hồ lớn, ngày và khu vực bạn đang đứng, thẻ hiện tiền mặt và số dư ngân hàng, lưới ứng dụng 4 cột. Ứng dụng có tin mới hiện chấm đỏ kèm số.
- **Trong ứng dụng**: thanh tiêu đề màu theo app, danh sách dạng thẻ, mục bấm được có dấu `>`, tiêu đề nhóm, thanh cuộn khi danh sách dài.
- **Ứng dụng có sẵn**:
  - **Tin nhắn**: hộp thư từ ông trùm, Grab, mạng xã hội…
  - **Taxi**: xe tới đón, đặt waypoint để chọn điểm đến, có thể bỏ qua chuyến đi.
  - **Đồng bọn**: gọi người đi theo và chiến đấu cùng.
  - **Xe cá nhân**: đưa chiếc xe vừa đi tới gần và sửa luôn.
  - **Việc làm**: giao hàng có giới hạn thời gian.
  - **Bản đồ**: hiện các cửa hàng trên bản đồ.
  - **Cài đặt**: đổi hình nền.
- **Ứng dụng tự xuất hiện khi cài mod tương ứng**: **Grab** (XeOm), **MXH** (Social), **Phi vu** (Jobs), **Kinh doanh** (Business), **BuckUp** (Economy), **Thú cưng** (Pets).
- Chữ không dấu vì font của game. Biểu tượng là ô màu kèm chữ viết tắt, không thêm file ảnh.

## Mod: Social (mạng xã hội) – app MXH

- **Clip lan truyền**: khi bạn gây chuyện (bị nhân chứng báo, cướp cửa hàng, cướp ngân hàng, cướp xe chở tiền, tai nạn xe), NPC quay clip đăng lên mạng. Lượt xem tăng dần theo giờ trong game.
- **Tai tiếng**: clip phạm tội **lộ mặt** (không đeo mặt nạ) làm tăng tai tiếng (0–100), mỗi ngày nguội 3. Tai tiếng cao thì cảnh sát (RealisticWanted) **nhận ra bạn từ xa hơn, tới gấp đôi**. Clip lớn có mặt bạn vượt 10 nghìn lượt xem thì có tin nhắn cảnh báo.
- **Tự đăng bài**: check-in, selfie, khoe xe, khoe chiến lợi phẩm (cá, da thú). Mỗi giờ trong game đăng được 1 bài, lượt thích tăng dần theo thời gian và mang lại **người theo dõi**.
- **Tài trợ**: từ **1.000 người theo dõi** có tiền tài trợ mỗi ngày ($1 cho mỗi 20 người). Tiền vào ngân hàng nếu cài Economy.
- **Bảng tin**: có thêm bài của NPC về kẹt xe, thời tiết, khu phố, cảnh sát rượt đuổi…

### Kiểu GTA 6: mọi thứ diễn ra trong thế giới game

- **Người đi đường quay bạn thật**: vụ ồn ào gần bạn (cướp, truy đuổi, tai nạn, bay xe, phóng trên 200 km/h giữa phố đông) → tối đa 3 NPC đứng lại **giơ điện thoại quay về phía bạn**, có **chấm đỏ + chữ REC** trên đầu (Focus thấy "DANG QUAY CLIP"). Khoảng 12–16 giây sau họ đăng lên MXH; **nhiều góc quay** thì clip lan nhanh hơn (tối đa ×2).
  - **Chĩa súng** vào người đang quay → họ xóa clip và bỏ chạy. Dọa hết thì không có clip.
- **Tự quay clip dọc** (phím **Home** hoặc app MXH → "Quay clip doc"): nhân vật cầm điện thoại, màn hình thành **khung dọc 9:16** có REC, đồng hồ, thanh 60 giây, **độ hot**.
  - Các pha được cộng điểm, có chữ "+ ..." bật lên: phóng nhanh, **bay xe** (tính theo số giây bay), cảnh sát đuổi, bắn nhau, đâm xe, siêu xe, giờ vàng / hoàng hôn, **view đẹp** (bảng Vinewood, cầu tàu Del Perro, bãi biển Vespucci, đỉnh Chiliad, đài thiên văn, Maze Bank, sân bay, đập Land Act, cảng).
  - Dừng quay: clip được đăng kèm **caption + hashtag tự sinh**, độ hot 1–5. Clip dưới 5 giây bị bỏ; clip dài mà lê thê thì bị chấm thấp hơn.
  - **Clip có cảnh sát đuổi mà lộ mặt = tự tố mình**: tai tiếng tăng.
- **Phát trực tiếp (LIVE)**: góc phải có huy hiệu LIVE, số người xem, tiền donate, thanh "hype". Góc trái là **khung chat chạy liên tục**, phản ứng theo việc bạn làm ("canh sat kia!!!", "BAYYYY", "chan qua"…).
  - Người xem donate ($5–500, chữ vàng trong chat). Đứng yên lâu thì hype nguội và người xem bỏ đi.
  - Kết thúc live: nhận **tiền donate** (tiền mặt) và **người theo dõi mới** theo số người xem cao nhất.
- **Xem reels toàn màn hình** (app MXH → "Xem reels", hoặc chọn một bài trong bảng tin): khung dọc, viền đen.
  - Bài có vị trí thì **máy quay bay tới đúng chỗ đã quay clip** trong thành phố và xoay chậm quanh hiện trường.
  - Có tên tài khoản, caption, lượt thích / xem, bình luận; clip có mặt bạn được gắn **"CO MAT BAN"**.
  - Phím: Lên / Xuống (hoặc lăn chuột) để lướt, Enter để thích, Backspace để thoát. Không xem được khi đang bị truy nã, đang lái xe hay đánh nhau.
- **Fan ngoài đời**: từ 2.000 người theo dõi, thỉnh thoảng có người đi tới chào và xin chụp ảnh (**E**) → có tiếng chụp và đèn flash, fan đăng ảnh "gap idol", bạn thêm người theo dõi.
- **Bị nhận ra**: tai tiếng từ 50 mà không đeo mặt nạ → người lạ đứng xa rút điện thoại **gọi cảnh sát** (10 giây, Focus thấy "DANG GOI 911"). Chĩa súng dọa thì họ bỏ chạy; để yên thì cảnh sát biết bạn đang ở đâu (1 sao).
- `Social.ini`: phím quay (Home), bật / tắt NPC quay clip, số người quay tối đa, fan, clip pha bay xe, máy quay reels.
- **Chưa test trong game**: tên động tác cầm điện thoại / ăn mừng, tên âm thanh và tọa độ các view đẹp là ước lượng. Nếu thiếu động tác thì nhân vật chỉ cầm điện thoại, phần còn lại vẫn chạy.

## Mod: Jobs (phi vụ ngẫu nhiên) – app Phi vu

Cứ 5–10 phút (khi không bị truy nã), **"Ong trum"** nhắn tin mời một phi vụ. Mở **app Phi vu** để nhận. Không cài SmartPhone thì bấm **End**. Lời mời hết hạn sau 3 phút.

| Phi vụ | Cách làm | Thưởng |
|---|---|---|
| **Cướp xe chở tiền** | Chặn chiếc xe chở tiền đang chạy (đỏ trên bản đồ). Đụng vào xe là bị báo động 3 sao. Xe dừng thì bảo vệ xuống bắn. Ra đuôi xe **giữ E** để lấy từng túi | 2–4 túi, mỗi túi $6k–12k (4kg/túi). **Thoát truy nã 10 giây** thì đếm thành tiền mặt. Chết hoặc bị bắt thì mất |
| **Trộm xe theo đơn** | Tới lấy đúng mẫu xe đang đỗ, lái tới điểm hẹn, dừng lại. Phải cắt đuôi cảnh sát trước khi giao | Theo giá trị xe × tình trạng (tối thiểu 30%) |
| **Đòi nợ** | Tìm con nợ. 30% khả năng con nợ bỏ chạy. **Chĩa súng 2 giây** hoặc **đánh cho dưới 60% máu** thì chịu trả. **Giết con nợ là thất bại** | 50% số nợ ($1,5k–4k) |

Mỗi phi vụ có giới hạn thời gian (6–8 phút thật), tiến độ hiện ở giữa màn hình phía trên. Số phi vụ thành công và tổng tiền được lưu theo từng nhân vật.

## Mod: WeaponSystem + TrunkInventory (thay cho WeaponLimit)

Hai module dùng chung một kho đồ trong `GtaMods.Core.dll`. Chi tiết kỹ thuật nằm ở [docs/NEXTGEN_MODULES.md](docs/NEXTGEN_MODULES.md).

**WeaponSystem: quản lý vũ khí**
- **Giới hạn mang theo**: 1 vũ khí **chính** (súng dài), 2 vũ khí **phụ** (súng ngắn), 1 vũ khí **cận chiến**, 2 loại vũ khí **ném**. Tổng trọng lượng mang theo tối đa **30 kg** (vũ khí + đạn + đồ). Mang quá nặng thì không chạy nước rút được.
- Nhặt hoặc mua quá giới hạn: vũ khí tự được cất vào cốp chiếc xe bạn vừa đi (nếu ở gần), không thì gửi về tủ ở nhà.
- **Độ bền**: giảm theo số viên đã bắn. Độ bền dưới 60% thì súng bắt đầu **kẹt** (tỉ lệ tăng dần). Độ bền 0% thì không bắn được nữa.
- **Bảo dưỡng**: cầm súng, đứng ở cốp xe hoặc ở nhà, bấm **T** và chờ 4 giây. Tốn tiền tùy loại súng và mức hao mòn.
- **Độ giật**: camera bị đẩy lên mỗi phát bắn, súng càng mòn càng giật mạnh.
- **Đổi vũ khí**: sau khi đổi súng phải chờ một chút mới bắn được, súng càng nặng chờ càng lâu.
- Khi ngắm súng, góc phải màn hình hiện độ bền và số kg đang mang.
- **Súng dài đeo sau lưng**: vũ khí chính đang mang mà không cầm trên tay thì hiện trên lưng (cùng màu sơn), ẩn khi ngồi xe. Súng xuyên vào người / túi thì chỉnh `[Visual] BackX/Y/Z`, `BackRotX/Y/Z` trong `WeaponSystem.ini`; tắt bằng `WeaponOnBack=false`.
- Độ giật và tốc độ đổi súng là **giả lập**. Script không sửa được thông số thật của súng, vì chúng nằm trong file dữ liệu của game.

**TrunkInventory: kho đồ cốp xe**
- **Kiểu GTA 6 (mặc định):** đứng sau đuôi xe sẽ thấy chữ **MO COP** nổi ngay trên cốp, bấm **E** để mở. Các lựa chọn hiện ngay tại cốp, **mũi tên lên/xuống** hoặc **lăn chuột** để chọn, **E** xác nhận, **Backspace / Esc** quay lại:
  - **LOADOUT**: danh sách vũ khí *trên người* và *trong cốp*. E trên súng đang mang = cất vào cốp; E trên súng trong cốp = mang theo (lấy luôn đạn cùng loại trong cốp). Súng vượt giới hạn / quá nặng hiện mờ kèm lý do.
  - **DO DAC**: mở kho ô lưới như bên dưới (đạn, tiền, chiến lợi phẩm…). Đóng kho thì quay lại danh sách.
  - **CAT XAC** (cần CarryInteract): đang vác người thì đặt họ vào cốp. Xe đó có **LAY XAC** để lấy ra (vác luôn lên vai). Tối đa 4 người trong các cốp; xe biến mất / nổ thì người rơi ra tại chỗ.
  - **DONG**: đóng cốp.
  - **Xe lạ bị khóa:** hiện **PHA KHOA**, **giữ E** khoảng 4 giây (vòng chấm chạy quanh phím, thả ra là hủy). 50% hú còi báo động; **xe cảnh sát** luôn hú còi và bị báo cảnh sát. Chỉnh `BreakInSeconds`, `BreakInAlarmChance`.
  - Muốn kiểu cũ ("Nhan E de mo cop xe" + bảng kho): `PromptUI=false` trong `TrunkInventory.ini`.
- Kiểu cũ: đứng **sau đuôi xe** bấm **E**: cửa cốp mở ra, kèm **kho dạng ô lưới, kéo thả bằng chuột** gồm 3 bảng: **TREN NGUOI**, **COP XE / TU DO**, **MAT DAT**.
  - Giữ chuột trái trên một món rồi kéo sang bảng khác: từ người sang kho là cất, từ kho sang người là lấy.
  - Kéo sang **Mat dat**, hoặc kéo ra **ngoài cửa sổ**, là **vứt xuống đường**: món đồ thành vật thể thật, bấm E để nhặt lại.
  - Đồ dưới đất quanh bạn (4m) hiện ở bảng Mat dat; kéo vào người hoặc kho để nhặt.
  - Vũ khí, đạn, tiền mặt và túi đang đeo không vứt ra đường được.
  - **Shift** khi thả: chuyển một nửa chồng (đạn, tiền, thịt…). **Ctrl**: chuyển 1 cái. **Chuột phải**: chuyển nhanh. **Lăn chuột**: cuộn bảng.
  - Thả vào ô khác trong cùng bảng để **tự sắp xếp**; vị trí được lưu cùng món đồ.
  - Không dùng chuột: mũi tên chọn ô (sang trái / phải hết hàng thì qua bảng bên cạnh), **Enter** nhấc / đặt, **Space** chuyển nhanh, **Backspace** đóng.
  - Ô có màu theo loại: đỏ là vũ khí, cam là đạn, xanh lá là tiền / chiến lợi phẩm, vàng là đồ quý. Rê chuột lên ô để xem tên, trọng lượng, giá trị, độ bền, đồ "nóng".
  - Muốn dùng lại menu danh sách cũ thì đặt `GridUI=false` trong `TrunkInventory.ini`.
- Cất hoặc lấy được: **vũ khí** (giữ nguyên độ bền), **đạn** theo loại (chọn số lượng), **tiền mặt**, **vật phẩm và chiến lợi phẩm**.
- **Sức chứa theo loại xe**: siêu xe 20 kg, xe thể thao 30, sedan 60, SUV 90, xe địa hình 120, xe van 200, xe tải 300. Mô tô, thuyền và máy bay không có cốp.
- Xe bị khóa mà không phải xe của bạn thì không mở được cốp. Dùng VehicleTheft để vào xe trước.
- Cốp **xe cá nhân** và **xe bạn vừa lái** được lưu qua các lần chơi. Xe bị **phá hủy** thì mất đồ trong cốp (tắt được).
- **Tủ đồ ở nhà** của Michael, Franklin và Trevor: bấm **G** ở bất kỳ đâu trong hoặc gần nhà (trước đây là Page Down, nhiều bàn phím laptop không có) (trong khoảng 25m; không dùng F4 vì F4 là phím console của ScriptHookVDotNet). Lúc về tới nhà có thông báo nhắc phím. Đổi phím và bán kính trong `TrunkInventory.ini`.
- **Động tác**: mở cốp thì nhân vật quay mặt vào cốp, cúi lục đồ; mỗi lần cất hoặc lấy một món có động tác đặt đồ vào. Tắt được bằng `Animations=false`.
- **Cất túi đang đeo vào cốp / tủ** (cần mod Backpack): tháo túi ra cất trong kho, lúc cần thì lấy ra đeo lại.

**Chuyển từ WeaponLimit**: gỡ `WeaponLimit.dll`. Lần chạy đầu, đồ trong cốp và tủ cũ tự được chuyển sang. Nếu vẫn để WeaponLimit thì nó tự đứng yên.

## Mod: WeaponLimit (CŨ – đã thay thế)

- Trên người chỉ mang được **1 súng dài** (tiểu liên, súng trường, shotgun, bắn tỉa, súng máy, vũ khí hạng nặng), **2 súng ngắn**, **1 vũ khí cận chiến** và **1 loại vũ khí ném**. Các con số này đổi được trong `.ini`.
- Đứng **sau đuôi xe** bấm **E** để mở cốp: cất hoặc lấy vũ khí, có giữ lại số đạn. Cốp xe lưu theo **biển số**, nên xe cá nhân giữ đồ qua các lần chơi.
- **Tủ vũ khí ở nhà** của Michael, Franklin và Trevor (bấm E tại nhà).
- Nhặt hoặc mua quá giới hạn thì vũ khí thừa **tự được cất vào cốp chiếc xe bạn vừa đi** (nếu xe ở trong vòng 50m), không thì **gửi về tủ ở nhà**. Không mất vũ khí nào.
- Mod tự tạm dừng khi đang làm nhiệm vụ cốt truyện, để không lấy mất vũ khí nhiệm vụ phát cho bạn.
- Hạn chế: chưa lưu phụ kiện gắn súng (ống ngắm, giảm thanh…). Các súng dùng chung loại đạn có thể bị tính trùng số đạn.

## Mod: HuntingFishing (săn bắn & câu cá)

**Săn bắn**
- Hạ thú rồi lại gần bấm **E** để **lột da và lấy thịt**. Thú săn được gồm hươu, lợn rừng, báo sư tử, báo đen, sói, thỏ, chim và cá mập. Giết bò, lợn hay gà nhà thì bị tính là **phạm tội**.
- **Chất lượng da** phụ thuộc cách hạ thú:

  | Cách hạ thú | Chất lượng |
  |---|---|
  | Súng trường / bắn tỉa, bắn vào đầu | Hoàn hảo |
  | Súng trường không trúng đầu, súng ngắn trúng đầu, dao | Tốt |
  | Shotgun, tiểu liên, súng ngắn không trúng đầu | Kém |
  | Nổ, xe cán, lửa | Hỏng (không có da, chỉ được nửa giá thịt) |

  Ví dụ: da báo đen hoàn hảo giá $2000, da báo sư tử $1200.
- **Còi gọi thú (B)**: dùng ở núi, rừng, sa mạc hoặc đầm lầy để dụ một con thú tới gần, có đánh dấu vàng trên bản đồ 20 giây.

**Câu cá**
- Đứng ở **bờ, cầu tàu hoặc trên boong thuyền**, quay mặt ra nước rồi bấm **U** để thả câu.
- Khi có thông báo **"CA CAN CAU!"** thì bấm **U** thật nhanh.
- Sau đó **giữ U để kéo, nhả để chùng dây**, giữ kim trong **vùng xanh** cho tới khi thanh tiến độ đầy. Kéo căng quá thì **đứt dây**, để dây chùng quá lâu thì **cá thoát**.
- Loài cá tùy chỗ câu: **nước ngọt** (hồ Alamo, Zancudo…: chép, rô, trê, hồi), **biển gần bờ** (thu, hồng, bơn, vược), **biển sâu** (thêm cá ngừ và cá kiếm nặng tới 150kg). Ban đêm dễ gặp cá trê và cá vược hơn. Thỉnh thoảng câu phải ủng cũ.

**Kho đồ chung** (cần `GtaMods.Core.dll`, đã kèm trong gói):
- Thịt, da, cá nằm trong **kho đồ trên người**, tính bằng **kg**. Ví dụ: thịt hươu 4 kg, da báo 4 kg, cá theo đúng cân nặng câu được.
- Kho này dùng chung giới hạn mang theo với vũ khí (30 kg nếu cài WeaponSystem). Mang quá nặng thì không chạy nước rút được.
- Đồ quá nặng để vác (cá ngừ, cá kiếm tới 150 kg) tự được cho vào **cốp xe** hoặc **khoang thuyền** bạn vừa dùng, nếu trong vòng 50m. Không có chỗ chứa thì phải thả cá hoặc bỏ lại.
- Dùng TrunkInventory (bấm E sau đuôi xe hoặc trên thuyền) để cất hoặc lấy thịt, da, cá. Thuyền có khoang chứa 250 kg.
- Túi đồ cũ (bản trước, giới hạn 25 món) tự được chuyển sang kho mới ở lần chạy đầu.

**Bán hàng**: cửa hàng mua cả đồ trên người lẫn đồ trong cốp xe hoặc khoang thuyền **đậu trong vòng 30m**, nên có thể chở cá lớn bằng thuyền hay xe tới chợ cá để bán.

Các điểm thu mua có biểu tượng trên bản đồ. Đại lý thu mua ở Sandy Shores và Paleto Bay mua thịt và da. Chợ cá ở Del Perro, Paleto Cove và Galilee mua cá (Galilee mua cả thịt và da). Bấm **I** để xem đồ săn, đồ câu đang mang và tổng số kg.

**Kết hợp với WildAnimals**: mọi thú do WildAnimals sinh ra đều săn được. Còi gọi thú nhờ WildAnimals sinh thú, nên thú dữ được gọi tới sẽ **tấn công thật** (báo sư tử có thể vồ ngược lại thợ săn). Xác thú được giữ tới 300m để bạn bắn tỉa từ xa rồi vẫn kịp tới lột da. Chạy riêng HuntingFishing thì còi vẫn dụ được thú, nhưng thú dữ sẽ không tấn công.

## Mod: VehicleTheft (trộm xe kiểu GTA 6)

Cài: `VehicleTheft.dll`, `VehicleTheft.ini`, `GtaMods.Core.dll` (dụng cụ nằm trong kho đồ chung), `LemonUI.SHVDN3.dll` (menu xưởng). Có trong gói gộp **Leonida** (khi đó không cài `VehicleTheft.dll` riêng). **Chưa test trong game.**

**Ba mức bảo mật** (theo lớp xe và giá ước tính từ tốc độ tối đa):

| Mức | Khóa | Báo động | Định vị | Slim Jim | Sao chép chìa |
|---|---|---|---|---|---|
| Thuong | 40% | 25% | không | 2 lần trúng | 2,5 giây |
| Tam trung | 65% | 55% | 20% | 3 lần trúng, vùng xanh hẹp hơn | 4 giây |
| Xe sang (mọi siêu xe) | 90% | 85% | 60% | không dùng được (khóa điện tử) | 6 giây |

- **Chữ thao tác ở cửa lái** (giống cốp xe): đứng cạnh cửa lái xe khóa, mũi tên / lăn chuột để chọn, **E** để làm:
  - **SLIM JIM**: mini-game, vạch trắng chạy qua lại, bấm **E** khi vạch nằm trong vùng xanh. Đủ số lần trúng thì mở khóa (vào xe vẫn phải câu điện). Trượt tay: xe có báo động thì hú còi và bị báo án; Slim Jim có thể gãy. Backspace để bỏ.
  - **SAO CHEP CHIA**: **giữ E** vài giây. Mở khóa, vào xe là nổ máy luôn, không cần câu điện. Ngồi ghế lái mà có máy thì "câu điện" thành sao chép chìa, nhanh hơn.
  - **DAP KINH**: vào ngay, ồn. Xe có báo động thì chắc chắn hú còi.
  - Phím cũ vẫn dùng được: **N** đập kính, **M** cạy khóa không cần dụng cụ (chậm, mỗi giây 4% trượt tay).
  - Đứng gần đuôi xe hơn thì hiện chữ của cốp xe như cũ.
- **Dụng cụ** nằm trong túi trên người (kho đồ chung với túi đeo, cốp xe):
  - Mua ở **tiệm kim khí YouTool** (Grand Senora, biểu tượng tím trên bản đồ): đứng ở quầy, chọn, bấm E. Slim Jim $250 (tối đa 3), máy sao chép chìa $4,500 (1 cái, dùng mãi).
  - Hoặc **đặt online trong app CarScan**: đắt hơn 25%, giao vào túi sau 60 giây.
  - Trả bằng tài khoản BuckUp nếu có Economy, không thì tiền mặt.
- **App CarScan** (điện thoại F2 của SmartPhone, và ô app trên màn hình chính iFruit gốc nếu cài thư viện iFruit Jailbreak):
  - Mở app = quét xe đang nhìn. **Thẻ thông tin hiện ngay trên xe** trong 10 giây: tên xe, mức bảo mật, giá, khóa, báo động, định vị, giá bán lại, dụng cụ nên dùng.
  - Trong app: quét lại, xem đồ nghề đang có, đặt mua online, chỉ đường tới YouTool.
- **Định vị**: lái xe trộm có định vị khoảng 20 giây thì cảnh sát nhận vị trí, sau đó cứ 45 giây báo lại (tối đa 3 lần).
- Vào ghế lái xe đậu phải **câu điện** (2,5–9 giây tùy mức). Cướp xe đang chạy (có chìa trong ổ) thì không cần.
- Tiến độ hiện bằng hình, không còn chữ "%": câu điện / sao chép chìa là **thanh tiến độ** dưới màn hình, cạy khóa (M) là **vòng tiến độ** ngay ở cửa xe.
- Không ảnh hưởng tới **xe cá nhân** (có biểu tượng trên bản đồ), xe nhiệm vụ, xe do mod khác tạo, xe công vụ.
- Thông số trong `[Theft]`, `[Tools]`, `[MiniGame]`, `[CarScan]` (độ khó mini-game, giá, thời gian giao hàng, vị trí quầy YouTool...).

### Đăng ký / bán xe ở xưởng có cửa cuốn (kiểu GTA 6)

Biến xe trộm thành **xe của bạn** hoặc **bán cho xưởng**, giống thợ máy trong GTA 6. Xưởng làm kiểu **nhà có cửa cuốn** như xưởng sơn / LS Customs của game. **Chưa test trong game.**

- **Hai xưởng** (biểu tượng bình sơn màu xanh trên bản đồ): **Xưởng Hayes** (Los Santos) và **Xưởng Sandy Shores**.
- **Cửa cuốn tự mở**: lái xe tới gần, nếu xưởng nhận xe thì cửa kéo lên; không nhận thì cửa đóng và hiện lý do (đang bị truy nã, có cảnh sát trong 50m, xe quá hỏng, xe nhiệm vụ / công vụ / xe cá nhân của game).
- **Chạy qua cửa**: màn hình tối một chút, xe vào chỗ đậu bên trong, cửa đóng lại, **camera nhìn vào xe**, mở **menu kiểu LS Customs**:

| Mục | Xe trộm | Xe của bạn |
|---|---|---|
| **Mau son chinh / phu** | Lướt qua là **xem trước ngay trên xe**. Chỉ giữ màu khi đăng ký | Đổi màu miễn phí, giữ khi rời xưởng |
| **Go dinh vi** | Tầm trung $1,500 chờ 30 giây, xe sang $6,000 chờ 60 giây (thanh tiến độ, Backspace hủy và hoàn tiền). Trong lúc chờ **định vị vẫn báo cảnh sát**. Xe sang cần đã đăng ký đủ 3 xe | — |
| **Dang ky xe** | Biển mới, xe thành xe của bạn. **Lần đầu miễn phí**, sau đó 5% giá xe. Xe còn định vị thì không đăng ký được | — |
| **Doi bien so** | — | $500, biển cũ trong hồ sơ truy nã không còn khớp |
| **Huy dang ky** | — | Xe thành xe thường |
| **Ban xe** | Giá bán lại × tình trạng xe (xe nát còn 40%), nhận **tiền mặt**. Xưởng **không mua xe còn định vị** | Bán được, xe bị xóa khỏi danh sách |
| **Roi xuong** | Xe trở về màu cũ | Giữ màu mới |

  - Sau mỗi lần bán phải chờ **5 phút** mới bán tiếp (`SellCooldownMinutes`), để không trộm - bán liên tục.
  - Backspace / Esc thoát menu = rời xưởng: cửa mở, xe ra ngoài quay đầu về phía đường, cửa tự đóng khi bạn đi xa.
- **Xe của bạn** (tối đa 10, lưu theo **biển số** trong `GtaMods.save.ini`: mẫu xe, màu, đồ độ, biển):
  - Không bị khóa, không phải câu điện, không còn định vị.
  - App **CarScan** → mục **"Xe cua ban"**: **gọi xe** (xe chạy tới chỗ bạn sau ~15 giây), **tìm xe** đang ở ngoài, **lấy lại xe bị phá hủy** (3% giá xe, tối thiểu $500, sẵn sàng sau 3 phút), chỉ đường tới xưởng gần nhất.
  - Thẻ CarScan hiện "XE CUA BAN · DA DANG KY" khi quét xe của bạn; xe trộm hiện thêm tình trạng **đã bị báo mất** hay chưa.
- **Cảnh sát quét biển** (mặc định **TẮT**, bật bằng `[Registry] PolicePlateScan=true`): lái xe trộm **đã bị báo mất** (báo động hú, có người thấy, cướp xe có người lái, định vị đã báo) gần cảnh sát (25m) thì có thể bị quét ra và truy nã 1 sao. Xe đã đăng ký thì an toàn.
- Xe của bạn không bị xóa khi đổi / gọi xe khác (chỉ bỏ ghim, game tự dọn khi bạn đi xa). Chỉ xe đã **bán** cho xưởng mới bị xóa.

**Đặt xưởng vào đúng tòa nhà (làm một lần):** cửa cuốn là vật thể của mod gắn vào khung cửa của một tòa nhà. Tọa độ mặc định **chưa kiểm tra trong game**, nên có thể cửa lơ lửng hoặc lệch. Chỉnh ngay trong game:

1. Mở app **CarScan** → **"Chinh vi tri xuong"** (menu cài đặt).
2. Chọn **Xuong** (Hayes / Sandy Shores). Có thể chọn **"Dat diem den toi xuong nay"** để đi tới đó.
3. Đi bộ tới **giữa khung cửa** của một garage / nhà kho còn trống, **mặt hướng vào trong**, chọn **"Dat cua tai cho dang dung"**.
4. Chỉnh **"Do sau cho dau xe"** (vòng tròn xanh là chỗ xe đậu, phải nằm trong nhà), **"Nang / ha cua"** cho mép dưới chạm đất, **"Mau cua cuon"** cho vừa khung, bấm **"Mo / dong cua (thu)"** để xem cửa kéo lên có lọt khung không.
5. Vị trí được lưu trong `GtaMods.save.ini`. **"Ve vi tri mac dinh"** để bỏ. Không muốn dòng cài đặt trong app thì đặt `SetupInApp=false`.

**Nút phụ trong Los Santos Customs THẬT của game** (không sửa file nào của game):

- Đang ở menu độ xe gốc của LS Customs, giữa trên màn hình hiện **"K: Dang ky / Ban xe / Go dinh vi (mod)"**.
- Bấm **K**: mod **đóng menu gốc** (dừng script xưởng của game trong phiên chơi, trả lại camera / HUD / điều khiển) rồi mở **menu của mod** ngay tại chỗ (màu sơn, gỡ định vị, đăng ký, đổi biển, bán xe). Xưởng không nhận xe (bị truy nã, có cảnh sát gần...) thì menu gốc giữ nguyên và hiện lý do.
- Rời menu mod: xe được đưa ra đường trước xưởng. Muốn độ xe tiếp thì chạy vào lại, game tự mở menu gốc như thường.
- Không làm thêm mục vào chính menu gốc được (phải sửa script đã biên dịch của Rockstar, hỏng mỗi lần game cập nhật).
- Chưa test trong game: nếu sau khi bấm K bị kẹt camera / kẹt cửa xưởng thì tắt bằng `[Registry] LsCustomsButton=false` và báo lại. Đổi phím: `LsCustomsKey`.

Cài bản riêng: thêm `LemonUI.SHVDN3.dll` (menu xưởng). Thông số trong `[Registry]`.

## Công cụ: BilingualText (phụ đề song ngữ Anh / Việt)

Công cụ chạy trên PC, **không phải mod trong game**. Ghép chữ tiếng Anh gốc của game với gói Việt hóa (cộng đồng) để mỗi câu thoại / chữ nhiệm vụ hiện **tiếng Anh ở trên, tiếng Việt màu xám ở dưới**: vừa chơi vừa học tiếng Anh.

- Chỉ ghép câu từ 3 từ trở lên, giữ nguyên menu (`global.gxt2`) để không tràn khung. Màu, thứ tự, số từ tối thiểu chỉnh bằng tùy chọn.
- Không chứa chữ của Rockstar hay nhóm dịch: chỉ xử lý file `.gxt2` bạn tự xuất bằng OpenIV. Kết quả cài vào `mods\` bằng OpenIV (không đụng file gốc).
- Cần gói Việt hóa đã cài (font tiếng Việt + 2 file ASI).
- Hướng dẫn từng bước: [`docs/SONG_NGU.md`](docs/SONG_NGU.md). Gói: `BilingualText.zip`. **Chưa test với file thật của game.**

## Gói gộp: Leonida (dùng chung với ViceInterface)

**Một DLL duy nhất** cho người dùng HUD ViceInterface: chỉ gồm những tính năng ViceInterface **không có**. **Chưa test trong game.**

Cài: chép `Leonida.dll`, `Leonida.ini`, `LemonUI.SHVDN3.dll` và thư mục `GtaModsItems\` (icon vật phẩm) vào `GTA V\scripts\`. Không cần DLL kho đồ riêng (đã gộp sẵn bên trong).
**Xóa** `Backpack.dll`, `TrunkInventory.dll`, `CarryInteract.dll`, `VehicleTheft.dll`, `LeonidaHud.dll` nếu còn trong `scripts\` (Leonida báo khi phát hiện bản riêng).

| Có trong Leonida | Từ mod |
|---|---|
| Túi đeo: tăng sức chứa, vòng túi đồ (giữ I), túi dạng lưới, chỉnh vị trí túi (F7) | Backpack |
| Cốp xe kiểu GTA 6: LOADOUT, đồ đạc, phá khóa (giữ E), tủ đồ ở nhà (G) | TrunkInventory |
| Vác người (J), cất xác vào cốp, cướp ví (K), bắt quỳ (L), ngồi thụp (Ctrl) | CarryInteract |
| Trộm xe kiểu GTA 6: 3 mức bảo mật, Slim Jim, sao chép chìa, đập kính (N), cạy khóa (M), app CarScan, **xưởng cửa cuốn: đăng ký / bán xe** (2 xưởng) | VehicleTheft |
| Súng dài đeo sau lưng (`[Visual] WeaponOnBack`) | bản độc lập, không cần WeaponSystem |

| Không đưa vào (ViceInterface đã có) |
|---|
| Sao truy nã + icon nhận diện, đạn, vòng súng (TAB), radio (Q), banner rẽ / thẻ xe, nhắc lên xe, xăng, tiền ví + ngân hàng, radar → giữ nguyên ViceInterface |

- Tất cả thông số và phím nằm trong **một file `Leonida.ini`**.
- **Hình vật phẩm trong túi đồ / cốp xe** (thay cho chữ cái đầu):
  - Súng và tiền: dùng **ảnh có sẵn trong game** (bộ ảnh cửa hàng súng). Mod kiểm tra lúc chạy, tên ảnh không có ở bản game của bạn thì tự chuyển sang icon tự vẽ.
  - Món khác (thịt, cá, da, túi, đạn, đồ giá trị, Slim Jim, máy sao chép chìa, đồ lặt vặt) và súng không có ảnh game: icon tự vẽ trong `scripts\GtaModsItems\`.
  - Muốn ảnh khác: thay file PNG cùng tên trong `GtaModsItems\` (PNG nền trong suốt, vuông). Thiếu file thì hiện chữ cái như cũ.
- Bật / tắt từng phần trong `GtaMods.ini` `[Modules]`: `Backpack`, `TrunkInventory`, `CarryInteract`, `VehicleTheft` (thiếu dòng = bật).
- Các mod riêng lẻ vẫn còn trong repo cho ai muốn cài từng cái.

## Mod: LeonidaHud (HUD phong cách GTA 6)

Mod độc lập (không cần `GtaMods.Core`). Code và bộ icon đều tự làm (icon vẽ bằng `tools/icons/make_leonida_icons.py`),
**không** dùng code hay hình ảnh của mod khác. **Chưa test trong game.**

Cài: chép `LeonidaHud.dll`, `LeonidaHud.ini` và cả thư mục `LeonidaHud\` (icon PNG) vào `GTA V\scripts\`.
Không chạy chung với mod HUD khác (ví dụ ViceInterface), vì hai HUD sẽ vẽ chồng lên nhau.

| Phần | Mô tả |
|---|---|
| Radar | Mặc định **tắt** (`[Modules] Radar=false`): radar bo góc và nhà hồng lấy từ texture game. Khi không cài texture thì bật để có viền trắng mảnh + lớp phủ màu pastel (`[Radar] Filter/Frame`). Căn khung bằng `OffsetX/OffsetY/Width/Height`, bật `ShowBoundingBox` để thấy |
| Số dư BuckUp | Có mod Economy: góc phải dưới sao truy nã hiện `$6,000` + vòng tròn tối có **icon chữ b tím** (icon tự vẽ). Thay cho dòng chữ `BuckUp $...` của Economy và ẩn tiền mặt HUD gốc. Tắt: `[Modules] BuckUpBalance=false` |
| Thông báo BuckUp | Có mod Economy: mỗi giao dịch BuckUp hiện thẻ kiểu GTA 6 ở góc phải dưới tiền (chữ BuckUp xanh, số tiền lớn xanh / đỏ, trượt vào rồi mờ dần, tối đa 3 thẻ). Khi bật thì Economy không hiện thông báo thường cho giao dịch nữa. Tắt: `[Modules] BuckUpToast=false` |
| Truy nã | 5 sao, quầng đỏ đập theo nhịp khi đang bị đuổi, sao trắng nhấp nháy khi đang trốn (cảnh sát mất dấu) |
| Icon nhận diện | Cạnh sao: mặt (không đeo mặt nạ), xe (đang ở trong xe), trang phục, vũ khí lộ ra. Đỏ = cảnh sát đang nhận diện được |
| Súng | Tên súng + đạn trong băng / đạn dự trữ (góc dưới phải) |
| Vòng đổi súng | **Giữ TAB**: 8 nhóm có icon, rê chuột chọn nhóm, cuộn chuột đổi súng trong nhóm, thả TAB để cầm |
| Radio | **Giữ Q** trong xe: dải đài radio phía trên, rê chuột / cuộn chọn, thả Q để chuyển (có "Tat radio") |
| Banner rẽ | Khi lái và có điểm đánh dấu: banner rẽ phía trên radar khi chỗ rẽ gần hơn `ShowWithin` mét |
| Lên xe | Nhắc "F Len xe" ở cửa tài xế khi đứng cạnh xe trống |

Ghi chú:
- Radar bo góc / tròn, nhà màu hồng trên radar và icon bản đồ pastel **không làm được bằng script**, vì chúng nằm trong texture của game. Dùng công cụ `LeonidaMapTool.exe` (gói `LeonidaMapTool.zip`): xuất texture gốc bằng OpenIV, công cụ tạo bản mới, rồi nhập lại vào bản sao trong `mods\`. Hướng dẫn từng bước: [docs/LEONIDA_TEXTURES.md](docs/LEONIDA_TEXTURES.md).
- Mã hướng của banner rẽ lấy theo tài liệu native cộng đồng, chưa kiểm chứng.
- Tiền, tên xe, tên đường và khu: dùng HUD gốc của game (mod không vẽ, không có hệ thống xăng).

## Mod: QuickMask (mặt nạ & phụ kiện)

- **Mặt nạ đeo thật trên mặt nhân vật.** Michael, Franklin, Trevor không có mặt nạ trong bộ quần áo, nên mod **gắn mặt nạ thật lên đầu**. Có 5 loại: đặc nhiệm, chống đạn, cứu hỏa, motocross, Bugstar. Nhân vật khác vẫn dùng mặt nạ trong bộ quần áo.
- **Bấm O**: đeo hoặc tháo mặt nạ, có động tác đưa tay lên mặt, kể cả khi đang lái xe. **Shift+O**: đổi sang mặt nạ khác.
- **Giữ O: vòng phụ kiện** kiểu vòng đổi súng (thời gian chậm lại). Rê chuột hoặc dùng mũi tên để chọn, thả O để chọn. Các mục: đeo/tháo mặt nạ, đổi mặt nạ, **mũ, kính, khuyên tai, đồng hồ, vòng tay** (tháo ra thì nhớ để đeo lại), **túi** (mod Backpack).
- **Mặt nạ lệch hoặc xuyên vào đầu?** Giữ O → "Chinh vi tri mat na":
  - Mũi tên: chỉnh X/Y. PgUp/PgDn: chỉnh Z.
  - NumPad 4/6, 8/2, 7/9: xoay. Giữ Shift để chỉnh bước lớn.
  - Enter: lưu (vào `QuickMask.data.ini`). Backspace: hủy.
- Mặt nạ mua ở cửa hàng được tự nhớ làm mặt nạ mặc định của từng nhân vật.
- **Kết hợp RealisticWanted**:
  - Gây án khi đang đeo mặt nạ thì nhân chứng **không tả được mặt**: giảm 1 sao, và sau đó không bị cảnh sát nhớ mặt.
  - Đang bị truy nã, **tháo mặt nạ lúc cảnh sát mất dấu** (sao xám) được tính là đổi diện mạo, giúp cắt đuôi.
  - Bị nhớ mặt sau một vụ án mà **đeo mặt nạ vào**, cảnh sát sẽ không nhận ra bạn.
- **Đeo mặt nạ nơi công cộng**: cảnh sát trong vòng 15m nhìn thấy sẽ yêu cầu tháo ra. Không tháo trong 6 giây thì bị **truy nã 1 sao**. Tắt được trong `.ini`.

## Mod: Trainer (menu LemonUI)

Nhấn **F3** để mở/đóng menu (đổi phím trong `Trainer.ini`). Dùng phím mũi tên/Enter/Backspace hoặc tay cầm.

| Menu | Chức năng |
|---|---|
| **Nhan vat** | Bất tử, không bao giờ bị truy nã, thể lực vô hạn, siêu nhảy, chạy nhanh, tàng hình, hồi máu, thêm tiền, đặt mức truy nã |
| **Xe** | Spawn từ danh sách hoặc nhập tên model, ngồi luôn vào xe, nâng cấp tối đa, xe bất tử, tăng tốc bằng Shift, sửa/lật/đổi màu/xóa xe |
| **Vu khi** | Nhận/xóa tất cả vũ khí, đạn vô hạn, đạn nổ, đạn lửa, đấm nổ |
| **The gioi** | Đặt giờ, đóng băng thời gian, thời tiết, tắt xe và người đi đường, slow motion, dọn dẹp khu vực |
| **Dich chuyen** | Tới waypoint trên bản đồ hoặc các địa điểm có sẵn |

**Cài đặt:** copy `Trainer.dll`, `Trainer.ini` **và `LemonUI.SHVDN3.dll`** vào `GTA V\scripts`.

> Nếu dùng chung với RealisticWanted thì đừng bật "Khong bao gio bi truy na" — hai mod sẽ giành nhau điều khiển mức truy nã.

## Mod: RealisticWanted

**Độ khó** (chọn trong **F8 → Tính năng → "Do kho truy na"**, bấm **Insert** để áp dụng):

| Mức | Nhân chứng | Gọi 911 sau | Tội nhỏ (cướp xe, trộm xe, đánh người, bắn chỉ thiên) |
|---|---|---|---|
| Easy | trong 20m, phải nhìn thẳng vào bạn | 12–20 giây | chỉ 20% người báo |
| **Normal** (mặc định) | trong 30m, phải nhìn thẳng vào bạn | 8–14 giây | 35% người báo |
| Hard (bản cũ) | trong 45m | 5–9 giây | ai thấy cũng báo |

Tội nặng (giết người, tấn công cảnh sát) luôn bị báo. Cảnh sát tận mắt thấy thì bị báo ngay, giống game gốc.

Hệ thống truy nã kiểu thực tế, thay cho truy nã mặc định khi chơi tự do (tự tắt khi đang làm nhiệm vụ cốt truyện):

| Tính năng | Cách hoạt động |
|---|---|
| **Nhân chứng gọi 911** | Gây án (nổ súng, đánh người, cướp/trộm xe, giết người) **không** bị truy nã ngay. Người xung quanh nhìn thấy sẽ được đánh dấu vàng trên bản đồ và mất 5–9 giây để gọi. Bạn có thể chĩa súng dọa họ (70% bỏ cuộc gọi) hoặc chạy xa. Nếu cảnh sát tận mắt thấy thì bị báo ngay. |
| **Số sao theo mức độ** | Nổ súng/đánh người/trộm xe: 1 sao · giết người hoặc tấn công cảnh sát: 2 sao · giết cảnh sát: 3 sao · giết từ 3 người trở lên: +1 sao. |
| **Đặc điểm nhận dạng** | Nhân chứng mô tả trang phục và xe của bạn. Đeo **mặt nạ** khi gây án thì giảm 1 sao và cảnh sát không có mô tả. |
| **Cắt đuôi bằng ngụy trang** | Khi sao chuyển xám (cảnh sát mất dấu), **đổi xe** hoặc **thay đồ** rồi giữ khoảng 6 giây là thoát truy nã. |
| **Hồ sơ truy nã + vùng đỏ** | Thoát truy nã rồi thì cảnh sát vẫn giữ **hồ sơ**: mặt (nếu không đeo mặt nạ), trang phục, xe (mẫu xe + biển số), vũ khí đã dùng, có đồng phạm đi cùng xe hay không. Bản đồ hiện **vùng tròn đỏ** quanh nơi bạn bị thấy lần cuối (1 sao 450m … 5 sao 1.250m). Góc màn hình hiện **sao đỏ sẫm** + thời hạn hồ sơ (chữ nhỏ). Mặc định gọn: đặc điểm nhận dạng (mỗi cái một dòng, cái nào còn khớp tô đỏ) chỉ hiện khi cảnh sát đang để ý. `[General] ProfileHud=Full` hiện đầy đủ như cũ, `Off` ẩn hẳn. |
| **Thời hạn theo ngày trong game** | 1 sao: 1 ngày · 2 sao: 2 ngày · 3 sao: 3 ngày · 4 sao: 5 ngày · 5 sao: 7 ngày · 6 sao: 10 ngày. Hồ sơ được lưu lại, thoát game vào lại vẫn còn. Đầu hàng (H) hoặc bị bắt thì hồ sơ bị xóa. |
| **Bị nhận ra trong vùng đỏ** | Cảnh sát nhìn thấy bạn trong vùng đỏ thì thanh **"Canh sat dang de y"** đầy dần, đủ thời gian để bạn chạy khỏi tầm nhìn. Thanh đầy thì bị truy nã lại với số sao cũ, hồ sơ được cập nhật mô tả mới. Còn nguyên bộ đồ cũ, xe cũ, súng cũ thì đầy rất nhanh (2–3 giây). Đổi đồ và đổi xe thì chỉ còn mặt bị nhận ra, phải ở gần (dưới 15m) khoảng 9 giây. Đeo mặt nạ thì không bị nhận ra. Ngoài vùng đỏ, chỉ chiếc xe có biển số trong hồ sơ là còn bị để ý. |
| **Camera an ninh** | Gây án gần camera (cột / góc tường có camera), cướp cửa hàng hoặc cướp ngân hàng: 45–90 giây sau cảnh sát xem băng và lập hồ sơ, **kể cả khi không ai gọi 911**. Đeo mặt nạ thì camera chỉ thấy trang phục và xe. |
| **Mỗi nhân vật một hồ sơ** | Michael, Franklin, Trevor có hồ sơ và vùng đỏ riêng. Đổi nhân vật thì không mang theo sao hay vùng đỏ của người kia. |
| **6 sao** | Đang 5 sao mà giết thêm 4 cảnh sát: **quân đội vào cuộc**, mỗi tổ gồm 1 xe Crusader và 3 lính, tối đa 2 tổ, nằm trong ngân sách NPC chung. Cảnh sát cũng được điều tới nhanh gấp đôi. Hồ sơ 6 sao kéo dài 10 ngày trong game. |
| **Đầu hàng** | Khi bị truy nã từ 3 sao trở xuống và đang đi bộ, giữ **H** để giơ tay. Cảnh sát gần nhất sẽ tới còng tay; bạn bị phạt 1000$ mỗi sao và được thả ở đồn gần nhất. |

Mọi thông số (thời gian gọi, bán kính, phím, tiền phạt…) chỉnh trong `RealisticWanted.ini`.

> Chữ hiển thị trong game viết không dấu vì font của GTA V không hỗ trợ tiếng Việt có dấu.

## Tài liệu tham khảo

- API ScriptHookVDotNet: https://github.com/scripthookvdotnet/scripthookvdotnet/wiki
- Native DB: https://nativedb.dotindustries.dev/gta5/natives
- Danh sách model xe/ped/weapon: https://wiki.rage.mp/
