"""
Круг лифта Башни (этаж 2 → этаж 3): каменная платформа-«чаша».
  • обод из 16 каменных блоков, в зазорах — голубые светящиеся швы;
  • пол — плитка по диагонали, швы между плитками светятся;
  • днище — неровные каменные глыбы конусом вниз, по ним бегут светящиеся трещины.

Объекты:
  Lift_Stone   — весь камень (пол, обод, пояс, днище), текстура T_Lift_Stone (box-UV)
  Lift_Grooves — тёмные бороздки между плитками (видны всегда)
  Lift_Glow    — светящиеся швы и трещины (в Unity включаются, когда лифт «просыпается»)

Верх пола — z = 0 (в Unity y = 0), радиус обода 3.3 м — совпадает с LiftCarRadius сборщика этажей.

Запуск в Blender:
    exec(open(".../BuildLift.py").read()); scene = build(); make_texture(); export(scene)
Результат:
    ArtSource/Isatay/Lift/Blender/Lift.blend, ArtSource/Isatay/Lift/Export/SM_Lift.fbx
    + копия в Assets/_Project/Isatay/Art/Props/Lift/Models, текстура в .../Lift/Textures/T_Lift_Stone.png
"""
import math
import os
import random
import shutil

import bmesh
import bpy
from mathutils import Matrix, Vector

ROOT = "/Users/is/dev/solo/slop/GameSu26"
OUT_DIR = ROOT + "/ArtSource/Isatay/Lift"
UNITY_DIR = ROOT + "/Assets/_Project/Isatay/Art/Props/Lift"
SCENE = "Lift"

R_OUT = 3.3        # внешний радиус обода
R_IN = 2.72        # внутренний радиус обода = край плиточного пола
RIM_TOP = 0.16     # обод чуть выше пола
RIM_BOTTOM = -0.5
RIM_BLOCKS = 16
RIM_GAP = 0.035    # зазор между блоками (м)
TILE = 0.78        # шаг плитки
UV_SCALE = 0.45

COLORS = {
    "Stone": (0.55, 0.56, 0.58),
    "Groove": (0.08, 0.09, 0.11),
    "Glow": (0.45, 0.9, 1.0),
}


class MeshBuilder:
    def __init__(self):
        self.bm = bmesh.new()

    def v(self, p):
        return self.bm.verts.new(p)

    def quad(self, a, b, c, d):
        self.bm.faces.new((a, b, c, d))

    def bridge(self, a, b, closed=True):
        n = len(a)
        for i in range(n if closed else n - 1):
            j = (i + 1) % n
            self.bm.faces.new((a[i], a[j], b[j], b[i]))

    def box(self, center, size, rot=Matrix.Identity(3)):
        sx, sy, sz = (s * 0.5 for s in size)
        corners = [Vector((x, y, z)) for x in (-sx, sx) for y in (-sy, sy) for z in (-sz, sz)]
        vs = [self.v(Vector(center) + rot @ c) for c in corners]
        for f in ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)):
            self.bm.faces.new([vs[i] for i in f])

    def tube(self, points, radius, sides=4):
        rings = []
        for k, p in enumerate(points):
            p = Vector(p)
            d = (Vector(points[min(k + 1, len(points) - 1)]) - Vector(points[max(k - 1, 0)])).normalized()
            up = Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((1, 0, 0))
            u = d.cross(up).normalized()
            w = d.cross(u).normalized()
            rings.append([self.v(p + (u * math.cos(a) + w * math.sin(a)) * radius)
                          for a in (i * 2 * math.pi / sides + math.pi / sides for i in range(sides))])
        for a, b in zip(rings, rings[1:]):
            self.bridge(a, b)
        self.bm.faces.new(list(reversed(rings[0])))
        self.bm.faces.new(rings[-1])

    def to_object(self, name, material, collection):
        bmesh.ops.remove_doubles(self.bm, verts=self.bm.verts, dist=1e-5)
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        uv = self.bm.loops.layers.uv.new("UVMap")
        for face in self.bm.faces:
            face.normal_update()
            n = face.normal
            ax = max(range(3), key=lambda i: abs(n[i]))
            for loop in face.loops:
                c = loop.vert.co
                u, w = ((c.y, c.z), (c.x, c.z), (c.x, c.y))[ax]
                loop[uv].uv = (u * UV_SCALE, w * UV_SCALE)
        mesh = bpy.data.meshes.new(name)
        self.bm.to_mesh(mesh)
        self.bm.free()
        for poly in mesh.polygons:
            poly.use_smooth = False
        mesh.materials.append(material)
        obj = bpy.data.objects.new(name, mesh)
        collection.objects.link(obj)
        return obj


def polar(r, a, z):
    return Vector((math.cos(a) * r, math.sin(a) * r, z))


def rim_angles():
    """Углы начала/конца каждого блока обода (с зазором)."""
    step = 2 * math.pi / RIM_BLOCKS
    half_gap = RIM_GAP / R_OUT * 0.5
    return [(i * step + half_gap, (i + 1) * step - half_gap) for i in range(RIM_BLOCKS)]


def build_stone(col, mats, rnd):
    m = MeshBuilder()

    # Пол: многоугольный диск чуть меньше обода, верх z=0, уходит под обод
    sides = 32
    top = [m.v(polar(R_IN + 0.05, i * 2 * math.pi / sides, 0.0)) for i in range(sides)]
    bottom = [m.v(polar(R_IN + 0.05, i * 2 * math.pi / sides, RIM_BOTTOM)) for i in range(sides)]
    m.bm.faces.new(top)
    m.bm.faces.new(list(reversed(bottom)))
    m.bridge(bottom, top)

    # Обод: 16 трапециевидных блоков, верх чуть скошен наружу, у каждого своя неровность
    for a0, a1 in rim_angles():
        jitter = rnd.uniform(-0.015, 0.015)
        ri, ro = R_IN, R_OUT + rnd.uniform(-0.02, 0.02)
        zt = RIM_TOP + jitter
        pts = [
            polar(ri, a0, zt), polar(ri, a1, zt), polar(ro - 0.06, a1, zt - 0.02), polar(ro - 0.06, a0, zt - 0.02),
            polar(ri, a0, -0.05), polar(ri, a1, -0.05), polar(ro, a1, RIM_BOTTOM), polar(ro, a0, RIM_BOTTOM),
            polar(ro, a0, zt - 0.1), polar(ro, a1, zt - 0.1),
        ]
        v = [m.v(p) for p in pts]
        # верх, фаска, внешняя грань, низ, внутренняя грань, торцы
        m.bm.faces.new((v[0], v[1], v[2], v[3]))
        m.bm.faces.new((v[3], v[2], v[9], v[8]))
        m.bm.faces.new((v[8], v[9], v[6], v[7]))
        m.bm.faces.new((v[7], v[6], v[5], v[4]))
        m.bm.faces.new((v[4], v[5], v[1], v[0]))
        m.bm.faces.new((v[0], v[3], v[8], v[7], v[4]))
        m.bm.faces.new((v[1], v[5], v[6], v[9], v[2]))

    # Пояс под ободом — второй ряд блоков, со сдвигом на полблока, чуть уже
    step = 2 * math.pi / RIM_BLOCKS
    for i in range(RIM_BLOCKS):
        a = (i + 0.5) * step
        r = R_OUT - 0.18
        h = rnd.uniform(0.32, 0.42)
        rot = Matrix.Rotation(a, 3, "Z")
        m.box(polar(r - 0.25, a, RIM_BOTTOM - h * 0.5), (0.55, 2 * math.pi * r / RIM_BLOCKS - RIM_GAP, h), rot)

    # Днище: неровный каменный конус (сильный разброс вершин → грани-глыбы)
    rings = []
    profile = [(-0.62, 2.95), (-1.05, 2.6), (-1.5, 2.0), (-1.95, 1.25), (-2.3, 0.55)]
    n = 16
    for k, (z, r) in enumerate(profile):
        ring = []
        for i in range(n):
            a = (i + 0.5 * (k % 2)) * 2 * math.pi / n
            rr = r * rnd.uniform(0.88, 1.1) if k > 0 else r
            zz = z + (rnd.uniform(-0.12, 0.12) if k > 0 else 0.0)
            ring.append(m.v(polar(rr, a, zz)))
        rings.append(ring)
    for a, b in zip(rings, rings[1:]):
        m.bridge(b, a)
    m.bm.faces.new(rings[0])
    tip = m.v((rnd.uniform(-0.1, 0.1), rnd.uniform(-0.1, 0.1), -2.6))
    last = rings[-1]
    for i in range(n):
        m.bm.faces.new((last[(i + 1) % n], last[i], tip))

    # Выступающие глыбы по днищу
    for k in range(22):
        a = rnd.uniform(0, 2 * math.pi)
        t = rnd.uniform(0.1, 0.85)
        z = -0.7 - t * 1.6
        r = 2.95 - t * 2.3
        size = rnd.uniform(0.35, 0.7) * (1.1 - t * 0.5)
        rot = Matrix.Rotation(rnd.uniform(0, math.pi), 3, "Z") @ Matrix.Rotation(rnd.uniform(-0.6, 0.6), 3, "X")
        m.box(polar(r - size * 0.25, a, z), (size, size * rnd.uniform(0.7, 1.1), size * rnd.uniform(0.8, 1.3)), rot)

    return m.to_object("Lift_Stone", mats["Stone"], col)


def tile_lines():
    """Диагональные линии плитки, обрезанные по кругу пола: [(p0, p1)]."""
    lines = []
    r = R_IN - 0.02
    for diag in (Vector((1, 1, 0)).normalized(), Vector((1, -1, 0)).normalized()):
        normal = Vector((-diag.y, diag.x, 0))
        k = -int(r / TILE)
        while k * TILE < r:
            off = k * TILE + TILE * 0.5
            if abs(off) < r:
                half = math.sqrt(r * r - off * off)
                c = normal * off
                lines.append((c - diag * half, c + diag * half))
            k += 1
    return lines


def strip(m, p0, p1, width, z, height=0.01):
    d = (p1 - p0)
    length = d.length
    a = math.atan2(d.y, d.x)
    mid = (p0 + p1) * 0.5
    m.box((mid.x, mid.y, z), (length, width, height), Matrix.Rotation(a, 3, "Z"))


def build_grooves(col, mats):
    m = MeshBuilder()
    for p0, p1 in tile_lines():
        strip(m, p0, p1, 0.09, 0.005, 0.01)
    return m.to_object("Lift_Grooves", mats["Groove"], col)


def build_glow(col, mats, rnd):
    m = MeshBuilder()
    # Швы плитки — тонкая светящаяся линия в бороздке; часть швов «погасла»
    for p0, p1 in tile_lines():
        if rnd.random() < 0.8:
            strip(m, p0, p1, 0.035, 0.011, 0.004)
    # Швы обода: в каждом зазоре — светящаяся пластина сверху и по внешней грани
    for a0, _ in rim_angles():
        a = a0 - RIM_GAP / R_OUT * 0.5
        rot = Matrix.Rotation(a, 3, "Z")
        mid_r = (R_IN + R_OUT) * 0.5
        m.box(polar(mid_r, a, RIM_TOP - 0.02), (R_OUT - R_IN, RIM_GAP * 0.7, 0.03), rot)
        m.box(polar(R_OUT - 0.04, a, (RIM_TOP + RIM_BOTTOM) * 0.5), (0.04, RIM_GAP * 0.7, RIM_TOP - RIM_BOTTOM - 0.05), rot)
    # Светящийся край пола у обода (кусками)
    for i in range(RIM_BLOCKS):
        if rnd.random() < 0.55:
            a0, a1 = rim_angles()[i]
            strip(m, polar(R_IN - 0.02, a0 + 0.02, 0), polar(R_IN - 0.02, a1 - 0.02, 0), 0.03, 0.006, 0.006)
    # Трещины по днищу: зигзаги вниз от пояса
    for k in range(9):
        a = k * 2 * math.pi / 9 + rnd.uniform(-0.2, 0.2)
        pts = []
        z, r = -0.66, 2.98
        for s in range(5):
            pts.append(polar(r + 0.05, a, z))
            a += rnd.uniform(-0.12, 0.12)
            z -= rnd.uniform(0.2, 0.32)
            r = max(0.8, 2.98 - (-0.66 - z) * 1.25)
        m.tube(pts, 0.022, 4)
    return m.to_object("Lift_Glow", mats["Glow"], col)


def make_material(name, color):
    mat = bpy.data.materials.get("M_Lift_" + name) or bpy.data.materials.new("M_Lift_" + name)
    mat.use_nodes = True
    bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Roughness"].default_value = 0.9
    if name == "Glow":
        bsdf.inputs["Emission Color"].default_value = (*color, 1.0)
        bsdf.inputs["Emission Strength"].default_value = 6.0
    mat.diffuse_color = (*color, 1.0)
    return mat


def build(seed=11):
    rnd = random.Random(seed)
    old = bpy.data.scenes.get(SCENE)
    if old is not None:
        for obj in list(old.collection.all_objects):
            bpy.data.objects.remove(obj, do_unlink=True)
        bpy.data.scenes.remove(old)
    scene = bpy.data.scenes.new(SCENE)
    scene.unit_settings.system = "METRIC"
    col = scene.collection
    mats = {k: make_material(k, c) for k, c in COLORS.items()}
    objs = [build_stone(col, mats, rnd), build_grooves(col, mats), build_glow(col, mats, rnd)]
    root = bpy.data.objects.new("Lift", None)
    col.objects.link(root)
    for o in objs:
        o.parent = root
    tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objs)
    print("Lift built:", [o.name for o in objs], "triangles:", tris)
    return scene


def make_texture(size=128, seed=5):
    """Серый тёсаный камень: пятна тона, сколы, тонкие трещины. Тайлится."""
    rnd = random.Random(seed)
    px = [[[0.66, 0.67, 0.69] for _ in range(size)] for _ in range(size)]

    def splat(cx, cy, r, color, strength):
        for dy in range(-r, r + 1):
            for dx in range(-r, r + 1):
                d = math.hypot(dx, dy) / r
                if d >= 1:
                    continue
                k = strength * (1 - d) ** 1.5 * (0.6 + 0.4 * rnd.random())
                p = px[(cy + dy) % size][(cx + dx) % size]
                for c in range(3):
                    p[c] = p[c] * (1 - k) + color[c] * k

    for _ in range(80):
        t = rnd.uniform(0.5, 0.78)
        splat(rnd.randrange(size), rnd.randrange(size), rnd.randint(5, 14), (t, t * 1.01, t * 1.04), 0.4)
    for _ in range(18):
        t = rnd.uniform(0.78, 0.86)
        splat(rnd.randrange(size), rnd.randrange(size), rnd.randint(2, 5), (t, t, t * 1.02), 0.5)
    for _ in range(8):
        x, y = rnd.uniform(0, size), rnd.uniform(0, size)
        ang = rnd.uniform(0, math.pi)
        for _ in range(rnd.randint(15, 35)):
            ang += rnd.uniform(-0.6, 0.6)
            x += math.cos(ang)
            y += math.sin(ang)
            p = px[int(y) % size][int(x) % size]
            for c in range(3):
                p[c] *= 0.6
    for row in px:
        for p in row:
            n = rnd.uniform(-0.03, 0.03)
            for c in range(3):
                p[c] = min(1.0, max(0.0, p[c] + n))

    img = bpy.data.images.get("T_Lift_Stone") or bpy.data.images.new("T_Lift_Stone", size, size)
    flat = []
    for row in px:
        for p in row:
            flat.extend((p[0], p[1], p[2], 1.0))
    img.pixels = flat
    os.makedirs(UNITY_DIR + "/Textures", exist_ok=True)
    img.filepath_raw = UNITY_DIR + "/Textures/T_Lift_Stone.png"
    img.file_format = "PNG"
    img.save()
    return img


def export(scene):
    os.makedirs(OUT_DIR + "/Export", exist_ok=True)
    os.makedirs(OUT_DIR + "/Blender", exist_ok=True)
    os.makedirs(UNITY_DIR + "/Models", exist_ok=True)
    window = bpy.context.window
    previous = window.scene
    window.scene = scene
    try:
        for obj in scene.objects:
            obj.select_set(True)
        path = OUT_DIR + "/Export/SM_Lift.fbx"
        bpy.ops.export_scene.fbx(
            filepath=path, use_selection=True, object_types={"EMPTY", "MESH"},
            apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS", bake_space_transform=True,
            axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE", use_mesh_modifiers=True,
            add_leaf_bones=False, bake_anim=False)
        shutil.copy(path, UNITY_DIR + "/Models/SM_Lift.fbx")
        bpy.data.libraries.write(OUT_DIR + "/Blender/Lift.blend", {scene}, fake_user=True)
        print("exported", path)
    finally:
        window.scene = previous
