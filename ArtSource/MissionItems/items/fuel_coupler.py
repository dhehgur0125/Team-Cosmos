# 연료 커플러: 길이 약 41cm(X축), 플랜지 지름 19cm, 위 레버·압력계 포함 높이 약 23cm.
exec(open("C:/Team-Cosmos/ArtSource/MissionItems/vl_items.py", encoding="utf-8").read(), globals())
begin("FuelCoupler")

steel = surface("FC_Steel", (0.6, 0.61, 0.63), rough=0.3, metal=0.9, grime=0.75, scratch=0.7, brushed=True)
dsteel = surface("FC_Knurl", (0.3, 0.31, 0.33), rough=0.45, metal=0.9, grime=0.8, scratch=0.4, bump=0.3, noise_scale=90)
brass = surface("FC_Brass", (0.78, 0.55, 0.23), rough=0.33, metal=0.85, grime=0.85, scratch=0.5, color_var=0.15)
orange = surface("FC_Orange", (0.88, 0.32, 0.04), rough=0.42, wear=0.5, under=(0.5, 0.5, 0.52), grime=0.7, scratch=0.5)
rubber = surface("FC_Rubber", (0.02, 0.02, 0.022), rough=0.85, grime=0.5, bump=0.35, noise_scale=150)
dark = ink("FC_Bore", (0.01, 0.01, 0.012), 0.7)
dial = ink("FC_Dial", (0.86, 0.85, 0.8), 0.4)
blk = ink("FC_Ink", (0.02, 0.02, 0.02))
red = ink("FC_Red", (0.7, 0.04, 0.03))
white = ink("FC_White", (0.88, 0.88, 0.85))
yel = ink("FC_Yellow", (0.95, 0.68, 0.05))

AZ = 0.098            # 축 높이 (플랜지 바닥이 땅에 닿음)
AX = (0, 90, 0)       # 회전체 축(Z) → X


def flange(name, sign):
    prof = [(0.032, -0.2), (0.093, -0.2), (0.095, -0.198), (0.095, -0.184), (0.093, -0.182), (0.056, -0.182),
            (0.052, -0.17), (0.052, -0.155), (0.032, -0.155), (0.032, -0.2)]
    if sign > 0:
        prof = [(r, -t) for r, t in prof]
    lathe(name, prof, loc=(0, 0, AZ), rot=AX, mat=steel, n=64, bev=0.0)
    lathe(name + " Gasket", [(0.036, -0.2 * sign), (0.06, -0.2 * sign), (0.06, -0.2025 * sign), (0.036, -0.2025 * sign),
                             (0.036, -0.2 * sign)], loc=(0, 0, AZ), rot=AX, mat=rubber, n=48)
    cyl(name + " Bore", 0.0325, 0.002, loc=(sign * 0.168, 0, AZ), rot=AX, mat=dark, n=32, bev=0)
    for k in range(8):
        a = 2 * math.pi * k / 8 + math.pi / 8
        y, z = math.cos(a) * 0.075, AZ + math.sin(a) * 0.075
        hexp = [(math.cos(math.radians(60 * i)) * 0.0075, math.sin(math.radians(60 * i)) * 0.0075) for i in range(6)]
        prism(name + " Bolt %d" % k, hexp, 0.0055, loc=(sign * 0.179, y, z), rot=AX, mat=steel, bev=0.0008)
        cyl(name + " Washer %d" % k, 0.0095, 0.0012, loc=(sign * 0.1814, y, z), rot=AX, mat=steel, n=16, bev=0.0002)
        cyl(name + " Thread %d" % k, 0.0042, 0.006, loc=(sign * 0.2025, y, z), rot=AX, mat=steel, n=12, bev=0.0006)


flange("Flange L", -1)
flange("Flange R", 1)
# 관 (황동)
lathe("Pipe L", [(0.05, -0.158), (0.058, -0.155), (0.058, -0.07), (0.05, -0.066)], loc=(0, 0, AZ), rot=AX, mat=brass, n=56)
lathe("Pipe R", [(0.05, 0.066), (0.056, 0.07), (0.056, 0.155), (0.05, 0.158)], loc=(0, 0, AZ), rot=AX, mat=brass, n=56)
# 잠금 고리 (톱니 무늬)
cp = [(0.055, -0.07), (0.068, -0.07), (0.072, -0.066), (0.072, -0.058)]
t = -0.058
while t < 0.016:
    cp += [(0.0695, t + 0.002), (0.072, t + 0.004)]
    t += 0.004
cp += [(0.072, 0.026), (0.068, 0.03), (0.055, 0.03)]
lathe("Collar", cp, loc=(0, 0, AZ), rot=AX, mat=dsteel, n=56)
lathe("Collar Band", [(0.06, -0.0665), (0.0726, -0.0665), (0.0726, -0.0595), (0.06, -0.0595)], loc=(0, 0, AZ), rot=AX,
      mat=orange, n=56)
# 큰 육각 너트
hexn = [(math.cos(math.radians(60 * i + 30)) * 0.075, math.sin(math.radians(60 * i + 30)) * 0.075) for i in range(6)]
prism("Hex Nut", hexn, 0.04, loc=(0.05, 0, AZ), rot=AX, mat=steel, bev=0.004, seg=2)
lathe("Nut Lip", [(0.05, 0.07), (0.062, 0.07), (0.062, 0.074), (0.05, 0.074)], loc=(0, 0, AZ), rot=AX, mat=steel, n=48)

# 잠금 레버
for s in (-1, 1):
    box("Lever Bracket %d" % s, (0.03, 0.005, 0.03), loc=(-0.018, s * 0.016, AZ + 0.072), mat=dsteel, bev=0.0015)
cyl("Lever Pivot", 0.009, 0.04, loc=(-0.018, 0, AZ + 0.08), rot=(90, 0, 0), mat=steel, n=20, bev=0.0015)
tube_path("Lever Arm", [(-0.018, 0, AZ + 0.08), (-0.05, 0, AZ + 0.094), (-0.1, 0, AZ + 0.1), (-0.122, 0, AZ + 0.1)],
          0.0085, mat=orange, n=12)
cyl("Lever Grip", 0.0125, 0.05, loc=(-0.135, 0, AZ + 0.1), rot=AX, mat=rubber, n=24, bev=0.004, seg=3)
text("Lever Text", "LOCK", 0.0075, loc=(-0.07, -0.0092, AZ + 0.097), rot=(90, -12, 0), mat=white)

# 압력계 (앞 -Y를 봄)
GX, GZ = 0.115, AZ + 0.105
cyl("Gauge Stem", 0.006, 0.03, loc=(GX, 0, AZ + 0.07), mat=brass, n=16, bev=0.001)
prism("Gauge Nut", [(math.cos(math.radians(60 * i)) * 0.009, math.sin(math.radians(60 * i)) * 0.009) for i in range(6)],
      0.008, loc=(GX, 0, AZ + 0.06), mat=brass, bev=0.0008)
cyl("Gauge Body", 0.03, 0.018, loc=(GX, 0.002, GZ), rot=(90, 0, 0), mat=steel, n=48, bev=0.003, seg=2)
torus("Gauge Bezel", 0.0285, 0.0025, loc=(GX, -0.007, GZ), rot=(90, 0, 0), mat=steel, n1=48, n2=8)
DF = -0.0072
flat("Dial", [(math.cos(2 * math.pi * k / 48) * 0.026, math.sin(2 * math.pi * k / 48) * 0.026) for k in range(48)],
     loc=(GX, DF, GZ), rot=(90, 0, 0), mat=dial)
for k in range(11):
    a = math.radians(225 - k * 27)
    ln = 0.006 if k % 5 == 0 else 0.0035
    flat("Tick %d" % k, rect(ln, 0.0009), loc=(GX + math.cos(a) * (0.021 - ln / 2), DF - 0.0002, GZ + math.sin(a) * (0.021 - ln / 2)),
         rot=(90, 0, -math.degrees(a)), mat=blk)
flat("Red Zone", [(math.cos(a) * r, math.sin(a) * r) for a, r in
                  [(math.radians(-45), 0.0215), (math.radians(-45), 0.0245), (math.radians(-10), 0.0245), (math.radians(-10), 0.0215)]],
     loc=(GX, DF - 0.0002, GZ), rot=(90, 0, 0), mat=red)
text("Dial Text", "PSI", 0.006, loc=(GX, DF - 0.0002, GZ - 0.012), rot=(90, 0, 0), mat=blk)
na = math.radians(70)
flat("Needle", [(-0.0015, -0.0015), (0.019, 0.0), (-0.0015, 0.0015)], loc=(GX, DF - 0.0004, GZ), rot=(90, 0, -70), mat=red)
cyl("Needle Cap", 0.0025, 0.0015, loc=(GX, DF - 0.0008, GZ), rot=(90, 0, 0), mat=steel, n=12, bev=0.0004)

# 관 위 글자와 흐름 화살표
text("Pipe Text", "LH2  FUEL", 0.011, loc=(-0.112, -0.0582, AZ), rot=(90, 0, 0), mat=blk, spacing=1.1)
arrow = [(-0.014, -0.003), (0.006, -0.003), (0.006, -0.007), (0.016, 0.0), (0.006, 0.007), (0.006, 0.003), (-0.014, 0.003)]
flat("Flow Arrow", arrow, loc=(0.112, -0.0562, AZ - 0.004), rot=(90, 0, 0), mat=blk)
text("Pipe Text R", "7B", 0.009, loc=(0.112, -0.0562, AZ - 0.02), rot=(90, 0, 0), mat=blk)
