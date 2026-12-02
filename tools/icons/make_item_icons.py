#!/usr/bin/env python3
"""
Vẽ icon vật phẩm cho kho đồ dạng lưới / vòng túi đồ (tự vẽ bằng hình học, không lấy ảnh của mod khác hay của game).
Dùng khi game không có sẵn ảnh cho món đó (ảnh có sẵn của game được ưu tiên, xem shared/ItemIcons.cs).
Chạy: python3 tools/icons/make_item_icons.py  (cần Pillow) -> shared/items/*.png
Icon màu trắng, nền trong suốt. Muốn dùng ảnh thật: thay file PNG cùng tên trong scripts\\GtaModsItems\\.
"""
import os, shutil
from PIL import Image, ImageDraw

BIG, OUT = 512, 128
here = os.path.dirname(os.path.abspath(__file__))
root = os.path.join(here, "..", "..")
out_dir = os.path.join(root, "shared", "items")
os.makedirs(out_dir, exist_ok=True)
W, T = (255, 255, 255, 255), (0, 0, 0, 0)

def canvas():
    im = Image.new("RGBA", (BIG, BIG), T)
    return im, ImageDraw.Draw(im)

def save(im, name):
    im.resize((OUT, OUT), Image.LANCZOS).save(os.path.join(out_dir, name + ".png"), optimize=True)

# tiền: hai tờ tiền chồng lệch, giữa có hình tròn rỗng
im, d = canvas()
d.rounded_rectangle((60, 120, 420, 320), 24, fill=W)
d.rounded_rectangle((92, 192, 452, 392), 24, fill=T)
d.rounded_rectangle((100, 200, 444, 384), 18, fill=W)
d.ellipse((222, 242, 322, 342), fill=T)
d.ellipse((246, 266, 298, 318), fill=W)
save(im, "cash")

# đồ giá trị: viên kim cương
im, d = canvas()
d.polygon([(130, 150), (382, 150), (460, 230), (256, 450), (52, 230)], fill=W)
d.line([(52, 230), (460, 230)], fill=T, width=14)
d.line([(180, 150), (150, 230), (256, 450)], fill=T, width=12)
d.line([(332, 150), (362, 230), (256, 450)], fill=T, width=12)
save(im, "valuable")

# thịt: miếng bít tết có xương tròn
im, d = canvas()
d.ellipse((60, 110, 460, 410), fill=W)
d.ellipse((300, 140, 440, 260), fill=T)
d.ellipse((330, 165, 410, 235), fill=W)
d.ellipse((120, 250, 280, 360), fill=T)
d.ellipse((140, 268, 262, 344), fill=W)
save(im, "meat")

# cá: thân bầu dục, đuôi tam giác, mắt
im, d = canvas()
d.ellipse((60, 160, 380, 352), fill=W)
d.polygon([(350, 256), (470, 150), (470, 362)], fill=W)
d.ellipse((120, 220, 160, 260), fill=T)
d.arc((190, 180, 300, 330), 120, 240, fill=T, width=12)
save(im, "fish")

# da thú: tấm da căng
im, d = canvas()
d.polygon([(256, 40), (330, 120), (450, 100), (400, 230), (470, 330), (350, 360), (300, 470),
           (256, 400), (212, 470), (162, 360), (42, 330), (112, 230), (62, 100), (182, 120)], fill=W)
save(im, "pelt")

# túi / balo: thân bo góc, quai trên, túi trước
im, d = canvas()
d.arc((170, 30, 342, 190), 180, 360, fill=W, width=34)
d.rounded_rectangle((100, 110, 412, 480), 70, fill=W)
d.rounded_rectangle((160, 290, 352, 430), 30, fill=T)
d.rounded_rectangle((178, 308, 334, 412), 20, fill=W)
d.line([(160, 350), (352, 350)], fill=T, width=12)
save(im, "bag")

# đạn: ba viên đạn đứng
im, d = canvas()
for x in (110, 220, 330):
    d.rectangle((x, 230, x + 72, 470), fill=W)
    d.pieslice((x, 110, x + 72, 350), 180, 360, fill=W)
    d.rectangle((x - 6, 400, x + 78, 416), fill=T)
save(im, "ammo")

# Slim Jim: thanh dẹt dài, đầu dưới có móc
im, d = canvas()
d.polygon([(330, 40), (380, 60), (210, 420), (160, 400)], fill=W)
d.polygon([(160, 400), (210, 420), (180, 480), (100, 470), (110, 430), (160, 440)], fill=W)
d.rounded_rectangle((300, 30, 400, 110), 20, fill=W)
save(im, "slimjim")

# máy sao chép chìa: thiết bị cầm tay có màn hình và ăng-ten
im, d = canvas()
d.rounded_rectangle((140, 140, 372, 480), 40, fill=W)
d.rounded_rectangle((176, 180, 336, 300), 14, fill=T)
d.rectangle((300, 40, 330, 150), fill=W)
d.ellipse((290, 20, 340, 70), fill=W)
for cx in (206, 256, 306):
    d.ellipse((cx - 20, 350, cx + 20, 390), fill=T)
d.rectangle((196, 420, 316, 440), fill=T)
save(im, "keycloner")

# đồ khác: hộp các-tông
im, d = canvas()
d.polygon([(256, 60), (460, 160), (256, 260), (52, 160)], fill=W)
d.polygon([(52, 190), (240, 284), (240, 470), (52, 376)], fill=W)
d.polygon([(272, 284), (460, 190), (460, 376), (272, 470)], fill=W)
d.line([(154, 110), (358, 210)], fill=T, width=14)
save(im, "box")

# súng theo nhóm: dùng lại icon tự vẽ của LeonidaHud
for n in ("w_pistol", "w_smg", "w_rifle", "w_shotgun", "w_sniper", "w_heavy", "w_thrown", "w_melee"):
    shutil.copyfile(os.path.join(root, "mods", "LeonidaHud", "assets", n + ".png"), os.path.join(out_dir, n + ".png"))
print("Da ve icon vao", os.path.normpath(out_dir))
