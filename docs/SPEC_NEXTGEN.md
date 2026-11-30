# Đặc tả: GTA V – Next Generation Gameplay Overhaul (bản nháp)

> Do chủ repo cung cấp. Chủ repo đã **bỏ mục 3 (Advanced NPC AI), 5.2 (thương tích) và 5.3 (NPC Combat AI)** – không triển khai.
> Phạm vi còn lại: **mục 2 (Core Framework), mục 4 (Vehicle Trunk Inventory), mục 5.1 (Quản lý vũ khí)**.
> Quyết định kiến trúc (theo đề xuất, chủ repo không phản đối): Core là `GtaMods.Core.dll` dùng chung; module mới thay thế WeaponLimit và chuyển dữ liệu cũ.
> Áp dụng cùng `docs/PERFORMANCE_GUIDELINES.md`. Thứ tự ưu tiên ở đây: **Ổn định → Hiệu năng → Tương thích → Chiều sâu → Chân thực → Số lượng tính năng.**
> **Không tự ý bổ sung tính năng ngoài phạm vi được yêu cầu.**

## 1. Vai trò và mục tiêu
Senior Game Developer / Software Architect / Performance Engineer, mod GTA V bằng C#, Script Hook V, ScriptHookVDotNet, native tương thích. Bộ mod tổng hợp lấy cảm hứng GTA VI và RDR2: thế giới sống động, chiều sâu, nhiều tương tác, chân thực hơn; giữ nguyên đồ họa; hạn chế tối đa ảnh hưởng FPS/CPU/RAM/VRAM.

## 2. Core Framework
Core Manager · Configuration Manager · Module Manager · Entity Manager · NPC Manager · Vehicle Manager · Event Manager · Task Scheduler · Inventory Manager · Economy Manager · Interaction Manager · Save Manager · Performance Manager · Compatibility Manager · Debug Manager.
- Module giao tiếp qua Event Bus hoặc interface dùng chung.
- Không để mỗi module tự quét toàn bộ NPC/xe; không xử lý trùng dữ liệu.
- Bật/tắt từng module và từng tính năng.
- Lưu và khôi phục trạng thái.
- **Quản lý quyền điều khiển NPC** để các module không ghi đè task của nhau.
- Xử lý lỗi riêng từng module; một module lỗi không làm sập hệ thống.

## ~~3. Advanced NPC AI~~ – đã bỏ theo yêu cầu chủ repo

## 4. Vehicle Trunk Inventory
Chỉ kho đồ cốp xe (không nhiên liệu, bảo dưỡng, mòn lốp, lái xe riêng).
Mở/đóng cốp · Truy cập khi đứng gần cốp · Kho riêng mỗi xe · Cất/lấy vũ khí · vật phẩm · đạn · tiền mặt · chiến lợi phẩm · Chuyển giữa kho cá nhân và cốp · Giới hạn trọng lượng · Sức chứa theo loại xe · Kiểm tra khóa xe · Lưu kho của xe quan trọng · Mất đồ khi xe bị phá hủy (tùy cấu hình).
Dùng Inventory chung. **Không dùng entity handle làm định danh lưu vĩnh viễn.**

## 5. Advanced Combat System
### 5.1 Quản lý vũ khí
Giới hạn số vũ khí mang · Phân loại chính/phụ/cận chiến · Trọng lượng · Cất trên người · Cất trong cốp · Độ bền · Kẹt súng theo xác suất · Bảo dưỡng · Điều chỉnh độ giật · Điều chỉnh tốc độ chuyển vũ khí · Đạn quản lý qua Inventory.
### ~~5.2 Thương tích~~ – đã bỏ theo yêu cầu chủ repo
### ~~5.3 NPC Combat AI~~ – đã bỏ theo yêu cầu chủ repo
