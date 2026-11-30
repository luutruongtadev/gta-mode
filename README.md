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

DLL nằm ở `dist/Release/`. Copy `*.dll` + `*.ini` vào `GTA V\scripts`.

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

## Tài liệu tham khảo

- API ScriptHookVDotNet: https://github.com/scripthookvdotnet/scripthookvdotnet/wiki
- Native DB: https://nativedb.dotindustries.dev/gta5/natives
- Danh sách model xe/ped/weapon: https://wiki.rage.mp/
