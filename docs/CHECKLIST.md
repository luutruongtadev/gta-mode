# GTA V – Next Gen Mod Checklist (152 hạng mục)

> Lộ trình chung do chủ repo đề xuất. Mức: 🟢 nhẹ · 🟡 trung bình · 🔴 nặng (chỉ làm bản giản lược).
> Trạng thái: **✅ đã có code** (build được, **chưa test trong game**) · **🟨 một phần** · **⬜ chưa làm**.
> Cột "Ở đâu" ghi mod/tệp đang hiện thực. Cập nhật file này mỗi khi xong một hạng mục.

## Tổng quan

| # | Module | ✅ | 🟨 | ⬜ | Tổng |
|---|---|---|---|---|---|
| 1 | Core Framework | 5 | 5 | 0 | 10 |
| 2 | NPC AI | 2 | 2 | 6 | 10 |
| 3 | Police AI | 10 | 2 | 3 | 15 |
| 4 | Vehicle System | 1 | 1 | 18 | 20 |
| 5 | Combat System | 6 | 1 | 8 | 15 |
| 6 | Life Simulation | 0 | 0 | 10 | 10 |
| 7 | Body System | 0 | 0 | 5 | 5 |
| 8 | Inventory | 7 | 0 | 1 | 8 |
| 9 | Criminal System | 6 | 1 | 3 | 10 |
| 10 | Economy | 6 | 3 | 1 | 10 |
| 11 | Living World | 1 | 2 | 9 | 12 |
| 12 | Interaction | 0 | 0 | 7 | 7 |
| 13 | Companion | 0 | 2 | 6 | 8 |
| 14 | Phone | 3 | 2 | 0 | 5 |
| 15 | Optimization | 3 | 2 | 2 | 7 |
| | **Tổng** | **50** | **23** | **79** | **152** |

## 1. Core Framework – Nền tảng

| Hạng mục | Mức | TT | Ở đâu / ghi chú |
|---|---|---|---|
| Quản lý cấu hình chung | 🟢 | ✅ | `GtaMods.ini`, `Perf`, `Core.Features` |
| Quản lý bật/tắt module | 🟢 | ✅ | `[Modules]`, `[Features]` + menu trong game ModManager (F8): tắt có hiệu lực ngay, bật lại cần Insert |
| Quản lý NPC tập trung | 🟡 | 🟨 | `SharedScan`, `NpcControl` (quyền điều khiển), ngân sách spawn – chưa có registry NPC + phân loại nâng cao/đơn giản |
| Quản lý phương tiện tập trung | 🟡 | 🟨 | `SharedScan.Vehicles`, `VehicleId`, `Trunks` – chưa có registry xe quan trọng |
| Task Scheduler | 🟢 | 🟨 | `ModUtil.Every` (chu kỳ co giãn theo tải) – chưa có hàng đợi chia việc qua nhiều frame |
| Event Manager | 🟢 | ✅ | `Core.EventBus` (+ `ModBus` cho mod cũ) |
| Save Manager | 🟢 | ✅ | `Core.SaveManager` (debounce 15s) |
| Performance Manager | 🟢 | ✅ | `Perf` (preset, adaptive, đo ms/mod) + PerfMonitor |
| Simulation LOD | 🟡 | 🟨 | Có ở WildAnimals; `Perf.Radius/Interval` – chưa thành dịch vụ chung |
| Compatibility Manager | 🟡 | 🟨 | `ShouldPause` (nhiệm vụ/cutscene/đổi nhân vật), cờ nhường chỗ mod cũ |

## 2. NPC AI – Trí thông minh người dân

| Hạng mục | Mức | TT | Ở đâu / ghi chú |
|---|---|---|---|
| Tính cách riêng cho NPC | 🟢 | ⬜ | |
| Mức độ sợ hãi và can đảm | 🟢 | ⬜ | |
| NPC ghi nhớ người chơi | 🟡 | ⬜ | |
| NPC tự vệ khi bị tấn công | 🟢 | ⬜ | (hành vi gốc của game) |
| NPC đầu hàng khi bị đe dọa | 🟢 | ✅ | CarryInteract (chĩa súng → giơ tay / quỳ) |
| NPC nổi nóng khi va chạm xe | 🟢 | ✅ | LivelyNPC (road rage) |
| NPC giúp đỡ người bị thương | 🟡 | ⬜ | |
| NPC trò chuyện theo hoàn cảnh | 🟡 | 🟨 | LivelyNPC phím Y (phản ứng theo vũ khí / truy nã) |
| NPC phản ứng theo nhóm | 🟡 | 🟨 | LivelyNPC (xúm xem, quay phim) |
| Lịch sinh hoạt NPC theo khu vực | 🔴 | ⬜ | |

## 3. Police AI – Cảnh sát và truy nã

| Hạng mục | Mức | TT | Ở đâu / ghi chú |
|---|---|---|---|
| Hệ thống nhân chứng | 🟡 | ✅ | RealisticWanted |
| NPC gọi điện báo cảnh sát | 🟢 | ✅ | RealisticWanted (nhân chứng gọi 911, dọa được) |
| Cảnh sát đến hiện trường có độ trễ | 🟢 | 🟨 | Độ trễ ở khâu báo án; chưa có độ trễ riêng khi cảnh sát tới |
| Truy nã dựa trên hành vi bị phát hiện | 🟡 | ✅ | RealisticWanted |
| Nhận diện khuôn mặt và trang phục | 🟡 | ✅ | RealisticWanted + QuickMask |
| Nhận diện phương tiện và biển số | 🟡 | ✅ | RealisticWanted: hồ sơ lưu mẫu xe + biển số |
| Camera an ninh giả lập | 🟡 | ✅ | RealisticWanted: camera thật trong map + cửa hàng / ngân hàng, xem băng sau 45-90s |
| Hồ sơ truy nã dài hạn | 🟢 | ✅ | RealisticWanted: vùng đỏ, 1-10 ngày trong game, lưu theo nhân vật |
| Truy nã 6 sao tùy chỉnh | 🟡 | ✅ | RealisticWanted: quân đội (trong ngân sách NPC) |
| Cảnh sát tìm kiếm vị trí cuối cùng | 🔴 | ✅ | SmartPolice (phong tỏa quanh vị trí cuối – bản giản lược) |
| Đầu hàng và bắt giữ | 🟡 | ✅ | RealisticWanted (giữ H) |
| Cảnh sát tuần tra theo khu vực | 🟡 | ⬜ | |
| Kiểm tra vi phạm giao thông | 🟡 | ⬜ | |
| Phạt tiền và tạm giữ xe | 🟢 | 🟨 | Phạt khi đầu hàng; chưa tạm giữ xe |
| Hệ thống nhà tù giản lược | 🟡 | ⬜ | |

## 4. Vehicle System – Phương tiện

| Hạng mục | Mức | TT | Ở đâu / ghi chú |
|---|---|---|---|
| Vật lý xe và handling chân thực | 🟢 | ⬜ | |
| Tiêu hao nhiên liệu | 🟢 | ⬜ | |
| Đổ xăng tại trạm | 🟢 | ⬜ | |
| Nhiệt độ động cơ | 🟢 | ⬜ | |
| Hỏng động cơ | 🟢 | ⬜ | |
| Độ mòn lốp xe | 🟢 | ⬜ | |
| Độ mòn phanh | 🟢 | ⬜ | |
| Dây an toàn | 🟢 | ⬜ | |
| Đèn xi nhan | 🟢 | ⬜ | |
| Giữ tốc độ tự động | 🟢 | ⬜ | |
| Chìa khóa và khóa xe | 🟢 | 🟨 | VehicleTheft: 3 mức bảo mật, Slim Jim + máy sao chép chìa (vật phẩm trong kho đồ), mini-game, app CarScan, xưởng cửa cuốn đăng ký / bán xe (biển mới, gỡ định vị, gọi / lấy lại xe) – chưa có chìa khóa riêng từng xe |
| Kho đồ trong cốp xe | 🟡 | ✅ | TrunkInventory – chữ thao tác kiểu GTA 6 tại cốp: Loadout, đồ đạc, cất xác, phá khóa cốp (giữ E) |
| Quyền sở hữu phương tiện | 🟢 | ⬜ | |
| Bảo hiểm phương tiện | 🟢 | ⬜ | |
| Đồng hồ kilomet | 🟢 | ⬜ | |
| Bảo dưỡng định kỳ | 🟢 | ⬜ | |
| Hư hỏng từng bộ phận | 🟡 | ⬜ | |
| Sửa chữa từng bộ phận | 🟡 | ⬜ | |
| Hộp số sàn | 🟡 | ⬜ | |
| Cải thiện AI giao thông | 🔴 | ⬜ | |

## 5. Combat System – Chiến đấu

| Hạng mục | Mức | TT | Ở đâu / ghi chú |
|---|---|---|---|
| Giới hạn số vũ khí mang theo | 🟢 | ✅ | WeaponSystem |
| Trọng lượng vũ khí | 🟢 | ✅ | WeaponSystem |
| Cất vũ khí trên người | 🟡 | ✅ | WeaponSystem + kho người chơi; súng dài hiện sau lưng |
| Độ bền vũ khí | 🟢 | ✅ | WeaponSystem |
| Kẹt vũ khí | 🟢 | ✅ | WeaponSystem |
| Điều chỉnh độ giật | 🟡 | ✅ | WeaponSystem (giả lập bằng camera) |
| Thương tích theo bộ phận | 🟡 | ⬜ | |
| Chảy máu theo thời gian | 🟢 | ⬜ | |
| Đau đớn ảnh hưởng di chuyển | 🟢 | ⬜ | |
| NPC bất tỉnh | 🟡 | ⬜ | |
| NPC mất tinh thần và bỏ chạy | 🟢 | ⬜ | |
| Cải thiện AI chiến đấu | 🔴 | 🟨 | SmartPolice (cảnh sát núp, áp sát, chính xác theo sao) |
| Cải thiện ragdoll | 🟡 | ⬜ | |
| Băng bó và điều trị | 🟢 | ⬜ | |
| Hệ thống hồi phục sức khỏe | 🟢 | ⬜ | |

## 6. Life Simulation – Sinh hoạt

| Hạng mục | Mức | TT |
|---|---|---|
| Đói bụng | 🟢 | ⬜ |
| Khát nước | 🟢 | ⬜ |
| Nhu cầu ngủ | 🟢 | ⬜ |
| Mệt mỏi | 🟢 | ⬜ |
| Căng thẳng | 🟢 | ⬜ |
| Vệ sinh cá nhân | 🟢 | ⬜ |
| Nhiệt độ cơ thể | 🟢 | ⬜ |
| Nồng độ cồn | 🟢 | ⬜ |
| Tiêu hao năng lượng | 🟢 | ⬜ |
| Phát triển kỹ năng | 🟢 | ⬜ |

## 7. Body System – Cơ thể nhân vật

| Hạng mục | Mức | TT |
|---|---|---|
| Chỉ số cân nặng | 🟢 | ⬜ |
| Chỉ số cơ bắp | 🟢 | ⬜ |
| Tập gym bằng animation có sẵn | 🟡 | ⬜ |
| Chế độ ăn ảnh hưởng thể lực | 🟢 | ⬜ |
| Tóc và râu phát triển theo thời gian | 🟡 | ⬜ |

## 8. Inventory – Kho đồ

| Hạng mục | Mức | TT | Ở đâu / ghi chú |
|---|---|---|---|
| Kho đồ cá nhân | 🟢 | ✅ | `Core.Inventory` – kho `player:<nhân vật>` |
| Giới hạn trọng lượng | 🟢 | ✅ | `Container.MaxWeight` |
| Kho đồ riêng cho từng xe | 🟡 | ✅ | TrunkInventory |
| Kho đồ tại nhà | 🟢 | ✅ | TrunkInventory (tủ đồ ở nhà) |
| Nhặt và vứt vật phẩm | 🟡 | ✅ | `Core.WorldItems`: đồ rơi thành vật thể thật + mũi tên, E để nhặt; vứt từ vòng túi đồ (Backpack) |
| Vật phẩm tiêu hao | 🟢 | ⬜ | |
| Menu tương tác nhanh | 🟢 | ✅ | `shared/Radial.cs`: vòng túi đồ (giữ I), vòng phụ kiện (giữ O) |
| Chuyển vật phẩm giữa các kho | 🟢 | ✅ | `Inventory.Move/MoveStack` + kho dạng ô lưới kéo thả (người / cốp / tủ / mặt đất), tách chồng, tự sắp xếp |

## 9. Criminal System – Tội phạm

| Hạng mục | Mức | TT | Ở đâu / ghi chú |
|---|---|---|---|
| Cướp cửa hàng tự do | 🟡 | ✅ | StoreRobbery |
| Phi vụ ngẫu nhiên | 🔴 | ✅ | Jobs: lời mời ngẫu nhiên qua tin nhắn (xe chở tiền, trộm xe theo đơn, đòi nợ); BankRobbery |
| Thu thập chiến lợi phẩm | 🟢 | ✅ | Thịt, da, cá (HuntingFishing) nằm trong Inventory chung, cất được vào cốp; tiền cướp ví vào ví |
| Bán vật phẩm tại cửa hàng | 🟢 | ✅ | HuntingFishing (thịt, da, cá); Valuables (tiệm cầm đồ, tiệm vàng); Business (chợ đầu mối) |
| Thị trường ngầm giả lập | 🟢 | ✅ | Valuables: tay buôn chợ đen (hẹn đêm, cảnh sát chìm, bẫy cướp), đồ "nóng" |
| Danh tiếng với băng nhóm | 🟢 | ⬜ | |
| Lãnh thổ băng nhóm | 🟡 | ⬜ | |
| Xung đột băng nhóm tự phát | 🟡 | ⬜ | |
| Nhiệm vụ tội phạm ngẫu nhiên | 🟡 | ✅ | Jobs |
| Hậu quả khi thất bại | 🟢 | 🟨 | StoreRobbery (báo động, thu ngân phản kháng), bị bắt / phạt |

## 10. Economy – Kinh tế

| Hạng mục | Mức | TT | Ở đâu / ghi chú |
|---|---|---|---|
| Tài khoản ngân hàng | 🟢 | ✅ | Economy |
| Tiền mặt riêng biệt | 🟢 | ✅ | Economy |
| Giá hàng hóa theo chu kỳ | 🟢 | ✅ | Business: giá sỉ theo tuần, chu kỳ kinh tế 2 tuần, sự kiện tuần (hiện ra trong thành phố) |
| Hệ thống vay nợ | 🟢 | 🟨 | Business: vay vốn kinh doanh, lãi ngày, người đòi nợ tới tận nơi – chưa có vay cá nhân |
| Thuê nhà và trả tiền định kỳ | 🟢 | ⬜ | |
| Sở hữu bất động sản | 🟡 | 🟨 | Business: mua cơ sở kinh doanh, chung cư cho thuê (chưa có nhà ở cho bản thân) |
| Quản lý doanh nghiệp | 🟡 | ✅ | Business: cửa hàng, nhà hàng, bar, cho thuê nhà (người thuê NPC), xưởng xe (thợ NPC) |
| Công việc kiếm tiền | 🟡 | 🟨 | XeOm (xe ôm công nghệ: chở khách, giao đồ ăn, chấm sao), SmartPhone (giao hàng), HuntingFishing |
| Chi phí sinh hoạt | 🟢 | ✅ | Economy |
| Hàng hóa và tồn kho cửa hàng | 🟢 | ✅ | Business: tồn kho, nhập hàng, tự nhập |

## 11. Living World – Thế giới sống động

| Hạng mục | Mức | TT | Ở đâu / ghi chú |
|---|---|---|---|
| Sự kiện ngẫu nhiên theo khu vực | 🟡 | 🟨 | Business: lễ hội, mùa giải, du lịch, cướp, ẩu đả, đối thủ quanh cơ sở của bạn |
| Tai nạn giao thông ngẫu nhiên | 🟡 | ⬜ | |
| Xe cứu thương phản ứng sự kiện | 🟡 | 🟨 | LivelyNPC (gọi cứu thương khi có xác người) |
| Cứu hỏa phản ứng sự kiện | 🟡 | ⬜ | |
| Mật độ dân cư theo giờ | 🟡 | ⬜ | |
| Giao thông giờ cao điểm | 🟡 | ⬜ | |
| NPC tìm chỗ trú mưa | 🟡 | ⬜ | |
| Cửa hàng đóng mở theo giờ | 🟢 | ⬜ | |
| Cuộc sống về đêm | 🟡 | ⬜ | |
| Công trường và đường bị chặn | 🟡 | ⬜ | |
| Hành vi động vật | 🟡 | ✅ | WildAnimals; thú cưng nuôi được (Pets) |
| Lưu trạng thái sự kiện quan trọng | 🟡 | ⬜ | |

## 12. Interaction – Tương tác môi trường

| Hạng mục | Mức | TT |
|---|---|---|
| Ngồi ghế | 🟢 | ⬜ |
| Nằm giường và ngủ | 🟢 | ⬜ |
| Ăn uống bằng animation gốc | 🟢 | ⬜ |
| Sử dụng máy bán hàng | 🟢 | ⬜ |
| Tương tác với đồ vật | 🟡 | ⬜ |
| Mở rộng nội thất có sẵn | 🟡 | ⬜ |
| Sử dụng đồ đạc trong nhà | 🟡 | ⬜ |

## 13. Companion – Đồng đội và tình cảm

| Hạng mục | Mức | TT | Ở đâu / ghi chú |
|---|---|---|---|
| NPC đồng hành | 🟡 | 🟨 | SmartPhone (gọi đồng bọn) |
| Ra lệnh cho đồng đội | 🟡 | ⬜ | |
| Chỉ số tình cảm | 🟢 | ⬜ | |
| Chỉ số tin tưởng | 🟢 | ⬜ | |
| Đi chơi cùng đồng đội | 🟡 | ⬜ | |
| Đồng đội hỗ trợ chiến đấu | 🟡 | 🟨 | SmartPhone (đồng bọn chiến đấu cùng) |
| Đồng đội phản ứng với hành vi người chơi | 🟡 | ⬜ | |
| Phối hợp hai nhân vật | 🔴 | ⬜ | |

## 14. Phone – Điện thoại và mạng xã hội

| Hạng mục | Mức | TT | Ở đâu / ghi chú |
|---|---|---|---|
| Ứng dụng quản lý phương tiện | 🟢 | 🟨 | SmartPhone (gọi xe cá nhân) |
| Ứng dụng ngân hàng | 🟢 | ✅ | App BuckUp (Economy) trong điện thoại F2: tài khoản chính + tiết kiệm có lãi, lịch sử 30 giao dịch, gửi / nhận tiền giữa 3 nhân vật |
| Tin nhắn NPC theo sự kiện | 🟢 | ✅ | Hộp thư điện thoại: ông trùm (phi vụ), Grab, MXH |
| Giao diện HUD kiểu GTA 6 | 🟡 | 🟨 | LeonidaHud: sao + icon nhận diện, súng, vòng súng, radio, banner rẽ (tiền / xe dùng HUD gốc). Radar bo góc / tròn, nhà hồng, icon pastel: công cụ LeonidaMapTool + hướng dẫn OpenIV (chưa kiểm chứng trong game) |
| Mạng xã hội giả lập | 🟡 | ✅ | Social: NPC quay clip thật (dọa xóa được), tự quay clip dọc chấm độ hot, LIVE có chat + donate, reels toàn màn hình (máy quay tới nơi quay clip), fan xin chụp ảnh, người lạ nhận ra gọi cảnh sát, tai tiếng, tài trợ |
| Tin tức phản ánh hành động người chơi | 🟢 | 🟨 | Bảng tin MXH đăng clip về việc bạn làm (chưa có kênh tin tức riêng) |

## 15. Optimization – Kiểm thử và tối ưu

| Hạng mục | Mức | TT | Ở đâu / ghi chú |
|---|---|---|---|
| Preset Potato/Low/Balanced/High | 🟢 | ✅ | `Perf` + `GtaMods.ini` (đúng bảng cấu hình đề xuất) |
| Tự giảm tải khi frame time tăng | 🟡 | ✅ | `Perf` (Normal/Stressed/Critical, hysteresis) |
| Giới hạn entity toàn bộ dự án | 🟢 | ✅ | Ngân sách NPC spawn chung |
| Kiểm tra memory leak | 🟢 | 🟨 | PerfMonitor báo bộ nhớ managed – **chưa chạy thử trên máy thật** |
| Kiểm tra xung đột nhiệm vụ | 🟡 | 🟨 | Mod tự dừng khi làm nhiệm vụ / cutscene; không xóa xe cá nhân / entity nhiệm vụ; `check-safety.sh` + test ghi file chạy trong CI – **chưa kiểm thử trong game** |
| Benchmark FPS và 1% Low | 🟢 | ⬜ | Đã có công cụ (Shift+F11) nhưng **chưa có kết quả đo thật** |
| Kiểm tra chơi dài hạn và reload | 🟢 | ⬜ | Cần chơi thử trên máy có GTA V |

## Thứ tự triển khai

| GĐ | Module | Ưu tiên |
|---|---|---|
| 1 | Core Framework | Bắt buộc |
| 2 | Inventory | Rất cao |
| 3 | Vehicle System | Rất cao |
| 4 | Combat System | Rất cao |
| 5 | Police AI | Rất cao |
| 6 | NPC AI | Rất cao |
| 7 | Life Simulation | Cao |
| 8 | Living World | Cao |
| 9 | Interaction | Cao |
| 10 | Criminal System | Cao |
| 11 | Economy | Trung bình |
| 12 | Companion | Trung bình |
| 13 | Phone | Trung bình |
| 14 | Body System | Trung bình |
| 15 | Kiểm thử tổng thể | Bắt buộc |

Tối ưu và kiểm thử làm xuyên suốt mọi giai đoạn. Mỗi giai đoạn: phát triển → kiểm thử ổn định → mới tích hợp.

## Không làm / tắt mặc định

| Không nên làm | Thay thế bằng |
|---|---|
| AI toàn bản đồ | AI quanh người chơi |
| Tăng hàng trăm NPC | Cải thiện hành vi NPC gốc |
| AI tạo sinh cho NPC | Hội thoại theo ngữ cảnh |
| Mô phỏng kinh tế thời gian thực | Cập nhật theo chu kỳ |
| Mở toàn bộ nội thất | Tận dụng nội thất có sẵn |
| Thay đổi hình thể bằng model phức tạp | Chỉ số cơ bắp, cân nặng |
| Vật lý phá hủy công trình | Vật lý gốc |
| Pathfinding riêng | Native GTA 5 |
| Mô phỏng mọi phương tiện | Chỉ mô phỏng xe quan trọng |
| Lưu trạng thái mọi NPC | Chỉ lưu NPC quan trọng |
| Thay thế toàn bộ animation | Tái sử dụng animation gốc |
