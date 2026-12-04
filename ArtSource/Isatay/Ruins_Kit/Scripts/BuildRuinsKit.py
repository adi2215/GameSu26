"""
Набор руин для этажа 2 (по референсу: колонны, обелиск, каменное кольцо, обломки арки, ступенчатый
зиккурат, арочный мост-лестница, треснувшая плита, камни). Low-poly, рубленые фаски — под PS1-стиль игры.

Текстуры не нужны: материалы этажа (Adilet M_F1_*) кладут текстуру по мировым координатам (_WorldUV).
Слоты материалов (в Unity подменяются по имени сборщиком этажа 2):
    RU_Stone      — основной камень (колонны, кольцо, блоки)        → M_F1_Pillar
    RU_Tile       — плиты сверху (пол, ступени, верх зиккурата)      → M_F1_Floor
    RU_Broken     — свежие сколы, изломы, тёмные швы                 → M_F1_Chunk

Каждый проп — отдельный меш в одном FBX, pivot — центр основания (на земле).
Оси: Blender Z вверх, «вперёд» -Y (в Unity +Z). Метры; Вела в игре ~2.4 м.

Запуск в Blender:
    ns = {}; exec(open(".../BuildRuinsKit.py").read(), ns); scene = ns["build"](); ns["export"](scene)
Сцена «RuinsKit» создаётся отдельно (текущий файл не трогается), результат:
    ArtSource/Isatay/Ruins_Kit/Blender/RuinsKit.blend
    ArtSource/Isatay/Ruins_Kit/Export/SM_RuinsKit.fbx (+ копия в Assets/_Project/Isatay/Art/Props/Ruins/Models)
"""
import math
import os
import random
import shutil

import bmesh
import bpy
from mathutils import Matrix, Vector

ROOT = "/Users/is/dev/solo/slop/GameSu26"
OUT_DIR = ROOT + "/ArtSource/Isatay/Ruins_Kit"
UNITY_DIR = ROOT + "/Assets/_Project/Isatay/Art/Props/Ruins/Models"
SCENE = "RuinsKit"

MATS = [
    ("RU_Stone", (0.66, 0.66, 0.69)),
    ("RU_Tile", (0.74, 0.74, 0.76)),
    ("RU_Broken", (0.45, 0.45, 0.5)),
]
STONE, TILE, BROKEN = range(3)


# ---------------------------------------------------------------------------
# Построитель меша
# ---------------------------------------------------------------------------

class Mesh:
    def __init__(self, seed):
        self.bm = bmesh.new()
        self.mat = STONE
        self.rng = random.Random(seed)

    def _new(self, before):
        return [f for f in self.bm.faces if f not in before]

    def box(self, center, size, rot=None, bevel=0.06, top=None, jitter=0.0):
        """Блок с фаской. top — материал верхней грани. jitter — сдвиг вершин (неровный камень)."""
        before = set(self.bm.faces)
        m = Matrix.Translation(Vector(center)) @ (rot or Matrix.Identity(4)) @ Matrix.Diagonal((*size, 1.0))
        geom = bmesh.ops.create_cube(self.bm, size=1.0, matrix=m)
        verts = geom["verts"]
        if jitter > 0:
            for v in verts:
                v.co += Vector((self.rng.uniform(-1, 1), self.rng.uniform(-1, 1), self.rng.uniform(-1, 1))) * jitter
        if bevel > 0:
            edges = list({e for v in verts for e in v.link_edges})
            bmesh.ops.bevel(self.bm, geom=edges, offset=bevel, segments=1, affect="EDGES", profile=0.5,
                            clamp_overlap=True)
        faces = self._new(before)
        up = (rot or Matrix.Identity(4)).to_3x3() @ Vector((0, 0, 1))
        for f in faces:
            f.material_index = self.mat
            if top is not None and f.normal.dot(up) > 0.95:
                f.material_index = top
        return faces

    def prism(self, sides, r0, r1, z0, z1, center=(0, 0, 0), rot_z=0.0, ragged=0.0, ragged_mat=None, twist=0.0):
        """Многогранная призма (ствол, обелиск): радиус r0 внизу → r1 вверху. ragged — рваный верх (излом)."""
        before = set(self.bm.faces)
        c = Vector(center)
        bottom, topv = [], []
        for i in range(sides):
            a = rot_z + 2 * math.pi * i / sides
            bottom.append(self.bm.verts.new(c + Vector((math.cos(a) * r0, math.sin(a) * r0, z0))))
            a2 = a + twist
            h = z1 + (self.rng.uniform(-ragged, ragged * 0.4) if ragged > 0 else 0.0)
            topv.append(self.bm.verts.new(c + Vector((math.cos(a2) * r1, math.sin(a2) * r1, h))))
        for i in range(sides):
            j = (i + 1) % sides
            self.bm.faces.new((bottom[i], bottom[j], topv[j], topv[i]))
        self.bm.faces.new(list(reversed(bottom)))
        cap = self.bm.faces.new(topv)
        if ragged > 0:
            # Излом: центр крышки чуть поднят/опущен — неровный скол
            res = bmesh.ops.poke(self.bm, faces=[cap])
            for v in res["verts"]:
                v.co.z += self.rng.uniform(-ragged * 0.5, ragged * 0.3)
        faces = self._new(before)
        for f in faces:
            f.material_index = self.mat
        if ragged > 0 and ragged_mat is not None:
            for f in faces:
                if f.normal.z > 0.3:
                    f.material_index = ragged_mat
        return faces

    def wedge_arc(self, radius_in, radius_out, depth, a0, a1, z_center, gap=0.03, broken_end=False):
        """Клин арки/кольца в плоскости XZ (кольцо смотрит вдоль Y)."""
        before = set(self.bm.faces)
        a0 += gap / radius_out
        a1 -= gap / radius_out
        pts = []
        for r, a in ((radius_in, a0), (radius_out, a0), (radius_out, a1), (radius_in, a1)):
            pts.append(Vector((math.cos(a) * r, 0.0, z_center + math.sin(a) * r)))
        if broken_end:
            for k in (2, 3):
                pts[k] += Vector((self.rng.uniform(-0.12, 0.12), 0, self.rng.uniform(-0.15, 0.15)))
        front = [self.bm.verts.new(p + Vector((0, -depth / 2, 0))) for p in pts]
        back = [self.bm.verts.new(p + Vector((0, depth / 2, 0))) for p in pts]
        self.bm.faces.new(front)
        self.bm.faces.new(list(reversed(back)))
        for i in range(4):
            j = (i + 1) % 4
            self.bm.faces.new((front[i], back[i], back[j], front[j]))
        faces = self._new(before)
        bmesh.ops.recalc_face_normals(self.bm, faces=faces)
        edges = list({e for f in faces for e in f.edges})
        bmesh.ops.bevel(self.bm, geom=edges, offset=0.04, segments=1, affect="EDGES", profile=0.5, clamp_overlap=True)
        faces = self._new(before)
        for f in faces:
            f.material_index = self.mat
        return faces

    def rock(self, center, size, rot_z=0.0):
        """Обломок: неровный рубленый камень."""
        before = set(self.bm.faces)
        m = Matrix.Translation(Vector(center)) @ Matrix.Rotation(rot_z, 4, "Z") @ Matrix.Diagonal((*size, 1.0))
        geom = bmesh.ops.create_icosphere(self.bm, subdivisions=1, radius=0.5, matrix=m)
        for v in geom["verts"]:
            v.co += Vector((self.rng.uniform(-1, 1), self.rng.uniform(-1, 1), self.rng.uniform(-0.6, 0.6))) * (min(size) * 0.12)
        # Плоское дно — лежит на земле
        zmin = min(v.co.z for v in geom["verts"])
        for v in geom["verts"]:
            if v.co.z < zmin + min(size) * 0.2:
                v.co.z = zmin
        faces = self._new(before)
        for f in faces:
            f.material_index = self.mat
            if f.normal.z > 0.6 and self.rng.random() < 0.5:
                f.material_index = BROKEN
        return faces

    def finish(self, name, collection, ground=True):
        bmesh.ops.remove_doubles(self.bm, verts=self.bm.verts, dist=0.0005)
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        if ground:
            zmin = min(v.co.z for v in self.bm.verts)
            for v in self.bm.verts:
                v.co.z -= zmin
        me = bpy.data.meshes.new(name)
        self.bm.to_mesh(me)
        self.bm.free()
        for mat_name, _ in MATS:
            me.materials.append(bpy.data.materials[mat_name])
        for p in me.polygons:
            p.use_smooth = False
        ob = bpy.data.objects.new(name, me)
        collection.objects.link(ob)
        return ob


# ---------------------------------------------------------------------------
# Пропсы
# ---------------------------------------------------------------------------

def column_base(mesh):
    mesh.box((0, 0, 0.18), (1.7, 1.7, 0.36), top=TILE)
    mesh.box((0, 0, 0.47), (1.35, 1.35, 0.22))
    mesh.prism(8, 0.62, 0.56, 0.58, 0.82, rot_z=math.pi / 8)


def column_drums(mesh, z_from, z_to, drum=1.05):
    z = z_from
    while z < z_to - 0.01:
        z1 = min(z_to, z + drum)
        mesh.prism(8, 0.48, 0.47, z + 0.02, z1 - 0.02, rot_z=math.pi / 8)
        mesh.prism(8, 0.44, 0.44, z1 - 0.03, z1 + 0.03, rot_z=math.pi / 8)   # шов между барабанами
        z = z1


def capital(mesh, z):
    mesh.prism(8, 0.47, 0.6, z, z + 0.3, rot_z=math.pi / 8)
    mesh.prism(8, 0.62, 0.62, z + 0.3, z + 0.42, rot_z=math.pi / 8)
    mesh.box((0, 0, z + 0.6), (1.45, 1.45, 0.36), top=TILE)


def build_column(col):
    m = Mesh(1)
    column_base(m)
    column_drums(m, 0.82, 4.6)
    capital(m, 4.6)
    return m.finish("Ruins_Column", col)


def build_column_broken(col):
    m = Mesh(2)
    column_base(m)
    column_drums(m, 0.82, 1.9)
    m.mat = STONE
    m.prism(8, 0.48, 0.46, 1.9, 2.55, rot_z=math.pi / 8, ragged=0.45, ragged_mat=BROKEN)
    # Осколки у основания
    m.rock((1.15, -0.5, 0.1), (0.35, 0.3, 0.22), 0.4)
    m.rock((0.8, -1.05, 0.08), (0.22, 0.2, 0.16), 1.1)
    return m.finish("Ruins_ColumnBroken", col)


def build_capital(col):
    """Упавшая капитель с куском ствола (лежит на боку)."""
    m = Mesh(3)
    capital(m, 0.0)
    m.prism(8, 0.47, 0.47, -0.7, 0.02, rot_z=math.pi / 8, )
    m.mat = BROKEN
    m.prism(8, 0.46, 0.46, -0.78, -0.68, rot_z=math.pi / 8)
    me = m.bm
    rot = Matrix.Rotation(math.radians(80), 4, "X") @ Matrix.Rotation(math.radians(12), 4, "Y")
    bmesh.ops.transform(me, matrix=rot, verts=me.verts)
    return m.finish("Ruins_Capital", col)


def build_obelisk(col):
    m = Mesh(4)
    m.box((0, 0, 0.25), (2.2, 2.2, 0.5), top=TILE)
    m.box((0, 0, 0.62), (1.7, 1.7, 0.26))
    # Тело: неровная шестигранная призма, сужается, верх срезан наискось
    m.prism(6, 0.72, 0.46, 0.74, 6.6, rot_z=0.3, twist=0.08)
    tip_faces = m.prism(6, 0.46, 0.05, 6.6, 7.6, rot_z=0.38)
    for f in tip_faces:
        for v in f.verts:
            if v.co.z > 6.65:
                v.co.z -= v.co.x * 0.35   # скошенная вершина
    return m.finish("Ruins_Obelisk", col)


def build_ring(col):
    """Каменное кольцо из 16 клиньев, стоит на двух опорах."""
    m = Mesh(5)
    r_in, r_out, depth = 1.85, 2.55, 0.85
    zc = r_out + 0.25
    n = 16
    for i in range(n):
        a0 = 2 * math.pi * i / n - math.pi / 2 - math.pi / n
        a1 = a0 + 2 * math.pi / n
        m.mat = STONE if i % 4 else BROKEN
        m.wedge_arc(r_in, r_out, depth, a0, a1, zc)
    m.mat = STONE
    m.box((0, 0, 0.16), (2.6, 1.3, 0.32), top=TILE)
    return m.finish("Ruins_Ring", col)


def build_arch_piece(col, name, seed, count):
    """Обломок арки: несколько клиньев дуги, конец разломан."""
    m = Mesh(seed)
    r_in, r_out, depth = 1.7, 2.3, 0.75
    for i in range(count):
        a0 = math.radians(-8 + i * 22)
        a1 = a0 + math.radians(22)
        m.mat = BROKEN if i == count - 1 else STONE
        m.wedge_arc(r_in, r_out, depth, a0, a1, 0.0, broken_end=(i == count - 1))
    # Положить обломок дугой вверх, как он упал
    bmesh.ops.transform(m.bm, matrix=Matrix.Translation((-2.0, 0, 0)), verts=m.bm.verts)
    return m.finish(name, col)


def build_ziggurat(col):
    """Ступенчатое возвышение из плит: три яруса, угол обвалился."""
    m = Mesh(6)
    tiers = [(5.2, 0.0, 0.55), (4.0, 0.55, 0.5), (2.8, 1.05, 0.5)]
    tile = 0.98
    for t, (w, z, h) in enumerate(tiers):
        n = int(round(w / tile))
        step = w / n
        for ix in range(n):
            for iy in range(n):
                x = -w / 2 + step * (ix + 0.5)
                y = -w / 2 + step * (iy + 0.5)
                edge = ix in (0, n - 1) or iy in (0, n - 1)
                if t < 2 and not edge:
                    continue   # внутри яруса — следующий ярус
                # Обвалившийся угол
                if t == 0 and ix >= n - 2 and iy <= 1 and (ix, iy) != (n - 2, 1):
                    if m.rng.random() < 0.7:
                        continue
                hh = h + m.rng.uniform(-0.04, 0.02)
                m.box((x, y, z + hh / 2), (step - 0.05, step - 0.05, hh), top=TILE, bevel=0.05)
        # сердцевина яруса — чтобы не просвечивало
        m.mat = BROKEN
        m.box((0, 0, z + h / 2 - 0.02), (w - step * 1.2, w - step * 1.2, h - 0.05), bevel=0.0)
        m.mat = STONE
    # Камни обвала
    for k in range(4):
        m.rock((w * 0 + 2.2 + m.rng.uniform(0, 0.8), -2.2 - m.rng.uniform(0, 0.8), 0.15),
               (0.45, 0.4, 0.3), m.rng.uniform(0, 3))
    return m.finish("Ruins_Ziggurat", col)


def build_stair_bridge(col):
    """Арочный мостик-лестница: подъём по ступеням, площадка, арка снизу, парапеты."""
    m = Mesh(7)
    width, top_h, landing = 2.6, 2.3, 2.4
    steps = 8
    run = 0.42
    # Ступени (вдоль -Y = вперёд)
    for i in range(steps):
        h = top_h * (i + 1) / steps
        y = landing / 2 + run * (steps - i - 0.5)
        m.box((0, y, h / 2), (width, run + 0.02, h), top=TILE, bevel=0.03)
    # Площадка наверху на двух опорах, под ней сквозная арка (проход вдоль X)
    m.box((0, 0, top_h - 0.17), (width + 0.1, landing + 0.1, 0.34), top=TILE)
    arch_z, r_in, r_out = 1.05, 0.62, 0.92
    for sy in (-1, 1):
        pier_w = landing / 2 - r_in
        m.box((0, sy * (r_in + pier_w / 2), arch_z / 2), (width, pier_w, arch_z), bevel=0.04)
        # заполнение над пятой арки до площадки
        m.box((0, sy * (r_out + (landing / 2 - r_out) / 2 + 0.02), (arch_z + top_h - 0.34) / 2),
              (width, landing / 2 - r_out, top_h - 0.34 - arch_z), bevel=0.03)
    segs = 7
    for i in range(segs):
        a0 = math.pi * i / segs
        a1 = math.pi * (i + 1) / segs
        mid_a = (a0 + a1) / 2
        r = (r_in + r_out) / 2
        c = Vector((0, math.cos(mid_a) * r, arch_z + math.sin(mid_a) * r))
        chord = 2 * r * math.sin((a1 - a0) / 2) - 0.03
        rot = Matrix.Rotation(mid_a - math.pi / 2, 4, "X")
        if i == segs // 2:
            m.mat = BROKEN   # замковый камень темнее
        m.box(c, (width + 0.12, chord, r_out - r_in), rot=rot, bevel=0.03)
        m.mat = STONE
    # Над аркой (между клиньями и площадкой) — кладка
    m.box((0, 0, (arch_z + r_out * 0.7 + top_h - 0.34) / 2), (width - 0.1, r_out * 1.4, top_h - 0.34 - arch_z - r_out * 0.7 + 0.05), bevel=0.02)
    # Обратный спуск — короткий обрыв со сколом
    m.mat = BROKEN
    m.box((0, -landing / 2 - 0.4, top_h * 0.55), (width * 0.9, 0.8, top_h * 0.5), jitter=0.08, bevel=0.03)
    m.mat = STONE
    # Парапеты
    for sx in (-1, 1):
        x = sx * (width / 2 + 0.17)
        m.box((x, 0, top_h + 0.25), (0.34, landing + 0.2, 0.5))
        # наклонный парапет вдоль лестницы (поднимается к площадке, т.е. к -Y)
        dy = steps * run
        ang = math.atan2(top_h, dy)
        mid = Vector((x, landing / 2 + dy / 2, top_h / 2 + 0.25))
        rot = Matrix.Rotation(-ang, 4, "X")
        m.box(mid, (0.34, math.hypot(dy, top_h) + 0.1, 0.5), rot=rot)
    return m.finish("Ruins_StairBridge", col)


def build_floor_slab(col):
    """Плита из 4×4 треснувших плиток, угол раскрошился."""
    m = Mesh(8)
    n, tile, h = 4, 1.0, 0.32
    m.mat = BROKEN
    m.box((0, 0, h * 0.35), (n * tile - 0.5, n * tile - 0.5, h * 0.7), bevel=0.0)
    m.mat = STONE
    for ix in range(n):
        for iy in range(n):
            if (ix, iy) in ((3, 0), (3, 1), (2, 0)) and m.rng.random() < 0.8:
                continue
            x = -n * tile / 2 + tile * (ix + 0.5)
            y = -n * tile / 2 + tile * (iy + 0.5)
            hh = h + m.rng.uniform(-0.05, 0.03)
            if m.rng.random() < 0.25:
                # треснувшая плитка — две половинки
                m.box((x - 0.24, y, hh / 2), (0.46, 0.93, hh), top=TILE, bevel=0.035)
                m.box((x + 0.25, y, (hh - 0.04) / 2), (0.44, 0.93, hh - 0.04), top=TILE, bevel=0.035,
                      rot=Matrix.Rotation(m.rng.uniform(-0.05, 0.05), 4, "Z"))
            else:
                m.box((x, y, hh / 2), (0.94, 0.94, hh), top=TILE, bevel=0.035)
    for k in range(4):
        m.box((1.6 + m.rng.uniform(-0.2, 0.5), -1.8 + m.rng.uniform(-0.4, 0.3), 0.1),
              (0.22, 0.22, 0.2), rot=Matrix.Rotation(m.rng.uniform(0, 3), 4, "Z"), top=TILE, bevel=0.02)
    return m.finish("Ruins_FloorSlab", col)


def build_rocks(col):
    out = []
    specs = [("Ruins_Rock_A", (1.2, 1.0, 0.9), 11), ("Ruins_Rock_B", (0.8, 0.7, 0.75), 12),
             ("Ruins_Rock_C", (1.6, 1.2, 0.8), 13)]
    for name, size, seed in specs:
        m = Mesh(seed)
        m.rock((0, 0, size[2] / 2), size, 0.3)
        if name == "Ruins_Rock_C":
            m.rock((0.8, 0.5, 0.25), (0.6, 0.5, 0.45), 1.2)
            m.rock((-0.7, -0.4, 0.2), (0.45, 0.4, 0.35), 2.0)
        out.append(m.finish(name, col))
    return out


PROPS = ["Ruins_Column", "Ruins_ColumnBroken", "Ruins_Capital", "Ruins_Obelisk", "Ruins_Ring",
         "Ruins_ArchPiece_A", "Ruins_ArchPiece_B", "Ruins_Ziggurat", "Ruins_StairBridge", "Ruins_FloorSlab",
         "Ruins_Rock_A", "Ruins_Rock_B", "Ruins_Rock_C"]


def build():
    old = bpy.data.scenes.get(SCENE)
    if old is not None:
        for o in list(old.objects):
            bpy.data.objects.remove(o, do_unlink=True)
        bpy.data.scenes.remove(old)
    scene = bpy.data.scenes.new(SCENE)
    col = scene.collection

    for name, color in MATS:
        mat = bpy.data.materials.get(name) or bpy.data.materials.new(name)
        mat.diffuse_color = (*color, 1.0)
        mat.use_nodes = True
        bsdf = next((n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
        if bsdf is not None:
            bsdf.inputs["Base Color"].default_value = (*color, 1.0)
            bsdf.inputs["Roughness"].default_value = 0.9

    objs = [build_column(col), build_column_broken(col), build_capital(col), build_obelisk(col), build_ring(col),
            build_arch_piece(col, "Ruins_ArchPiece_A", 21, 4), build_arch_piece(col, "Ruins_ArchPiece_B", 22, 3),
            build_ziggurat(col), build_stair_bridge(col), build_floor_slab(col)] + build_rocks(col)

    # Разложить в ряд для просмотра (в экспорте всё ставится в начало координат)
    x = 0.0
    for o in objs:
        w = o.dimensions.x
        o.location = (x + w / 2, 0, 0)
        x += w + 1.5
    return scene


def export(scene):
    os.makedirs(OUT_DIR + "/Export", exist_ok=True)
    os.makedirs(OUT_DIR + "/Blender", exist_ok=True)
    os.makedirs(UNITY_DIR, exist_ok=True)
    window = bpy.context.window
    previous = window.scene
    window.scene = scene
    try:
        parts = [scene.objects[n] for n in PROPS]
        saved = {o: o.location.copy() for o in parts}
        for o in scene.objects:
            o.hide_set(False)
            o.select_set(o in parts)
        for o in parts:
            o.location = (0, 0, 0)
        path = OUT_DIR + "/Export/SM_RuinsKit.fbx"
        bpy.ops.export_scene.fbx(
            filepath=path, use_selection=True, object_types={"MESH"},
            apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS", bake_space_transform=True,
            axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE", use_mesh_modifiers=True,
            add_leaf_bones=False, bake_anim=False)
        shutil.copy(path, UNITY_DIR + "/SM_RuinsKit.fbx")
        for o, loc in saved.items():
            o.location = loc
        print("exported", path)
        bpy.data.libraries.write(OUT_DIR + "/Blender/RuinsKit.blend", {scene}, fake_user=True)
    finally:
        window.scene = previous
