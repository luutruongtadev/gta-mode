#!/usr/bin/env bash
# Tạo mod mới từ templates/ModTemplate.  Dùng: ./tools/new-mod.sh TenMod
set -euo pipefail
name="${1:-}"
if [[ ! "$name" =~ ^[A-Za-z_][A-Za-z0-9_]*$ ]]; then
  echo "Dùng: $0 <TenMod>  (chữ, số, _; không bắt đầu bằng số)" >&2; exit 1
fi
root="$(cd "$(dirname "$0")/.." && pwd)"
dest="$root/mods/$name"
[[ -e "$dest" ]] && { echo "Đã tồn tại: mods/$name" >&2; exit 1; }
cp -r "$root/templates/ModTemplate" "$dest"
for f in "$dest"/*; do
  sed -i.bak "s/ModTemplate/$name/g" "$f" && rm -f "$f.bak"
  base="$(basename "$f")"
  [[ "$base" == ModTemplate.* ]] && mv "$f" "$dest/${base/ModTemplate/$name}"
done
dotnet sln "$root/GtaMods.sln" add "$dest/$name.csproj" --solution-folder mods
echo "Đã tạo mods/$name — sửa mods/$name/Main.cs rồi chạy: dotnet build -c Release"
