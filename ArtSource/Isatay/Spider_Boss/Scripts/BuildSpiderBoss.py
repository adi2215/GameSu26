"""
Босс этажа 2 — «Инкубатор»: паук, в брюшке которого в клетках-сотах заточены души.
Процедурная low-poly модель для Unity; ноги — отдельные сегменты (бедро, голень) под процедурный IK в игре.

Части (каждая — отдельный меш в одном FBX):
    Spider_Thorax   — головогрудь с головой, 8 красными глазами, шипами и тазиками ног. Pivot — стебелёк (сочленение с брюшком).
    Spider_Abdomen  — брюшко-инкубатор: полая костяная клетка (рёбра) над чашей со светящейся стенкой, шипы.
                      Внутри пусто — там летают души (в игре: 18 CagedSoul и частицы). Pivot — стебелёк.
    Spider_Fang     — хелицера (клык). Pivot — основание, смотрит вниз-вперёд. В игре ставится дважды (зеркально).
    Spider_Femur    — бедро ноги: от тазика вдоль «вперёд» (Blender -Y = Unity +Z), длина FEMUR.
    Spider_Tibia    — голень с когтем: от колена вдоль «вперёд», длина TIBIA (кончик когтя — ступня).

Положения тазиков, клеток с душами и хелицер пишутся в JSON (уже в координатах Unity, относительно стебелька):
    Assets/_Project/Isatay/Art/Bosses/Spider/Models/SpiderBoss_Sockets.json

Оси: Blender Z вверх, морда паука смотрит в -Y (в Unity это +Z). Размер — метры, Вела в игре ~2.4 м.

Запуск в Blender:
    ns = {}; exec(open(".../BuildSpiderBoss.py").read(), ns); scene = ns["build"](); ns["export"](scene)
Сцена «SpiderBoss» создаётся отдельно (текущий файл не трогается), результат:
    ArtSource/Isatay/Spider_Boss/Blender/SpiderBoss.blend
    ArtSource/Isatay/Spider_Boss/Export/SM_SpiderBoss.fbx (+ копия в Assets/_Project/Isatay/Art/Bosses/Spider/Models)
"""
import json
import math
import os
import shutil

import bmesh
import bpy
from mathutils import Matrix, Vector

ROOT = "/Users/is/dev/solo/slop/GameSu26"
OUT_DIR = ROOT + "/ArtSource/Isatay/Spider_Boss"
UNITY_DIR = ROOT + "/Assets/_Project/Isatay/Art/Bosses/Spider/Models"
SCENE = "SpiderBoss"

FEMUR = 3.4
TIBIA = 4.3

# Головогрудь: центр и полуоси
THORAX_C = Vector((0.0, -1.15, 0.1))
THORAX_R = Vector((1.2, 1.4, 0.62))
# Брюшко-инкубатор: центр, полуоси, наклон (задний край приподнят)
ABD_C = Vector((0.0, 3.3, 1.2))
ABD_R = Vector((2.55, 3.45, 2.05))
ABD_TILT = math.radians(-14.0)

# Материалы (в Unity подменяются по имени — SP_*)
MATS = [
    ("SP_Bone", (0.46, 0.41, 0.34)),     # решётка брюшка, прутья клеток
    ("SP_Chitin", (0.12, 0.08, 0.06)),   # панцирь, ноги
    ("SP_Glass", (0.35, 0.9, 1.0)),      # светящаяся стенка внутри полого брюшка
    ("SP_Eye", (1.0, 0.08, 0.04)),       # глаза
    ("SP_Claw", (0.06, 0.045, 0.04)),    # когти, клыки, шипы
    ("SP_Ember", (1.0, 0.25, 0.08)),     # красное свечение снизу
]
BONE, CHITIN, GLASS, EYE, CLAW, EMBER = range(6)


# ---------------------------------------------------------------------------
# Построитель меша
# ---------------------------------------------------------------------------

class Mesh:
    def __init__(self):
        self.bm = bmesh.new()
        self.mat = 0
        self.inner = []   # грани, которые смотрят внутрь (стенка полого брюшка)
        self.outer = []   # открытая поверхность, которая смотрит наружу (панцирь чаши)

    def _tag(self, before):
        for f in set(self.bm.faces) - before:
            f.material_index = self.mat

    def ellipsoid(self, center, radii, seg=12, rings=8, rot=None):
        before = set(self.bm.faces)
        m = Matrix.Translation(center) @ (rot or Matrix.Identity(4)) @ Matrix.Diagonal((radii[0], radii[1], radii[2], 1.0))
        bmesh.ops.create_uvsphere(self.bm, u_segments=seg, v_segments=rings, radius=1.0, matrix=m)
        self._tag(before)

    def tube(self, pts, radii, sides=6, cap_start=True, cap_end=True, twist=0.0):
        """Труба по ломаной: кольца в плоскостях, перпендикулярных направлению (параллельный перенос рамки)."""
        before = set(self.bm.faces)
        pts = [Vector(p) for p in pts]
        tangents = []
        for i in range(len(pts)):
            a = pts[max(0, i - 1)]
            b = pts[min(len(pts) - 1, i + 1)]
            tangents.append((b - a).normalized())
        up = Vector((0, 0, 1)) if abs(tangents[0].z) < 0.9 else Vector((1, 0, 0))
        normal = (up - tangents[0] * up.dot(tangents[0])).normalized()
        rings = []
        for i, (p, t) in enumerate(zip(pts, tangents)):
            if i > 0:
                normal = (normal - t * normal.dot(t)).normalized()
            binormal = t.cross(normal)
            ring = []
            for k in range(sides):
                a = 2 * math.pi * k / sides + twist
                d = normal * math.cos(a) + binormal * math.sin(a)
                ring.append(self.bm.verts.new(p + d * radii[i]))
            rings.append(ring)
        for ra, rb in zip(rings, rings[1:]):
            for k in range(sides):
                j = (k + 1) % sides
                self.bm.faces.new((ra[k], ra[j], rb[j], rb[k]))
        if cap_start and radii[0] > 1e-4:
            self.bm.faces.new(list(reversed(rings[0])))
        if cap_end and radii[-1] > 1e-4:
            self.bm.faces.new(rings[-1])
        self._tag(before)
        return rings

    def cone(self, base, direction, length, radius, sides=5):
        direction = Vector(direction).normalized()
        before = set(self.bm.faces)
        up = Vector((0, 0, 1)) if abs(direction.z) < 0.9 else Vector((1, 0, 0))
        n = direction.cross(up).normalized()
        b = direction.cross(n)
        ring = [self.bm.verts.new(Vector(base) + (n * math.cos(2 * math.pi * k / sides) + b * math.sin(2 * math.pi * k / sides)) * radius)
                for k in range(sides)]
        tip = self.bm.verts.new(Vector(base) + direction * length)
        for k in range(sides):
            self.bm.faces.new((ring[k], ring[(k + 1) % sides], tip))
        self.bm.faces.new(list(reversed(ring)))
        self._tag(before)

    def hook(self, base, direction, bend, length, radius, steps=4, sides=5):
        """Изогнутый коготь: сужающаяся труба, загибающаяся в сторону bend."""
        direction = Vector(direction).normalized()
        bend = Vector(bend).normalized()
        pts, radii = [], []
        p = Vector(base)
        d = direction.copy()
        for i in range(steps + 1):
            pts.append(p.copy())
            radii.append(radius * (1.0 - i / steps) + 0.004)
            d = (d + bend * (0.45 / steps)).normalized()
            p = p + d * (length / steps)
        self.tube(pts, radii, sides, cap_start=True, cap_end=True)

    def box(self, center, size, rot=None):
        before = set(self.bm.faces)
        m = Matrix.Translation(center) @ (rot or Matrix.Identity(4)) @ Matrix.Diagonal((size[0], size[1], size[2], 1.0))
        bmesh.ops.create_cube(self.bm, size=1.0, matrix=m)
        self._tag(before)

    def to_object(self, name, collection, materials):
        if not self.inner:
            bmesh.ops.remove_doubles(self.bm, verts=self.bm.verts, dist=1e-5)
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        if self.inner:
            # recalc развернул внутреннюю стенку наружу — смотрим ею внутрь (к центру брюшка)
            for f in self.inner:
                if f.normal.dot(f.calc_center_median() - ABD_C) > 0:
                    f.normal_flip()
            for f in self.outer:
                if f.normal.dot(f.calc_center_median() - ABD_C) < 0:
                    f.normal_flip()
        me = bpy.data.meshes.new(name)
        self.bm.to_mesh(me)
        self.bm.free()
        for mat in materials:
            me.materials.append(mat)
        for p in me.polygons:
            p.use_smooth = False
        obj = bpy.data.objects.new(name, me)
        collection.objects.link(obj)
        return obj


def make_materials():
    out = []
    for name, color in MATS:
        mat = bpy.data.materials.get(name) or bpy.data.materials.new(name)
        mat.use_nodes = True
        bsdf = next((n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
        if bsdf is not None:
            bsdf.inputs["Base Color"].default_value = (*color, 1.0)
            if name in ("SP_Glass", "SP_Eye", "SP_Ember"):
                for key in ("Emission Color", "Emission"):
                    if key in bsdf.inputs:
                        bsdf.inputs[key].default_value = (*color, 1.0)
                        break
                if "Emission Strength" in bsdf.inputs:
                    bsdf.inputs["Emission Strength"].default_value = 2.0
        mat.diffuse_color = (*color, 1.0)
        out.append(mat)
    return out


def to_unity(v):
    """Blender (X, Y, Z) → Unity при экспорте -Z forward / Y up: морда (-Y) → +Z."""
    return {"x": round(-v.x, 4), "y": round(v.z, 4), "z": round(-v.y, 4)}


# ---------------------------------------------------------------------------
# Головогрудь
# ---------------------------------------------------------------------------

HIP_ANGLES = [38.0, 72.0, 106.0, 140.0]   # от «вперёд», по часовой — передняя пара первая


def hip_point(angle_deg, side):
    a = math.radians(angle_deg)
    return THORAX_C + Vector((side * THORAX_R.x * 0.92 * math.sin(a), -THORAX_R.y * 0.9 * math.cos(a), -0.05))


def build_thorax(col, mats):
    m = Mesh()
    m.mat = CHITIN
    m.ellipsoid(THORAX_C, THORAX_R, seg=14, rings=8)
    # Карапакс — приподнятая пластина и гребень
    m.ellipsoid(THORAX_C + Vector((0, 0.1, 0.42)), Vector((0.85, 1.05, 0.32)), seg=10, rings=6)
    for i, y in enumerate((-0.6, -1.15, -1.7)):
        m.box(Vector((0, y, 0.78 - i * 0.04)), Vector((0.22, 0.42, 0.16)))
    # Голова
    head_c = Vector((0, -2.45, 0.32))
    m.ellipsoid(head_c, Vector((0.78, 0.62, 0.5)), seg=10, rings=6)
    # Глаза: пара больших спереди и три пары поменьше
    m.mat = EYE
    eyes = [((0.24, -2.98, 0.5), 0.15), ((0.5, -2.85, 0.6), 0.1), ((0.17, -2.82, 0.76), 0.085), ((0.66, -2.62, 0.5), 0.075)]
    for (x, y, z), r in eyes:
        for side in (-1, 1):
            m.ellipsoid(Vector((x * side, y, z)), Vector((r, r, r)), seg=6, rings=4)
    # Шипы на спине головогруди
    m.mat = CLAW
    for side in (-1, 1):
        for y, length in ((-0.5, 0.5), (-1.3, 0.62), (-1.9, 0.4)):
            base = Vector((side * 0.42, y, 0.62))
            m.cone(base, Vector((side * 0.55, 0.45, 1.0)), length, 0.11)
    # Тазики ног
    m.mat = CHITIN
    hips = {}
    for side, prefix in ((1, "L"), (-1, "R")):
        for i, ang in enumerate(HIP_ANGLES):
            p = hip_point(ang, side)
            m.ellipsoid(p, Vector((0.36, 0.36, 0.32)), seg=8, rings=5)
            m.mat = BONE
            m.ellipsoid(p + (p - THORAX_C).normalized() * 0.22 + Vector((0, 0, 0.05)), Vector((0.2, 0.2, 0.2)), seg=6, rings=4)
            m.mat = CHITIN
            hips[f"{prefix}{i + 1}"] = p + (p - THORAX_C).normalized() * 0.3
    # Красное свечение снизу
    m.mat = EMBER
    m.ellipsoid(THORAX_C + Vector((0, 0, -0.5)), Vector((0.7, 0.9, 0.12)), seg=10, rings=4)
    # Стебелёк к брюшку
    m.mat = CHITIN
    m.tube([(0, -0.2, 0.15), (0, 0.25, 0.3), (0, 0.55, 0.5)], [0.38, 0.32, 0.4], sides=8)
    obj = m.to_object("Spider_Thorax", col, mats)
    fangs = [Vector((side * 0.27, -2.86, 0.02)) for side in (1, -1)]
    return obj, hips, fangs


def build_fang(col, mats):
    m = Mesh()
    m.mat = CHITIN
    # Основание хелицеры — толстый сегмент вниз, затем загнутый клык
    m.tube([(0, 0, 0.12), (0, -0.12, -0.25), (0, -0.2, -0.55)], [0.2, 0.17, 0.12], sides=6)
    m.mat = CLAW
    m.hook(Vector((0, -0.2, -0.55)), Vector((0, -0.35, -1.0)), Vector((0, 1.0, 0.3)), 0.62, 0.1, steps=4, sides=5)
    return m.to_object("Spider_Fang", col, mats)


# ---------------------------------------------------------------------------
# Брюшко-инкубатор
# ---------------------------------------------------------------------------

ABD_ROT = Matrix.Rotation(ABD_TILT, 4, "X")
LATITUDES = [-0.8, -0.55, -0.28, 0.0, 0.28, 0.55, 0.8]           # рёбра поперёк (доля полуоси Y)
MERIDIANS = [0, 30, -30, 62, -62, 100, -100, 140, -140, 180]      # продольные рёбра (угол от верха)
BOWL_EDGE = 100.0   # ниже этого угла от верха брюшко закрыто чашей, выше — только решётка


def abd_local(t, phi_deg, scale=1.0):
    s = math.sqrt(max(0.0, 1.0 - t * t))
    phi = math.radians(phi_deg)
    return Vector((ABD_R.x * s * math.sin(phi), ABD_R.y * t, ABD_R.z * s * math.cos(phi))) * scale


def abd_point(t, phi_deg, lift=0.0):
    """Точка на поверхности брюшка: t — вдоль (−1 перед … 1 зад), phi — угол от верха. lift — отступ по нормали."""
    local = abd_local(t, phi_deg)
    normal = Vector((local.x / ABD_R.x ** 2, local.y / ABD_R.y ** 2, local.z / ABD_R.z ** 2)).normalized()
    rot = ABD_ROT.to_3x3()
    p = ABD_C + rot @ local
    n = rot @ normal
    return p + n * lift, n


def bowl(m, lift, inner):
    """Нижняя чаша брюшка (|phi| > BOWL_EDGE): снаружи панцирь, изнутри светящаяся стенка."""
    ts = [-0.995 + 1.99 * i / 18 for i in range(19)]
    phis = [BOWL_EDGE + (360 - 2 * BOWL_EDGE) * j / 14 for j in range(15)]
    grid = [[m.bm.verts.new(abd_point(t, ph, lift)[0]) for ph in phis] for t in ts]
    faces = []
    for i in range(len(ts) - 1):
        for j in range(len(phis) - 1):
            quad = (grid[i][j], grid[i][j + 1], grid[i + 1][j + 1], grid[i + 1][j])
            f = m.bm.faces.new(quad)
            f.material_index = m.mat
            faces.append(f)
    (m.inner if inner else m.outer).extend(faces)


def build_abdomen(col, mats):
    m = Mesh()
    # Брюшко полое: снизу чаша (панцирь снаружи, светящаяся стенка внутри), сверху и по бокам — костяная клетка.
    # Внутри летают души (в игре — CagedSoul и частицы).
    m.mat = CHITIN
    bowl(m, 0.0, False)
    m.mat = GLASS
    bowl(m, -0.08, True)
    # Решётка: поперечные кольца и продольные рёбра (кость)
    m.mat = BONE
    for t in LATITUDES:
        pts = [abd_point(t, a, 0.04)[0] for a in range(-180, 181, 15)]
        m.tube(pts, [0.13] * len(pts), sides=4, twist=math.pi / 4)
    for phi in MERIDIANS:
        pts = [abd_point(t / 20.0, phi, 0.04)[0] for t in range(-19, 20)]
        m.tube(pts, [0.12 if abs(phi) != BOWL_EDGE else 0.16] * len(pts), sides=4, twist=math.pi / 4)
    # Души: точки внутри брюшка (три пояса по шесть), «наружу» — от центра
    cells = []
    for t in (-0.45, 0.0, 0.45):
        for k in range(6):
            phi = k * 60.0 + (30.0 if t == 0.0 else 0.0)
            local = abd_local(t, phi, 0.5) + Vector((0, 0, ABD_R.z * 0.12))
            rot = ABD_ROT.to_3x3()
            p = ABD_C + rot @ local
            n = (p - ABD_C).normalized()
            cells.append((p, n))
    # Шипы: на пересечениях рёбер сверху и пучок сзади
    m.mat = CLAW
    for t in LATITUDES[1:-1]:
        for phi in (0, 62, -62):
            p, n = abd_point(t, phi, 0.08)
            m.cone(p, n + Vector((0, 0.35, 0)), 0.4 + (0.25 if phi == 0 else 0.0), 0.11)
    for phi, length in ((0, 1.2), (60, 0.9), (-60, 0.9), (120, 0.7), (-120, 0.7), (180, 0.6)):
        p, n = abd_point(0.9, phi, 0.0)
        m.cone(p, n + Vector((0, 1.2, 0.2)), length, 0.17)
    # Красное свечение под брюшком
    m.mat = EMBER
    p, n = abd_point(0.0, 180.0, 0.02)
    m.ellipsoid(p + Vector((0, 0, -0.02)), Vector((0.9, 1.6, 0.12)), seg=10, rings=4, rot=ABD_ROT)
    obj = m.to_object("Spider_Abdomen", col, mats)
    center = ABD_C.copy()
    return obj, cells, center


# ---------------------------------------------------------------------------
# Сегменты ног (вдоль -Y = Unity +Z, «верх» сегмента — +Z Blender)
# ---------------------------------------------------------------------------

def build_femur(col, mats):
    m = Mesh()
    m.mat = CHITIN
    us = [0.0, 0.08, 0.35, 0.7, 0.92, 1.0]
    rs = [0.3, 0.33, 0.27, 0.23, 0.27, 0.22]
    m.tube([(0, -u * FEMUR, 0) for u in us], rs, sides=6)
    m.mat = BONE
    m.ellipsoid(Vector((0, -FEMUR, 0)), Vector((0.29, 0.29, 0.29)), seg=8, rings=5)   # колено
    m.mat = CLAW
    for u, length in ((0.25, 0.42), (0.45, 0.5), (0.65, 0.42), (0.82, 0.32)):
        m.cone(Vector((0, -u * FEMUR, 0.22)), Vector((0, 0.6, 1.0)), length, 0.08, sides=4)
    for u in (0.35, 0.6):
        m.cone(Vector((0.2, -u * FEMUR, 0.05)), Vector((1.0, 0.5, 0.3)), 0.28, 0.06, sides=4)
        m.cone(Vector((-0.2, -u * FEMUR, 0.05)), Vector((-1.0, 0.5, 0.3)), 0.28, 0.06, sides=4)
    return m.to_object("Spider_Femur", col, mats)


def build_tibia(col, mats):
    m = Mesh()
    m.mat = CHITIN
    body = TIBIA - 0.55
    us = [0.0, 0.1, 0.4, 0.75, 1.0]
    rs = [0.24, 0.22, 0.18, 0.14, 0.12]
    m.tube([(0, -u * body, 0) for u in us], rs, sides=6)
    # Сустав лапки и коготь
    m.mat = BONE
    m.ellipsoid(Vector((0, -body, 0)), Vector((0.15, 0.15, 0.15)), seg=6, rings=4)
    m.mat = CLAW
    m.hook(Vector((0, -body, 0)), Vector((0, -1.0, 0)), Vector((0, 0, -1.0)), 0.6, 0.12, steps=4, sides=5)
    for u, length in ((0.15, 0.35), (0.35, 0.38), (0.55, 0.32), (0.75, 0.24)):
        m.cone(Vector((0, -u * body, 0.15)), Vector((0, 0.7, 1.0)), length, 0.065, sides=4)
    return m.to_object("Spider_Tibia", col, mats)


# ---------------------------------------------------------------------------

def build():
    old = bpy.data.scenes.get(SCENE)
    if old:
        for o in list(old.objects):
            bpy.data.objects.remove(o, do_unlink=True)
        bpy.data.scenes.remove(old)
    scene = bpy.data.scenes.new(SCENE)
    col = scene.collection
    mats = make_materials()

    thorax, hips, fangs = build_thorax(col, mats)
    abdomen, cells, abd_center = build_abdomen(col, mats)
    fang = build_fang(col, mats)
    femur = build_femur(col, mats)
    tibia = build_tibia(col, mats)

    # Для просмотра: собранный паук с ногами в покое
    preview = bpy.data.collections.new("Preview")
    col.children.link(preview)
    for side, prefix in ((1, "L"), (-1, "R")):
        for i in range(4):
            hip = hips[f"{prefix}{i + 1}"]
            out = Vector((hip.x - THORAX_C.x, hip.y - THORAX_C.y, 0)).normalized()
            knee = hip + out * 2.6 + Vector((0, 0, 2.2))
            foot = hip + out * 5.0 + Vector((0, 0, -2.75))
            for seg, a, b in ((femur, hip, knee), (tibia, knee, foot)):
                inst = bpy.data.objects.new(f"{seg.name}_{prefix}{i + 1}", seg.data)
                preview.objects.link(inst)
                d = (b - a).normalized()
                inst.matrix_world = Matrix.Translation(a) @ (-d).to_track_quat("Y", "Z").to_matrix().to_4x4()
    for side, p in zip((1, -1), fangs):
        inst = bpy.data.objects.new(f"Fang_{side}", fang.data)
        preview.objects.link(inst)
        inst.location = p
    fang.location = (6, 0, 0)
    femur.location = (8, 0, 0)
    tibia.location = (10, 0, 0)

    scene["sockets"] = json.dumps({
        "femur": FEMUR,
        "tibia": TIBIA,
        "hips": [{"name": k, "position": to_unity(v)} for k, v in sorted(hips.items())],
        "fangs": [to_unity(v) for v in fangs],
        "abdomenCenter": to_unity(abd_center),
        "cells": [{"position": to_unity(p), "normal": to_unity(n)} for p, n in cells],
    })
    tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in (thorax, abdomen, fang, femur, tibia))
    print("Spider built: cells", len(cells), "triangles (one leg segment each)", tris)
    return scene


def export(scene):
    os.makedirs(OUT_DIR + "/Export", exist_ok=True)
    os.makedirs(OUT_DIR + "/Blender", exist_ok=True)
    os.makedirs(UNITY_DIR, exist_ok=True)

    window = bpy.context.window
    previous = window.scene
    window.scene = scene
    try:
        parts = [scene.objects[n] for n in ("Spider_Thorax", "Spider_Abdomen", "Spider_Fang", "Spider_Femur", "Spider_Tibia")]
        saved = {o: o.location.copy() for o in parts}
        for o in scene.objects:
            o.select_set(o in parts)
        for o in parts:
            o.location = (0, 0, 0)
        path = OUT_DIR + "/Export/SM_SpiderBoss.fbx"
        bpy.ops.export_scene.fbx(
            filepath=path, use_selection=True, object_types={"MESH"},
            apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS", bake_space_transform=True,
            axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE", use_mesh_modifiers=True,
            add_leaf_bones=False, bake_anim=False)
        shutil.copy(path, UNITY_DIR + "/SM_SpiderBoss.fbx")
        for o, loc in saved.items():
            o.location = loc
        with open(UNITY_DIR + "/SpiderBoss_Sockets.json", "w") as f:
            f.write(json.dumps(json.loads(scene["sockets"]), indent=2))
        print("exported", path)
        bpy.data.libraries.write(OUT_DIR + "/Blender/SpiderBoss.blend", {scene}, fake_user=True)
    finally:
        window.scene = previous
