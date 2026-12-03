# 절단기: 무선 원형 절단기. 길이 약 43cm(X), 높이 약 21cm. 날은 -Y 쪽 XZ 평면.
exec(open("C:/Team-Cosmos/ArtSource/MissionItems/vl_items.py", encoding="utf-8").read(), globals())
begin("Cutter")

orange = surface("Cut_Orange", (0.85, 0.3, 0.035), rough=0.42, wear=0.45, under=(0.45, 0.45, 0.47), grime=0.75,
                 scratch=0.55, bump=0.12)
black = surface("Cut_Black", (0.032, 0.034, 0.038), rough=0.55, wear=0.3, under=(0.13, 0.13, 0.14), under_metal=0.0,
                under_rough=0.7, grime=0.6, scratch=0.45)
rubber = surface("Cut_Rubber", (0.02, 0.02, 0.022), rough=0.85, grime=0.5, bump=0.35, noise_scale=150)
steel = surface("Cut_Steel", (0.72, 0.73, 0.75), rough=0.24, metal=0.95, grime=0.4, scratch=0.85, brushed=True)
alu = surface("Cut_Alu", (0.6, 0.62, 0.64), rough=0.38, metal=0.85, grime=0.7, scratch=0.6, brushed=True)
dmetal = surface("Cut_DarkMetal", (0.13, 0.13, 0.14), rough=0.4, metal=0.9, grime=0.6, scratch=0.5)
red = surface("Cut_Red", (0.62, 0.04, 0.03), rough=0.45, grime=0.4, wear=0.2, under=(0.3, 0.3, 0.3), under_metal=0.0)
led = glow("Cut_Led", (0.2, 1.0, 0.35), 5.0)
white = ink("Cut_White", (0.86, 0.86, 0.83))
blk = ink("Cut_Ink", (0.02, 0.02, 0.02))
yel = ink("Cut_Yellow", (0.95, 0.68, 0.05))
hazard = surface("Cut_Hazard", (0.95, 0.68, 0.04), rough=0.45, grime=0.5, bump=0.0, hazard=((0.02, 0.02, 0.02), 0.005))

BX, BY, BZ, BR = 0.115, -0.040, 0.112, 0.092

# 바닥판 (날이 지나가는 홈)
shoe = box("Shoe", (0.42, 0.115, 0.006), loc=(-0.01, -0.0025, 0.003), mat=alu, bev=0.0015)
boolean(shoe, box("Shoe Slot", (0.17, 0.009, 0.03), loc=(0.12, BY, 0.003)))
for i in range(5):   # 앞쪽 눈금
    flat("Shoe Mark %d" % i, rect(0.0008, 0.012), loc=(0.17 + i * 0.006, -0.052, 0.0062), mat=blk)

# 몸통
box("Lower Housing", (0.17, 0.066, 0.032), loc=(0.02, 0.012, 0.022), mat=black, bev=0.006, seg=2)
body = box("Body", (0.2, 0.07, 0.1), loc=(0.02, 0.012, 0.085), mat=orange, bev=0.014, seg=3)
for i in range(5):   # 뒤쪽(+Y) 통풍구
    boolean(body, box("Vent %d" % i, (0.005, 0.02, 0.032), loc=(-0.055 + i * 0.012, 0.047, 0.09)))
box("Vent Back", (0.062, 0.004, 0.036), loc=(-0.031, 0.04, 0.09), mat=dmetal, bev=0.0)

# 모터 (Y축) + 냉각 핀
cyl("Motor", 0.048, 0.095, loc=(BX, 0.0275, BZ), rot=(90, 0, 0), mat=dmetal, n=48, bev=0.004)
for i in range(6):
    cyl("Fin %d" % i, 0.0535, 0.0028, loc=(BX, 0.036 + i * 0.0068, BZ), rot=(90, 0, 0), mat=dmetal, n=48, bev=0.0008)
cyl("Motor Cap", 0.046, 0.012, loc=(BX, 0.078, BZ), rot=(90, 0, 0), mat=orange, n=48, bev=0.005, seg=3)
cyl("Brush Cap A", 0.008, 0.01, loc=(BX, 0.06, BZ + 0.052), mat=black, n=20, bev=0.002)
cyl("Brush Cap B", 0.008, 0.01, loc=(BX, 0.06, BZ - 0.052), mat=black, n=20, bev=0.002)

# 날
N = 40
pts = []
for i in range(N):
    a0 = 2 * math.pi * i / N
    st = 2 * math.pi / N
    for r, f in ((BR - 0.006, 0.0), (BR, 0.55), (BR - 0.001, 0.75)):
        a = a0 + st * f
        pts.append((math.cos(a) * r, math.sin(a) * r))
blade = prism("Blade", pts, 0.0022, loc=(BX, BY, BZ), rot=(90, 0, 0), mat=steel)
boolean(blade, cyl("Arbor Hole", 0.011, 0.02, loc=(BX, BY, BZ), rot=(90, 0, 0), n=24))
for k in range(4):
    a = math.radians(20 + 90 * k)
    boolean(blade, box("Blade Slot %d" % k, (0.02, 0.03, 0.0014),
                       loc=(BX + math.cos(a) * 0.066, BY, BZ + math.sin(a) * 0.066), rot=(0, -math.degrees(a), 0)))
cyl("Washer", 0.018, 0.0025, loc=(BX, BY - 0.0022, BZ), rot=(90, 0, 0), mat=steel, n=40, bev=0.0006)
prism("Arbor Nut", [(math.cos(math.radians(60 * i)) * 0.011, math.sin(math.radians(60 * i)) * 0.011) for i in range(6)],
      0.007, loc=(BX, BY - 0.006, BZ), rot=(90, 0, 0), mat=steel, bev=0.001)
text("Blade Text", "CARBIDE 184  ·  40T", 0.0068, loc=(BX, BY - 0.0014, BZ - 0.052), rot=(90, 0, 0), mat=blk, spacing=1.1)
text("Blade Rpm", "MAX 6200 RPM", 0.0052, loc=(BX, BY - 0.0014, BZ - 0.062), rot=(90, 0, 0), mat=blk, spacing=1.1)

# 날 덮개 (위쪽 반)
gp = [(0.04, 0.011), (0.04, 0.014), (0.104, 0.014), (0.104, -0.014), (0.06, -0.014), (0.06, -0.011), (0.1, -0.011),
      (0.1, 0.011), (0.04, 0.011)]
guard = lathe("Guard", gp, loc=(BX, BY, BZ), rot=(90, 0, 0), mat=orange, n=64, bev=0.0015)
boolean(guard, box("Guard Cut", (0.3, 0.1, 0.2), loc=(BX, BY, BZ - 0.022 - 0.1)))
# 덮개 앞 가장자리 경고 줄 (호)
arc = []
a0, a1, segs = math.radians(-12), math.radians(192), 40
for i in range(segs):
    for r1, r2 in ((0.093, 0.103),):
        t0 = a0 + (a1 - a0) * i / segs
        t1 = a0 + (a1 - a0) * (i + 1) / segs
        flat("Guard Hz %d" % i, [(math.cos(t0) * r1, math.sin(t0) * r1), (math.cos(t0) * r2, math.sin(t0) * r2),
                                 (math.cos(t1) * r2, math.sin(t1) * r2), (math.cos(t1) * r1, math.sin(t1) * r1)],
             loc=(BX, BY - 0.0142, BZ), rot=(90, 0, 0), mat=hazard)
flat("Warn Plate", rr_pts(0.034, 0.024, 0.003), loc=(BX - 0.052, BY - 0.0142, BZ + 0.045), rot=(90, 0, -0), mat=yel)
text("Warn Text", "! KEEP HANDS CLEAR", 0.0032, loc=(BX - 0.052, BY - 0.0144, BZ + 0.045), rot=(90, 0, 0), mat=blk)
# 회전 방향 화살표
arrow = [(-0.008, -0.002), (0.004, -0.002), (0.004, -0.005), (0.01, 0.0), (0.004, 0.005), (0.004, 0.002), (-0.008, 0.002)]
flat("Arrow", arrow, loc=(BX + 0.045, BY - 0.0142, BZ + 0.052), rot=(90, 0, -35), mat=white)
# 덮개 손잡이 레버
box("Depth Lever", (0.012, 0.01, 0.045), loc=(BX - 0.075, BY + 0.016, BZ - 0.01), rot=(0, 25, 0), mat=red, bev=0.003)

# 뒤 손잡이 (D자)
tube_path("Rear Handle", [(-0.055, 0.012, 0.128), (-0.072, 0.012, 0.172), (-0.09, 0.012, 0.18), (-0.15, 0.012, 0.18),
                          (-0.19, 0.012, 0.165), (-0.207, 0.012, 0.125), (-0.205, 0.012, 0.07)], 0.0135, mat=black, n=16)
cyl("Grip", 0.0172, 0.064, loc=(-0.12, 0.012, 0.1795), rot=(0, 90, 0), mat=rubber, n=32, bev=0.005, seg=3)
for i in range(6):
    torus("Grip Ridge %d" % i, 0.0172, 0.0016, loc=(-0.146 + i * 0.0105, 0.012, 0.1795), rot=(0, 90, 0), mat=rubber,
          n1=28, n2=6)
box("Trigger", (0.03, 0.011, 0.016), loc=(-0.106, 0.012, 0.159), rot=(0, -10, 0), mat=red, bev=0.003)
cyl("Lock Button", 0.0045, 0.008, loc=(-0.085, -0.002, 0.172), rot=(90, 0, 0), mat=red, n=16, bev=0.0015)

# 앞 손잡이 (버섯 모양)
lathe("Front Knob", [(0.0, 0.133), (0.011, 0.133), (0.011, 0.158), (0.019, 0.163), (0.021, 0.172), (0.016, 0.18),
                     (0.0, 0.181)], loc=(0.035, 0.012, 0.0), mat=rubber, n=32, bev=0.0)

# 배터리 팩
bat = rbox("Battery", 0.1, 0.074, 0.058, 0.008, loc=(-0.168, 0.012, 0.036), mat=black, bev=0.004, seg=2)
box("Battery Band", (0.101, 0.075, 0.008), loc=(-0.168, 0.012, 0.058), mat=orange, bev=0.002)
box("Release", (0.022, 0.03, 0.006), loc=(-0.2, 0.012, 0.066), mat=orange, bev=0.002)
for i in range(4):
    box("Charge %d" % i, (0.0012, 0.006, 0.0032), loc=(-0.2186, -0.0075 + i * 0.0085 + 0.002, 0.04),
        mat=led if i < 3 else black, bev=0.0)
text("Bat Volt", "36V  5.0Ah", 0.008, loc=(-0.168, 0.012 - 0.0372, 0.036), rot=(90, 0, 0), mat=white)
text("Bat Name", "VL POWER", 0.006, loc=(-0.168, 0.012 - 0.0372, 0.024), rot=(90, 0, 0), mat=white)

# 몸통 앞(-Y) 글자
text("Name", "CUT-90", 0.017, loc=(-0.028, -0.0232, 0.098), rot=(90, 0, 0), mat=white, spacing=1.05)
text("Name Sub", "HEAVY DUTY CUTTER", 0.0058, loc=(-0.028, -0.0232, 0.08), rot=(90, 0, 0), mat=white, spacing=1.15)
flat("Name Line", rect(0.07, 0.0016), loc=(-0.028, -0.0232, 0.087), rot=(90, 0, 0), mat=white)
