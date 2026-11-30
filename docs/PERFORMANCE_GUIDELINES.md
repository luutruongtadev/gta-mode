# GTA V – Next Generation Gameplay Overhaul: chỉ thị hiệu năng

> Chỉ thị chung cho toàn bộ dự án, do chủ repo đặt ra. Mọi mod mới hoặc sửa đổi phải tuân theo.
> Các con số (bán kính, giới hạn entity, tần suất) là **thông số khởi điểm**, cần chỉnh theo benchmark thực tế.

## 1. Mục tiêu và thứ tự ưu tiên

Bộ mod nâng cấp GTA V theo phong cách gameplay GTA VI / RDR2: AI, NPC, cảnh sát, phương tiện, vật lý, chiến đấu, tương tác, kinh tế, thế giới mở sống động.

Ưu tiên: **1. Hiệu năng → 2. Ổn định → 3. Tương thích → 4. Chiều sâu gameplay → 5. Chân thực → 6. Số lượng tính năng.**
Không đánh đổi hiệu năng/ổn định để thêm chi tiết ít ảnh hưởng trải nghiệm.

## 2. Giới hạn đồ họa

Không nâng texture/shader/ánh sáng, không ENB/ReShade/ray tracing, không tăng render distance, không tăng mật độ NPC/xe không cần thiết. Ưu tiên model, animation, âm thanh, tài nguyên có sẵn. Không sửa engine nếu script nhẹ hơn làm được.

## 3. Tối ưu CPU và script

- Không chạy logic phức tạp mỗi frame; Tick mỗi frame chỉ cho thứ cần phản hồi tức thời (phím, vẽ HUD).
- Event-driven khi khả thi; timer/cooldown/scheduler dùng chung; chia tác vụ nặng qua nhiều frame.
- Không vòng lặp chặn game thread. Không quét toàn bộ NPC/xe mỗi Tick.
- Cache kết quả native; hạn chế gọi native trùng lặp.
- **Không LINQ, reflection, cấp phát bộ nhớ liên tục trong code chạy thường xuyên.**
- Không gọi native từ background thread.
- Tự giảm tần suất xử lý khi game chịu tải cao.

## 4. Dynamic Simulation LOD

| Khoảng cách | Mức mô phỏng | Chu kỳ cập nhật |
|---|---|---|
| 0–25m | AI chi tiết | 100–250ms |
| 25–75m | AI trung bình | 500–1000ms |
| 75–150m | AI đơn giản | 2–5s |
| 150–300m | Chỉ trạng thái cần thiết | — |
| > 300m | Ngừng xử lý, chỉ lưu dữ liệu nếu cần | — |

Hành vi cần phản ứng tức thời xử lý riêng theo sự kiện. Chỉ ưu tiên NPC đang tương tác, chiến đấu, nhân chứng, cảnh sát truy đuổi, entity ảnh hưởng trực tiếp người chơi.

## 5. Giới hạn entity (mặc định, chỉnh được)

| Loại | Tối đa |
|---|---|
| NPC AI nâng cao | 12 |
| NPC AI đơn giản | 30 |
| NPC có trí nhớ dài hạn | 100 bản ghi |
| Phương tiện mô phỏng nâng cao | 10 |
| Sự kiện ngẫu nhiên đang hoạt động | 2 |
| NPC do mod tạo thêm | 6 |
| Đồng đội đồng thời | 2 |

Ưu tiên dùng NPC/xe có sẵn thay vì spawn. Không tạo trùng. Tự giải phóng entity không cần thiết, **không xóa entity của nhiệm vụ / game gốc**.

## 6. Tối ưu AI

FSM / điểm số hành vi / logic đơn giản. Không AI tạo sinh, LLM, ML chạy liên tục. Không pathfinding riêng nếu navmesh gốc đủ. **Không liên tục ghi đè task NPC** – chỉ đổi khi: trạng thái đổi, có sự kiện mới, NPC gặp nguy, người chơi tương tác, task hiện tại kết thúc/thất bại. NPC ở xa chỉ lưu trạng thái trừu tượng.

## 7. Adaptive Performance System

Tự điều chỉnh theo **frame time trung bình** và **chi phí xử lý script** (không chỉ FPS tức thời). Khi tải cao: giảm NPC AI nâng cao, tăng chu kỳ cập nhật, giảm bán kính, tạm dừng sự kiện ngẫu nhiên mới, giảm truy vấn native, tạm ngừng module không quan trọng. Khôi phục từ từ. Dùng hysteresis + cooldown.

## 8. Quản lý tài nguyên

Không memory leak; không giữ tham chiếu entity đã bị xóa; kiểm tra tồn tại trước khi dùng; giải phóng model/animation; cache có giới hạn; object pooling khi phù hợp; không log/ghi file liên tục; không I/O nặng trên game thread; dọn sạch khi unload/reload.

## 9. Kiến trúc module

Core Framework dùng chung: Entity / NPC / Vehicle / Event Manager, Task Scheduler, Performance Manager, Save / Configuration / Compatibility / Debug Manager. Module không tự quét NPC/xe/môi trường riêng nếu dùng được dữ liệu chung. Mỗi module bật/tắt/chỉnh độc lập.

## 10. Phân loại tính năng

Trước khi làm, đánh giá: CPU, GPU, RAM/VRAM, tần suất native, số entity, nguy cơ stutter, xung đột nhiệm vụ, xung đột mod khác, lợi ích gameplay.
**LOW** – nhẹ, ưu tiên · **MEDIUM** – làm nếu tối ưu · **HIGH** – giới hạn phạm vi & tần suất · **EXTREME** – không bật mặc định.
Tính năng quá nặng → thiết kế phiên bản mô phỏng đơn giản hơn.

## 11. Chế độ hiệu năng

4 preset: **Potato** (rất nhẹ) · **Low** (AI giới hạn, bán kính nhỏ) · **Balanced** (mặc định) · **High** (chi tiết hơn, vẫn có giới hạn). Mọi giới hạn chỉnh được trong file cấu hình.

## 12. Ổn định và tương thích

Không can thiệp nhiệm vụ chính nếu không cần; tạm dừng module rủi ro khi làm nhiệm vụ / cutscene; không đổi entity nhiệm vụ; không hỏng save; không ghi đè file game gốc; khôi phục trạng thái ban đầu khi tắt module; kiểm tra Legacy/Enhanced; chỉ Story Mode.

## 13. Kiểm thử và benchmark

Đo: FPS trung bình, 1% low, frame time, thời gian script, CPU, RAM, số entity quản lý, memory leak, ổn định khi chơi lâu.
Mục tiêu cả bộ mod: lý tưởng giảm FPS ≤ 5%, chấp nhận ≤ 10%, không stutter đáng kể, không tăng bộ nhớ liên tục, không crash/treo.
Đây là **mục tiêu**, không phải giả định đã đạt. Không đạt → tối ưu, giảm độ phức tạp hoặc tắt tính năng nặng.

## 14. Yêu cầu đầu ra khi phát triển module

1. Mô tả cơ chế · 2. Đánh giá hiệu năng dự kiến · 3. Giải pháp nhẹ nhất · 4. Kiến trúc & luồng xử lý · 5. Source code hoàn chỉnh · 6. File cấu hình · 7. Xử lý lỗi · 8. Hướng dẫn cài đặt · 9. Phương pháp benchmark · 10. Giới hạn kỹ thuật.

Không bịa native/API/khả năng engine. Không khẳng định đã kiểm thử nếu chưa.

**Nguyên tắc cuối cùng: mô phỏng thông minh thay vì mô phỏng toàn diện. Không cần mô phỏng những gì người chơi không nhìn thấy, không tương tác và không chịu ảnh hưởng.**

## Phụ lục: giản lược tính năng nặng

| Tính năng nặng | Thay thế nhẹ |
|---|---|
| AI toàn thành phố | AI nâng cao quanh người chơi |
| Lịch sinh hoạt mọi NPC | Lịch sinh hoạt giả lập theo khu vực |
| Trí nhớ mọi NPC | Chỉ lưu NPC từng tương tác |
| AI giao thông toàn bản đồ | Chỉ xử lý xe gần người chơi |
| Cảnh sát điều tra phức tạp | Trạng thái + điểm nghi ngờ |
| Kinh tế toàn thành phố | Tính giá theo chu kỳ |
| Thế giới lưu trạng thái vĩnh viễn | Chỉ lưu sự kiện quan trọng |
| Hội thoại AI tạo sinh | Hội thoại dựng sẵn theo ngữ cảnh |
| Vật lý xe riêng | Handling & native gốc |
| Pathfinding tùy chỉnh | Điều hướng gốc |
| Hàng trăm sự kiện đồng thời | Tối đa 1–2 sự kiện gần người chơi |
| NPC có cuộc sống riêng hoàn chỉnh | Mô phỏng xác suất hành vi |
| Thay đổi hình thể chi tiết | Chỉ số cơ thể + model có sẵn |
