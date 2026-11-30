#!/usr/bin/env bash
# Kiểm tra an toàn: mod KHÔNG được đụng vào file của game hay file ngoài thư mục scripts\.
# Chạy: ./tools/check-safety.sh   (CI chạy tự động; trả mã lỗi 1 nếu vi phạm)
set -uo pipefail
cd "$(dirname "$0")/.."
SRC="mods core shared templates"
fail=0

report() { echo "  [LOI] $1"; echo "$2" | sed 's/^/        /'; fail=1; }

echo "1) API nguy hiem (xoa / di chuyen file, registry, chay chuong trinh ngoai, thu muc he thong):"
hits=$(grep -rnE 'File\.Delete|Directory\.(Delete|Move|CreateDirectory)|File\.Copy|Process\.Start|Microsoft\.Win32|Registry\.|Environment\.GetFolderPath|SpecialFolder' $SRC --include=*.cs || true)
[ -n "$hits" ] && report "Dung API bi cam" "$hits" || echo "  [OK]"

echo "2) Duong dan tuyet doi / nhay ra thu muc cha trong code:"
hits=$(grep -rnE '"[A-Za-z]:\\\\|"\.\.[\\/]|[\\/]\.\.[\\/]' $SRC --include=*.cs || true)
[ -n "$hits" ] && report "Duong dan tuyet doi hoac '..'" "$hits" || echo "  [OK]"

echo "3) Ghi file chi o cac cho da duyet (log, cau hinh, du lieu luu, bao cao benchmark):"
allowed='core/GtaMods.Core/EventBus.cs|shared/Perf.cs|mods/ModManager/Main.cs|mods/ModManager/SelfTest.cs|mods/PerfMonitor/Main.cs'
hits=$(grep -rnE 'File\.(Write|Append|Replace|Move|Create|Open)|new StreamWriter|new FileStream' $SRC --include=*.cs | grep -vE "^($allowed):" || true)
[ -n "$hits" ] && report "Ghi file o cho chua duoc duyet (xem lai roi them vao danh sach)" "$hits" || echo "  [OK]"

echo "4) Moi file cau hinh / du lieu nam trong thu muc scripts (BaseDirectory hoac thu muc cua DLL):"
hits=$(grep -rnE 'ScriptSettings\.Load\(|File\.(ReadAll|Exists|Write|Append)' $SRC --include=*.cs \
       | grep -vE 'BaseDirectory|Path\.Combine\((dir|baseDir)|\((path|_dataPath|_oldDataPath|_iniPath|_sitesPath|tmp)\b|\((path|tmp), ' || true)
[ -n "$hits" ] && report "Duong dan file khong ro nguon goc" "$hits" || echo "  [OK]"

echo "5) Ten file du lieu chi la cac file cua bo mod:"
hits=$(grep -rnoE 'Path\.Combine\([^,]+, *"[^"]+"' $SRC --include=*.cs | grep -vE '"(GtaMods\.(ini|log|save\.ini)|[A-Za-z]+\.data\.ini|WeaponLimit\.data\.ini|WeaponLimit\.dll|HuntingFishing\.data\.ini)"' | grep -vE 'GtaMods-(benchmark|selftest)' || true)
[ -n "$hits" ] && report "File du lieu la" "$hits" || echo "  [OK]"

if [ $fail -eq 0 ]; then echo "KET QUA: an toan - khong co thao tac nao dung vao file game."; else echo "KET QUA: CO VI PHAM"; fi
exit $fail
