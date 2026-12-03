# 검역 카드 / 관리자 카드: 18 × 11.5cm, 두께 5mm (게임에서 잘 보이게 실제 카드보다 큼). 앞면 = +Z(위)
# 실행 전에 CARD = "QuarantineCard" 또는 "AdminCard"
exec(open("C:/Team-Cosmos/ArtSource/MissionItems/vl_items.py", encoding="utf-8").read(), globals())
import random
kind = CARD
begin(kind)
Q = kind == "QuarantineCard"

W, D, T = 0.18, 0.115, 0.005
top = T + 0.0002      # 인쇄 1층
top2 = T + 0.0004     # 인쇄 2층

if Q:
    body = surface("Card_Q_Body", (0.8, 0.81, 0.78), rough=0.42, wear=0.18, under=(0.55, 0.55, 0.53), under_metal=0.0,
                   under_rough=0.6, grime=0.65, scratch=0.55, bump=0.08, noise_scale=60)
    band = surface("Card_Q_Hazard", (0.95, 0.68, 0.04), rough=0.45, grime=0.4, bump=0.0, hazard=((0.02, 0.02, 0.02), 0.0045))
    accent = ink("Card_Q_Red", (0.62, 0.05, 0.03), 0.45)
    led = glow("Card_Q_Led", (1.0, 0.12, 0.05), 6.0)
    txt = ink("Card_Q_Ink", (0.03, 0.03, 0.035), 0.5)
    sub = ink("Card_Q_Ink2", (0.25, 0.26, 0.27), 0.5)
else:
    body = surface("Card_A_Body", (0.03, 0.065, 0.16), rough=0.33, wear=0.2, under=(0.12, 0.14, 0.2), under_metal=0.0,
                   under_rough=0.55, grime=0.55, scratch=0.6, bump=0.08, noise_scale=60)
    band = surface("Card_A_Band", (0.74, 0.76, 0.8), rough=0.3, metal=0.7, grime=0.35, scratch=0.5, brushed=True)
    accent = ink("Card_A_Cyan", (0.1, 0.62, 0.78), 0.4)
    led = glow("Card_A_Led", (0.1, 0.85, 1.0), 6.0)
    txt = ink("Card_A_Ink", (0.86, 0.88, 0.9), 0.45)
    sub = ink("Card_A_Ink2", (0.5, 0.56, 0.66), 0.5)
gold = surface("Card_Gold", (0.95, 0.72, 0.36), rough=0.3, metal=0.75, grime=0.3, scratch=0.4)
dark = ink("Card_Dark", (0.025, 0.025, 0.03), 0.6)

# 몸통 + 목걸이 구멍
card = rbox("Card", W, D, T, 0.009, loc=(0, 0, T / 2), mat=body, bev=0.0011, seg=2, n=8)
slot = rbox("Slot Cut", 0.0045, 0.024, T * 3, 0.002, loc=(-0.0805, 0, T / 2))
boolean(card, slot)

# 머리 띠
flat("Header", rr_pts(0.158, 0.013, 0.002), loc=(0.006, 0.043, top), mat=band)
# 제목
if Q:
    text("Title", "QUARANTINE", 0.0145, loc=(-0.066, 0.025, top), mat=txt, align='LEFT', spacing=1.05)
    text("Sub", "CARGO ACCESS  ·  LEVEL 2", 0.0062, loc=(-0.066, 0.0125, top), mat=sub, align='LEFT', spacing=1.1)
else:
    text("Title", "ADMINISTRATOR", 0.0128, loc=(-0.066, 0.025, top), mat=txt, align='LEFT', spacing=1.05)
    text("Sub", "BRIDGE  ·  SECURITY OVERRIDE", 0.0062, loc=(-0.066, 0.0125, top), mat=sub, align='LEFT', spacing=1.1)

# IC 칩 (살짝 튀어나옴) + 접점 무늬
box("Chip", (0.024, 0.019, 0.0006), loc=(-0.053, -0.014, T + 0.0003), mat=gold, bev=0.0002, seg=1)
for i, (w, d, x, y) in enumerate([(0.0005, 0.019, -0.0595, -0.014), (0.0005, 0.019, -0.0465, -0.014),
                                   (0.0115, 0.0005, -0.0595 + 0.006, -0.0075), (0.0115, 0.0005, -0.0595 + 0.006, -0.014),
                                   (0.0115, 0.0005, -0.0595 + 0.006, -0.0205), (0.0115, 0.0005, -0.0465 - 0.006, -0.0075),
                                   (0.0115, 0.0005, -0.0465 - 0.006, -0.014), (0.0115, 0.0005, -0.0465 - 0.006, -0.0205),
                                   (0.007, 0.007, -0.053, -0.014)]):
    flat("ChipLine %d" % i, rect(w, d), loc=(x, y, T + 0.0006 + 0.0002), mat=dark)

# 표지 (오른쪽)
ex, ey = 0.055, -0.014
if Q:
    decal(lathe("Emblem Ring", [(0.0155, 0), (0.0195, 0)], loc=(ex, ey, top), mat=accent, n=64))
    text("Emblem Q", "Q7", 0.017, loc=(ex, ey - 0.0005, top), mat=accent)
    for a in (45, 135, 225, 315):
        r = math.radians(a)
        flat("Tick %d" % a, rect(0.006, 0.0016), loc=(ex + math.cos(r) * 0.0225, ey + math.sin(r) * 0.0225, top),
             rot=(0, 0, a), mat=accent)
else:
    hexo = [(math.cos(math.radians(30 + 60 * i)) * 0.02, math.sin(math.radians(30 + 60 * i)) * 0.02) for i in range(6)]
    hexi = [(math.cos(math.radians(30 + 60 * i)) * 0.0165, math.sin(math.radians(30 + 60 * i)) * 0.0165) for i in range(6)]
    for i in range(6):
        j = (i + 1) % 6
        flat("Hex %d" % i, [hexi[i], hexo[i], hexo[j], hexi[j]], loc=(ex, ey, top), mat=accent)
    text("Emblem A", "A", 0.019, loc=(ex, ey - 0.0005, top), mat=accent)

# 아이디·바코드
text("ID", ("ID 0429-K  ·  CARGO DIV." if Q else "ID 0001-A  ·  COMMAND"), 0.0052, loc=(-0.076, -0.043, top),
     mat=sub, align='LEFT', spacing=1.08)
random.seed(7 if Q else 11)
x = 0.018
i = 0
while x < 0.077:
    w = random.choice((0.0006, 0.0006, 0.0011, 0.0017))
    flat("Bar %d" % i, rect(w, 0.011), loc=(x + w / 2, -0.041, top), mat=txt if not Q else dark)
    x += w + random.choice((0.0007, 0.0007, 0.0012))
    i += 1
text("BarNo", ("04 2917 0429 K" if Q else "00 0001 7731 A"), 0.0036, loc=(0.0475, -0.0505, top), mat=sub, spacing=1.15)

# 상태 등
lathe("Led", [(0, T), (0.0028, T), (0.0028, T + 0.0004), (0.002, T + 0.0009), (0, T + 0.001)], loc=(0.077, 0.025, 0),
      mat=led, n=24)
flat("Led Ring", [(math.cos(2 * math.pi * k / 24) * 0.0042, math.sin(2 * math.pi * k / 24) * 0.0042) for k in range(24)],
     loc=(0.077, 0.025, top), mat=dark)

# 뒷면 (-Z): 자기띠 + 안내 문구
flat("Mag Stripe", rect(0.172, 0.016), loc=(0, 0.03, -0.0002), rot=(180, 0, 0), mat=dark)
text("Back Note", "IF FOUND, RETURN TO SECURITY OFFICE", 0.005, loc=(0, -0.012, -0.0002), rot=(180, 0, 0), mat=sub)
text("Back Note 2", "KESTREL ORBITAL  ·  DECK 2", 0.0046, loc=(0, -0.022, -0.0002), rot=(180, 0, 0), mat=sub)
