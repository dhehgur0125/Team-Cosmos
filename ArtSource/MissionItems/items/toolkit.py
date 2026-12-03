# 공구 상자: 40 × 18cm, 손잡이까지 높이 약 24cm. 앞 = -Y (걸쇠·글자)
exec(open("C:/Team-Cosmos/ArtSource/MissionItems/vl_items.py", encoding="utf-8").read(), globals())
begin("ToolKit")

red = surface("TK_Red", (0.62, 0.06, 0.04), rough=0.4, wear=0.6, under=(0.5, 0.5, 0.52), grime=0.8, scratch=0.75, bump=0.12)
steel = surface("TK_Steel", (0.62, 0.63, 0.65), rough=0.3, metal=0.9, grime=0.65, scratch=0.7, brushed=True)
dsteel = surface("TK_DarkSteel", (0.15, 0.15, 0.16), rough=0.45, metal=0.85, grime=0.6)
rubber = surface("TK_Rubber", (0.02, 0.02, 0.022), rough=0.85, grime=0.5, bump=0.35, noise_scale=150)
white = ink("TK_White", (0.86, 0.86, 0.82), 0.55)
blk = ink("TK_Ink", (0.02, 0.02, 0.02))
sticker = surface("TK_Sticker", (0.93, 0.7, 0.07), rough=0.5, grime=0.6, wear=0.25, under=(0.75, 0.72, 0.6), under_metal=0.0,
                  under_rough=0.8, bump=0.05)

FY = -0.09
# 몸통
box("Body", (0.4, 0.18, 0.14), loc=(0, 0, 0.075), mat=red, bev=0.004, seg=2)
for z in (0.035, 0.115):
    for s in (-1, 1):
        box("Rib %d %.3f" % (s, z), (0.36, 0.006, 0.012), loc=(0, s * 0.0905, z), mat=red, bev=0.002)
for x in (-0.17, 0.17):
    for y in (-0.065, 0.065):
        cyl("Foot %.2f %.3f" % (x, y), 0.012, 0.006, loc=(x, y, 0.003), mat=rubber, n=16, bev=0.0015)
# 뚜껑 (지붕 모양)
lid = [(-0.2025, 0.0), (0.2025, 0.0), (0.2025, 0.03), (0.172, 0.045), (-0.172, 0.045), (-0.2025, 0.03)]
prism("Lid", lid, 0.185, loc=(0, 0, 0.1465), rot=(90, 0, 0), mat=red, bev=0.003, seg=2)
box("Lid Seam", (0.398, 0.178, 0.004), loc=(0, 0, 0.1455), mat=dsteel, bev=0.0)
# 경첩 (뒤)
cyl("Hinge", 0.0058, 0.38, loc=(0, 0.0935, 0.146), rot=(0, 90, 0), mat=steel, n=16, bev=0.001)
for i in range(7):
    box("Hinge Leaf %d" % i, (0.05, 0.002, 0.02), loc=(-0.165 + i * 0.055, 0.0915, 0.146 + (0.01 if i % 2 else -0.01)),
        mat=steel, bev=0.0005, seg=1)
# 걸쇠 2개 + 자물쇠 고리
for x in (-0.13, 0.13):
    box("Latch Plate %.2f" % x, (0.036, 0.004, 0.032), loc=(x, FY - 0.002, 0.128), mat=steel, bev=0.0012)
    box("Latch Lever %.2f" % x, (0.026, 0.007, 0.038), loc=(x, FY - 0.006, 0.134), rot=(-6, 0, 0), mat=steel, bev=0.002)
    box("Latch Keeper %.2f" % x, (0.022, 0.006, 0.012), loc=(x, FY - 0.004, 0.158), mat=steel, bev=0.0015)
    tube_path("Latch Wire %.2f" % x, [(x - 0.009, FY - 0.009, 0.15), (x - 0.009, FY - 0.0095, 0.16), (x + 0.009, FY - 0.0095, 0.16),
                                      (x + 0.009, FY - 0.009, 0.15)], 0.0016, mat=steel, n=8)
    for dx in (-0.013, 0.013):
        cyl("Rivet %.2f %.3f" % (x, dx), 0.0024, 0.002, loc=(x + dx, FY - 0.0045, 0.118), rot=(90, 0, 0), mat=steel, n=10, bev=0.0006)
box("Hasp Plate", (0.03, 0.004, 0.028), loc=(0, FY - 0.002, 0.152), mat=steel, bev=0.0012)
torus("Hasp Ring", 0.0075, 0.0019, loc=(0, FY - 0.0045, 0.138), rot=(90, 0, 0), mat=steel, n1=20, n2=8)
# 손잡이
for x in (-0.09, 0.09):
    box("Handle Mount %.2f" % x, (0.022, 0.032, 0.012), loc=(x, 0, 0.1975), mat=dsteel, bev=0.003)
tube_path("Handle", [(-0.09, 0, 0.198), (-0.09, 0, 0.22), (-0.076, 0, 0.233), (0.076, 0, 0.233), (0.09, 0, 0.22),
                     (0.09, 0, 0.198)], 0.0055, mat=steel, n=12)
cyl("Handle Grip", 0.011, 0.12, loc=(0, 0, 0.233), rot=(0, 90, 0), mat=rubber, n=24, bev=0.004, seg=3)

# 글자·스티커
text("Front Text", "MAINT  TOOLS", 0.024, loc=(0, FY - 0.0002, 0.077), rot=(90, 0, 0), mat=white, spacing=1.15)
text("Front Sub", "ENGINEERING  ·  DECK 1", 0.0085, loc=(0, FY - 0.0002, 0.054), rot=(90, 0, 0), mat=white, spacing=1.2)
flat("Sticker", rr_pts(0.05, 0.026, 0.003), loc=(0.135, FY - 0.0002, 0.075), rot=(90, 0, 0), mat=sticker)
text("Sticker Text", "TK-04", 0.011, loc=(0.135, FY - 0.0004, 0.078), rot=(90, 0, 0), mat=blk)
text("Sticker Sub", "RETURN TO CRIB", 0.0036, loc=(0.135, FY - 0.0004, 0.068), rot=(90, 0, 0), mat=blk)
for sx in (-1, 1):
    text("Side Num %d" % sx, "04", 0.04, loc=(sx * 0.2002, 0, 0.075), rot=(90, 0, sx * 90), mat=white)
text("Lid Text", "TOOL KIT", 0.016, loc=(0, -0.045, 0.1917), mat=white, spacing=1.2)
text("Back Text", "TK-04", 0.02, loc=(0, 0.0902, 0.075), rot=(90, 0, 180), mat=white, spacing=1.15)
