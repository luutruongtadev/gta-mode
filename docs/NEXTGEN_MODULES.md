# Next-Gen Overhaul – Core, TrunkInventory, WeaponSystem

Tài liệu theo 14 yêu cầu đầu ra của `docs/PERFORMANCE_GUIDELINES.md`, cho phạm vi còn lại của `docs/SPEC_NEXTGEN.md`
(mục 2, 4, 5.1). **Chưa kiểm thử trong game** – chỉ mới build thành công.

---

## 1. Mô tả cơ chế

### GtaMods.Core (`core/GtaMods.Core`, thư viện dùng chung)
| Thành phần đặc tả | Hiện thực |
|---|---|
| Event Manager / Event Bus | `EventBus.Subscribe/Publish`, mỗi handler cô lập lỗi, tự gỡ sau 10 lỗi |
| Inventory Manager | `Inventory`: định nghĩa vật phẩm, kho (`Container`) giới hạn kg, thêm / bớt / chuyển, lưu bền vững |
| Save Manager | `SaveManager`: `scripts\GtaMods.save.ini`, ghi debounce ≤ 1 lần / 15s + Flush khi unload |
| Configuration / Module Manager | `Features`: `GtaMods.ini [Modules]` và `[Features] Module.TinhNang` |
| Quản lý quyền điều khiển NPC | `NpcControl.TryAcquire/Release`: quyền có ưu tiên & hết hạn |
| Vehicle Manager (phần cần cho cốp) | `VehicleId` (model + biển số), `Trunks` (sức chứa, vị trí cốp, tủ ở nhà) |
| Debug / xử lý lỗi | `CoreLog` (giới hạn tần suất) + `Perf.Wrap` cho từng module |
| Performance / Task Scheduler / quét chung | `shared/Perf.cs`, `ModUtil.Every`, `SharedScan` (đã có từ trước) |
| Compatibility | `ModUtil.ShouldPause()` (nhiệm vụ / cutscene), cờ `ModBus` cho mod cũ nhường chỗ |
| Chuyển dữ liệu cũ | `Migration`: WeaponLimit → Inventory chung, chạy 1 lần |

> Các Manager của mục 3 (NPC AI), Economy Manager, Interaction Manager **chưa làm** vì mục 3 đã bị bỏ và
> chưa module nào trong phạm vi cần chúng. `NpcControl` có sẵn cho module sau này.

### TrunkInventory (mục 4)
**Kiểu GTA 6 (mặc định, `PromptUI=true`):** chữ thao tác vẽ ngay tại đuôi xe (`shared/WorldPrompt.cs`, chỉ DRAW_RECT + chữ, không texture).
`MO COP` (E) → `LOADOUT` (chọn vũ khí mang theo, lấy súng kèm đạn cùng loại trong cốp) · `DO DAC` (kho ô lưới) ·
`CAT XAC` / `LAY XAC` (người đang vác của CarryInteract, qua `ModBus.CallFunc("Carry.*")`; gắn vào xe, ẩn, tối đa 4) · `DONG`.
Cốp khóa: `PHA KHOA` giữ E `BreakInSeconds` giây (vòng chấm tiến độ), có thể hú còi + báo tội; xe đã phá khóa và xác trong cốp
chỉ nhớ theo handle **trong phiên chơi** (không lưu file).
Kiểu cũ (`PromptUI=false`): đứng sau đuôi xe (bone `boot`) nhấn E → cửa cốp mở thật, menu 2 phần *Trên người* / *Trong kho*.
Cất / lấy vũ khí (giữ độ bền), đạn theo loại (chọn số lượng), tiền mặt, vật phẩm khác / chiến lợi phẩm.
Sức chứa theo loại xe (siêu xe 20 kg … xe tải 300 kg; mô tô, thuyền, máy bay không có cốp).
Xe khóa mà không phải xe của bạn → không mở được. Xe quan trọng (xe cá nhân / xe vừa lái) lưu qua các lần chơi;
cốp xe ngẫu nhiên chỉ ở RAM. Xe bị phá hủy → mất đồ (tắt được). Tủ ở nhà dùng cùng menu.

### WeaponSystem (mục 5.1)
| Đặc tả | Cách làm |
|---|---|
| Giới hạn số vũ khí, phân loại chính / phụ / cận chiến | Nhóm theo `GET_WEAPONTYPE_GROUP`: Chính 1, Phụ 2, Cận chiến 1, Ném 2 (chỉnh được) |
| Trọng lượng | Vũ khí 0.1–12 kg, đạn theo viên; tổng ≤ 30 kg; quá nặng → không chạy nước rút |
| Cất trên người / trong cốp | Kho `player:<nhân vật>` + TrunkInventory; vượt giới hạn tự cất vào cốp xe gần hoặc tủ nhà |
| Súng đeo sau lưng | Vũ khí chính đang mang mà không cầm: 1 vật thể `CREATE_WEAPON_OBJECT` gắn xương lưng, cùng màu sơn; ẩn khi ngồi xe / cutscene / tải nặng |
| Độ bền | Giảm theo **số viên bắn** (đếm qua `GET_AMMO_IN_CLIP`), hao khác nhau theo nhóm |
| Kẹt súng theo xác suất | Độ bền < 60%: tỉ lệ tăng dần tới 4%/viên; 0% thì không bắn được. Kẹt = khóa bắn 1.8s + `MAKE_PED_RELOAD` |
| Bảo dưỡng | Phím T tại cốp xe / nhà, 4 giây, tốn tiền theo nhóm và mức hao mòn |
| Điều chỉnh độ giật | **Giả lập**: đẩy pitch camera mỗi phát (`SET_GAMEPLAY_CAM_RELATIVE_PITCH`), súng mòn giật hơn tới 50% |
| Điều chỉnh tốc độ đổi vũ khí | **Giả lập**: khóa bắn 150–1000ms sau khi đổi, theo nhóm |
| Đạn qua Inventory | Số đạn thật do game giữ theo loại; kho phản ánh lại mỗi giây để tính trọng lượng và cất / lấy |

## 2. Đánh giá hiệu năng dự kiến (ước lượng, chưa đo)

| Module | Mức | Chi phí chính |
|---|---|---|
| Core | LOW | Không có tick riêng; ghi file debounce 15s |
| TrunkInventory | LOW | Tìm cốp 200ms qua SharedScan; kiểm tra xe nổ 2s; menu chỉ dựng lại khi thao tác |
| WeaponSystem | LOW–MEDIUM | Đồng bộ 1s: ~100 `HasWeapon` + vài native đạn. Mỗi frame: 2–3 native (vũ khí hiện tại, số đạn trong băng) chỉ khi đi bộ |

## 3. Giải pháp nhẹ nhất đã chọn
- Không quét toàn bộ entity: chỉ xe quanh người chơi (SharedScan).
- Game là nguồn sự thật cho vũ khí & đạn đang mang; kho chỉ phản ánh → không phải "ép" game mỗi frame.
- Độ giật và tốc độ đổi súng giả lập bằng camera / khóa phím thay vì sửa file dữ liệu vũ khí của game.
- Độ bền ghi xuống kho theo lô (mỗi giây), không phải mỗi viên đạn.

## 4. Kiến trúc & luồng xử lý
```
GtaMods.Core.dll  (Inventory, EventBus, SaveManager, NpcControl, VehicleId, Trunks, Features, Migration, CoreLog)
   ▲                         ▲
WeaponSystem.dll        TrunkInventory.dll
 - đăng ký WeaponRules    - đọc WeaponRules.CanCarry / PlayerContainer (nếu có WeaponSystem)
 - đồng bộ game <-> kho   - menu cất / lấy, đổi trực tiếp vũ khí / đạn / tiền trong game
 - mỗi frame: đổi súng, độ bền, kẹt, độ giật
```
Luồng nhặt vũ khí: game có vũ khí mới → Sync (≤1s) → `CanCarry`? → thêm vào kho người / hoặc cất vào cốp xe gần / tủ nhà và gỡ khỏi game → `WeaponMoved` trên EventBus.

## 5. Source code
`core/GtaMods.Core/*.cs`, `mods/WeaponSystem/Main.cs`, `mods/TrunkInventory/Main.cs`.

## 6. File cấu hình
`WeaponSystem.ini`, `TrunkInventory.ini`, và trong `GtaMods.ini`: `[Modules]` + `[Features] WeaponSystem.Durability / Jamming / Recoil / SwitchDelay`, `TrunkInventory.LoseItemsOnDestroy`.

## 7. Xử lý lỗi
- Mỗi module bọc bởi `Perf.Wrap`: lỗi ghi `GtaMods.log`, lỗi liên tục → module tự tắt, module khác chạy tiếp.
- EventBus cô lập handler lỗi.
- Nạp kho: mục hỏng bị bỏ qua và ghi log, không làm mất cả kho.
- Ghi file thất bại → thử lại sau 60s, không làm treo game.
- Module tự tạm dừng khi làm nhiệm vụ / cutscene (không đụng vũ khí nhiệm vụ phát).

## 8. Cài đặt
Giải nén `WeaponSystem.zip` và/hoặc `TrunkInventory.zip` vào thư mục GTA V (đã kèm `GtaMods.Core.dll`, `LemonUI.SHVDN3.dll`).
**Gỡ `WeaponLimit.dll`**: dữ liệu cốp / tủ cũ tự chuyển sang lần chạy đầu; nếu vẫn để WeaponLimit, nó sẽ tự đứng yên.

## 9. Benchmark
Dùng PerfMonitor (xem `docs/PERFORMANCE_AUDIT.md`): F10 xem ms/frame của `WeaponSystem` / `TrunkInventory`;
Shift+F11 đối chứng. Kịch bản nên đo: bắn liên tục súng tự động 30s; đứng giữa bãi xe đông; mở / đóng cốp nhiều lần.

## 10. Giới hạn kỹ thuật
- **Chưa test trong game.** Đặc biệt cần xác nhận: SHVDN nạp `GtaMods.Core.dll` một lần và chia sẻ cho các mod; tên bone `boot` có trên đa số xe; `MAKE_PED_RELOAD` cho cảm giác kẹt súng hợp lý.
- Độ giật thật và tốc độ rút súng thật nằm trong file dữ liệu vũ khí của game – script chỉ giả lập.
- Đạn trong game tính theo **loại đạn** (các súng cùng loại dùng chung), nên kho đạn cũng theo loại.
- Phụ kiện gắn súng (ống ngắm, giảm thanh) và màu sơn chưa được lưu khi cất vũ khí.
- Định danh cốp bằng model + biển số: hai xe cùng model, cùng biển số (hiếm) sẽ dùng chung cốp.
- Chiến lợi phẩm HuntingFishing (thịt, da, cá) đã nằm trong Inventory chung: mỗi món một chồng riêng với tên / giá trị / kg trong `Data`. Thuyền có khoang chứa 250 kg (không có cửa cốp, mở khi đứng trên / cạnh thuyền).
- Vật phẩm được người chơi mang theo bị mất khi game tự lấy vũ khí (ví dụ bị bắt) – kho tự xóa theo.
