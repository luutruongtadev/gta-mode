# Đặc tả: GTA V – Next Generation Gameplay Overhaul (bản nháp)

> Do chủ repo cung cấp. **Bản nhận được bị cắt ngang ở mục 5.3** – đang chờ phần còn lại.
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

## 3. Advanced NPC AI
### 3.1 Tính cách
Nhút nhát · Can đảm · Hung hăng · Bình tĩnh · Thân thiện · Khó chịu · Tò mò · Ích kỷ · Thích giúp đỡ · Có xu hướng phạm tội. Ảnh hưởng phản ứng với người chơi và môi trường.
### 3.2 Cảm xúc và hành vi
Sợ hãi · Tức giận · Hoảng loạn · Nghi ngờ · Tò mò · Thù địch · Thân thiện · Mức độ can đảm · Tinh thần chiến đấu. Phản ứng theo tính cách, hoàn cảnh, mức nguy hiểm – không dùng một hành vi cố định.
### 3.3 Trí nhớ
Nhớ người chơi từng giúp / tấn công; tương tác tiêu cực / tích cực; đổi thái độ khi gặp lại; trí nhớ suy giảm theo thời gian. Chỉ lưu NPC quan trọng hoặc từng tương tác.
### 3.4 Phản ứng nâng cao
Tự vệ · Đầu hàng · Bỏ chạy · Cầu cứu · Gọi cảnh sát bằng hệ thống gốc · Giúp người bị thương · Nổi nóng khi va chạm giao thông · Phản ứng khi người chơi mang vũ khí · Phản ứng khi chứng kiến đánh nhau · Tò mò trước sự kiện bất thường · Phản ứng với hành vi của NPC khác.
### 3.5 Tương tác trực tiếp
Chào hỏi · Trò chuyện · Khiêu khích · Đe dọa · Xin lỗi · Cảm ơn · Hỏi thông tin · Kết thúc tương tác. Dùng hội thoại/giọng/animation có sẵn. Không AI tạo sinh/LLM.
### 3.6 Hành vi xã hội
Trò chuyện nhóm · Phản ứng nhóm · Bảo vệ bạn bè · Giúp đỡ nhau · Tụ tập quan sát sự kiện · Nghề nghiệp giả lập · Hành vi theo thời gian & khu vực · Lịch sinh hoạt giản lược. Chỉ tạo hành vi quanh người chơi.

## 4. Vehicle Trunk Inventory
Chỉ kho đồ cốp xe (không nhiên liệu, bảo dưỡng, mòn lốp, lái xe riêng).
Mở/đóng cốp · Truy cập khi đứng gần cốp · Kho riêng mỗi xe · Cất/lấy vũ khí · vật phẩm · đạn · tiền mặt · chiến lợi phẩm · Chuyển giữa kho cá nhân và cốp · Giới hạn trọng lượng · Sức chứa theo loại xe · Kiểm tra khóa xe · Lưu kho của xe quan trọng · Mất đồ khi xe bị phá hủy (tùy cấu hình).
Dùng Inventory chung. **Không dùng entity handle làm định danh lưu vĩnh viễn.**

## 5. Advanced Combat System
### 5.1 Quản lý vũ khí
Giới hạn số vũ khí mang · Phân loại chính/phụ/cận chiến · Trọng lượng · Cất trên người · Cất trong cốp · Độ bền · Kẹt súng theo xác suất · Bảo dưỡng · Điều chỉnh độ giật · Điều chỉnh tốc độ chuyển vũ khí · Đạn quản lý qua Inventory.
### 5.2 Thương tích
Đầu · Thân · Tay · Chân · Chảy máu theo thời gian · Đau · Giảm tốc độ di chuyển · Giảm ngắm bắn · Giảm khả năng chiến đấu · Bất tỉnh · Băng bó · Thuốc · Điều trị tại bệnh viện · Hồi phục theo thời gian. Chỉ dùng chỉ số + native có sẵn.
### 5.3 NPC Combat AI
Tinh thần chiến đấu · Sợ khi bị áp đảo · Đầu hàng · Rút lui · Tìm chỗ nấp · Bảo vệ đồng đội · Phản ứng khi bị thương · Đổi hành vi khi thiếu đạn · Gọi hỗ trợ trong phạm vi hợp lý · Phân biệt NPC dân thường *(bị cắt tại đây)*
