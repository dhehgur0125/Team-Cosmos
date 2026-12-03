# 배터리: 지름 약 11cm, 높이 약 21.5cm. 고무 손잡이 링, 충전 표시 띠(청록빛), 위 단자.
exec(open("C:/Team-Cosmos/ArtSource/MissionItems/vl_items.py", encoding="utf-8").read(), globals())
begin("Battery")

body = surface("Bat_Body", (0.045, 0.05, 0.056), rough=0.5, wear=0.35, under=(0.16, 0.16, 0.17), under_rough=0.65,
               under_metal=0.0, grime=0.7, scratch=0.5, bump=0.12)
rub = surface("Bat_Rubber", (0.018, 0.018, 0.02), rough=0.85, grime=0.5, bump=0.35, noise_scale=140)
steel = surface("Bat_Steel", (0.62, 0.62, 0.64), rough=0.32, metal=1.0, grime=0.6, scratch=0.7, brushed=True)
brass = surface("Bat_Brass", (0.78, 0.56, 0.26), rough=0.28, metal=1.0, grime=0.5, scratch=0.3)
cyan = glow("Bat_Glow", (0.12, 0.8, 1.0), 7.0)
glass = surface("Bat_Window", (0.02, 0.06, 0.07), rough=0.08, grime=0.15, bump=0.0)
white = ink("Bat_InkWhite", (0.78, 0.78, 0.74), 0.5)
yellow = ink("Bat_InkYellow", (0.9, 0.62, 0.05), 0.45)

R = 0.053
# 아래 금속 받침
lathe("Base Ring", [(0, 0), (R - 0.003, 0), (R + 0.002, 0.003), (R + 0.002, 0.013), (R - 0.001, 0.016), (R - 0.004, 0.016)],
      mat=steel, n=64)
# 몸통
lathe("Body", [(R, 0.014), (R, 0.192)], mat=body, n=64)
# 고무 손잡이 링 (아래쪽)
for i in range(4):
    torus("Grip %d" % i, R + 0.0005, 0.0034, loc=(0, 0, 0.038 + i * 0.014), mat=rub, n1=48, n2=10)
# 충전 표시 창: 어두운 유리 띠 + 안쪽 빛 칸 6개
lathe("Window", [(R - 0.001, 0.112), (R + 0.0012, 0.112), (R + 0.0016, 0.114), (R + 0.0016, 0.146), (R + 0.0012, 0.148), (R - 0.001, 0.148)],
      mat=glass, n=64)
for i in range(6):
    a = math.radians(-90 + (i - 2.5) * 13)
    box("Cell %d" % i, (0.0095, 0.0012, 0.026), loc=(math.cos(a) * (R + 0.0021), math.sin(a) * (R + 0.0021), 0.13),
        rot=(0, 0, math.degrees(a) + 90), mat=cyan if i < 5 else glass, bev=0.0004, seg=1)
# 창 위아래 금속 띠
for z in (0.108, 0.152):
    lathe("Trim %.3f" % z, [(R - 0.001, z - 0.003), (R + 0.0022, z - 0.003), (R + 0.0028, z), (R + 0.0022, z + 0.003), (R - 0.001, z + 0.003)],
          mat=steel, n=64)
# 세로 보호 갈비뼈 (창 양옆과 뒤)
for k in range(8):
    if k in (5, 6):   # 앞쪽(-Y)은 창이 보이게 비움
        continue
    a = 2 * math.pi * k / 8 + math.pi / 8
    box("Rib %d" % k, (0.007, 0.004, 0.17), loc=(math.cos(a) * (R + 0.0012), math.sin(a) * (R + 0.0012), 0.103),
        rot=(0, 0, math.degrees(a) + 90), mat=body, bev=0.0012, seg=2)
# 위 뚜껑과 단자
lathe("Top Cap", [(R - 0.003, 0.19), (R - 0.001, 0.19), (R + 0.0015, 0.193), (R + 0.0015, 0.2), (R - 0.004, 0.205),
                  (0.034, 0.206), (0.034, 0.209), (0, 0.209)], mat=steel, n=64)
lathe("Terminal Ring", [(0.022, 0.2085), (0.024, 0.209), (0.024, 0.213), (0.016, 0.213), (0.016, 0.211), (0, 0.211)],
      mat=body, n=48)
lathe("Terminal", [(0.0095, 0.2105), (0.011, 0.211), (0.011, 0.2165), (0.009, 0.218), (0, 0.218)], mat=brass, n=40)
for k in range(3):
    a = 2 * math.pi * k / 3 + 0.3
    cyl("Contact %d" % k, 0.003, 0.004, loc=(math.cos(a) * 0.028, math.sin(a) * 0.028, 0.2075), mat=brass, n=16, bev=0.0006)
# 손잡이 고리 (위 뚜껑 양옆)
for s in (-1, 1):
    box("Lug %d" % s, (0.008, 0.014, 0.012), loc=(s * 0.047, 0, 0.2), mat=steel, bev=0.0015)
# 인쇄: 앞(-Y) 위쪽에 이름, 아래쪽에 경고
text("Label A", "VL-CELL 7", 0.0085, loc=(0, -(R + 0.0003), 0.168), rot=(90, 0, 0), mat=white)
text("Label B", "48V  2.4kWh", 0.0058, loc=(0, -(R + 0.0003), 0.158), rot=(90, 0, 0), mat=white)
flat("Warn", [(-0.006, -0.005), (0.006, -0.005), (0, 0.006)], loc=(0, -(R + 0.0003), 0.094), rot=(90, 0, 0), mat=yellow)
text("Warn Mark", "!", 0.006, loc=(0, -(R + 0.0006), 0.093), rot=(90, 0, 0), mat=ink("Bat_InkBlack", (0.02, 0.02, 0.02)))
