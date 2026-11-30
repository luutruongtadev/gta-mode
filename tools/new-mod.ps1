# Tạo mod mới từ templates/ModTemplate.  Dùng: .\tools\new-mod.ps1 TenMod
param([Parameter(Mandatory = $true)][string]$Name)
$ErrorActionPreference = 'Stop'
if ($Name -notmatch '^[A-Za-z_][A-Za-z0-9_]*$') { throw "Tên mod không hợp lệ: $Name" }
$root = Split-Path -Parent $PSScriptRoot
$dest = Join-Path $root "mods\$Name"
if (Test-Path $dest) { throw "Đã tồn tại: mods\$Name" }
Copy-Item -Recurse (Join-Path $root 'templates\ModTemplate') $dest
Get-ChildItem $dest -File | ForEach-Object {
    $text = [IO.File]::ReadAllText($_.FullName) -replace 'ModTemplate', $Name
    [IO.File]::WriteAllText($_.FullName, $text, (New-Object Text.UTF8Encoding $false))
    if ($_.Name -like 'ModTemplate.*') { Rename-Item $_.FullName ($_.Name -replace 'ModTemplate', $Name) }
}
dotnet sln (Join-Path $root 'GtaMods.sln') add (Join-Path $dest "$Name.csproj") --solution-folder mods
Write-Host "Đã tạo mods\$Name — sửa Main.cs rồi chạy: dotnet build -c Release"
