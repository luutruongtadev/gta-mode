#!/usr/bin/env bash
# Đóng gói mỗi mod thành một file zip riêng: dist/packages/<TenMod>.zip
# (gồm DLL + .ini + thư viện phụ thuộc như LemonUI). Chạy sau: dotnet build -c Release
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
rel="$root/dist/Release"
out="$root/dist/packages"
rm -rf "$out" && mkdir -p "$out"
for proj in "$root"/mods/*/*.csproj; do
  name="$(basename "$proj" .csproj)"
  [[ -f "$rel/$name.dll" ]] || { echo "Bo qua $name (chua build)"; continue; }
  stage="$(mktemp -d)"
  mkdir -p "$stage/scripts"
  cp "$rel/$name.dll" "$stage/scripts/"
  [[ -f "$rel/$name.ini" ]] && cp "$rel/$name.ini" "$stage/scripts/"
  grep -q 'LemonUI.SHVDN3' "$proj" && cp "$rel/LemonUI.SHVDN3.dll" "$stage/scripts/"
  grep -q 'ProjectReference.*GtaMods.Core' "$proj" && cp "$rel/GtaMods.Core.dll" "$stage/scripts/"
  # Thư mục tài nguyên riêng của mod (icon...) -> scripts\<TenMod>\
  [[ -d "$rel/$name" ]] && cp -r "$rel/$name" "$stage/scripts/"
  # Icon vật phẩm dùng chung của kho đồ (túi đồ, cốp xe) -> scripts\GtaModsItems\
  case "$name" in Backpack|TrunkInventory|Leonida) [[ -d "$rel/GtaModsItems" ]] && cp -r "$rel/GtaModsItems" "$stage/scripts/";; esac
  (cd "$stage" && zip -qr "$out/$name.zip" scripts)
  rm -rf "$stage"
  echo "  $name.zip"
done
# Công cụ texture bản đồ của LeonidaHud (chạy trên PC, không chép vào scripts\)
if [[ -f "$rel/LeonidaMapTool/LeonidaMapTool.exe" ]]; then
  stage="$(mktemp -d)"; mkdir -p "$stage/LeonidaMapTool"
  cp "$rel/LeonidaMapTool/"* "$stage/LeonidaMapTool/"
  cp "$root/docs/LEONIDA_TEXTURES.md" "$stage/LeonidaMapTool/HUONG_DAN.md"
  (cd "$stage" && zip -qr "$out/LeonidaMapTool.zip" LeonidaMapTool); rm -rf "$stage"
  echo "  LeonidaMapTool.zip"
fi
# Công cụ phụ đề song ngữ Anh / Việt (chạy trên PC, không chép vào scripts\)
if [[ -f "$rel/BilingualText/BilingualText.exe" ]]; then
  stage="$(mktemp -d)"; mkdir -p "$stage/BilingualText"
  cp "$rel/BilingualText/BilingualText.exe" "$stage/BilingualText/"
  cp "$root/docs/SONG_NGU.md" "$stage/BilingualText/HUONG_DAN.md"
  (cd "$stage" && zip -qr "$out/BilingualText.zip" BilingualText); rm -rf "$stage"
  echo "  BilingualText.zip"
fi
# File cấu hình chung riêng một gói (không nhét vào từng mod để tránh ghi đè bản bạn đã chỉnh)
stage="$(mktemp -d)"; mkdir -p "$stage/scripts"
cp "$root/config/GtaMods.ini" "$stage/scripts/"
(cd "$stage" && zip -qr "$out/_GtaMods-config.zip" scripts); rm -rf "$stage"
echo "  _GtaMods-config.zip"
