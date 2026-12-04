"""
Шахматные фигуры для головоломки этажа 2 (доска 5×5, «мат в 1 ход»). Процедурные low-poly модели для Unity.

Фигуры размером с героиню (Вела в игре ~2.4 м): пешка 1.9 м, ладья 2.5 м, король 3.2 м.
Основание — радиус 0.95 м (клетка доски 3 м). Цвет задаётся в Unity материалом (белые/чёрные),
здесь у всех один материал M_Chess_Piece.

Запуск в Blender:
    ns = {}; exec(open(".../BuildChessPieces.py").read(), ns); scene = ns["build"](); ns["export"](scene)
Сцена «ChessPieces» создаётся отдельно (текущий файл не трогается), результат:
    ArtSource/Isatay/Chess/Blender/ChessPieces.blend
    ArtSource/Isatay/Chess/Export/SM_Chess_{King,Rook,Pawn}.fbx  (+ копии в Assets/_Project/Isatay/Art/Props/Chess/Models)

Оси: Blender Z вверх. Pivot каждой фигуры — центр основания на полу.
"""
import math
import os
import shutil

import bmesh
import bpy
import mathutils

ROOT = "/Users/is/dev/solo/slop/GameSu26"
OUT_DIR = ROOT + "/ArtSource/Isatay/Chess"
UNITY_DIR = ROOT + "/Assets/_Project/Isatay/Art/Props/Chess/Models"
SCENE = "ChessPieces"
SIDES = 12


class Lathe:
    def __init__(self):
        self.bm = bmesh.new()

    def revolve(self, profile, sides=SIDES, cap_bottom=True, cap_top=True):
        """profile: [(radius, z), ...] снизу вверх. Кольца соединяются гранями, концы закрываются."""
        rings = []
        for r, z in profile:
            ring = []
            for i in range(sides):
                a = 2 * math.pi * i / sides + math.pi / sides
                ring.append(self.bm.verts.new((r * math.cos(a), r * math.sin(a), z)))
            rings.append(ring)
        for a, b in zip(rings, rings[1:]):
            for i in range(sides):
                j = (i + 1) % sides
                self.bm.faces.new((a[i], a[j], b[j], b[i]))
        if cap_bottom:
            self.bm.faces.new(list(reversed(rings[0])))
        if cap_top:
            self.bm.faces.new(rings[-1])

    def box(self, center, size):
        res = bmesh.ops.create_cube(self.bm, size=1.0)
        for v in res["verts"]:
            v.co.x = v.co.x * size[0] + center[0]
            v.co.y = v.co.y * size[1] + center[1]
            v.co.z = v.co.z * size[2] + center[2]

    def sphere(self, center, radius, subdiv=2):
        res = bmesh.ops.create_icosphere(self.bm, subdivisions=subdiv, radius=radius)
        bmesh.ops.translate(self.bm, verts=res["verts"], vec=center)

    def to_object(self, name, material, collection, location=(0, 0, 0)):
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        mesh = bpy.data.meshes.new(name)
        self.bm.to_mesh(mesh)
        self.bm.free()
        for poly in mesh.polygons:
            poly.use_smooth = False
        mesh.materials.append(material)
        obj = bpy.data.objects.new(name, mesh)
        obj.location = location
        collection.objects.link(obj)
        return obj


# Общее основание: широкий диск-ступень + валик
BASE = [(0.95, 0.0), (0.95, 0.16), (0.86, 0.22), (0.80, 0.30), (0.72, 0.36)]


def build_pawn(col, mat):
    m = Lathe()
    m.revolve(BASE + [(0.52, 0.48), (0.38, 0.75), (0.30, 1.05), (0.28, 1.18),
                      (0.52, 1.24), (0.52, 1.32), (0.26, 1.38)], cap_top=True)
    m.sphere((0, 0, 1.62), 0.34)
    return m.to_object("Chess_Pawn", mat, col)


def build_rook(col, mat):
    m = Lathe()
    m.revolve(BASE + [(0.62, 0.50), (0.52, 0.85), (0.48, 1.40), (0.50, 1.75),
                      (0.66, 1.92), (0.66, 2.05)], cap_top=False)
    # Верхняя площадка-чаша: внутренний край ниже, чтобы зубцы стояли на кольце
    m.revolve([(0.66, 2.05), (0.66, 2.10), (0.46, 2.10), (0.46, 1.98)], cap_bottom=False, cap_top=True)
    # Зубцы башни: 4 блока по кругу
    for i in range(4):
        a = math.pi / 4 + i * math.pi / 2
        c = (0.56 * math.cos(a), 0.56 * math.sin(a), 2.30)
        m.box(c, (0.34, 0.34, 0.40))
    return m.to_object("Chess_Rook", mat, col)


def build_king(col, mat):
    m = Lathe()
    m.revolve(BASE + [(0.60, 0.52), (0.46, 0.95), (0.38, 1.55), (0.40, 1.90),
                      (0.62, 2.02), (0.62, 2.12), (0.40, 2.18), (0.48, 2.45),
                      (0.54, 2.58), (0.30, 2.66)], cap_top=True)
    # Крест на макушке
    m.box((0, 0, 2.92), (0.16, 0.16, 0.56))
    m.box((0, 0, 2.98), (0.48, 0.16, 0.15))
    return m.to_object("Chess_King", mat, col)


def chop(src_obj, name, mat, col):
    """Раскалывает фигуру на куски: горизонтальные слои × клинья. Каждый кусок — отдельный объект,
    pivot в его центре (в Unity куски разлетаются физикой). Срезы закрыты гранями."""
    layers = [0.0, 0.55, 1.25, 1.95, 2.45, 3.4]
    wedges = [3, 3, 3, 2, 2]
    shards = []
    rot = 0.0
    for li in range(len(layers) - 1):
        z0, z1 = layers[li], layers[li + 1]
        n = wedges[li]
        rot += 0.7  # слои повёрнуты друг относительно друга — трещины не по одной линии
        for wi in range(n):
            a0 = rot + 2 * math.pi * wi / n
            a1 = rot + 2 * math.pi * (wi + 1) / n
            bm = bmesh.new()
            bm.from_mesh(src_obj.data)
            # слой по высоте
            for co, no in (((0, 0, z0), (0, 0, -1)), ((0, 0, z1), (0, 0, 1))):
                if (no[2] < 0 and z0 <= 0.0) or (no[2] > 0 and z1 >= 3.4):
                    continue
                bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:],
                                       plane_co=co, plane_no=no, clear_outer=True)
            # клин между углами a0..a1 (при n=1 не режем)
            if n > 1:
                for ang, sign in ((a0, -1), (a1, 1)):
                    # нормаль плоскости перпендикулярна лучу ang; «наружу» = за пределы клина
                    nx, ny = -math.sin(ang) * sign, math.cos(ang) * sign
                    bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:],
                                           plane_co=(0, 0, 0), plane_no=(nx, ny, 0), clear_outer=True)
            boundary = [e for e in bm.edges if e.is_boundary]
            if boundary:
                filled = bmesh.ops.holes_fill(bm, edges=boundary, sides=0)["faces"]
                # срезы могут быть вогнутыми — Unity такие n-угольники отбрасывает; режем на треугольники
                bmesh.ops.triangulate(bm, faces=filled, quad_method="BEAUTY", ngon_method="EAR_CLIP")
            if not bm.verts:
                bm.free()
                continue
            # весь осколок — в треугольники, плюс чистка вырожденной геометрии от срезов
            bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=0.0005)
            bmesh.ops.dissolve_degenerate(bm, edges=bm.edges[:], dist=0.0005)
            bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method="BEAUTY", ngon_method="EAR_CLIP")
            center = sum((v.co for v in bm.verts), mathutils.Vector()) / len(bm.verts)
            bmesh.ops.translate(bm, verts=bm.verts[:], vec=-center)
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
            mesh = bpy.data.meshes.new(f"{name}_{len(shards):02d}")
            bm.to_mesh(mesh)
            bm.free()
            for poly in mesh.polygons:
                poly.use_smooth = False
            mesh.materials.append(mat)
            obj = bpy.data.objects.new(mesh.name, mesh)
            obj.location = center
            col.objects.link(obj)
            shards.append(obj)
    return shards


def build_key(col, mat):
    """Старинный ключ ~1.3 м (крупный, чтобы видно с камеры): кольцо-ушко, стержень, бородка. Вдоль оси X."""
    m = Lathe()
    # Ушко: кольцо из 12 коротких «брусков»
    seg = 12
    R = 0.24
    for i in range(seg):
        a = 2 * math.pi * i / seg
        c = (-0.42 + R * math.cos(a), 0.0, R * math.sin(a))
        res = bmesh.ops.create_cube(m.bm, size=1.0)
        for v in res["verts"]:
            v.co.x *= 0.07
            v.co.y *= 0.08
            v.co.z *= 0.14
        bmesh.ops.rotate(m.bm, verts=res["verts"], cent=(0, 0, 0),
                         matrix=mathutils.Matrix.Rotation(-a, 3, "Y"))
        bmesh.ops.translate(m.bm, verts=res["verts"], vec=c)
    # Стержень и муфта
    m.box((0.18, 0, 0), (0.86, 0.07, 0.07))
    m.box((-0.13, 0, 0), (0.08, 0.11, 0.11))
    # Бородка: зубцы вниз
    m.box((0.50, 0, -0.10), (0.10, 0.06, 0.20))
    m.box((0.38, 0, -0.07), (0.07, 0.06, 0.14))
    m.box((0.58, 0, -0.06), (0.06, 0.06, 0.12))
    return m.to_object("Chess_Key", mat, col)


def make_material():
    mat = bpy.data.materials.get("M_Chess_Piece") or bpy.data.materials.new("M_Chess_Piece")
    mat.use_nodes = True
    bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (0.8, 0.78, 0.72, 1.0)
    bsdf.inputs["Roughness"].default_value = 0.7
    mat.diffuse_color = (0.8, 0.78, 0.72, 1.0)
    return mat


def build():
    old = bpy.data.scenes.get(SCENE)
    if old:
        for o in list(old.objects):
            bpy.data.objects.remove(o, do_unlink=True)
        bpy.data.scenes.remove(old)
    scene = bpy.data.scenes.new(SCENE)
    col = scene.collection
    mat = make_material()
    objs = [build_king(col, mat), build_rook(col, mat), build_pawn(col, mat)]
    # Осколки короля (для «гибели» при мате) — отдельная коллекция, экспорт одним FBX
    shard_col = bpy.data.collections.new("KingShards")
    col.children.link(shard_col)
    shards = chop(objs[0], "Chess_KingShard", mat, shard_col)
    key_col = bpy.data.collections.new("Key")
    col.children.link(key_col)
    key = build_key(key_col, mat)
    # Для просмотра в Blender — рядом; при экспорте каждая фигура в нуле
    for i, o in enumerate(objs):
        o.location.x = (i - 1) * 2.4
    for sh in shards:
        sh.location.x -= 4.8
    key.location = (0, -2.5, 1.0)
    tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objs + shards + [key])
    print("Chess built:", [o.name for o in objs], "shards:", len(shards), "triangles:", tris)
    return scene


def export(scene):
    os.makedirs(OUT_DIR + "/Export", exist_ok=True)
    os.makedirs(OUT_DIR + "/Blender", exist_ok=True)
    os.makedirs(UNITY_DIR, exist_ok=True)

    window = bpy.context.window
    previous = window.scene
    window.scene = scene
    try:
        pieces = [o for o in scene.objects if o.name in ("Chess_King", "Chess_Rook", "Chess_Pawn", "Chess_Key")]
        shards = [o for o in scene.objects if o.name.startswith("Chess_KingShard")]
        # Осколки: одним FBX, положения относительно основания короля
        for o in scene.objects:
            o.select_set(o in shards)
        for sh in shards:
            sh.location.x += 4.8
        path = OUT_DIR + "/Export/SM_Chess_KingShards.fbx"
        bpy.ops.export_scene.fbx(
            filepath=path, use_selection=True, object_types={"MESH"},
            apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS", bake_space_transform=True,
            axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE", use_mesh_modifiers=True,
            add_leaf_bones=False, bake_anim=False)
        shutil.copy(path, UNITY_DIR + "/SM_Chess_KingShards.fbx")
        for sh in shards:
            sh.location.x -= 4.8
        print("exported", path)

        for obj in pieces:
            name = obj.name.replace("Chess_", "")
            saved = obj.location.copy()
            obj.location = (0, 0, 0)
            for o in scene.objects:
                o.select_set(o == obj)
            path = OUT_DIR + "/Export/SM_Chess_" + name + ".fbx"
            bpy.ops.export_scene.fbx(
                filepath=path, use_selection=True, object_types={"MESH"},
                apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS", bake_space_transform=True,
                axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE", use_mesh_modifiers=True,
                add_leaf_bones=False, bake_anim=False)
            shutil.copy(path, UNITY_DIR + "/SM_Chess_" + name + ".fbx")
            obj.location = saved
            print("exported", path)

        bpy.data.libraries.write(OUT_DIR + "/Blender/ChessPieces.blend", {scene}, fake_user=True)
    finally:
        window.scene = previous
