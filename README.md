# gta-mode

Repo để viết **mod script cho GTA V (chế độ chơi đơn)** bằng C# với
[ScriptHookVDotNet v3](https://github.com/scripthookvdotnet/scripthookvdotnet).

> ⚠️ Chỉ dùng cho **Story Mode**. Dùng mod trong GTA Online có thể bị ban tài khoản.

## Cấu trúc

```
GtaMods.sln                     solution chứa mọi mod
Directory.Build.props           cấu hình chung (net48, x64, ScriptHookVDotNet3 từ NuGet)
Directory.Build.targets         sau build: copy DLL + .ini vào dist/ và GTA V\scripts
Directory.Build.user.props.example   mẫu cấu hình đường dẫn GTA V (cá nhân)
mods/
  HelloWorld/                   mod mẫu: F5 spawn xe, F6 bất tử, F7 hồi máu + xoá truy nã
  RealisticWanted/              hệ thống truy nã kiểu "thực tế" (nhân chứng, nhận diện, đầu hàng)
  Trainer/                      menu trainer (LemonUI), mở bằng F3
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

Hệ thống truy nã kiểu thực tế, thay cho truy nã mặc định khi chơi tự do (tự tắt khi đang làm nhiệm vụ cốt truyện):

| Tính năng | Cách hoạt động |
|---|---|
| **Nhân chứng gọi 911** | Gây án (nổ súng, đánh người, cướp/trộm xe, giết người) **không** bị truy nã ngay. Người xung quanh nhìn thấy sẽ được đánh dấu vàng trên bản đồ và mất 5–9 giây để gọi. Bạn có thể chĩa súng dọa họ (70% bỏ cuộc gọi) hoặc chạy xa. Nếu cảnh sát tận mắt thấy thì bị báo ngay. |
| **Số sao theo mức độ** | Nổ súng/đánh người/trộm xe: 1 sao · giết người hoặc tấn công cảnh sát: 2 sao · giết cảnh sát: 3 sao · giết từ 3 người trở lên: +1 sao. |
| **Đặc điểm nhận dạng** | Nhân chứng mô tả trang phục và xe của bạn. Đeo **mặt nạ** khi gây án thì giảm 1 sao và cảnh sát không có mô tả. |
| **Cắt đuôi bằng ngụy trang** | Khi sao chuyển xám (cảnh sát mất dấu), **đổi xe** hoặc **thay đồ** rồi giữ khoảng 6 giây là thoát truy nã. |
| **Bị nhớ mặt** | Thoát truy nã mà không ngụy trang thì trong 5 phút, cảnh sát nhìn thấy bạn trong phạm vi 20m sẽ nhận ra và truy nã lại. Nếu gây án mới trong thời gian này thì bị cộng thêm 1 sao. |
| **Đầu hàng** | Khi bị truy nã từ 3 sao trở xuống và đang đi bộ, giữ **H** để giơ tay. Cảnh sát gần nhất sẽ tới còng tay; bạn bị phạt 1000$ mỗi sao và được thả ở đồn gần nhất. |

Mọi thông số (thời gian gọi, bán kính, phím, tiền phạt…) chỉnh trong `RealisticWanted.ini`.

> Chữ hiển thị trong game viết không dấu vì font của GTA V không hỗ trợ tiếng Việt có dấu.

## Tài liệu tham khảo

- API ScriptHookVDotNet: https://github.com/scripthookvdotnet/scripthookvdotnet/wiki
- Native DB: https://nativedb.dotindustries.dev/gta5/natives
- Danh sách model xe/ped/weapon: https://wiki.rage.mp/
