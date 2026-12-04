"""
Флюгер — NPC второго этажа Башни. Процедурная low-poly модель для Unity (стиль PS1 этажей Адилета).

Высокая фигура в чёрной мантии с капюшоном (пустота вместо лица), длинные тонкие серые руки,
одна опирается на кривую трость. Над головой парят ОТДЕЛЬНЫЕ объекты — стрела-флюгер и «плюсик»
(крест сторон света): в Unity они крутятся вокруг вертикальной оси (скрипт WeathervaneSpin).

Запуск в Blender (Python-консоль или --python):
    exec(open(".../BuildFlyuger.py").read()); build()
Сцена «Flyuger» создаётся отдельно (текущий файл не трогается), результат:
    ArtSource/Isatay/Flyuger_Character/Blender/Flyuger.blend
    ArtSource/Isatay/Flyuger_Character/Export/SM_Flyuger.fbx  (+ копия в Assets/_Project/Isatay/Art/Characters/Flyuger/Models)

Оси: Blender Z вверх, лицом к −Y. Высота ~2.55 м до острия капюшона, стрела на 3.05 м.
"""
import math
import os
import shutil

import bmesh
import bpy
from mathutils import Matrix, Vector

ROOT = "/Users/is/dev/solo/slop/GameSu26"
OUT_DIR = ROOT + "/ArtSource/Isatay/Flyuger_Character"
UNITY_DIR = ROOT + "/Assets/_Project/Isatay/Art/Characters/Flyuger/Models"
SCENE = "Flyuger"

ARROW_Z = 3.05
CROSS_Z = 2.8

COLORS = {
    "Robe": (0.11, 0.115, 0.13),
    "Skin": (0.27, 0.28, 0.30),
    "Wood": (0.20, 0.16, 0.13),
    "Iron": (0.13, 0.14, 0.16),
    "Void": (0.0, 0.0, 0.0),
}


# -----------------------------------------------------------------------------
# Геометрия
# -----------------------------------------------------------------------------

class MeshBuilder:
    def __init__(self):
        self.bm = bmesh.new()

    def ring(self, z, rx, ry, sides, cy=0.0, cx=0.0, phase=0.0, wobble=None):
        verts = []
        for i in range(sides):
            a = phase + i * 2 * math.pi / sides
            k = 1.0 if wobble is None else wobble(i)
            verts.append(self.bm.verts.new((cx + math.sin(a) * rx * k, cy - math.cos(a) * ry * k, z)))
        return verts

    def bridge(self, a, b):
        n = len(a)
        for i in range(n):
            j = (i + 1) % n
            self.bm.faces.new((a[i], a[j], b[j], b[i]))

    def cap(self, ring, flip=False):
        self.bm.faces.new(list(reversed(ring)) if flip else ring)

    def fan(self, ring, point, flip=False):
        tip = self.bm.verts.new(point)
        n = len(ring)
        for i in range(n):
            j = (i + 1) % n
            self.bm.faces.new((ring[j], ring[i], tip) if flip else (ring[i], ring[j], tip))

    def tube(self, points, radii, sides=6):
        """Трубка по ломаной: points — центры, radii — радиусы в них."""
        rings = []
        for k, (p, r) in enumerate(zip(points, radii)):
            p = Vector(p)
            if k == 0:
                d = Vector(points[1]) - p
            elif k == len(points) - 1:
                d = p - Vector(points[k - 1])
            else:
                d = Vector(points[k + 1]) - Vector(points[k - 1])
            d.normalize()
            up = Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((1, 0, 0))
            u = d.cross(up).normalized()
            v = d.cross(u).normalized()
            ring = []
            for i in range(sides):
                a = i * 2 * math.pi / sides
                ring.append(self.bm.verts.new(p + (u * math.cos(a) + v * math.sin(a)) * r))
            rings.append(ring)
        for a, b in zip(rings, rings[1:]):
            self.bridge(a, b)
        self.cap(rings[0], flip=True)
        self.cap(rings[-1])
        return rings

    def box(self, center, size, rot=Matrix.Identity(3)):
        cx, cy, cz = center
        sx, sy, sz = (s * 0.5 for s in size)
        corners = [Vector((x, y, z)) for x in (-sx, sx) for y in (-sy, sy) for z in (-sz, sz)]
        vs = [self.bm.verts.new(Vector(center) + rot @ c) for c in corners]
        for f in ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)):
            self.bm.faces.new([vs[i] for i in f])

    def prism(self, outline, thickness, axis="y"):
        """Плоская пластина: outline — точки (u, w) в плоскости XZ (axis='y') толщиной thickness."""
        h = thickness * 0.5
        def P(u, w, s):
            return (u, s, w) if axis == "y" else (u, w, s)
        front = [self.bm.verts.new(P(u, w, -h)) for u, w in outline]
        back = [self.bm.verts.new(P(u, w, h)) for u, w in outline]
        self.bm.faces.new(front)
        self.bm.faces.new(list(reversed(back)))
        n = len(outline)
        for i in range(n):
            j = (i + 1) % n
            self.bm.faces.new((front[j], front[i], back[i], back[j]))

    def to_object(self, name, material, collection, location=(0, 0, 0)):
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        mesh = bpy.data.meshes.new(name)
        self.bm.to_mesh(mesh)
        self.bm.free()
        for poly in mesh.polygons:
            poly.use_smooth = False  # гранёный low-poly
        mesh.materials.append(material)
        obj = bpy.data.objects.new(name, mesh)
        obj.location = location
        collection.objects.link(obj)
        return obj


def robe_wobble(i):
    return 1.0 + (0.07 if i % 2 == 0 else -0.03)  # складки ткани


def build_robe(col, mats):
    m = MeshBuilder()
    sides = 12
    # Мантия: расширяется книзу, сзади чуть длиннее и шире
    profile = [(0.0, 0.64, 0.54), (0.45, 0.55, 0.46), (0.95, 0.44, 0.36), (1.35, 0.35, 0.28), (1.62, 0.29, 0.23)]
    rings = [m.ring(z, rx, ry, sides, wobble=robe_wobble if z < 1.0 else None) for z, rx, ry in profile]
    for a, b in zip(rings, rings[1:]):
        m.bridge(a, b)
    m.cap(rings[0], flip=True)
    m.cap(rings[-1])

    # Наплечная пелерина: шире плеч, спереди уходит углом вниз
    top = m.ring(1.82, 0.19, 0.18, 10)
    mid = m.ring(1.72, 0.40, 0.33, 10)
    low = []
    for i in range(10):
        a = i * 2 * math.pi / 10
        x, y = math.sin(a) * 0.50, -math.cos(a) * 0.41
        front = max(0.0, -math.cos(a))  # 1 спереди, 0 по бокам и сзади
        low.append(m.bm.verts.new((x, y, 1.47 - 0.14 * front ** 2)))
    m.bridge(top, mid)
    m.bridge(mid, low)
    inner = [m.bm.verts.new((v.co.x * 0.9, v.co.y * 0.9, v.co.z + 0.06)) for v in low]
    m.bridge(low, inner)

    # Капюшон: высокий, остриё чуть назад
    hood = [(1.78, 0.00, 0.19, 0.20), (1.95, 0.02, 0.215, 0.23), (2.15, 0.04, 0.20, 0.215), (2.32, 0.07, 0.15, 0.16), (2.45, 0.10, 0.08, 0.09)]
    hr = [m.ring(z, rx, ry, 9, cy=cy) for z, cy, rx, ry in hood]
    for a, b in zip(hr, hr[1:]):
        m.bridge(a, b)
    m.fan(hr[-1], (0, 0.14, 2.56))
    m.cap(hr[0], flip=True)
    return m.to_object("Flyuger_Robe", mats["Robe"], col)


def build_void(col, mats):
    """Пустота под капюшоном: чёрный овал чуть перед передней гранью капюшона."""
    m = MeshBuilder()
    pts = []
    for i in range(10):
        a = i * 2 * math.pi / 10
        pts.append((math.sin(a) * 0.12, 2.07 + math.cos(a) * 0.16))
    verts = [m.bm.verts.new((u, -0.215 + 0.03 * (1 - abs(u) / 0.12), w)) for u, w in pts]
    m.bm.faces.new(list(reversed(verts)))
    return m.to_object("Flyuger_Void", mats["Void"], col)


def build_hand(m, wrist, direction, curl, finger_len=0.13):
    """Кисть: ладонь + 4 длинных пальца, загнутых вниз (curl 0..1)."""
    d = Vector(direction).normalized()
    side = d.cross(Vector((0, 0, 1)))
    if side.length < 0.01:
        side = Vector((1, 0, 0))
    side.normalize()
    palm = Vector(wrist) + d * 0.05
    m.tube([wrist, palm], [0.028, 0.034], 6)
    for k in range(4):
        base = palm + side * (k - 1.5) * 0.018 + d * 0.02
        bend = (d * (1 - curl) + Vector((0, 0, -1)) * curl).normalized()
        mid = base + d * finger_len * 0.5
        tip = mid + bend * finger_len * 0.55
        m.tube([base, mid, tip], [0.011, 0.009, 0.006], 4)
    # большой палец
    m.tube([palm - side * 0.03, palm - side * 0.05 + d * 0.05], [0.010, 0.007], 4)


def build_arms(col, mats):
    m = MeshBuilder()
    # Единственная рука (−X) — на трости
    # Рука вынесена вперёд-вбок: трость стоит СНАРУЖИ мантии (подол у земли — радиус 0.66)
    m.tube([(-0.34, 0.0, 1.56), (-0.48, -0.08, 1.36), (-0.56, -0.24, 1.18), (-0.60, -0.38, 1.10)],
           [0.045, 0.038, 0.034, 0.03], 6)
    build_hand(m, (-0.60, -0.38, 1.10), (-0.1, -0.6, -0.2), 0.85)
    # Рука одна: второй у Флюгера нет, левый рукав пуст и скрыт под накидкой
    return m.to_object("Flyuger_Arms", mats["Skin"], col)


def build_cane(col, mats):
    m = MeshBuilder()
    # Кривая трость: от кисти наружу к земле, кончик в ~0.95 м от оси (снаружи подола)
    pts = [(-0.62, -0.42, 1.08), (-0.67, -0.46, 0.82), (-0.70, -0.47, 0.56), (-0.76, -0.52, 0.28), (-0.79, -0.55, 0.0)]
    m.tube(pts, [0.03, 0.028, 0.027, 0.026, 0.024], 6)
    knob = bmesh.ops.create_icosphere(m.bm, subdivisions=1, radius=0.05)
    bmesh.ops.translate(m.bm, verts=knob["verts"], vec=(-0.62, -0.42, 1.11))
    return m.to_object("Flyuger_Cane", mats["Wood"], col)


def build_arrow(col, mats):
    """Стрела-флюгер вдоль оси X, плоская в вертикальной плоскости. Центр (ось вращения) — в начале координат."""
    m = MeshBuilder()
    m.tube([(-0.72, 0, 0), (0.72, 0, 0)], [0.025, 0.025], 6)
    # Наконечник
    m.prism([(0.66, 0.0), (0.70, 0.15), (1.02, 0.0), (0.70, -0.15)], 0.035)
    # Оперение: два шеврона
    for x0 in (-0.80, -0.62):
        m.prism([(x0, 0.0), (x0 - 0.05, 0.17), (x0 + 0.13, 0.17), (x0 + 0.18, 0.0), (x0 + 0.13, -0.17), (x0 - 0.05, -0.17)], 0.03)
    hub = bmesh.ops.create_icosphere(m.bm, subdivisions=1, radius=0.1)
    return m.to_object("Flyuger_Arrow", mats["Iron"], col, location=(0, 0, ARROW_Z))


def build_cross(col, mats):
    """«Плюсик» — крест сторон света из двух стержней в горизонтальной плоскости, центр — ось вращения."""
    m = MeshBuilder()
    for ang in (0.0, 90.0):
        a = math.radians(ang)
        d = Vector((math.cos(a), math.sin(a), 0))
        m.tube([d * -0.55, d * -0.42, d * 0.42, d * 0.55], [0.018, 0.03, 0.03, 0.018], 6)
    hub = bmesh.ops.create_icosphere(m.bm, subdivisions=1, radius=0.05)
    return m.to_object("Flyuger_Cross", mats["Iron"], col, location=(0, 0, CROSS_Z))


# -----------------------------------------------------------------------------
# Сцена, материалы, экспорт
# -----------------------------------------------------------------------------

def make_material(name, color):
    mat = bpy.data.materials.get("M_Flyuger_" + name) or bpy.data.materials.new("M_Flyuger_" + name)
    mat.use_nodes = True
    bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Roughness"].default_value = 0.85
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
    objs = [
        build_robe(col, mats),
        build_void(col, mats),
        build_arms(col, mats),
        build_cane(col, mats),
        build_arrow(col, mats),
        build_cross(col, mats),
    ]

    root = bpy.data.objects.new("Flyuger", None)
    col.objects.link(root)
    for obj in objs:
        obj.parent = root

    tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objs)
    print("Flyuger built:", [o.name for o in objs], "triangles:", tris)
    return scene


def export(scene):
    os.makedirs(OUT_DIR + "/Export", exist_ok=True)
    os.makedirs(OUT_DIR + "/Blender", exist_ok=True)
    os.makedirs(UNITY_DIR, exist_ok=True)

    window = bpy.context.window
    previous = window.scene
    window.scene = scene
    try:
        for obj in scene.objects:
            obj.select_set(True)
        path = OUT_DIR + "/Export/SM_Flyuger.fbx"
        bpy.ops.export_scene.fbx(
            filepath=path, use_selection=True, object_types={"EMPTY", "MESH"},
            apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS", bake_space_transform=True,
            axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE", use_mesh_modifiers=True,
            add_leaf_bones=False, bake_anim=False)
        shutil.copy(path, UNITY_DIR + "/SM_Flyuger.fbx")
        print("exported", path)

        # Отдельный .blend только со сценой Флюгера
        bpy.data.libraries.write(OUT_DIR + "/Blender/Flyuger.blend", {scene}, fake_user=True)
    finally:
        window.scene = previous
