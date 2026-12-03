# 전력 셀: 지름 약 28cm, 손잡이까지 높이 약 56cm. 가운데 청록빛 심 + 보호 창살, 위아래 금속 뚜껑.
exec(open("C:/Team-Cosmos/ArtSource/MissionItems/vl_items.py", encoding="utf-8").read(), globals())
begin("PowerCell")

gun = surface("PC_Cap", (0.07, 0.075, 0.085), rough=0.45, wear=0.45, under=(0.5, 0.5, 0.52), grime=0.75, scratch=0.6, bump=0.12)
steel = surface("PC_Steel", (0.6, 0.61, 0.63), rough=0.3, metal=0.9, grime=0.6, scratch=0.7, brushed=True)
dsteel = surface("PC_DarkSteel", (0.14, 0.14, 0.15), rough=0.4, metal=0.85, grime=0.65, scratch=0.4)
brass = surface("PC_Brass", (0.8, 0.58, 0.27), rough=0.3, metal=0.85, grime=0.5)
rubber = surface("PC_Rubber", (0.02, 0.02, 0.022), rough=0.85, grime=0.5, bump=0.35, noise_scale=150)
yel = surface("PC_Yellow", (0.9, 0.62, 0.04), rough=0.45, wear=0.5, under=(0.45, 0.45, 0.47), grime=0.75, scratch=0.5)
hazard = surface("PC_Hazard", (0.95, 0.68, 0.04), rough=0.45, grime=0.6, wear=0.3, under=(0.4, 0.4, 0.42), bump=0.0,
                 hazard=((0.02, 0.02, 0.02), 0.012))
core = glow("PC_Core", (0.12, 0.82, 1.0), 8.0)
white = ink("PC_White", (0.86, 0.86, 0.83))
yink = ink("PC_YellowInk", (0.95, 0.68, 0.05))
blk = ink("PC_Ink", (0.02, 0.02, 0.02))

# 아래 뚜껑
lathe("Bottom Cap", [(0.0, 0.0), (0.124, 0.0), (0.13, 0.004), (0.138, 0.012), (0.138, 0.058), (0.132, 0.066),
                     (0.11, 0.07), (0.08, 0.07)], mat=gun, n=72)
torus("Foot Ring", 0.122, 0.0055, loc=(0, 0, 0.0055), mat=rubber, n1=64, n2=8)
for k in range(8):
    a = 2 * math.pi * k / 8 + math.pi / 8
    cyl("Bottom Bolt %d" % k, 0.0055, 0.004, loc=(math.cos(a) * 0.12, math.sin(a) * 0.12, 0.0695), mat=steel, n=6, bev=0.0008)
text_ring("Name", "PC-400  POWER CELL", 0.1384, 0.04, 0.0135, a_center=-90, mat=white)
text_ring("Weight", "38 kg  ·  LIFT WITH CARE", 0.1384, 0.026, 0.0085, a_center=-90, mat=white)
text_ring("Back Name", "PC-400", 0.1384, 0.035, 0.016, a_center=90, mat=white)
flat("Warn", [(-0.009, -0.008), (0.009, -0.008), (0.0, 0.009)],
     loc=(math.cos(math.radians(-40)) * 0.1384, math.sin(math.radians(-40)) * 0.1384, 0.037), rot=(90, 0, -40 + 90), mat=yink)
text("Warn Mark", "!", 0.011, loc=(math.cos(math.radians(-40)) * 0.1387, math.sin(math.radians(-40)) * 0.1387, 0.0355),
     rot=(90, 0, -40 + 90), mat=blk)

# 빛나는 심 + 구분 고리
lathe("Core", [(0.085, 0.066), (0.085, 0.434)], mat=core, n=64)
for i in range(9):
    z = 0.09 + i * 0.04
    torus("Core Ring %d" % i, 0.0865, 0.0038, loc=(0, 0, z), mat=dsteel, n1=56, n2=8)
# 보호 창살 6개
for k in range(6):
    a = math.radians(30 + 60 * k)
    box("Bar %d" % k, (0.018, 0.012, 0.37), loc=(math.cos(a) * 0.1, math.sin(a) * 0.1, 0.25), rot=(0, 0, math.degrees(a) + 90),
        mat=dsteel, bev=0.003)
    for z in (0.085, 0.415):
        cyl("Bar Bolt %d %.3f" % (k, z), 0.004, 0.004, loc=(math.cos(a) * 0.1075, math.sin(a) * 0.1075, z),
            rot=(90, 0, math.degrees(a) + 90), mat=steel, n=6, bev=0.0006)
# 가운데 노란 띠 + 얇은 금속 고리 2개
lathe("Mid Band", [(0.084, 0.232), (0.108, 0.232), (0.111, 0.236), (0.111, 0.264), (0.108, 0.268), (0.084, 0.268)], mat=yel, n=64)
text_ring("Band Text", "HIGH VOLTAGE", 0.1112, 0.25, 0.0105, a_center=-90, mat=blk)
for z in (0.155, 0.345):
    lathe("Ring %.3f" % z, [(0.084, z - 0.005), (0.106, z - 0.005), (0.108, z), (0.106, z + 0.005), (0.084, z + 0.005)],
          mat=steel, n=64)

# 위 뚜껑
lathe("Top Cap", [(0.08, 0.43), (0.11, 0.43), (0.132, 0.434), (0.138, 0.442), (0.138, 0.488), (0.13, 0.496), (0.11, 0.5),
                  (0.04, 0.5)], mat=gun, n=72)
lathe("Top Hazard", [(0.137, 0.452), (0.1386, 0.452), (0.1386, 0.48), (0.137, 0.48)], mat=yel, n=72)
for k in range(36):   # 둘레를 따라 같은 간격의 비스듬한 검은 줄
    a = 2 * math.pi * k / 36
    w, h, sh = 0.011, 0.0278, 0.0065
    flat("Hz %d" % k, [(-w / 2 - sh, -h / 2), (w / 2 - sh, -h / 2), (w / 2 + sh, h / 2), (-w / 2 + sh, h / 2)],
         loc=(math.cos(a) * 0.1389, math.sin(a) * 0.1389, 0.466), rot=(90, 0, math.degrees(a) + 90), mat=blk)
lathe("Terminal", [(0.038, 0.4995), (0.045, 0.5), (0.045, 0.507), (0.036, 0.511), (0.034, 0.518), (0.028, 0.523), (0.0, 0.524)],
      mat=steel, n=48)
lathe("Terminal Core", [(0.0, 0.5235), (0.016, 0.5235), (0.016, 0.527), (0.0, 0.528)], mat=brass, n=32)
for k in range(4):
    a = math.radians(45 + 90 * k)
    cyl("Pin %d" % k, 0.006, 0.01, loc=(math.cos(a) * 0.078, math.sin(a) * 0.078, 0.504), mat=brass, n=16, bev=0.001)
    cyl("Pin Base %d" % k, 0.01, 0.003, loc=(math.cos(a) * 0.078, math.sin(a) * 0.078, 0.5015), mat=dsteel, n=20, bev=0.0006)
# 손잡이
for x in (-0.07, 0.07):
    box("Handle Post %.2f" % x, (0.024, 0.026, 0.014), loc=(x, 0, 0.507), mat=dsteel, bev=0.003)
tube_path("Handle", [(-0.07, 0, 0.508), (-0.07, 0, 0.532), (-0.052, 0, 0.549), (0.052, 0, 0.549), (0.07, 0, 0.532),
                     (0.07, 0, 0.508)], 0.0075, mat=steel, n=12)
cyl("Handle Grip", 0.0125, 0.08, loc=(0, 0, 0.549), rot=(0, 90, 0), mat=rubber, n=24, bev=0.004, seg=3)
text("Top Text", "MAX 400 kW", 0.011, loc=(0, -0.088, 0.5002), mat=white, spacing=1.1)
