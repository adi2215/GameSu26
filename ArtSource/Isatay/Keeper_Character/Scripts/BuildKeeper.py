"""
Хранитель — NPC в начале этажа 1. Каменная статуя-страж: капюшон с пустотой и светящимся глазом,
гранёный нагрудник и наплечники, бронзовая отделка, длинная мантия-юбка, двузубый посох в правой руке,
левая ладонь раскрыта. Над головой парит нимб — ОТДЕЛЬНЫЙ объект (в Unity покачивается и вращается).

Запуск в Blender (Python-консоль или --python):
    exec(open(".../BuildKeeper.py").read()); scene = build(); make_texture(); export(scene)
Сцена «Keeper» создаётся отдельно (текущий файл не трогается), результат:
    ArtSource/Isatay/Keeper_Character/Blender/Keeper.blend
    ArtSource/Isatay/Keeper_Character/Export/SM_Keeper.fbx  (+ копия в Assets/_Project/Isatay/Art/Characters/Keeper/Models)
    Assets/_Project/Isatay/Art/Characters/Keeper/Textures/T_Keeper_Stone.png (выветренный камень, world-UV)

Оси: Blender Z вверх, лицом к −Y. Высота ~2.95 м до острия капюшона, нимб на 3.2 м, посох 3.45 м.
"""
import math
import os
import random
import shutil

import bmesh
import bpy
from mathutils import Matrix, Vector

ROOT = "/Users/is/dev/solo/slop/GameSu26"
OUT_DIR = ROOT + "/ArtSource/Isatay/Keeper_Character"
UNITY_DIR = ROOT + "/Assets/_Project/Isatay/Art/Characters/Keeper"
SCENE = "Keeper"

HALO_Z = 3.12
UV_SCALE = 0.55  # повторов текстуры камня на метр

COLORS = {
    "Stone": (0.62, 0.62, 0.58),
    "Patina": (0.36, 0.55, 0.52),
    "Bronze": (0.55, 0.42, 0.22),
    "Void": (0.0, 0.0, 0.0),
    "Glow": (0.55, 0.95, 1.0),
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

    def loft(self, profile, sides, phase=0.0, top=None, bottom_cap=True, wobble=None):
        """Тело вращения по профилю [(z, rx, ry, cy)]; top — точка острия (иначе плоская крышка)."""
        rings = [self.ring(z, rx, ry, sides, cy=cy, phase=phase, wobble=wobble) for z, rx, ry, cy in profile]
        for a, b in zip(rings, rings[1:]):
            self.bridge(a, b)
        if bottom_cap:
            self.cap(rings[0], flip=True)
        if top is not None:
            self.fan(rings[-1], top)
        else:
            self.cap(rings[-1])
        return rings

    def tube(self, points, radii, sides=6):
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
                a = i * 2 * math.pi / sides + math.pi / sides
                ring.append(self.bm.verts.new(p + (u * math.cos(a) + v * math.sin(a)) * r))
            rings.append(ring)
        for a, b in zip(rings, rings[1:]):
            self.bridge(a, b)
        self.cap(rings[0], flip=True)
        self.cap(rings[-1])
        return rings

    def box(self, center, size, rot=Matrix.Identity(3), taper=1.0):
        """Брусок; taper < 1 сужает верх (по Z) — гранёные доспехи."""
        sx, sy, sz = (s * 0.5 for s in size)
        corners = []
        for x in (-sx, sx):
            for y in (-sy, sy):
                for z in (-sz, sz):
                    k = taper if z > 0 else 1.0
                    corners.append(Vector((x * k, y * k, z)))
        vs = [self.bm.verts.new(Vector(center) + rot @ c) for c in corners]
        for f in ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)):
            self.bm.faces.new([vs[i] for i in f])
        return vs

    def prism(self, outline, thickness, origin=(0, 0, 0), rot=Matrix.Identity(3)):
        """Пластина: outline — точки (u, w) в плоскости XZ, толщина по Y; затем поворот и сдвиг."""
        h = thickness * 0.5
        o = Vector(origin)
        front = [self.bm.verts.new(o + rot @ Vector((u, -h, w))) for u, w in outline]
        back = [self.bm.verts.new(o + rot @ Vector((u, h, w))) for u, w in outline]
        self.bm.faces.new(front)
        self.bm.faces.new(list(reversed(back)))
        n = len(outline)
        for i in range(n):
            j = (i + 1) % n
            self.bm.faces.new((front[j], front[i], back[i], back[j]))

    def to_object(self, name, material, collection, location=(0, 0, 0)):
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        # UV — кубическая проекция по доминирующей оси нормали (UV_SCALE повторов текстуры на метр):
        # текстура «прилипает» к модели и не плывёт, когда NPC поворачивается к игроку
        uv = self.bm.loops.layers.uv.new("UVMap")
        for face in self.bm.faces:
            face.normal_update()
            n = face.normal
            ax = max(range(3), key=lambda i: abs(n[i]))
            for loop in face.loops:
                c = loop.vert.co + Vector(location)
                if ax == 0:
                    u, v = c.y, c.z
                elif ax == 1:
                    u, v = c.x, c.z
                else:
                    u, v = c.x, c.y
                loop[uv].uv = (u * UV_SCALE, v * UV_SCALE)
        mesh = bpy.data.meshes.new(name)
        self.bm.to_mesh(mesh)
        self.bm.free()
        for poly in mesh.polygons:
            poly.use_smooth = False  # гранёный камень
        mesh.materials.append(material)
        obj = bpy.data.objects.new(name, mesh)
        obj.location = location
        collection.objects.link(obj)
        return obj


def rot_z(deg):
    return Matrix.Rotation(math.radians(deg), 3, "Z")


def rot_xyz(x, y, z):
    return (Matrix.Rotation(math.radians(z), 3, "Z") @ Matrix.Rotation(math.radians(y), 3, "Y")
            @ Matrix.Rotation(math.radians(x), 3, "X"))


# Профиль мантии-юбки: (z, rx, ry, cy) — расширяется книзу, сзади чуть длиннее
SKIRT = [(0.0, 0.66, 0.56, 0.04), (0.45, 0.56, 0.47, 0.03), (0.95, 0.44, 0.36, 0.01), (1.38, 0.33, 0.26, 0.0)]


def skirt_wobble(i):
    return 1.0 + (0.05 if i % 2 == 0 else -0.02)  # каменные складки


def build_body(col, mats):
    """Камень: мантия, торс, капюшон, руки (плечо, предплечье), кисти."""
    m = MeshBuilder()
    # Мантия-юбка
    m.loft(SKIRT, 12, wobble=skirt_wobble)
    # Талия → грудь → плечи
    m.loft([(1.50, 0.27, 0.21, 0.0), (1.66, 0.31, 0.23, 0.0), (1.88, 0.41, 0.28, 0.0),
            (2.06, 0.38, 0.25, 0.01), (2.14, 0.20, 0.16, 0.02)], 8, phase=math.pi / 8)
    # Нагрудник: гранёная пластина-«щит» спереди
    m.prism([(-0.30, 1.70), (0.30, 1.70), (0.34, 1.92), (0.16, 2.04), (-0.16, 2.04), (-0.34, 1.92)], 0.08,
            origin=(0, -0.25, 0))
    m.prism([(-0.22, 1.56), (0.22, 1.56), (0.26, 1.70), (0.0, 1.66), (-0.26, 1.70)], 0.06, origin=(0, -0.22, 0))

    # Капюшон: широкий у плеч, закруглённый, остриё чуть назад; спереди — овальный проём (пустота отдельно)
    m.loft([(2.06, 0.31, 0.30, 0.02), (2.30, 0.30, 0.29, 0.02), (2.55, 0.27, 0.27, 0.03),
            (2.74, 0.21, 0.22, 0.05), (2.88, 0.12, 0.13, 0.07)], 10, top=(0, 0.08, 2.96))

    # Плечи и руки: каменные сегменты
    for side in (-1, 1):
        sh = Vector((0.46 * side, 0.0, 1.95))
        if side < 0:
            # Правая рука (−X) держит посох перед собой
            elbow = Vector((-0.58, -0.06, 1.60))
            wrist = Vector((-0.66, -0.34, 1.42))
        else:
            # Левая рука (+X) — раскрытая ладонь в сторону
            elbow = Vector((0.60, -0.04, 1.60))
            wrist = Vector((0.80, -0.30, 1.44))
        m.tube([sh, sh.lerp(elbow, 0.5), elbow], [0.10, 0.095, 0.085], 6)
        m.tube([elbow, elbow.lerp(wrist, 0.5), wrist], [0.085, 0.09, 0.07], 6)
        build_hand(m, wrist, (wrist - elbow).normalized(), side)
    return m.to_object("Keeper_Body", mats["Stone"], col)


def build_hand(m, wrist, forward, side):
    """Каменная кисть: ладонь + 4 пальца блоком + большой палец. Правая — кулак на посохе, левая — раскрыта."""
    f = Vector(forward)
    f.z = 0
    f.normalize()
    right = f.cross(Vector((0, 0, 1))).normalized()
    if side < 0:
        # Кулак вокруг посоха
        rot = Matrix((right, f, Vector((0, 0, 1)))).transposed()
        m.box(wrist + f * 0.07, (0.11, 0.13, 0.12), rot)
        m.box(wrist + f * 0.13 + Vector((0, 0, -0.01)), (0.12, 0.05, 0.1), rot)
    else:
        # Раскрытая ладонь вверх-вбок
        down = Vector((0, 0, -0.02))
        rot = Matrix((right, f, Vector((0, 0, 1)))).transposed() @ Matrix.Rotation(math.radians(-25), 3, "Y")
        m.box(wrist + f * 0.08 + down, (0.12, 0.13, 0.04), rot)
        for k in range(4):
            base = wrist + f * 0.15 + right * ((k - 1.5) * 0.03) + down
            tip = base + f * 0.09 + Vector((0, 0, 0.02 + 0.006 * k))
            m.tube([base, tip], [0.014, 0.011], 4)
        m.tube([wrist + f * 0.06 - right * 0.06 + down, wrist + f * 0.12 - right * 0.11 + Vector((0, 0, 0.02))],
               [0.016, 0.012], 4)


def build_patina(col, mats):
    """Зеленоватая медь: пояс-талия, вставки нагрудника, передняя панель мантии."""
    m = MeshBuilder()
    # Талия под поясом
    m.loft([(1.36, 0.30, 0.24, 0.0), (1.52, 0.275, 0.215, 0.0)], 8, phase=math.pi / 8)
    # Передняя панель мантии: от пояса до подола, расширяется книзу
    pts = []
    for z, rx, ry, cy in SKIRT:
        w = 0.12 + (1.38 - z) * 0.09
        pts.append((z, w, cy - ry * 1.04 - 0.012))
    left = [m.bm.verts.new((-w, y, z)) for z, w, y in pts]
    right = [m.bm.verts.new((w, y, z)) for z, w, y in pts]
    back_l = [m.bm.verts.new((-w, y + 0.035, z)) for z, w, y in pts]
    back_r = [m.bm.verts.new((w, y + 0.035, z)) for z, w, y in pts]
    for i in range(len(pts) - 1):
        m.bm.faces.new((left[i], right[i], right[i + 1], left[i + 1]))
        m.bm.faces.new((back_l[i + 1], back_r[i + 1], back_r[i], back_l[i]))
        m.bm.faces.new((left[i + 1], back_l[i + 1], back_l[i], left[i]))
        m.bm.faces.new((right[i], back_r[i], back_r[i + 1], right[i + 1]))
    m.bm.faces.new((left[0], back_l[0], back_r[0], right[0]))
    m.bm.faces.new((right[-1], back_r[-1], back_l[-1], left[-1]))
    # Вставки на груди
    for side in (-1, 1):
        m.prism([(0.04 * side, 1.75), (0.24 * side, 1.78), (0.27 * side, 1.90), (0.06 * side, 1.95)], 0.03,
                origin=(0, -0.292, 0))
    return m.to_object("Keeper_Patina", mats["Patina"], col)


def build_bronze(col, mats):
    """Бронзовая отделка: пояс с V-пряжкой, ворот, края наплечников, наручи."""
    m = MeshBuilder()
    # Пояс
    m.loft([(1.38, 0.345, 0.275, 0.0), (1.48, 0.33, 0.26, 0.0)], 10)
    m.prism([(-0.17, 1.48), (0.17, 1.48), (0.0, 1.28)], 0.05, origin=(0, -0.29, 0))
    # Ворот
    m.loft([(2.04, 0.36, 0.25, 0.01), (2.10, 0.30, 0.22, 0.015)], 10)
    # Края нагрудника (шеврон)
    m.prism([(-0.34, 1.92), (0.0, 1.82), (0.34, 1.92), (0.34, 1.96), (0.0, 1.86), (-0.34, 1.96)], 0.03,
            origin=(0, -0.30, 0))
    # Наплечники: каменная чаша в теле? — нет, наплечник целиком бронзово-каменный: бронзовый кант
    for side in (-1, 1):
        rot = rot_xyz(0, -22 * side, 0)
        m.box((0.52 * side, 0.0, 1.88), (0.30, 0.36, 0.04), rot)
        # Наручи
        if side < 0:
            a, b = Vector((-0.58, -0.06, 1.60)), Vector((-0.66, -0.34, 1.42))
        else:
            a, b = Vector((0.60, -0.04, 1.60)), Vector((0.80, -0.30, 1.44))
        m.tube([a.lerp(b, 0.62), a.lerp(b, 0.78)], [0.098, 0.092], 6)
        m.tube([a.lerp(b, -0.04), a.lerp(b, 0.06)], [0.1, 0.1], 6)
    # Нижний край капюшона на плечах
    m.loft([(2.07, 0.325, 0.315, 0.02), (2.12, 0.32, 0.31, 0.02)], 10)
    return m.to_object("Keeper_Bronze", mats["Bronze"], col)


def build_pauldrons(col, mats):
    """Каменные наплечники — гранёные, поверх бронзового канта."""
    m = MeshBuilder()
    for side in (-1, 1):
        rot = rot_xyz(0, -22 * side, 0)
        m.box((0.50 * side, 0.0, 1.98), (0.30, 0.36, 0.17), rot, taper=0.7)
    return m.to_object("Keeper_Pauldrons", mats["Stone"], col)


def build_staff(col, mats):
    """Двузубый бронзовый посох в правой руке."""
    m = MeshBuilder()
    x, y = -0.70, -0.38
    m.tube([(x, y, 0.0), (x, y, 3.05)], [0.032, 0.03], 6)
    # Муфта и развилка
    m.tube([(x, y, 2.95), (x, y, 3.06)], [0.05, 0.05], 6)
    for s in (-1, 1):
        m.tube([(x, y, 3.04), (x + 0.13 * s, y, 3.18), (x + 0.13 * s, y, 3.45)], [0.03, 0.026, 0.016], 5)
    m.tube([(x, y, 3.04), (x, y, 3.12)], [0.03, 0.02], 5)
    # Пятка посоха
    m.tube([(x, y, -0.02), (x, y, 0.08)], [0.045, 0.04], 6)
    return m.to_object("Keeper_Staff", mats["Bronze"], col)


def build_void(col, mats):
    """Пустота под капюшоном: чёрная овальная пластина на передней грани (пластина, а не полигон — видна с обеих сторон)."""
    m = MeshBuilder()
    pts = []
    for i in range(12):
        a = i * 2 * math.pi / 12
        pts.append((math.sin(a) * 0.15, 2.38 + math.cos(a) * 0.21))
    m.prism(pts, 0.03, origin=(0, -0.272, 0))
    return m.to_object("Keeper_Void", mats["Void"], col)


def build_eye(col, mats):
    """Светящийся глаз — ромб посередине пустоты."""
    m = MeshBuilder()
    m.prism([(0.0, 2.37), (0.04, 2.43), (0.0, 2.52), (-0.04, 2.43)], 0.02, origin=(0, -0.296, 0))
    return m.to_object("Keeper_Eye", mats["Glow"], col)


def build_halo(col, mats):
    """Нимб: плоское кольцо, центр — ось вращения."""
    m = MeshBuilder()
    sides = 24
    outer = m.ring(0.015, 0.34, 0.34, sides)
    inner = m.ring(0.015, 0.29, 0.29, sides)
    outer_b = m.ring(-0.015, 0.34, 0.34, sides)
    inner_b = m.ring(-0.015, 0.29, 0.29, sides)
    m.bridge(outer, inner)
    m.bridge(inner, inner_b)
    m.bridge(inner_b, outer_b)
    m.bridge(outer_b, outer)
    return m.to_object("Keeper_Halo", mats["Glow"], col, location=(0, 0.02, HALO_Z))


# -----------------------------------------------------------------------------
# Сцена, материалы, текстура, экспорт
# -----------------------------------------------------------------------------

def make_material(name, color):
    mat = bpy.data.materials.get("M_Keeper_" + name) or bpy.data.materials.new("M_Keeper_" + name)
    mat.use_nodes = True
    bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Roughness"].default_value = 0.9
    if name == "Glow":
        bsdf.inputs["Emission Color"].default_value = (*color, 1.0)
        bsdf.inputs["Emission Strength"].default_value = 6.0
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
        build_body(col, mats),
        build_pauldrons(col, mats),
        build_patina(col, mats),
        build_bronze(col, mats),
        build_staff(col, mats),
        build_void(col, mats),
        build_eye(col, mats),
        build_halo(col, mats),
    ]

    root = bpy.data.objects.new("Keeper", None)
    col.objects.link(root)
    for obj in objs:
        obj.parent = root

    tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objs)
    print("Keeper built:", [o.name for o in objs], "triangles:", tris)
    return scene


def make_texture(size=128, seed=7):
    """Выветренный камень (тайлится): светлый известняк, пятна патины и ржавчины, трещины. Для world-UV в Unity."""
    rnd = random.Random(seed)
    px = [[[0.72, 0.71, 0.66] for _ in range(size)] for _ in range(size)]

    def wrap(v):
        return v % size

    def splat(cx, cy, r, color, strength):
        for dy in range(-r, r + 1):
            for dx in range(-r, r + 1):
                d = math.hypot(dx, dy) / r
                if d >= 1:
                    continue
                k = strength * (1 - d) ** 1.5 * (0.6 + 0.4 * rnd.random())
                p = px[wrap(cy + dy)][wrap(cx + dx)]
                for c in range(3):
                    p[c] = p[c] * (1 - k) + color[c] * k

    # Крупная неровность тона
    for _ in range(70):
        tone = rnd.uniform(0.58, 0.80)
        splat(rnd.randrange(size), rnd.randrange(size), rnd.randint(6, 16), (tone, tone * 0.99, tone * 0.93), 0.35)
    # Патина (зелёно-бирюзовая) — потёки сверху вниз
    for _ in range(14):
        x, y = rnd.randrange(size), rnd.randrange(size)
        for k in range(rnd.randint(3, 8)):
            splat(x + rnd.randint(-2, 2), y + k * 3, rnd.randint(3, 7), (0.38, 0.60, 0.56), 0.45)
    # Ржавые пятна
    for _ in range(10):
        splat(rnd.randrange(size), rnd.randrange(size), rnd.randint(2, 5), (0.58, 0.40, 0.22), 0.5)
    # Трещины — ломаные тёмные линии
    for _ in range(7):
        x, y = rnd.uniform(0, size), rnd.uniform(0, size)
        ang = rnd.uniform(0, math.pi)
        for _ in range(rnd.randint(18, 40)):
            ang += rnd.uniform(-0.5, 0.5)
            x += math.cos(ang)
            y += math.sin(ang)
            p = px[wrap(int(y))][wrap(int(x))]
            for c in range(3):
                p[c] *= 0.62
    # Мелкое зерно
    for row in px:
        for p in row:
            n = rnd.uniform(-0.035, 0.035)
            for c in range(3):
                p[c] = min(1.0, max(0.0, p[c] + n))

    img = bpy.data.images.get("T_Keeper_Stone") or bpy.data.images.new("T_Keeper_Stone", size, size)
    flat = []
    for row in px:
        for p in row:
            flat.extend((p[0], p[1], p[2], 1.0))
    img.pixels = flat
    os.makedirs(UNITY_DIR + "/Textures", exist_ok=True)
    path = UNITY_DIR + "/Textures/T_Keeper_Stone.png"
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    print("texture", path)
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
        path = OUT_DIR + "/Export/SM_Keeper.fbx"
        bpy.ops.export_scene.fbx(
            filepath=path, use_selection=True, object_types={"EMPTY", "MESH"},
            apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS", bake_space_transform=True,
            axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE", use_mesh_modifiers=True,
            add_leaf_bones=False, bake_anim=False)
        shutil.copy(path, UNITY_DIR + "/Models/SM_Keeper.fbx")
        print("exported", path)

        bpy.data.libraries.write(OUT_DIR + "/Blender/Keeper.blend", {scene}, fake_user=True)
    finally:
        window.scene = previous
