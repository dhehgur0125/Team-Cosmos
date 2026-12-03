# VOID LAST 임무 물건 모델 공용 도구 (Blender 4.5)
# 사용: exec(open(r"C:/Team-Cosmos/ArtSource/MissionItems/vl_items.py", encoding="utf-8").read(), ns) 후
#      ns['begin']("Battery") → 모양 만들기 → ns['preview'](...) → ns['bake_export']()
# 단위 m, Blender Z = 위. 물건 바닥 중심이 원점. 앞(글자 쪽)은 -Y.
import bpy, bmesh, math, os
import numpy as np
from mathutils import Vector, Matrix

ROOT = "C:/Team-Cosmos"
OUT = ROOT + "/Assets/Map/Props/MissionItems"
S = {'col': None, 'kind': None}


# ------------------------------------------------------------------ 준비
def setup_engine():
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    p = bpy.context.preferences.addons['cycles'].preferences
    p.compute_device_type = 'OPTIX'
    p.get_devices()
    for d in p.devices:
        d.use = d.type == 'OPTIX'
    sc.cycles.device = 'GPU'
    sc.cycles.use_denoising = True


def begin(kind):
    setup_engine()
    S['kind'] = kind
    name = "Item_" + kind
    col = bpy.data.collections.get(name)
    if col is None:
        col = bpy.data.collections.new(name)
        bpy.context.scene.collection.children.link(col)
    for o in list(col.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    S['col'] = col
    for c in bpy.context.scene.collection.children:
        lc = bpy.context.view_layer.layer_collection.children.get(c.name)
        if lc is not None and c.name.startswith("Item_"):
            lc.exclude = c != col
    for o in list(bpy.context.scene.collection.objects):
        if o.type == 'MESH':
            bpy.data.objects.remove(o, do_unlink=True)   # 기본 큐브 등
    return col


def resume(kind):
    """이미 만든 물건을 지우지 않고 이어서 작업"""
    setup_engine()
    S['kind'] = kind
    S['col'] = bpy.data.collections["Item_" + kind]
    for c in bpy.context.scene.collection.children:
        lc = bpy.context.view_layer.layer_collection.children.get(c.name)
        if lc is not None and c.name.startswith("Item_"):
            lc.exclude = c != S['col']
    return S['col']


# ------------------------------------------------------------------ 모양
def _link(name, me, loc, rot, mat, decal=False):
    o = bpy.data.objects.new(name, me)
    S['col'].objects.link(o)
    o.location = loc
    o.rotation_euler = [math.radians(a) for a in rot]
    if mat is not None:
        me.materials.append(mat)
    if decal:
        o['decal'] = True
    return o


def _me(name, bm):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    return me


def bevel(o, w, seg=2, angle=40):
    if w and w > 0:
        m = o.modifiers.new("Bevel", 'BEVEL')
        m.width = w
        m.segments = seg
        m.limit_method = 'ANGLE'
        m.angle_limit = math.radians(angle)
        m.miter_outer = 'MITER_ARC'
        m.use_clamp_overlap = True
    return o


def box(name, size, loc=(0, 0, 0), rot=(0, 0, 0), mat=None, bev=0.002, seg=2):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    return bevel(_link(name, _me(name, bm), loc, rot, mat), bev, seg)


def cyl(name, r, depth, loc=(0, 0, 0), rot=(0, 0, 0), mat=None, n=48, bev=0.0015, seg=2, r2=None):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=n, radius1=r,
                          radius2=r if r2 is None else r2, depth=depth)
    return bevel(_link(name, _me(name, bm), loc, rot, mat), bev, seg)


def lathe(name, prof, loc=(0, 0, 0), rot=(0, 0, 0), mat=None, n=48, bev=0.0, seg=2):
    """prof = [(반지름, 높이), ...] 아래 중심 → 바깥 → 위 중심 순서면 닫힌 몸통"""
    bm = bmesh.new()
    vs = [bm.verts.new((r, 0, z)) for r, z in prof]
    es = [bm.edges.new((vs[i], vs[i + 1])) for i in range(len(vs) - 1)]
    bmesh.ops.spin(bm, geom=vs + es, cent=(0, 0, 0), axis=(0, 0, 1), angle=2 * math.pi, steps=n, use_merge=True)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.dissolve_degenerate(bm, dist=1e-7, edges=bm.edges)
    return bevel(_link(name, _me(name, bm), loc, rot, mat), bev, seg)


def rect(w, d, cx=0.0, cy=0.0):
    return [(cx - w / 2, cy - d / 2), (cx + w / 2, cy - d / 2), (cx + w / 2, cy + d / 2), (cx - w / 2, cy + d / 2)]


def decal(o):
    o['decal'] = True
    return o


def rr_pts(w, d, r, n=6):
    r = min(r, w / 2 - 1e-5, d / 2 - 1e-5)
    pts = []
    for cx, cy, a0 in ((w / 2 - r, d / 2 - r, 0), (-w / 2 + r, d / 2 - r, 90),
                       (-w / 2 + r, -d / 2 + r, 180), (w / 2 - r, -d / 2 + r, 270)):
        for i in range(n + 1):
            a = math.radians(a0 + 90 * i / n)
            pts.append((cx + r * math.cos(a), cy + r * math.sin(a)))
    return pts


def prism(name, pts, h, loc=(0, 0, 0), rot=(0, 0, 0), mat=None, bev=0.0, seg=2, decal=False):
    """XY 평면 다각형을 Z로 h만큼 세운 판 (가운데 기준)"""
    bm = bmesh.new()
    vs = [bm.verts.new((x, y, -h / 2)) for x, y in pts]
    f = bm.faces.new(vs)
    ext = bmesh.ops.extrude_face_region(bm, geom=[f])
    top = [e for e in ext['geom'] if isinstance(e, bmesh.types.BMVert)]
    bmesh.ops.translate(bm, vec=(0, 0, h), verts=top)
    o = _link(name, _me(name, bm), loc, rot, mat, decal)
    return bevel(o, bev, seg)


def rbox(name, w, d, h, r, loc=(0, 0, 0), rot=(0, 0, 0), mat=None, bev=0.0015, seg=2, n=6):
    """모서리가 둥근 직육면체 (위에서 본 모서리 반지름 r)"""
    return prism(name, rr_pts(w, d, r, n), h, loc, rot, mat, bev, seg)


def flat(name, pts, loc, rot=(0, 0, 0), mat=None):
    """두께 없는 무늬(인쇄) — 굽기 때만 쓰고 최종 모델엔 안 들어감"""
    bm = bmesh.new()
    vs = [bm.verts.new((x, y, 0)) for x, y in pts]
    bm.faces.new(vs)
    return _link(name, _me(name, bm), loc, rot, mat, decal=True)


def torus(name, R, r, loc=(0, 0, 0), rot=(0, 0, 0), mat=None, n1=40, n2=12):
    bm = bmesh.new()
    grid = []
    for i in range(n1):
        a = 2 * math.pi * i / n1
        row = []
        for j in range(n2):
            b = 2 * math.pi * j / n2
            rr = R + r * math.cos(b)
            row.append(bm.verts.new((rr * math.cos(a), rr * math.sin(a), r * math.sin(b))))
        grid.append(row)
    for i in range(n1):
        for j in range(n2):
            bm.faces.new((grid[i][j], grid[(i + 1) % n1][j], grid[(i + 1) % n1][(j + 1) % n2], grid[i][(j + 1) % n2]))
    return _link(name, _me(name, bm), loc, rot, mat)


def tube_path(name, pts, r, mat=None, n=12, loc=(0, 0, 0), rot=(0, 0, 0)):
    """점들을 잇는 둥근 막대 (손잡이·케이블)"""
    cu = bpy.data.curves.new(name, 'CURVE')
    cu.dimensions = '3D'
    sp = cu.splines.new('POLY')
    sp.points.add(len(pts) - 1)
    for p, q in zip(sp.points, pts):
        p.co = (q[0], q[1], q[2], 1)
    cu.bevel_depth = r
    cu.bevel_resolution = max(1, n // 4)
    cu.use_fill_caps = True
    o = bpy.data.objects.new(name + "_c", cu)
    S['col'].objects.link(o)
    o.location = loc
    o.rotation_euler = [math.radians(a) for a in rot]
    return _to_mesh(o, name, mat)


def _to_mesh(o, name, mat, decal=False):
    bpy.context.view_layer.update()
    deps = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(o.evaluated_get(deps))
    mw = o.matrix_world.copy()
    data = o.data
    bpy.data.objects.remove(o, do_unlink=True)
    if isinstance(data, bpy.types.Curve):
        bpy.data.curves.remove(data)
    ob = bpy.data.objects.new(name, me)
    S['col'].objects.link(ob)
    ob.matrix_world = mw
    me.materials.clear()
    if mat is not None:
        me.materials.append(mat)
    if decal:
        ob['decal'] = True
    return ob


def text(name, body, size, loc, rot=(0, 0, 0), mat=None, align='CENTER', extrude=0.0, spacing=1.0, decal=True, font=None):
    """글자. decal=True면 인쇄(굽기용), False면 튀어나온 글자(모델에 남음)"""
    cu = bpy.data.curves.new(name, 'FONT')
    cu.body = body
    cu.size = size
    cu.align_x = align
    cu.align_y = 'CENTER'
    cu.extrude = extrude
    cu.space_character = spacing
    if font:
        cu.font = bpy.data.fonts.load(font, check_existing=True)
    o = bpy.data.objects.new(name + "_c", cu)
    S['col'].objects.link(o)
    o.location = loc
    o.rotation_euler = [math.radians(a) for a in rot]
    return _to_mesh(o, name, mat, decal)


def text_ring(name, body, R, z, size, a_center=-90.0, mat=None, spacing=0.66):
    """원통(Z축, 반지름 R) 둘레에 글자를 한 자씩 휘어 붙임. a_center = 글 가운데 방향(도, -90 = 앞 -Y)"""
    out = []
    n = len(body)
    step = size * spacing / R
    for i, ch in enumerate(body):
        if ch == ' ':
            continue
        a = math.radians(a_center) + (i - (n - 1) / 2) * step
        out.append(text("%s %d" % (name, i), ch, size, loc=(math.cos(a) * R, math.sin(a) * R, z),
                        rot=(90, 0, math.degrees(a) + 90), mat=mat))
    return out


def boolean(target, cutter, op='DIFFERENCE'):
    m = target.modifiers.new("Bool_" + cutter.name, 'BOOLEAN')
    m.operation = op
    m.solver = 'EXACT'
    m.object = cutter
    # 불리언은 베벨보다 먼저
    while target.modifiers[0] != m:
        bpy.context.view_layer.objects.active = target
        with bpy.context.temp_override(object=target):
            bpy.ops.object.modifier_move_up(modifier=m.name)
    cutter.hide_render = True
    cutter.hide_viewport = True
    cutter['cutter'] = True
    return target


def mirror_x(o):
    m = o.modifiers.new("MirrorX", 'MIRROR')
    m.use_axis = (True, False, False)
    return o


def array(o, count, offset, merge=False):
    m = o.modifiers.new("Array", 'ARRAY')
    m.count = count
    m.use_relative_offset = False
    m.use_constant_offset = True
    m.constant_offset_displacement = offset
    m.use_merge_vertices = merge
    # 배열은 맨 앞(베벨보다 먼저)
    while o.modifiers[0] != m:
        with bpy.context.temp_override(object=o):
            bpy.ops.object.modifier_move_up(modifier=m.name)
    return o


def radial(o, count, axis_loc=(0, 0, 0)):
    """o를 원점(Z축) 기준으로 count개 돌려 복제한 뒤 하나로 합침"""
    objs = [o]
    for i in range(1, count):
        c = o.copy()
        c.data = o.data.copy()
        S['col'].objects.link(c)
        a = 2 * math.pi * i / count
        R = Matrix.Translation(axis_loc) @ Matrix.Rotation(a, 4, 'Z') @ Matrix.Translation(-Vector(axis_loc))
        c.matrix_world = R @ o.matrix_world
        objs.append(c)
    return join(o.name, objs)


def join(name, objs):
    bpy.context.view_layer.update()
    deps = bpy.context.evaluated_depsgraph_get()
    bm = bmesh.new()
    mats = []
    decal = all(o.get('decal') for o in objs)
    for o in objs:
        me = bpy.data.meshes.new_from_object(o.evaluated_get(deps))
        me.transform(o.matrix_world)
        idx = []
        for mm in me.materials:
            if mm not in mats:
                mats.append(mm)
            idx.append(mats.index(mm))
        for p in me.polygons:
            p.material_index = idx[p.material_index] if idx else 0
        bm.from_mesh(me)
        bpy.data.meshes.remove(me)
    for o in objs:
        bpy.data.objects.remove(o, do_unlink=True)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for mm in mats:
        me.materials.append(mm)
    ob = bpy.data.objects.new(name, me)
    S['col'].objects.link(ob)
    if decal:
        ob['decal'] = True
    return ob


# ------------------------------------------------------------------ 재질
def _new_mat(name):
    m = bpy.data.materials.get(name)
    if m is not None:
        bpy.data.materials.remove(m)
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new('ShaderNodeOutputMaterial')
    bsdf = nt.nodes.new('ShaderNodeBsdfPrincipled')
    nt.links.new(bsdf.outputs['BSDF'], out.inputs['Surface'])
    return m, nt, bsdf


def _n(nt, t, **kw):
    n = nt.nodes.new(t)
    for k, v in kw.items():
        if k == 'inputs':
            for ik, iv in v.items():
                n.inputs[ik].default_value = iv
        else:
            setattr(n, k, v)
    return n


def _math(nt, op, a, b=None, clamp=False):
    n = nt.nodes.new('ShaderNodeMath')
    n.operation = op
    n.use_clamp = clamp
    for i, v in enumerate((a, b)):
        if v is None:
            continue
        if isinstance(v, (int, float)):
            n.inputs[i].default_value = v
        else:
            nt.links.new(v, n.inputs[i])
    return n.outputs[0]


def _maprange(nt, v, f0, f1, t0=0.0, t1=1.0):
    n = nt.nodes.new('ShaderNodeMapRange')
    n.clamp = True
    nt.links.new(v, n.inputs['Value'])
    n.inputs['From Min'].default_value = f0
    n.inputs['From Max'].default_value = f1
    n.inputs['To Min'].default_value = t0
    n.inputs['To Max'].default_value = t1
    return n.outputs['Result']


def _mixc(nt, fac, a, b, blend='MIX'):
    n = nt.nodes.new('ShaderNodeMix')
    n.data_type = 'RGBA'
    n.blend_type = blend
    n.clamp_result = True
    for sock, v in (('Factor', fac), ('A', a), ('B', b)):
        idx = {'Factor': 0, 'A': 6, 'B': 7}[sock]
        if isinstance(v, (int, float)):
            n.inputs[idx].default_value = v
        elif isinstance(v, tuple):
            n.inputs[idx].default_value = v if len(v) == 4 else (*v, 1)
        else:
            nt.links.new(v, n.inputs[idx])
    return n.outputs[2]


def surface(name, color, rough=0.5, metal=0.0, wear=0.0, under=(0.55, 0.55, 0.56), under_rough=0.3,
            grime=0.5, bump=0.15, scratch=0.0, emission=None, strength=0.0, noise_scale=30.0,
            brushed=False, color_var=0.08, hazard=None, under_metal=1.0, edge_dist=0.0022):
    """칠/금속/플라스틱 공용. wear=모서리 칠 벗겨짐, grime=틈 때, scratch=긁힘, brushed=결 있는 금속,
    hazard=(색2, 줄 폭) 이면 대각선 경고 줄무늬"""
    m, nt, bsdf = _new_mat(name)
    L = nt.links.new
    tc = _n(nt, 'ShaderNodeTexCoord')
    co = tc.outputs['Object']
    n1 = _n(nt, 'ShaderNodeTexNoise', inputs={'Scale': noise_scale, 'Detail': 8.0, 'Roughness': 0.6})
    L(co, n1.inputs['Vector'])
    n2 = _n(nt, 'ShaderNodeTexNoise', inputs={'Scale': 6.0, 'Detail': 4.0, 'Roughness': 0.5})
    L(co, n2.inputs['Vector'])
    # 모서리 (볼록한 곳)
    ao_in = _n(nt, 'ShaderNodeAmbientOcclusion', inside=True, only_local=True, samples=8, inputs={'Distance': edge_dist})
    edge = _maprange(nt, ao_in.outputs['AO'], 0.95, 0.55)
    # 틈 (오목한 곳)
    ao = _n(nt, 'ShaderNodeAmbientOcclusion', only_local=True, samples=16, inputs={'Distance': 0.03})
    cav = _maprange(nt, ao.outputs['AO'], 1.0, 0.35)          # 0 = 트인 곳, 1 = 깊은 틈

    # 칠 벗겨짐
    if wear > 0:
        w = _math(nt, 'ADD', edge, _math(nt, 'MULTIPLY', _math(nt, 'SUBTRACT', n1.outputs['Fac'], 0.5), 1.6))
        thr = 1.0 - wear * 0.55
        wearm = _maprange(nt, w, thr, thr + 0.06)
    else:
        wearm = None
    # 긁힘
    if scratch > 0:
        mp = _n(nt, 'ShaderNodeMapping', inputs={'Scale': (1.0, 1.0, 1.0)})
        L(co, mp.inputs['Vector'])
        mp.inputs['Scale'].default_value = (3.0, 3.0, 3.0)
        mp.inputs['Rotation'].default_value = (0.4, 0.9, 0.2)
        mp2 = _n(nt, 'ShaderNodeMapping')
        L(mp.outputs['Vector'], mp2.inputs['Vector'])
        mp2.inputs['Scale'].default_value = (1.0, 45.0, 1.0)
        sn = _n(nt, 'ShaderNodeTexNoise', inputs={'Scale': 12.0, 'Detail': 2.0})
        L(mp2.outputs['Vector'], sn.inputs['Vector'])
        line = _maprange(nt, _math(nt, 'ABSOLUTE', _math(nt, 'SUBTRACT', sn.outputs['Fac'], 0.5)), 0.012, 0.0)
        gate = _maprange(nt, n2.outputs['Fac'], 0.62 - scratch * 0.2, 0.7 - scratch * 0.2)
        scr = _math(nt, 'MULTIPLY', line, gate)
        wearm = scr if wearm is None else _math(nt, 'MAXIMUM', wearm, scr)

    # 바탕색 (+ 경고 줄무늬)
    base = (*color, 1)
    base_sock = None
    if hazard:
        wave = _n(nt, 'ShaderNodeTexWave', wave_type='BANDS', bands_direction='DIAGONAL', wave_profile='SAW',
                  inputs={'Scale': 0.6283 / (2.0 * hazard[1]), 'Distortion': 0.0, 'Detail': 0.0})   # hazard[1] = 줄 하나 폭
        mpz = _n(nt, 'ShaderNodeMapping')
        L(co, mpz.inputs['Vector'])
        mpz.inputs['Scale'].default_value = (1.0, 1.0, 1.0)
        L(mpz.outputs['Vector'], wave.inputs['Vector'])
        band = _maprange(nt, wave.outputs['Fac'], 0.49, 0.51)
        base_sock = _mixc(nt, band, base, (*hazard[0], 1))
    var = _maprange(nt, n2.outputs['Fac'], 0.3, 0.7, 1.0 - color_var, 1.0 + color_var)
    col = _mixc(nt, 1.0, base_sock if base_sock is not None else base, (1, 1, 1, 1), 'MULTIPLY')
    varc = _n(nt, 'ShaderNodeCombineColor')
    for i in range(3):
        L(var, varc.inputs[i])
    col = _mixc(nt, 1.0, col, varc.outputs[0], 'MULTIPLY')
    # 때
    dirt = _math(nt, 'MULTIPLY', cav, grime)
    dirt = _math(nt, 'ADD', dirt, _math(nt, 'MULTIPLY', _maprange(nt, n2.outputs['Fac'], 0.55, 0.75), grime * 0.35))
    dirt = _math(nt, 'MINIMUM', dirt, 0.85)
    col = _mixc(nt, dirt, col, (0.035, 0.03, 0.025, 1))
    if wearm is not None:
        ucol = _mixc(nt, n1.outputs['Fac'], (*[c * 0.8 for c in under], 1), (*under, 1))
        col = _mixc(nt, wearm, col, ucol)
    L(col, bsdf.inputs['Base Color'])

    # 금속성
    if wearm is not None and abs(under_metal - metal) > 0.01:
        L(_math(nt, 'ADD', _math(nt, 'MULTIPLY', wearm, under_metal - metal), metal, clamp=True), bsdf.inputs['Metallic'])
    else:
        bsdf.inputs['Metallic'].default_value = metal
    # 거칠기
    rr = _math(nt, 'ADD', rough, _math(nt, 'MULTIPLY', _math(nt, 'SUBTRACT', n1.outputs['Fac'], 0.5), 0.3))
    if brushed:
        mpb = _n(nt, 'ShaderNodeMapping')
        L(co, mpb.inputs['Vector'])
        mpb.inputs['Scale'].default_value = (1.0, 1.0, 250.0)
        bn = _n(nt, 'ShaderNodeTexNoise', inputs={'Scale': 30.0, 'Detail': 3.0})
        L(mpb.outputs['Vector'], bn.inputs['Vector'])
        rr = _math(nt, 'ADD', rr, _math(nt, 'MULTIPLY', _math(nt, 'SUBTRACT', bn.outputs['Fac'], 0.5), 0.25))
    rr = _math(nt, 'ADD', rr, _math(nt, 'MULTIPLY', dirt, 0.25), clamp=True)
    if wearm is not None:
        rr = _math(nt, 'ADD', _math(nt, 'MULTIPLY', rr, _math(nt, 'SUBTRACT', 1.0, wearm)),
                   _math(nt, 'MULTIPLY', wearm, under_rough), clamp=True)
    L(rr, bsdf.inputs['Roughness'])

    # 요철
    if bump > 0:
        h = _math(nt, 'MULTIPLY', n1.outputs['Fac'], 0.25)
        if wearm is not None:
            h = _math(nt, 'SUBTRACT', h, _math(nt, 'MULTIPLY', wearm, 0.6))
        bp = _n(nt, 'ShaderNodeBump', inputs={'Strength': bump, 'Distance': 0.0006})
        L(h, bp.inputs['Height'])
        L(bp.outputs['Normal'], bsdf.inputs['Normal'])

    if emission is not None and strength > 0:
        bsdf.inputs['Emission Color'].default_value = (*emission, 1)
        bsdf.inputs['Emission Strength'].default_value = strength
    return m


def ink(name, color=(0.02, 0.02, 0.02), rough=0.5, metal=0.0, emission=None, strength=0.0):
    """인쇄·라벨용 단색"""
    m, nt, bsdf = _new_mat(name)
    bsdf.inputs['Base Color'].default_value = (*color, 1)
    bsdf.inputs['Roughness'].default_value = rough
    bsdf.inputs['Metallic'].default_value = metal
    if emission is not None and strength > 0:
        bsdf.inputs['Emission Color'].default_value = (*emission, 1)
        bsdf.inputs['Emission Strength'].default_value = strength
    return m


def glow(name, color, strength=4.0, base=None):
    return surface(name, base or tuple(c * 0.35 for c in color), rough=0.25, metal=0.0, grime=0.05, bump=0.0,
                   emission=color, strength=strength, color_var=0.02)


# ------------------------------------------------------------------ 미리보기
def preview(path, res=700, yaw=35, pitch=24, dist=None, objs=None, samples=48, target=None):
    sc = bpy.context.scene
    objs = objs or [o for o in S['col'].objects if o.type == 'MESH' and not o.get('cutter')]
    bpy.context.view_layer.update()
    pts = [o.matrix_world @ Vector(c) for o in objs for c in o.bound_box]
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    c = target or (lo + hi) / 2
    size = (hi - lo).length
    dist = dist or size * 2.1
    cam = bpy.data.objects.get("PrevCam")
    if cam is None:
        cam = bpy.data.objects.new("PrevCam", bpy.data.cameras.new("PrevCam"))
        sc.collection.objects.link(cam)
    cam.data.lens = 70
    yr, pr = math.radians(yaw), math.radians(pitch)
    d = Vector((math.sin(yr) * math.cos(pr), -math.cos(yr) * math.cos(pr), math.sin(pr)))
    cam.location = c + d * dist
    cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
    cam.data.clip_start = 0.01
    sc.camera = cam
    for nm, loc, en, sz, col in (("PrevKey", (-1.2, -1.6, 1.6), 60, 1.2, (1, 0.96, 0.9)),
                                 ("PrevRim", (1.4, 1.4, 1.0), 45, 1.0, (0.7, 0.85, 1.0))):
        l = bpy.data.objects.get(nm)
        if l is None:
            l = bpy.data.objects.new(nm, bpy.data.lights.new(nm, 'AREA'))
            sc.collection.objects.link(l)
        l.data.energy = en * max(size, 0.25) ** 2 * 4
        l.data.size = sz * max(size, 0.25) * 2
        l.data.color = col
        l.location = c + Vector(loc) * max(size, 0.25) * 2.2
        l.rotation_euler = (c - l.location).to_track_quat('-Z', 'Y').to_euler()
    w = sc.world or bpy.data.worlds.new("World")
    sc.world = w
    w.use_nodes = True
    w.node_tree.nodes['Background'].inputs['Color'].default_value = (0.045, 0.05, 0.06, 1)
    w.node_tree.nodes['Background'].inputs['Strength'].default_value = 1.0
    sc.render.resolution_x = res
    sc.render.resolution_y = res
    sc.render.resolution_percentage = 100
    sc.cycles.samples = samples
    sc.render.film_transparent = False
    sc.view_settings.view_transform = 'AgX'
    sc.render.image_settings.file_format = 'PNG'
    sc.render.filepath = path
    hidden = []
    for o in sc.objects:
        if o.type == 'MESH' and o not in objs and not o.hide_render:
            o.hide_render = True
            hidden.append(o)
    bpy.ops.render.render(write_still=True)
    for o in hidden:
        o.hide_render = False
    return path


# ------------------------------------------------------------------ 굽기·내보내기
def _merged(name, objs, triangulate=False):
    bpy.context.view_layer.update()
    deps = bpy.context.evaluated_depsgraph_get()
    bm = bmesh.new()
    mats = []
    for o in objs:
        me = bpy.data.meshes.new_from_object(o.evaluated_get(deps))
        me.transform(o.matrix_world)
        if o.matrix_world.determinant() < 0:
            me.flip_normals()
        idx = []
        for mm in me.materials:
            if mm not in mats:
                mats.append(mm)
            idx.append(mats.index(mm))
        for p in me.polygons:
            p.material_index = idx[p.material_index] if idx else 0
        bm.from_mesh(me)
        bpy.data.meshes.remove(me)
    if triangulate:
        bmesh.ops.triangulate(bm, faces=bm.faces, quad_method='BEAUTY', ngon_method='BEAUTY')
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for mm in mats:
        me.materials.append(mm)
    me.shade_smooth()
    me.set_sharp_from_angle(angle=math.radians(36))
    ob = bpy.data.objects.new(name, me)
    S['col'].objects.link(ob)
    return ob


def _img(name, size, noncolor):
    im = bpy.data.images.get(name)
    if im is not None:
        bpy.data.images.remove(im)
    im = bpy.data.images.new(name, size, size, alpha=True, float_buffer=False)
    im.colorspace_settings.name = 'Non-Color' if noncolor else 'sRGB'
    return im


def _px(im):
    a = np.empty(len(im.pixels), np.float32)
    im.pixels.foreach_get(a)
    return a.reshape(-1, 4)


class _Swap:
    """HIGH 재질의 특정 입력을 빛(Emission)으로 바꿔 그대로 굽는다"""
    def __init__(self, mats, socket):
        self.items = []
        for m in mats:
            nt = m.node_tree
            bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
            out = next(n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL')
            em = nt.nodes.new('ShaderNodeEmission')
            em.inputs['Strength'].default_value = 1.0
            inp = bsdf.inputs[socket]
            if socket == 'Emission Color' and bsdf.inputs['Emission Strength'].default_value <= 0:
                em.inputs['Color'].default_value = (0, 0, 0, 1)
            elif inp.is_linked:
                nt.links.new(inp.links[0].from_socket, em.inputs['Color'])
            else:
                v = inp.default_value
                em.inputs['Color'].default_value = (v, v, v, 1) if isinstance(v, float) else tuple(v)
            nt.links.new(em.outputs[0], out.inputs['Surface'])
            self.items.append((nt, bsdf, out, em))

    def restore(self):
        for nt, bsdf, out, em in self.items:
            nt.links.new(bsdf.outputs['BSDF'], out.inputs['Surface'])
            nt.nodes.remove(em)


def bake_export(size=1024, ao_mix=0.55, emission_intensity=None, cage=0.004):
    kind = S['kind']
    col = S['col']
    sc = bpy.context.scene
    for o in list(col.objects):
        if o.name.startswith(("HIGH_", "LOW_")) or o.name == kind:
            bpy.data.objects.remove(o, do_unlink=True)
    parts = [o for o in col.objects if o.type == 'MESH' and not o.get('cutter')]
    high = _merged("HIGH_" + kind, parts)
    low = _merged(kind, [p for p in parts if not p.get('decal')], triangulate=True)
    for p in parts:
        p.hide_render = True
        p.hide_viewport = True
    high_mats = [m for m in high.data.materials if m is not None]

    # UV
    bpy.ops.object.select_all(action='DESELECT')
    bpy.context.view_layer.objects.active = low
    low.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.003, area_weight=0.0,
                             correct_aspect=True, scale_to_bounds=False)
    bpy.ops.uv.pack_islands(margin=0.004, rotate=True)
    bpy.ops.object.mode_set(mode='OBJECT')

    # 낮은 모델: 굽기용 재질 하나
    bm_name = "M_" + kind
    old = bpy.data.materials.get(bm_name)
    if old is not None:
        bpy.data.materials.remove(old)
    bmat = bpy.data.materials.new(bm_name)
    bmat.use_nodes = True
    tex = bmat.node_tree.nodes.new('ShaderNodeTexImage')
    bmat.node_tree.nodes.active = tex
    low.data.materials.clear()
    low.data.materials.append(bmat)
    for p in low.data.polygons:
        p.material_index = 0

    sc.render.bake.use_selected_to_active = True
    sc.render.bake.cage_extrusion = cage
    sc.render.bake.max_ray_distance = cage * 3
    sc.render.bake.margin = 8
    sc.render.bake.margin_type = 'EXTEND'
    sc.render.bake.use_clear = True

    def run(img, typ, samples, **kw):
        tex.image = img
        sc.cycles.samples = samples
        bpy.ops.object.select_all(action='DESELECT')
        high.hide_render = False
        high.hide_viewport = False
        high.select_set(True)
        low.select_set(True)
        bpy.context.view_layer.objects.active = low
        bpy.ops.object.bake(type=typ, **kw)

    imgs = {}
    for key, socket, nc in (('base', 'Base Color', False), ('metal', 'Metallic', True),
                            ('rough', 'Roughness', True), ('emit', 'Emission Color', False)):
        if key == 'emit' and not any(next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
                                     .inputs['Emission Strength'].default_value > 0 for m in high_mats):
            continue
        im = _img("bake_%s_%s" % (kind, key), size, nc)
        sw = _Swap(high_mats, socket)
        try:
            run(im, 'EMIT', 32)
        finally:
            sw.restore()
        imgs[key] = im
    imgs['normal'] = _img("bake_%s_normal" % kind, size, True)
    run(imgs['normal'], 'NORMAL', 8, normal_space='TANGENT')
    imgs['ao'] = _img("bake_%s_ao" % kind, size, True)
    run(imgs['ao'], 'AO', 64)

    d = OUT + "/" + kind
    td = d + "/Textures"
    os.makedirs(td, exist_ok=True)

    def save(arr, name, noncolor):
        im = bpy.data.images.get(name) or bpy.data.images.new(name, size, size, alpha=True)
        im.colorspace_settings.name = 'Non-Color' if noncolor else 'sRGB'
        im.pixels.foreach_set(np.ascontiguousarray(arr, dtype=np.float32).ravel())
        im.filepath_raw = td + "/" + name + ".png"
        im.file_format = 'PNG'
        im.save()

    base = _px(imgs['base']).copy()
    ao = _px(imgs['ao'])[:, :1]
    base[:, :3] *= 1.0 - ao_mix * (1.0 - ao)
    base[:, 3] = 1
    save(base, "T_%s_BaseColor" % kind, False)
    ms = np.zeros((size * size, 4), np.float32)
    ms[:, 0] = _px(imgs['metal'])[:, 0]
    ms[:, 3] = 1.0 - _px(imgs['rough'])[:, 0]
    save(ms, "T_%s_MetallicSmoothness" % kind, True)
    nrm = _px(imgs['normal']).copy()
    nrm[:, 3] = 1
    save(nrm, "T_%s_Normal" % kind, True)
    if 'emit' in imgs:
        em = _px(imgs['emit']).copy()
        em[:, 3] = 1
        save(em, "T_%s_Emission" % kind, False)

    # 내보내기 (바닥 중심 원점, 텍스처 연결은 Unity에서)
    low.data.materials[0].name = "M_" + kind
    bpy.ops.object.select_all(action='DESELECT')
    low.select_set(True)
    bpy.context.view_layer.objects.active = low
    high.hide_render = True
    high.hide_viewport = True
    bpy.ops.export_scene.fbx(filepath=d + "/" + kind + ".fbx", use_selection=True, object_types={'MESH'},
                             apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z',
                             axis_up='Y', bake_space_transform=True, mesh_smooth_type='OFF', use_mesh_modifiers=True,
                             add_leaf_bones=False, path_mode='STRIP', use_tspace=True)
    tris = sum(len(p.vertices) - 2 for p in low.data.polygons)
    return {"kind": kind, "tris": tris, "high_tris": sum(len(p.vertices) - 2 for p in high.data.polygons),
            "emission": 'emit' in imgs, "dir": d}
