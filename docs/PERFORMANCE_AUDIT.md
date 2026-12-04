# Rà soát hiệu năng các mod

> Đánh giá theo `docs/PERFORMANCE_GUIDELINES.md`. Các mức dưới đây là **ước lượng từ việc đọc code**,
> **chưa đo trong game**. Số liệu thật phải lấy bằng PerfMonitor (F11 / Shift+F11) trên máy chạy GTA V.

## Core dùng chung (`shared/`)

| Thành phần | Vai trò |
|---|---|
| `Perf` | Preset Potato/Low/Balanced/High; adaptive Normal → Stressed → Critical theo frame time trung bình (EMA) **và** tổng thời gian script, hysteresis (lên mức sau 3s, xuống từng nấc sau 10s, cách nhau ≥5s); `Interval()`/`Radius()` co giãn theo tải; ngân sách NPC do mod tạo (chung cho mọi mod); `Wrap()` đo ms/frame từng mod, bắt lỗi, ghi `GtaMods.log` có giới hạn, tự tắt module khi lỗi ≥20 lần/60s; bật/tắt module qua `GtaMods.ini [Modules]`. |
| `SharedScan` | Một lần `World.GetNearbyPeds/Vehicles` được **dùng chung giữa các DLL** (ảnh chụp lưu trong AppDomain, tuổi tối đa 300ms × hệ số tải). Trả về list tái sử dụng, không cấp phát. |
| `ModUtil.Every()` | Hẹn giờ không cấp phát, tự giãn chu kỳ theo preset và tải. |
| `ModUtil.ShouldPause()` | Nhiệm vụ / cutscene / đang đổi nhân vật. |
| `ModBus` | Liên lạc giữa mod (tội phạm, ngân hàng, thú, cờ), mod vắng mặt thì tự bỏ qua. |

## Ảnh hưởng của tải lên từng chức năng

| Mức tải | Chu kỳ cập nhật | Bán kính | Spawn môi trường / sự kiện | Ngân sách NPC |
|---|---|---|---|---|
| Normal | × preset | × preset | bật (trừ Potato) | theo preset |
| Stressed | × 1.75 | × 0.8 | bật; đám đông "trang trí" tắt (trừ preset High) | theo preset |
| Critical | × 3 | × 0.6 | **tắt**; không lập chốt chặn mới | một nửa |

| Thông số | Potato | Low | **Balanced** | High |
|---|---|---|---|---|
| NPC AI nâng cao | 4 | 8 | **12** | 20 |
| NPC AI đơn giản | 8 | 15 | **30** | 50 |
| Bán kính mô phỏng | 30m | 50m | **75m** | 120m |
| Xe mô phỏng nâng cao | 2 | 5 | **10** | 15 |
| Sự kiện đồng thời | 1 | 1 | **2** | 3 |
| NPC spawn bổ sung | 0 | 2 | **6** | 10 |
| Chu kỳ cập nhật AI | 1500ms | 1000ms | **500ms** | 250ms |
| Đồng đội | 1 | 1 | **2** | 3 |

Hệ số dùng trong code: chu kỳ = chu kỳ gốc × (AiUpdateMs / 500), bán kính = bán kính gốc × (SimulationRadius / 75).
Không preset nào tăng mật độ dân cư hay nâng đồ họa.

## Phân loại từng mod

| Mod | Mức | Phần tốn nhất | Đã tối ưu | Rủi ro còn lại |
|---|---|---|---|---|
| RealisticWanted | MEDIUM | Quét tội phạm: duyệt NPC trong 80m, 3–4 native/NPC; hồ sơ: trong vùng đỏ quét cảnh sát 45m mỗi 250ms (SharedScan), đọc trang phục 1s/lần; camera: 1 lần tìm prop khi có án; 6 sao: tối đa 2 tổ lính (trong ngân sách) | SharedScan, 250ms × tải, bán kính co theo tải; `Appearance` bỏ LINQ; kiểm tra ngụy trang 500ms thay vì mỗi frame; HUD dựng chuỗi 200ms | Khu đông người (~60 NPC trong 80m) vẫn là chi phí lớn nhất của bộ mod → theo dõi bằng PerfMonitor |
| LivelyNPC | MEDIUM | Đám đông xem tai nạn (task sequence cho tối đa 8 NPC) | SharedScan; tối đa `MaxAmbientEvents` cảnh cùng lúc; đám đông là "trang trí" → tắt khi Stressed; khán giả ≤ `AdvancedAiNpcs`; cập nhật 250ms; nổ kiểm tra 150ms | Phát hiện tông xe vẫn mỗi frame (2 native, rẻ) để không bỏ sót |
| WildAnimals | MEDIUM | Spawn thú (tải model), AI thú | Simulation LOD 150ms / 750ms / 2.5s theo khoảng cách; spawn chỉ khi `AmbientAllowed` + còn ngân sách; bỏ LINQ | Tải model lần đầu có thể gây khựng nhẹ (giới hạn của game) |
| SmartPolice | HIGH → MEDIUM | Chốt chặn: 2 xe + cảnh sát | Balanced 1 chốt × 2 cảnh sát (High: 2 chốt × 4); xin ngân sách; không lập chốt khi Critical; ra lệnh chiến đấu 1 lần/cảnh sát; cập nhật chốt 200ms, dải đinh mỗi frame (1 phép đo khoảng cách); SharedScan | Spawn xe + model cảnh sát có thể khựng 1 frame khi lập chốt |
| WeaponLimit | MEDIUM → LOW | Kiểm tra vũ khí: trước đây ~400 native + cấp phát mỗi 0.5s | Một lần duyệt mảng vũ khí tính sẵn mỗi 1.5s × tải; cache phân loại; tìm cốp/tủ mỗi 200ms | — |
| WeaponSystem | LOW–MEDIUM | Đồng bộ vũ khí 1s (~100 native) + 2–3 native/frame khi đi bộ; súng sau lưng kiểm tra 400ms (1 vật thể, tắt khi tải nặng) | Mảng vũ khí & phân loại tính sẵn; độ bền ghi theo lô mỗi giây; chỉ đếm đạn khi cầm súng | Bắn tự động liên tục: mỗi frame đọc số đạn trong băng |
| TrunkInventory | LOW | Tìm cốp xe gần; chữ thao tác tại cốp (~10–40 lệnh vẽ, chỉ khi đứng ở cốp) | 200ms qua SharedScan; chữ thao tác dùng mảng cố định, không cấp phát mỗi frame; xác trong cốp kiểm tra 2s; kiểm tra xe nổ 2s; menu dựng lại chỉ khi thao tác; kho dạng lưới: chỉ vẽ khi mở (~110 ô + chữ mỗi frame), dựng lại 1s | Vẽ nhiều chữ khi mở lưới (chỉ lúc đứng ở cốp) |
| Business | LOW–MEDIUM | Tính toán 1 lần / ngày trong game (kể cả chuỗi cung ứng: sản xuất, tuyến xe, hợp đồng – vài chục phép tính); tìm cơ sở gần mỗi 300ms (33 điểm); khi ở gần cơ sở (<70m): khách ra vào 250ms (tối đa 6, mượn người có sẵn), 1 cảnh lớn tối đa 4 NPC + 1 xe (<150m), đồ trang trí + tối đa 3 NPC thường trực (<80m); cutscene chặn tick trong lúc chiếu (không tính vào đo thời gian) | Mọi NPC trong ngân sách chung; khách ưu tiên mượn người có sẵn; cảnh "trang trí" (khách, đồ vật, suy thoái) tắt khi Stressed; cảnh có xe chạy tới chỉ khi AmbientAllowed | Spawn NPC / xe khi tới gần có thể khựng 1 frame |
| BankRobbery | LOW | Chỉ hoạt động trong 40m quanh ngân hàng (kiểm tra 1s); khi cướp: HUD + phím mỗi frame | Không tạo NPC; dùng người có sẵn trong ngân hàng (giữ quyền qua NpcControl) | — |
| Focus | LOW (MEDIUM khi đang tập trung) | Chỉ khi giữ phím: quét người trong 40–100m mỗi 300ms (SharedScan, 1 phép kiểm tra tầm nhìn / người), tối đa 40 dấu vẽ mỗi frame | Không tạo NPC; không làm gì khi không dùng | Kiểm tra tầm nhìn nhiều người ở chỗ đông |
| Valuables | LOW | Quét người gần 4m mỗi 250ms (SharedScan); đồ rơi: tạo vật thể khi < 120m, mũi tên khi < 40m (tối đa 40 món) | NPC chỉ quanh tiệm cầm đồ / Vangelico / điểm hẹn / nhà giàu khi bạn ở gần, trong ngân sách chung | Tạo vật thể đồ rơi có thể khựng nhẹ lần đầu tải model |
| Leonida (gói gộp) | LOW | = Backpack + TrunkInventory + CarryInteract (cùng mã nguồn, cùng nhịp quét) + súng sau lưng: 400ms, ~40 native kiểm tra súng (danh sách dựng một lần) | 1 vật thể súng trên lưng, tắt khi `CosmeticAllowed` = false / ngồi xe / nhiệm vụ | — |
| Backpack | LOW | Kiểm tra túi trên người và tiệm quần áo gần (13 điểm) mỗi 500ms; túi dạng lưới: chỉ vẽ khi mở, dựng lại 1s; hình vật phẩm (ItemIcons) phân giải một lần mỗi món rồi nhớ, mỗi frame chỉ tra từ điển + DRAW_SPRITE / CustomSprite | Không tạo NPC; 1 vật thể gắn trên người, xóa khi lên xe | — |
| Pets | LOW | 1 thú cưng; kiểm tra 500ms, bảo vệ chủ 1s | Thú cưng được tính vào ngân sách NPC chung | — |
| XeOm | LOW | Chỉ chạy khi bật app; cập nhật cuốc 250ms; theo dõi va chạm mỗi frame khi đang chở (2 native) | Tối đa 1 NPC (khách / người nhận đồ) | — |
| SmartPhone (UI mới) | LOW | Vẽ ~40 phần tử khi mở điện thoại; chữ chỉ dựng lại khi nội dung đổi | Phần tử vẽ tạo sẵn một lần; không vẽ khi đóng | — |
| Social | LOW (MEDIUM khi xem reels) | Cập nhật 2s: tăng lượt xem 25 bài; NPC quay clip / fan: logic 250ms, chỉ khi có; quay clip / live: vẽ HUD mỗi frame, lấy mẫu 1s; reels: 1 máy quay script + tải map nơi quay clip | Không tạo NPC: mượn tối đa 3 người qua đường + 1 fan (bỏ qua NPC nhiệm vụ / mod khác giữ); 1 vật thể điện thoại khi tự quay | LINQ nhẹ mỗi 2s; reels ở xa phải tải map (có thể khựng lúc lướt) |
| LeonidaHud | LOW | Vẽ HUD mỗi frame (~60–120 lệnh vẽ, có ngân sách `DrawBudget`); icon PNG dựng sẵn một lần; banner rẽ 400ms; nhắc lên xe 200ms; hỏi giao dịch BuckUp 250ms (chỉ đọc chuỗi khi có giao dịch mới, tối đa 3 thẻ) | Chuỗi chữ chỉ dựng lại khi giá trị đổi; native dùng lại OutputArgument; không tạo NPC / xe; vòng súng chỉ dựng danh sách khi mở | Vòng súng duyệt danh sách vũ khí (~100 native) đúng lúc bấm TAB |
| Jobs | LOW–MEDIUM | Khi có phi vụ: tối đa 2 NPC + 1 xe; cập nhật 250ms | Lời mời 5-10 phút; NPC trong ngân sách chung | Xe chở tiền + bảo vệ có thể khựng 1 frame khi tạo |
| GtaMods.Core | LOW | Ghi file lưu | Debounce 15s, chỉ ghi khi có thay đổi | — |
| HuntingFishing | LOW | Tìm xác thú | 250ms qua SharedScan, cache hash model; tối thiểu khi câu cá | Minigame câu cá vẽ UI mỗi frame (chỉ khi đang kéo cá) |
| StoreRobbery | LOW | Xác định thu ngân khi ngắm | Chỉ chạy khi ở trong 40m quanh cửa hàng (kiểm tra 500ms); bỏ LINQ | — |
| CarryInteract | LOW | Animation khi vác | Kiểm tra animation 300ms | Ngắm súng vào NPC kiểm tra mỗi frame (cần phản hồi tức thì) |
| Economy | LOW | App BuckUp (chỉ chạy khi mở điện thoại; mỗi frame 1 native kiểm tra iFruit đang cầm; có iFruit Jailbreak thì mỗi frame gọi `appHome.Update()` của thư viện qua delegate dựng sẵn, không cấp phát; vẽ lại dòng app chỉ khi mở / chọn); tìm ATM; gắn biểu tượng ATM (quét props 150m mỗi 5s, tối đa 30 blip) | 250ms, mảng model tạo một lần; trấn lột cần ngân sách + `AmbientAllowed`; HUD chỉ dựng chuỗi khi số dư đổi | Ghi file dữ liệu khi giao dịch (hiếm, nhỏ) |
| SmartPhone | LOW | Taxi / đồng bọn | Đồng đội ≤ `MaxCrew` (Balanced 2); spawn do người chơi gọi được tính vào ngân sách | — |
| VehicleTheft | LOW | Quyết định khóa / bảo mật xe gần; chữ thao tác ở cửa lái; mini-game; thẻ CarScan; quầy YouTool | 250ms qua SharedScan; cache xe gần nhất; chữ thao tác / thẻ dựng chuỗi một lần (lúc tới gần / lúc quét), vẽ bằng DRAW_RECT + chữ; quét CarScan (raycast + GetNearbyVehicles) chỉ khi mở app; ô app iFruit gọi `Update()` qua delegate dựng sẵn. Xưởng cửa cuốn: 2 cửa (vật thể của mod) chỉ tạo khi trong 120m (xin `Perf.TryReserveSpawn`), xóa khi xa 200m, chỉ di chuyển khi đang kéo; so khoảng cách 2 xưởng mỗi frame khi đang lái; lý do từ chối (quét cảnh sát 50m qua SharedScan) 500ms; menu LemonUI chỉ dựng lại khi chọn; xe đang dùng / gọi xe 1s; quét biển (mặc định tắt) 1s qua SharedScan; gọi xe xin ngân sách spawn, tối đa 1 xe của mod; nút phụ LS Customs: kiểm tra script xưởng gốc + camera 250ms chỉ khi đang lái | Tối màn hình ~1s khi vào / ra xưởng (cố ý); tạo cửa / xe khi gọi xe có thể khựng 1 frame |
| QuickMask | LOW | Cảnh sát để ý mặt nạ | 500ms | — |
| Trainer | LOW | Tùy chọn bật mỗi frame | Chỉ chạy native khi tùy chọn đang bật | Xử lý menu LemonUI mỗi frame (thư viện) |
| PerfMonitor | LOW | Overlay | Dựng chuỗi 2 lần/giây; chỉ tính khi bật | 1% low cần sắp xếp 1000 số mỗi 0.5s khi overlay bật |

## Phương pháp benchmark

1. Cài **PerfMonitor**. Đứng yên tại một chỗ đông người (ví dụ Legion Square), không bị truy nã.
2. Nhấn **Shift+F11**: 30 giây đầu **tạm dừng mọi mod**, 30 giây sau **bật lại**. Báo cáo ghi ra `scripts\GtaMods-benchmark-*.txt` gồm FPS trung bình, 1% low, frame time, **% FPS giảm do mod**, ms/frame từng mod, số NPC mod tạo, bộ nhớ managed.
3. Lặp 2–3 lần, lấy trung bình. Mục tiêu: giảm ≤ 5% (lý tưởng), ≤ 10% (chấp nhận).
4. **F11** (60s, chơi bình thường) để xem mod nào tốn nhất trong tình huống thật (rượt đuổi, săn bắn...).
5. Kiểm tra leak: chơi 30–60 phút, chạy F11 vài lần, xem bộ nhớ managed có tăng đều không.
6. Nếu một mod vượt ngưỡng: hạ preset, tắt mod đó trong `GtaMods.ini [Modules]`, hoặc báo lại để tối ưu.

Giới hạn đo: PerfMonitor chỉ đo được thời gian xử lý của các mod trong repo này, không tách được chi phí GPU hay chi phí của engine khi spawn entity. Phép đo A/B không loại trừ hoàn toàn biến động của cảnh xung quanh.
