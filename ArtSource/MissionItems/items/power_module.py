# 전력 모듈: 약 42 × 30 × 30cm 무거운 상자. 앞 = -Y (계기판), 뒤 = +Y (큰 연결 단자)
exec(open("C:/Team-Cosmos/ArtSource/MissionItems/vl_items.py", encoding="utf-8").read(), globals())
begin("PowerModule")

gun = surface("PM_Case", (0.085, 0.095, 0.105), rough=0.48, wear=0.4, under=(0.5, 0.5, 0.52), grime=0.75, scratch=0.6,
              bump=0.12)
yel = surface("PM_Yellow", (0.9, 0.62, 0.04), rough=0.45, wear=0.55, under=(0.45, 0.45, 0.47), grime=0.8, scratch=0.6)
steel = surface("PM_Steel", (0.62, 0.63, 0.65), rough=0.3, metal=0.9, grime=0.55, scratch=0.7, brushed=True)
dmetal = surface("PM_DarkMetal", (0.11, 0.11, 0.12), rough=0.42, metal=0.85, grime=0.6, scratch=0.4)
rubber = surface("PM_Rubber", (0.02, 0.02, 0.022), rough=0.85, grime=0.5, bump=0.35, noise_scale=150)
glass = surface("PM_Glass", (0.01, 0.018, 0.02), rough=0.08, grime=0.25, bump=0.0)
brass = surface("PM_Brass", (0.8, 0.58, 0.28), rough=0.3, metal=0.85, grime=0.4)
red = surface("PM_Red", (0.62, 0.04, 0.03), rough=0.4, grime=0.3)
gl = glow("PM_Glow", (0.25, 1.0, 0.45), 6.0)
gl_off = surface("PM_GlowOff", (0.02, 0.06, 0.03), rough=0.2, grime=0.2, bump=0.0)
scr = ink("PM_ScreenText", (0.3, 1.0, 0.5), 0.3, emission=(0.3, 1.0, 0.5), strength=5.0)
white = ink("PM_White", (0.86, 0.86, 0.83))
blk = ink("PM_Ink", (0.02, 0.02, 0.02))
yink = ink("PM_YellowInk", (0.95, 0.68, 0.05))
hazard = surface("PM_Hazard", (0.95, 0.68, 0.04), rough=0.45, grime=0.6, bump=0.0, hazard=((0.02, 0.02, 0.02), 0.009))

FY = -0.135          # 앞면
# 받침 레일
for s in (-1, 1):
    box("Skid %d" % s, (0.41, 0.036, 0.03), loc=(0, s * 0.1, 0.015), mat=dmetal, bev=0.004)
    for x in (-0.17, 0.17):
        cyl("Foot %d %.2f" % (s, x), 0.013, 0.006, loc=(x, s * 0.1, 0.003), mat=rubber, n=20, bev=0.002)
# 몸통
case = box("Case", (0.38, 0.27, 0.23), loc=(0, 0, 0.145), mat=gun, bev=0.01, seg=3)
for i in range(5):   # 위 통풍구
    boolean(case, box("Top Vent %d" % i, (0.13, 0.006, 0.03), loc=(0, -0.026 + i * 0.013, 0.26)))
box("Top Vent Floor", (0.132, 0.062, 0.004), loc=(0, 0, 0.248), mat=dmetal, bev=0.0)
# 모서리 보호대
for sx in (-1, 1):
    for sy in (-1, 1):
        box("Corner %d %d" % (sx, sy), (0.042, 0.042, 0.252), loc=(sx * 0.184, sy * 0.129, 0.156), mat=yel, bev=0.005)
        for z in (0.06, 0.25):
            cyl("Corner Bolt %d %d %.2f" % (sx, sy, z), 0.0045, 0.004, loc=(sx * 0.184, sy * 0.129 - sy * 0.0215, z),
                rot=(90, 0, 0), mat=steel, n=6, bev=0.0008)
# 옆 방열판
for sx in (-1, 1):
    for i in range(9):
        box("Fin %d %d" % (sx, i), (0.014, 0.0035, 0.16), loc=(sx * 0.196, -0.08 + i * 0.02, 0.145), mat=dmetal, bev=0.0008, seg=1)
    box("Fin Base %d" % sx, (0.004, 0.18, 0.17), loc=(sx * 0.1915, 0, 0.145), mat=dmetal, bev=0.001)
# 위 손잡이 2개
for sy in (-1, 1):
    y = sy * 0.07
    tube_path("Handle %d" % sy, [(-0.1, y, 0.262), (-0.098, y, 0.29), (-0.085, y, 0.302), (0.085, y, 0.302),
                                 (0.098, y, 0.29), (0.1, y, 0.262)], 0.0075, mat=steel, n=12)
    cyl("Handle Grip %d" % sy, 0.012, 0.13, loc=(0, y, 0.302), rot=(0, 90, 0), mat=rubber, n=24, bev=0.004)
    for x in (-0.1, 0.1):
        box("Handle Mount %d %.1f" % (sy, x), (0.03, 0.026, 0.012), loc=(x, y, 0.262), mat=dmetal, bev=0.003)

# 앞 계기판
box("Panel", (0.3, 0.008, 0.17), loc=(0, FY - 0.002, 0.15), mat=steel, bev=0.003)
PF = FY - 0.006      # 계기판 앞면
for x in (-0.14, 0.14):
    for z in (0.075, 0.225):
        cyl("Panel Screw %.2f %.3f" % (x, z), 0.0052, 0.003, loc=(x, PF - 0.0012, z), rot=(90, 0, 0), mat=dmetal, n=16, bev=0.0008)
        flat("Screw Slot %.2f %.3f" % (x, z), rect(0.0065, 0.0012), loc=(x, PF - 0.0029, z), rot=(90, 0, 45), mat=blk)
for k, (z, lit) in enumerate(((0.198, 10), (0.168, 6))):
    box("Meter Frame %d" % k, (0.22, 0.005, 0.024), loc=(-0.02, PF - 0.0015, z), mat=dmetal, bev=0.0012)
    for i in range(10):
        box("Seg %d %d" % (k, i), (0.0185, 0.003, 0.015), loc=(-0.02 - 0.0945 + i * 0.021, PF - 0.0042, z),
            mat=gl if i < lit else gl_off, bev=0.0005, seg=1)
    text("Meter Label %d" % k, ("CELL" if k == 0 else "LOAD"), 0.0075, loc=(0.118, PF - 0.0002, z), rot=(90, 0, 0),
         mat=blk, align='LEFT')
# 화면
box("Screen Frame", (0.08, 0.006, 0.055), loc=(0.09, PF - 0.002, 0.108), mat=dmetal, bev=0.002)
box("Screen", (0.068, 0.003, 0.043), loc=(0.09, PF - 0.0048, 0.108), mat=glass, bev=0.0005, seg=1)
text("Screen Pct", "98%", 0.017, loc=(0.09, PF - 0.0066, 0.113), rot=(90, 0, 0), mat=scr)
text("Screen Sub", "OUTPUT  OK", 0.0055, loc=(0.09, PF - 0.0066, 0.097), rot=(90, 0, 0), mat=scr, spacing=1.15)
# 손잡이 스위치
lathe("Knob Base", [(0.0, 0.0), (0.024, 0.0), (0.024, 0.004), (0.0, 0.004)], loc=(-0.105, PF, 0.105), rot=(90, 0, 0),
      mat=dmetal, n=40, bev=0.0)
lathe("Knob", [(0.0, 0.004), (0.017, 0.004), (0.017, 0.012), (0.014, 0.018), (0.0, 0.019)], loc=(-0.105, PF, 0.105),
      rot=(90, 0, 0), mat=rubber, n=40)
box("Knob Pointer", (0.004, 0.017, 0.026), loc=(-0.105, PF - 0.016, 0.108), rot=(0, 30, 0), mat=red, bev=0.0012)
for i, t in enumerate(("OFF", "STBY", "ON")):
    a = math.radians(150 - i * 60)
    text("Knob Mark %d" % i, t, 0.0052, loc=(-0.105 + math.cos(a) * 0.033, PF - 0.0002, 0.105 + math.sin(a) * 0.033),
         rot=(90, 0, 0), mat=blk)
# 연결 소켓 2개
for i, x in enumerate((-0.045, 0.005)):
    lathe("Socket %d" % i, [(0.0, 0.0), (0.019, 0.0), (0.019, 0.012), (0.016, 0.014), (0.011, 0.014), (0.011, 0.006),
                            (0.0, 0.006)], loc=(x, PF, 0.105), rot=(90, 0, 0), mat=steel, n=40)
    for k in range(3):
        a = 2 * math.pi * k / 3 + math.pi / 2
        cyl("Socket Pin %d %d" % (i, k), 0.0022, 0.006, loc=(x + math.cos(a) * 0.006, PF - 0.009, 0.105 + math.sin(a) * 0.006),
            rot=(90, 0, 0), mat=brass, n=10, bev=0.0004)
    text("Socket Label %d" % i, ("AUX A" if i == 0 else "AUX B"), 0.0055, loc=(x, PF - 0.0002, 0.077), rot=(90, 0, 0), mat=blk)
text("Panel Title", "PM-02  POWER MODULE", 0.0095, loc=(-0.13, PF - 0.0002, 0.222), rot=(90, 0, 0), mat=blk, align='LEFT', spacing=1.1)
flat("Bolt Sign", [(-0.009, -0.008), (0.009, -0.008), (0.0, 0.009)], loc=(0.122, PF - 0.0002, 0.222), rot=(90, 0, 0), mat=yink)
flat("Bolt Mark", [(-0.0012, 0.004), (0.002, 0.004), (0.0002, 0.0005), (0.0022, 0.0005), (-0.0016, -0.0055),
                   (-0.0002, -0.001), (-0.0022, -0.001)], loc=(0.122, PF - 0.0004, 0.2212), rot=(90, 0, 0), mat=blk)

# 위 경고 줄 + 글자
flat("Top Hazard", rect(0.3, 0.022), loc=(0, -0.112, 0.2602), mat=hazard)
text("Top Text", "HEAVY  18 kg  ·  LIFT TWO HANDS", 0.009, loc=(0, 0.112, 0.2602), rot=(0, 0, 180), mat=white, spacing=1.1)
# 옆면 글자 (방열판 위)
for sx in (-1, 1):
    text("Side Text %d" % sx, "PM-02", 0.02, loc=(sx * 0.1902, 0.0, 0.243), rot=(90, 0, sx * 90), mat=white, spacing=1.1)

# 뒤 큰 연결 단자
BYF = 0.135
rbox("Plug Housing", 0.13, 0.07, 0.026, 0.012, loc=(0, BYF + 0.013, 0.14), rot=(90, 0, 0), mat=dmetal, bev=0.003)
rbox("Plug Face", 0.11, 0.05, 0.004, 0.009, loc=(0, BYF + 0.0275, 0.14), rot=(90, 0, 0), mat=rubber, bev=0.001)
for i in range(6):
    x = -0.04 + (i % 3) * 0.04
    z = 0.152 if i < 3 else 0.128
    cyl("Plug Pin %d" % i, 0.0055, 0.014, loc=(x, BYF + 0.034, z), rot=(90, 0, 0), mat=brass, n=16, bev=0.001)
for x in (-0.075, 0.075):
    lathe("Plug Lock %.3f" % x, [(0.0, 0.0), (0.01, 0.0), (0.01, 0.016), (0.007, 0.02), (0.0, 0.02)],
          loc=(x, BYF, 0.14), rot=(-90, 0, 0), mat=steel, n=24)
text("Back Text", "MAIN OUT  400A", 0.009, loc=(0, BYF + 0.0002, 0.215), rot=(90, 0, 180), mat=white, spacing=1.1)
flat("Back Hazard", rect(0.3, 0.016), loc=(0, BYF + 0.0002, 0.075), rot=(90, 0, 180), mat=hazard)
