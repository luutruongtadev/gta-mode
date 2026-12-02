#!/usr/bin/env python3
"""
Vẽ bộ icon gốc cho LeonidaHud (tự vẽ bằng hình học, không lấy từ mod khác).
Vẽ ở 512px rồi thu nhỏ bằng Lanczos -> cạnh mềm, không bị răng cưa khi game hiển thị nhỏ.
Chạy: python3 tools/icons/make_leonida_icons.py   (cần Pillow) -> mods/LeonidaHud/assets/*.png
Icon màu trắng (trừ khi ghi khác): game tô màu khi vẽ.
"""
import math, os
from PIL import Image, ImageDraw, ImageFilter

BIG, OUT = 512, 128
here = os.path.dirname(os.path.abspath(__file__))
out_dir = os.path.join(here, "..", "..", "mods", "LeonidaHud", "assets")
os.makedirs(out_dir, exist_ok=True)
W = (255, 255, 255, 255)

def canvas():
    im = Image.new("RGBA", (BIG, BIG), (0, 0, 0, 0))
    return im, ImageDraw.Draw(im)

def save(im, name, size=OUT):
    im.resize((size, size), Image.LANCZOS).save(os.path.join(out_dir, name + ".png"), optimize=True)

def poly(d, pts, s=1.0, ox=0, oy=0):
    d.polygon([(ox + x * s, oy + y * s) for x, y in pts], fill=W)

def star_points(cx, cy, r1, r2, n=5, rot=-90):
    pts = []
    for i in range(n * 2):
        r = r1 if i % 2 == 0 else r2
        a = math.radians(rot + i * 180 / n)
        pts.append((cx + r * math.cos(a), cy + r * math.sin(a)))
    return pts

# --- sao truy nã (đặc + viền rỗng) và quầng sáng
im, d = canvas(); d.polygon(star_points(256, 270, 240, 100), fill=W); save(im, "star")
im, d = canvas()
d.polygon(star_points(256, 270, 240, 100), fill=W)
d.polygon(star_points(256, 270, 190, 72), fill=(0, 0, 0, 0)); save(im, "star_empty")
im = Image.new("RGBA", (BIG, BIG), (0, 0, 0, 0))
g = Image.new("L", (BIG, BIG), 0); ImageDraw.Draw(g).ellipse((96, 96, 416, 416), fill=255)
g = g.filter(ImageFilter.GaussianBlur(70)); im.putalpha(g)
im = Image.merge("RGBA", (Image.new("L", (BIG, BIG), 255),) * 3 + (g,)); save(im, "glow")

# --- hình tròn đặc (nền icon)
im, d = canvas(); d.ellipse((8, 8, 504, 504), fill=W); save(im, "circle")

# --- trạng thái nhận diện: mặt, xe, trang phục (móc áo), vũ khí
im, d = canvas(); d.ellipse((166, 60, 346, 240), fill=W); d.pieslice((70, 270, 442, 640), 180, 360, fill=W); save(im, "status_look")
im, d = canvas()
d.rounded_rectangle((40, 220, 472, 380), 50, fill=W)
d.polygon([(120, 230), (170, 120), (342, 120), (392, 230)], fill=W)
d.polygon([(185, 215), (210, 150), (302, 150), (327, 215)], fill=(0, 0, 0, 0))
d.ellipse((90, 330, 190, 430), fill=W); d.ellipse((322, 330, 422, 430), fill=W)
d.ellipse((110, 350, 170, 410), fill=(0, 0, 0, 0)); d.ellipse((342, 350, 402, 410), fill=(0, 0, 0, 0)); save(im, "status_vehicle")
im, d = canvas()
d.arc((206, 50, 306, 150), 180, 450, fill=W, width=26)
d.line([(256, 150), (256, 200)], fill=W, width=26)
d.line([(256, 200), (40, 380), (472, 380), (256, 200)], fill=W, width=30, joint="curve"); save(im, "status_outfit")

def pistol(d, s=1.0, ox=0, oy=0):
    poly(d, [(40, 150), (470, 150), (470, 230), (230, 230), (200, 420), (110, 420), (130, 230), (40, 230)], s, ox, oy)
    poly(d, [(230, 230), (290, 230), (290, 300), (230, 300)], s, ox, oy)
im, d = canvas(); pistol(d); save(im, "status_weapon")

# --- nhóm vũ khí cho vòng đổi súng
im, d = canvas()  # nắm đấm
d.rounded_rectangle((110, 150, 400, 380), 70, fill=W)
for i in range(4):
    d.rounded_rectangle((120 + i * 70, 90, 180 + i * 70, 220), 30, fill=W)
d.rounded_rectangle((60, 220, 170, 330), 40, fill=W); save(im, "w_unarmed")
im, d = canvas()  # dao
poly(d, [(60, 300), (360, 120), (440, 100), (400, 180), (130, 360)])
d.rounded_rectangle((70, 320, 190, 450), 30, fill=W); save(im, "w_melee")
im, d = canvas(); pistol(d, 0.9, 30, 30); save(im, "w_pistol")
im, d = canvas()  # tiểu liên
poly(d, [(30, 170), (480, 170), (480, 240), (330, 240), (330, 420), (270, 420), (270, 240), (200, 240), (180, 380), (110, 380), (120, 240), (30, 240)]); save(im, "w_smg")
im, d = canvas()  # súng trường
poly(d, [(10, 200), (500, 200), (500, 250), (300, 250), (290, 400), (240, 400), (250, 250), (170, 250), (150, 330), (90, 330), (100, 270), (10, 290)])
d.rectangle((150, 160, 300, 200), fill=W); save(im, "w_rifle")
im, d = canvas()  # shotgun
poly(d, [(10, 210), (500, 200), (500, 250), (200, 260), (150, 340), (60, 360), (90, 270), (10, 270)])
d.rectangle((260, 255, 400, 290), fill=W); save(im, "w_shotgun")
im, d = canvas()  # bắn tỉa (súng dài + ống ngắm)
poly(d, [(0, 230), (512, 225), (512, 260), (240, 270), (200, 350), (110, 360), (140, 275), (0, 285)])
d.rounded_rectangle((180, 160, 340, 205), 20, fill=W); d.rectangle((240, 200, 270, 230), fill=W); save(im, "w_sniper")
im, d = canvas()  # hạng nặng (ống phóng)
d.rounded_rectangle((20, 190, 492, 290), 40, fill=W)
d.rectangle((180, 290, 230, 400), fill=W); d.rectangle((300, 290, 340, 360), fill=W); save(im, "w_heavy")
im, d = canvas()  # lựu đạn
d.ellipse((120, 150, 400, 470), fill=W); d.rectangle((210, 90, 300, 160), fill=W)
d.arc((280, 60, 400, 180), 180, 360, fill=W, width=24); save(im, "w_thrown")

# --- điểm đến (banner rẽ)
im, d = canvas()
d.ellipse((126, 40, 386, 300), fill=W); d.polygon([(150, 230), (362, 230), (256, 480)], fill=W)
d.ellipse((206, 120, 306, 220), fill=(0, 0, 0, 0)); save(im, "waypoint")

# --- mũi tên chỉ đường: thẳng, trái, phải, quay đầu
def arrow(rot, name):
    im, d = canvas()
    d.rectangle((220, 200, 292, 470), fill=W)
    d.polygon([(256, 40), (430, 230), (82, 230)], fill=W)
    im.rotate(rot, resample=Image.BICUBIC).save(os.path.join(out_dir, "_tmp.png"))
    save(Image.open(os.path.join(out_dir, "_tmp.png")), name)
arrow(0, "arrow_up"); arrow(90, "arrow_left"); arrow(-90, "arrow_right"); arrow(180, "arrow_down")
os.remove(os.path.join(out_dir, "_tmp.png"))

# --- radio (loa) và nút phím (khung bo góc rỗng)
im, d = canvas()
d.rectangle((80, 190, 190, 320), fill=W); d.polygon([(190, 190), (320, 80), (320, 430), (190, 320)], fill=W)
d.arc((300, 150, 440, 360), -50, 50, fill=W, width=30); save(im, "radio")
im, d = canvas(); d.rounded_rectangle((30, 30, 482, 482), 90, outline=W, width=36); save(im, "key")
print("Xong:", len([f for f in os.listdir(out_dir) if f.endswith('.png')]), "icon ->", os.path.normpath(out_dir))

# --- BuckUp (tài khoản / ví điện tử): chữ "b" thường nghiêng + 3 vạch tốc độ bên trái (mẫu tự vẽ)
im, d = canvas()
d.rounded_rectangle((200, 50, 268, 440), 34, fill=W)            # thân chữ b
d.ellipse((210, 200, 470, 450), fill=W)                         # bụng chữ b
d.ellipse((268, 262, 408, 388), fill=(0, 0, 0, 0))              # lỗ trong
for i, (x0, y) in enumerate(((40, 120), (70, 200), (100, 280))):  # vạch tốc độ
    d.rounded_rectangle((x0, y, 185, y + 40), 20, fill=W)
im = im.transform(im.size, Image.AFFINE, (1, 0.18, -46, 0, 1, 0), resample=Image.BICUBIC)  # nghiêng sang phải
save(im, "buckup")
