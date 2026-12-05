"""
Серафим — босс этажа 3. Парящий каменный обруч с крестом, золотым ядром, тремя внутренними обручами-гироскопом
(крутятся внутри в игре), нимбом над головой и шестью перьевыми крыльями (три пары: верхние, средние, нижние).

Запуск в Blender (Python-консоль или MCP):
    ns = {}; exec(open("ArtSource/Isatay/Seraph/Scripts/BuildSeraph.py").read(), ns)
    scene = ns["build"](); ns["export"](scene)
Сцена «Seraph» создаётся отдельно (текущий файл не трогается), результат:
    ArtSource/Isatay/Seraph/Blender/Seraph.blend  — исходник
    ArtSource/Isatay/Seraph/Export/SM_Seraph.fbx  (+ копия в Assets/_Project/Isatay/Art/Bosses/Seraph/Models)

Оси: Blender Z вверх, лицом к −Y (как у Хранителя). Каркас и крест лежат в плоскости XZ.
Радиус обруча 2.05, нимб на 2.95 м, размах крыльев около 11 м.

Части (каждая — отдельный меш; pivot крыльев — в точке крепления, у остальных — в центре модели):
    Seraph_Frame     обруч (12-угольник) с каменными стыками и крест
    Seraph_Bronze    бронзовые наконечники креста, скобы и манжеты у корней крыльев
    Seraph_Inlays    светящиеся ромбы на кресте
    Seraph_Core      золотое ядро
    Seraph_HoopA/B/C внутренние обручи (в игре крутятся вокруг разных осей)
    Seraph_Halo      нимб (два тонких кольца)
    Seraph_Wing_UR/UL/MR/ML/LR/LL  крылья: верхние / средние / нижние, правое / левое
"""
import math
import os
import shutil

import bmesh
import bpy
from mathutils import Matrix, Vector

ROOT = "/Users/is/dev/solo/slop/GameSu26"
OUT_DIR = ROOT + "/ArtSource/Isatay/Seraph"
UNITY_DIR = ROOT + "/Assets/_Project/Isatay/Art/Bosses/Seraph"
SCENE = "Seraph"
UV_SCALE = 0.55

RING_OUT = 2.05      # радиус обруча по вершинам, внешний
RING_IN = 1.72       # внутренний
RING_DEPTH = 0.34    # толщина обруча по Y
HALO_Z = 2.95

COLORS = {
    "Stone": (0.74, 0.72, 0.66),
    "Bronze": (0.62, 0.47, 0.20),
    "Gold": (1.0, 0.78, 0.30),
    "Glow": (1.0, 0.9, 0.6),
    "FeatherA": (0.60, 0.58, 0.54),
    "FeatherB": (0.78, 0.76, 0.70),
    "FeatherC": (0.93, 0.91, 0.85),
}
EMISSIVE = {"Gold": 5.0, "Glow": 6.0}


# -----------------------------------------------------------------------------
# Геометрия
# -----------------------------------------------------------------------------

class MeshBuilder:
    def __init__(self):
        self.bm = bmesh.new()
        self.mi = 0  # индекс материала для новых граней

    def v(self, p):
        return self.bm.verts.new(Vector(p))

    def face(self, verts):
        f = self.bm.faces.new(verts)
        f.material_index = self.mi
        return f

    def poly_ring(self, radius, y, sides, phase=0.0):
        return [self.v((math.cos(phase + i * 2 * math.pi / sides) * radius, y,
                        math.sin(phase + i * 2 * math.pi / sides) * radius)) for i in range(sides)]

    def bridge(self, a, b):
        n = len(a)
        for i in range(n):
            j = (i + 1) % n
            self.face((a[i], a[j], b[j], b[i]))

    def cap(self, ring, flip=False):
        self.face(list(reversed(ring)) if flip else ring)

    def box(self, center, size, rot=Matrix.Identity(3)):
        sx, sy, sz = (s * 0.5 for s in size)
        vs = [self.v(Vector(center) + rot @ Vector((x, y, z)))
              for x in (-sx, sx) for y in (-sy, sy) for z in (-sz, sz)]
        for f in ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)):
            self.face([vs[i] for i in f])

    def prism(self, outline, thickness, origin=(0, 0, 0), rot=Matrix.Identity(3)):
        """Пластина: outline — точки (u, w) в плоскости XZ, толщина по Y."""
        h = thickness * 0.5
        o = Vector(origin)
        front = [self.v(o + rot @ Vector((u, -h, w))) for u, w in outline]
        back = [self.v(o + rot @ Vector((u, h, w))) for u, w in outline]
        self.face(front)
        self.face(list(reversed(back)))
        n = len(outline)
        for i in range(n):
            j = (i + 1) % n
            self.face((front[j], front[i], back[i], back[j]))

    def hoop(self, radius, width, depth, sides=28):
        """Тонкий обруч в плоскости XZ с квадратным сечением."""
        rings = []
        for i in range(sides):
            a = 2 * math.pi * i / sides
            c = Vector((math.cos(a) * radius, 0, math.sin(a) * radius))
            r = Vector((math.cos(a), 0, math.sin(a)))
            n = Vector((0, 1, 0))
            rings.append([self.v(c + r * sx * width * 0.5 + n * sy * depth * 0.5)
                          for sx, sy in ((1, 1), (-1, 1), (-1, -1), (1, -1))])
        for i in range(sides):
            self.bridge(rings[i], rings[(i + 1) % sides])

    def arc(self, r_in, r_out, a0, a1, depth, steps=5, y=0.0):
        """Часть кольца (скоба) от угла a0 до a1 (радианы, в плоскости XZ)."""
        h = depth * 0.5
        angles = [a0 + (a1 - a0) * k / steps for k in range(steps + 1)]
        def pt(r, a, yy):
            return self.v((math.cos(a) * r, y + yy, math.sin(a) * r))
        f_out = [pt(r_out, a, -h) for a in angles]
        f_in = [pt(r_in, a, -h) for a in angles]
        b_out = [pt(r_out, a, h) for a in angles]
        b_in = [pt(r_in, a, h) for a in angles]
        for i in range(steps):
            self.face((f_in[i], f_in[i + 1], f_out[i + 1], f_out[i]))      # перед
            self.face((b_out[i], b_out[i + 1], b_in[i + 1], b_in[i]))      # зад
            self.face((f_out[i], f_out[i + 1], b_out[i + 1], b_out[i]))    # наружу
            self.face((b_in[i], b_in[i + 1], f_in[i + 1], f_in[i]))        # внутрь
        self.face((b_in[0], f_in[0], f_out[0], b_out[0]))
        self.face((f_in[-1], b_in[-1], b_out[-1], f_out[-1]))

    def to_object(self, name, materials, collection, location=(0, 0, 0)):
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        uv = self.bm.loops.layers.uv.new("UVMap")
        for face in self.bm.faces:
            face.normal_update()
            n = face.normal
            ax = max(range(3), key=lambda i: abs(n[i]))
            for loop in face.loops:
                c = loop.vert.co + Vector(location)
                u, w = (c.y, c.z) if ax == 0 else (c.x, c.z) if ax == 1 else (c.x, c.y)
                loop[uv].uv = (u * UV_SCALE, w * UV_SCALE)
        mesh = bpy.data.meshes.new(name)
        self.bm.to_mesh(mesh)
        self.bm.free()
        for poly in mesh.polygons:
            poly.use_smooth = False
        for mat in materials:
            mesh.materials.append(mat)
        obj = bpy.data.objects.new(name, mesh)
        obj.location = location
        collection.objects.link(obj)
        return obj


def rot_y(deg):
    return Matrix.Rotation(math.radians(deg), 3, "Y")


def diamond(w, h):
    return [(0, -h), (w, 0), (0, h), (-w, 0)]


# -----------------------------------------------------------------------------
# Части
# -----------------------------------------------------------------------------

def build_frame(col, mats):
    """Обруч-12-угольник с каменными стыками и крест (горизонтальная перекладина спереди)."""
    m = MeshBuilder()
    sides = 12
    h = RING_DEPTH * 0.5
    o_f, i_f = m.poly_ring(RING_OUT, -h, sides), m.poly_ring(RING_IN, -h, sides)
    o_b, i_b = m.poly_ring(RING_OUT, h, sides), m.poly_ring(RING_IN, h, sides)
    m.bridge(o_f, i_f)
    m.bridge(i_f, i_b)
    m.bridge(i_b, o_b)
    m.bridge(o_b, o_f)
    # Стыки-блоки на вершинах
    mid = (RING_OUT + RING_IN) * 0.5
    for k in range(sides):
        a = k * 2 * math.pi / sides
        c = (math.cos(a) * mid, 0, math.sin(a) * mid)
        m.box(c, (0.56, RING_DEPTH + 0.1, 0.5), rot_y(-math.degrees(a)))
    # Крест: горизонтальная перекладина впереди, вертикальная чуть глубже
    m.box((0, 0, 0), (RING_OUT * 2 - 0.1, 0.34, 0.36))
    m.box((0, 0.05, 0), (0.32, 0.30, RING_OUT * 2 - 0.1))
    return m.to_object("Seraph_Frame", [mats["Stone"]], col)


def build_bronze(col, mats):
    """Наконечники креста, скобы на кольце у корней крыльев, манжеты."""
    m = MeshBuilder()
    # Наконечники перекладин (выступают за стык)
    for sx, sz in ((1, 0), (-1, 0), (0, 1), (0, -1)):
        c = (sx * (RING_OUT + 0.08), 0, sz * (RING_OUT + 0.08))
        size = (0.3, 0.42, 0.5) if sx else (0.5, 0.42, 0.3)
        m.box(c, size)
    # Скобы: у каждого корня крыла дуга по внешнему краю кольца
    for tier in TIERS:
        for side in (1, -1):
            ang = math.radians(tier["root_angle"])
            a = ang if side > 0 else math.pi - ang
            m.arc(RING_OUT + 0.02, RING_OUT + 0.3, a - math.radians(15), a + math.radians(15), RING_DEPTH + 0.2)
    return m.to_object("Seraph_Bronze", [mats["Bronze"]], col)


def build_inlays(col, mats):
    """Светящиеся ромбы на лицевой стороне креста."""
    m = MeshBuilder()
    front = -0.19
    for x, s in ((0.0, 0.2), (0.95, 0.17), (-0.95, 0.17), (1.55, 0.1), (-1.55, 0.1)):
        m.prism(diamond(s * 0.8, s * 1.15), 0.05, origin=(x, front, 0))
    m.prism(diamond(0.15, 0.24), 0.05, origin=(0, front + 0.0, 1.1))
    m.prism(diamond(0.1, 0.16), 0.05, origin=(0, front + 0.0, -1.1))
    return m.to_object("Seraph_Inlays", [mats["Glow"]], col)


def build_core(col, mats):
    m = MeshBuilder()
    bmesh.ops.create_icosphere(m.bm, subdivisions=2, radius=0.58)
    return m.to_object("Seraph_Core", [mats["Gold"]], col, location=(0, 0.24, 0))


def build_hoops(col, mats):
    objs = []
    for name, radius, width, depth, mat in (
        ("Seraph_HoopA", 1.52, 0.14, 0.1, "Stone"),
        ("Seraph_HoopB", 1.2, 0.1, 0.1, "Bronze"),
        ("Seraph_HoopC", 0.86, 0.09, 0.09, "Gold"),
    ):
        m = MeshBuilder()
        m.hoop(radius, width, depth, sides=32)
        objs.append(m.to_object(name, [mats[mat]], col, location=(0, 0.24, 0)))
    return objs


def build_halo(col, mats):
    """Нимб: два тонких плоских кольца в горизонтальной плоскости (ось вращения — центр)."""
    m = MeshBuilder()
    sides = 28
    for r_out, r_in in ((0.62, 0.56), (0.5, 0.45)):
        rings = []
        for rad, y in ((r_out, 0.015), (r_in, 0.015), (r_in, -0.015), (r_out, -0.015)):
            rings.append([m.v((math.sin(i * 2 * math.pi / sides) * rad, math.cos(i * 2 * math.pi / sides) * rad, y))
                          for i in range(sides)])
        for a, b in zip(rings, rings[1:] + rings[:1]):
            m.bridge(a, b)
    # Кольцо лежит в плоскости XY (z — вверх) → это горизонтальный нимб
    return m.to_object("Seraph_Halo", [mats["Gold"]], col, location=(0, 0.1, HALO_Z))


# Крылья: три яруса. root_angle — где на обруче корень (от +X к +Z), root_r — расстояние корня от центра,
# theta0/curve — направление «руки» и её изгиб, length — размах, fan — в какую сторону веером расходятся перья
TIERS = [
    {"id": "U", "root_angle": 42.0, "root_r": 2.5, "theta0": 40.0, "curve": 10.0, "length": 2.7, "fan": -1},
    {"id": "M", "root_angle": 0.0, "root_r": 2.62, "theta0": 8.0, "curve": -12.0, "length": 3.2, "fan": 1},
    {"id": "L", "root_angle": -42.0, "root_r": 2.5, "theta0": -40.0, "curve": -10.0, "length": 2.8, "fan": 1},
]

# Ряды перьев: (кол-во, доля длины, смещение по Y, материал, угол у корня, угол у кончика, s от, s до, ширина)
ROWS = [
    (10, 0.62, 0.11, 0, 70.0, 3.0, 0.02, 1.0, 0.3),
    (9, 0.42, 0.0, 1, 78.0, 10.0, 0.02, 0.9, 0.26),
    (9, 0.24, -0.11, 2, 86.0, 20.0, 0.02, 0.75, 0.2),
]


def feather(m, base, angle, length, width, thickness, y):
    """Перо: вытянутый лист в плоскости XZ, толщина по Y. angle — направление от +X к +Z."""
    d = Vector((math.cos(angle), 0, math.sin(angle)))
    u = Vector((-math.sin(angle), 0, math.cos(angle)))
    outline = [(0.0, 0.0), (-0.28, 0.12), (-0.5, 0.5), (-0.38, 0.86), (0.0, 1.0), (0.34, 0.86), (0.5, 0.5), (0.28, 0.12)]
    h = thickness * 0.5
    pts = [base + u * (a * width) + d * (b * length) for a, b in outline]
    front = [m.v((p.x, y - h, p.z)) for p in pts]
    back = [m.v((p.x, y + h, p.z)) for p in pts]
    m.face(front)
    m.face(list(reversed(back)))
    n = len(pts)
    for i in range(n):
        j = (i + 1) % n
        m.face((front[j], front[i], back[i], back[j]))


def build_wing(col, mats, tier, side):
    m = MeshBuilder()
    length = tier["length"]
    arm_len = 0.5 * length
    steps = 40
    theta0 = math.radians(tier["theta0"])
    curve = math.radians(tier["curve"])
    # Рука: ломаная в локальных координатах корня (x наружу, z вверх)
    arm = [Vector((0, 0, 0))]
    for k in range(steps):
        s = (k + 0.5) / steps
        a = theta0 + curve * s
        arm.append(arm[-1] + Vector((math.cos(a), 0, math.sin(a))) * (arm_len / steps))

    def arm_at(s):
        f = s * steps
        i = min(int(f), steps - 1)
        return arm[i].lerp(arm[i + 1], f - i), theta0 + curve * s

    for n, lf, ry, mi, a_root, a_tip, s0, s1, wf in ROWS:
        m.mi = mi
        for i in range(n):
            t = i / (n - 1)
            s = s0 + (s1 - s0) * t
            pos, arm_angle = arm_at(s)
            ang = arm_angle + tier["fan"] * math.radians(a_root + (a_tip - a_root) * t)
            flen = length * lf * (0.5 + 0.5 * t ** 0.8)
            bow = 0.22 * (s * arm_len / length) ** 2  # кончики чуть назад (+Y)
            feather(m, pos, ang, flen, length * wf * 0.5, 0.024, ry + bow + 0.004 * i)
    if side < 0:
        for v in m.bm.verts:
            v.co.x = -v.co.x
    ra = math.radians(tier["root_angle"])
    rx, rz = math.cos(ra) * tier["root_r"], math.sin(ra) * tier["root_r"]
    loc = (side * rx, 0.0, rz)
    name = "Seraph_Wing_%s%s" % (tier["id"], "R" if side > 0 else "L")
    return m.to_object(name, [mats["FeatherA"], mats["FeatherB"], mats["FeatherC"]], col, location=loc)


# -----------------------------------------------------------------------------
# Сцена, материалы, экспорт
# -----------------------------------------------------------------------------

def make_material(name, color):
    mat = bpy.data.materials.get("SR_" + name) or bpy.data.materials.new("SR_" + name)
    mat.use_nodes = True
    bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Roughness"].default_value = 0.85
    if name in EMISSIVE:
        bsdf.inputs["Emission Color"].default_value = (*color, 1.0)
        bsdf.inputs["Emission Strength"].default_value = EMISSIVE[name]
    mat.diffuse_color = (*color, 1.0)
    return mat


def build():
    old = bpy.data.scenes.get(SCENE)
    if old is not None:
        for obj in list(old.collection.all_objects):
            bpy.data.objects.remove(obj, do_unlink=True)
        bpy.data.scenes.remove(old)
    scene = bpy.data.scenes.new(SCENE)
    scene.unit_settings.system = "METRIC"
    col = scene.collection

    mats = {k: make_material(k, c) for k, c in COLORS.items()}
    objs = [build_frame(col, mats), build_bronze(col, mats), build_inlays(col, mats), build_core(col, mats)]
    objs += build_hoops(col, mats)
    objs.append(build_halo(col, mats))
    for tier in TIERS:
        for side in (1, -1):
            objs.append(build_wing(col, mats, tier, side))

    root = bpy.data.objects.new("Seraph", None)
    col.objects.link(root)
    for obj in objs:
        obj.parent = root

    tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objs)
    print("Seraph built:", len(objs), "objects, triangles:", tris)
    return scene


def export(scene):
    os.makedirs(OUT_DIR + "/Export", exist_ok=True)
    os.makedirs(UNITY_DIR + "/Models", exist_ok=True)

    window = bpy.context.window
    previous = window.scene
    window.scene = scene
    try:
        for obj in scene.objects:
            obj.select_set(True)
        path = OUT_DIR + "/Export/SM_Seraph.fbx"
        bpy.ops.export_scene.fbx(
            filepath=path, use_selection=True, object_types={"EMPTY", "MESH"},
            apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS", bake_space_transform=True,
            axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE", use_mesh_modifiers=True,
            add_leaf_bones=False, bake_anim=False)
        shutil.copy(path, UNITY_DIR + "/Models/SM_Seraph.fbx")
        print("exported", path)
        os.makedirs(OUT_DIR + "/Blender", exist_ok=True)
        bpy.data.libraries.write(OUT_DIR + "/Blender/Seraph.blend", {scene}, fake_user=True)
    finally:
        window.scene = previous
