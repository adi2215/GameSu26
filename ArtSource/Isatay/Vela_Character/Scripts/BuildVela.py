"""
BuildVela.py — процедурная сборка персонажа Vela (Arcane Cannoneer) для Unity URP.

Запуск:
    blender --background --python BuildVela.py                 # всё целиком
    blender --background --python BuildVela.py -- --stages body,rig
Или из открытого Blender: exec(open(path).read()) c глобальной STAGES = [...].

Система координат Blender: Z вверх, персонаж смотрит в -Y, его левая сторона = +X (суффикс _L).
Единицы — метры. Рост ~1.5 м.
"""
import bpy
import bmesh
import math
import os
import sys
import numpy as np
from mathutils import Vector, Matrix, Euler

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__ if "__file__" in globals() else bpy.data.filepath), ".."))
if "VELA_ROOT" in globals():
    ROOT = VELA_ROOT  # noqa: F821 — задаётся при exec из открытого Blender
TEX_DIR = os.path.join(ROOT, "Textures")
EXPORT_DIR = os.path.join(ROOT, "Export")
PREVIEW_DIR = os.path.join(ROOT, "Preview")
BLEND_PATH = os.path.join(ROOT, "Blender", "Vela.blend")

# =============================================================================
# Палитра (из ТЗ)
# =============================================================================

def hexc(h):
    h = h.lstrip("#")
    return tuple(int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4))

PAL = {
    # палитра фэнтези-концепта (Tower Dungeon Project)
    "charcoal": hexc("#3A3336"),   # тёмная ткань / броня
    "stocking": hexc("#2B2527"),   # колготки
    "warmgray": hexc("#8F8389"),   # вторичная ткань
    "cream":    hexc("#E3D5C0"),   # ткань база
    "blouse":   hexc("#F1ECE4"),   # ткань светлая (блуза)
    "red":      hexc("#8E3A35"),   # акцент: шарф, вымпел
    "amber":    hexc("#EDAA59"),   # глаза (текстура лица)
    "leather":  hexc("#7A5440"),
    "leatherd": hexc("#4F362B"),
    "brass":    hexc("#B88A55"),
    "brassd":   hexc("#80603C"),
    "metal":    hexc("#B88A55"),
    "iron":     hexc("#3B3537"),
    "irond":    hexc("#27222A"),
    "wood":     hexc("#5C3E2E"),
    "hair":     hexc("#D8D5D5"),
    "hairshade": hexc("#B4AEB0"),
    "skin":     hexc("#F0D5C3"),
    "glow":     hexc("#F28A2E"),
    "black":    hexc("#231E20"),
    "white":    hexc("#F4EEE8"),
    "rune":     hexc("#6B4A36"),
}

def srgb_to_linear(c):
    return tuple(((x + 0.055) / 1.055) ** 2.4 if x > 0.04045 else x / 12.92 for x in c)

# =============================================================================
# Текстуры: атласы-палитры + полотна (вымпел с башней, табард с рунами) + лицо
# =============================================================================
# Атлас тела 1024: верхняя половина — сетка 8×4 ячеек по 128 px (плоские цвета),
# нижняя половина: слева (U 0..0.5) красный вымпел с башней и латунной каймой,
# справа (U 0.5..1) кремовое полотно табарда с рунической вышивкой у подола.

BODY_CELLS = ["charcoal", "stocking", "warmgray", "cream", "red", "amber", "leather", "leatherd",
              "hair", "hairshade", "skin", "metal", "black", "white", "blouse", "brass",
              "brassd", "glow", "rune"]
CANNON_CELLS = ["iron", "irond", "brass", "brassd", "wood", "red", "glow", "black", "leather", "cream"]

# UV-прямоугольники полотен в атласе тела
BANNER_UV = (0.03, 0.47, 0.02, 0.48)      # u0, u1, v0 (низ), v1 (верх)
TABARD_UV = (0.53, 0.97, 0.02, 0.48)


def cell_uv(cells, key, grid=8, rows=4):
    """Центр ячейки цвета в UV (ячейки занимают верхнюю половину текстуры)."""
    i = cells.index(key)
    cx, cy = i % grid, i // grid
    u = (cx + 0.5) / grid
    v = 1.0 - (cy + 0.5) / grid        # ячейки квадратные: 1/8 текстуры, строки сверху вниз
    return (u, v)


def _new_image(name, size):
    img = bpy.data.images.get(name)
    if img:
        bpy.data.images.remove(img)
    return bpy.data.images.new(name, size, size, alpha=True)


def _save(img, arr, path):
    img.pixels.foreach_set(arr.astype(np.float32).ravel())
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    img.update()


def _grid(h, w):
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    return xx, yy


def draw_tower(arr, x0, y0, w, h, color):
    """Символ Вавилонской башни: ступенчатый зиккурат с дверью и флажком (в пикселях, y вверх)."""
    tiers = 5
    for t in range(tiers):
        tw = w * (1.0 - t * 0.16)
        th = h * 0.15
        tx = x0 + (w - tw) / 2
        ty = y0 + t * th * 1.08
        arr[int(ty):int(ty + th), int(tx):int(tx + tw)] = color
    # шпиль
    sx = x0 + w * 0.46
    arr[int(y0 + tiers * h * 0.162):int(y0 + h * 0.98), int(sx):int(sx + w * 0.08)] = color
    # дверь-арка в основании (вырез красным)
    dw, dh = w * 0.16, h * 0.2
    arr[int(y0):int(y0 + dh), int(x0 + (w - dw) / 2):int(x0 + (w + dw) / 2)] = arr[int(y0) + 1, int(x0) - 2]


def _fill_cells(arr, cells, S):
    cell = S // 8
    for i, key in enumerate(cells):
        cx, cy = i % 8, i // 8
        y1 = S - cy * cell
        y0 = y1 - cell
        arr[y0:y1, cx * cell:(cx + 1) * cell, :3] = PAL[key]


def _draw_banner(arr, x0, x1, y0, y1, emblem=True):
    """Красное полотно: латунная кайма по краям и зубчатый подол, белая башня."""
    w = x1 - x0
    arr[y0:y1, x0:x1, :3] = PAL["red"]
    xx, yy = _grid(y1 - y0, w)
    edge = np.clip(1.0 - np.minimum(xx, w - 1 - xx) / 50.0, 0, 1) * 0.15      # рисованная тень к краям
    arr[y0:y1, x0:x1, :3] *= (1.0 - edge[..., None])
    b = max(6, w // 40)
    arr[y0:y1, x0:x0 + b, :3] = PAL["brass"]
    arr[y0:y1, x1 - b:x1, :3] = PAL["brass"]
    # подол: латунная полоса и зубцы
    tri = np.abs(((xx % 48) / 24.0) - 1.0)
    teeth = (yy < 18 + 26 * tri) & (yy > 8 + 26 * tri)
    band = (yy >= 44) & (yy < 54)
    sub = arr[y0:y1, x0:x1, :3]
    sub[teeth | band] = PAL["brass"]
    if emblem:
        draw_tower(arr[:, :, :3], x0 + int(w * 0.29), y0 + 90, int(w * 0.42), int((y1 - y0) * 0.32), PAL["cream"])


def _draw_tabard(arr, x0, x1, y0, y1):
    """Кремовое полотно с рунической вышивкой у подола."""
    w, h = x1 - x0, y1 - y0
    arr[y0:y1, x0:x1, :3] = PAL["cream"]
    xx, yy = _grid(h, w)
    sub = arr[y0:y1, x0:x1, :3]
    shade = np.clip(1.0 - np.minimum(xx, w - 1 - xx) / 40.0, 0, 1) * 0.08
    sub *= (1.0 - shade[..., None])
    rune = PAL["rune"]
    # две линии и между ними ряд ромбов-рун
    sub[(yy >= 14) & (yy < 20)] = rune
    sub[(yy >= 92) & (yy < 97)] = rune
    cx = (xx % 44) - 22
    cy = yy - 55
    d = np.abs(cx) + np.abs(cy) * 1.1
    sub[(d < 20) & (d > 14)] = rune
    sub[(np.abs(cx) < 2.5) & (np.abs(cy) < 9)] = rune
    # мелкие зубцы над вышивкой
    tri = np.abs(((xx % 22) / 11.0) - 1.0)
    sub[(yy > 100) & (yy < 104 + 8 * tri) & (yy > 98 + 8 * tri)] = rune


def make_body_atlas(path, emission_path=None):
    S = 1024
    arr = np.ones((S, S, 4), np.float32)
    _fill_cells(arr, BODY_CELLS, S)
    _draw_banner(arr, 0, S // 2, 0, S // 2)
    _draw_tabard(arr, S // 2, S, 0, S // 2)
    _save(_new_image("T_Vela_Body_BaseColor", S), arr, path)
    if emission_path:
        em = np.zeros((S, S, 4), np.float32)
        em[..., 3] = 1.0
        i = BODY_CELLS.index("glow")
        cell = S // 8
        cx, cy = i % 8, i // 8
        em[S - (cy + 1) * cell:S - cy * cell, cx * cell:(cx + 1) * cell, :3] = PAL["glow"]
        _save(_new_image("T_Vela_Body_Emission", S), em, emission_path)


def make_cannon_textures(base_path, emit_path):
    S = 512
    base = np.ones((S, S, 4), np.float32)
    emit = np.zeros((S, S, 4), np.float32)
    emit[..., 3] = 1.0
    _fill_cells(base, CANNON_CELLS, S)
    cell = S // 8
    i = CANNON_CELLS.index("glow")
    cx, cy = i % 8, i // 8
    emit[S - (cy + 1) * cell:S - cy * cell, cx * cell:(cx + 1) * cell, :3] = PAL["glow"]
    # нижняя половина — вымпел пушки
    _draw_banner(base, 96, 416, 0, S // 2)
    _save(_new_image("T_Vela_Cannon_BaseColor", S), base, base_path)
    _save(_new_image("T_Vela_Cannon_Emission", S), emit, emit_path)


def grid_faces(m, grid, rect):
    """Полотно из сетки вершин grid[ряд сверху вниз][столбец]; UV растягиваются на прямоугольник атласа."""
    u0, u1, v0, v1 = rect
    rows, cols = len(grid) - 1, len(grid[0]) - 1
    faces = []
    for r in range(rows):
        for c in range(cols):
            quad = (grid[r][c], grid[r][c + 1], grid[r + 1][c + 1], grid[r + 1][c])
            f = m.bm.faces.new(quad)
            uvs = [(c, r), (c + 1, r), (c + 1, r + 1), (c, r + 1)]
            for l, (cc, rr) in zip(f.loops, uvs):
                l[m.uv].uv = (u0 + (u1 - u0) * cc / cols, v1 - (v1 - v0) * rr / rows)
            faces.append(f)
    return faces


# ---------------- Лицо ----------------
FACE_SIZE = 512
FACE_SPAN = 0.30          # метров по ширине/высоте текстуры (фронтальная проекция)


def make_face_texture(path, chin_z, eye_dz, eye_dx, mouth_dz):
    """Рисует аниме-лицо во фронтальной проекции. Пиксели: x вправо (+X мира), y вверх (+Z)."""
    S = FACE_SIZE
    ppm = S / FACE_SPAN
    zc = chin_z + FACE_SPAN * 0.5 - 0.03     # центр текстуры по высоте (см. uv_face)
    def to_px(x, z):
        return S / 2 + x * ppm, S / 2 + (z - zc) * ppm

    arr = np.ones((S, S, 4), np.float32)
    arr[..., :3] = PAL["skin"]
    xx, yy = _grid(S, S)

    def ell(cx, cy, rx, ry):
        return ((xx - cx) / rx) ** 2 + ((yy - cy) / ry) ** 2

    def paint(mask, color, alpha=1.0):
        a = np.clip(mask, 0, 1)[..., None] * alpha
        arr[..., :3] = arr[..., :3] * (1 - a) + np.array(color, np.float32) * a

    def smooth_inside(d, soft=0.08):
        return np.clip((1.0 - d) / soft, 0, 1)

    eye_z = chin_z + eye_dz
    for side in (-1, 1):
        ex, ey = to_px(side * eye_dx, eye_z)
        rw, rh = 0.0255 * ppm, 0.034 * ppm
        # румянец
        bx, by = to_px(side * (eye_dx + 0.008), eye_z - 0.032)
        paint(smooth_inside(ell(bx, by, 0.022 * ppm, 0.009 * ppm), 0.6), hexc("#E9A79A"), 0.35)
        # белок
        paint(smooth_inside(ell(ex, ey, rw, rh)), PAL["white"])
        # радужка: градиент от тёмно-янтарного сверху к светлому снизу
        iris = smooth_inside(ell(ex + side * -0.0015 * ppm, ey - 0.002 * ppm, rw * 0.78, rh * 0.92))
        t = np.clip((yy - (ey - rh)) / (2 * rh), 0, 1)[..., None]
        top, bot = np.array(hexc("#7A3E1A")), np.array(PAL["amber"])
        grad = bot * (1 - t) + top * t
        a = iris[..., None]
        arr[..., :3] = arr[..., :3] * (1 - a) + grad * a
        # зрачок
        paint(smooth_inside(ell(ex, ey + 0.001 * ppm, rw * 0.34, rh * 0.5)), hexc("#3A1F14"))
        # блики
        hx, hy = ex - side * 0.006 * ppm, ey + 0.011 * ppm
        paint(smooth_inside(ell(hx, hy, 0.0055 * ppm, 0.0065 * ppm), 0.2), (1, 1, 1))
        paint(smooth_inside(ell(ex + side * 0.006 * ppm, ey - 0.012 * ppm, 0.0025 * ppm, 0.0025 * ppm), 0.3), (1, 1, 1), 0.9)
        # верхние ресницы: толстая дуга над глазом + «хвостик» к внешнему углу
        outer = ell(ex, ey + 0.002 * ppm, rw * 1.18, rh * 1.12)
        inner = ell(ex, ey - 0.002 * ppm, rw * 1.02, rh * 1.0)
        lash = (outer < 1.0) & (inner > 1.0) & (yy > ey + rh * 0.15)
        paint(lash.astype(np.float32), PAL["black"])
        wing = smooth_inside(ell(ex + side * rw * 1.05, ey + rh * 0.45, 0.006 * ppm, 0.0035 * ppm), 0.3)
        paint(wing, PAL["black"])
        # нижняя ресница (тонкая, у внешнего угла)
        low = (ell(ex, ey, rw * 1.02, rh * 1.05) < 1.0) & (ell(ex, ey + 0.002 * ppm, rw * 0.98, rh * 0.98) > 1.0) \
              & (yy < ey - rh * 0.55) & ((xx - ex) * side > 0)
        paint(low.astype(np.float32), hexc("#5A4646"), 0.85)
        # бровь: тонкая наклонная полоса
        bx0, by0 = to_px(side * (eye_dx - 0.02), eye_z + 0.047)
        bx1, by1 = to_px(side * (eye_dx + 0.024), eye_z + 0.051)
        for k in np.linspace(0, 1, 40):
            px, py = bx0 + (bx1 - bx0) * k, by0 + (by1 - by0) * k + math.sin(k * math.pi) * 0.004 * ppm
            r = 0.0028 * ppm * (1.0 - 0.5 * k)
            paint(smooth_inside(ell(px, py, r * 1.6, r), 0.3), hexc("#8C8487"))
    # нос: маленький штрих тени
    nx, ny = to_px(0.0, chin_z + eye_dz * 0.55)
    paint(smooth_inside(ell(nx + 0.002 * ppm, ny, 0.0022 * ppm, 0.004 * ppm), 0.5), hexc("#D9A898"), 0.8)
    # рот: короткая лёгкая улыбка
    mx, my = to_px(0.0, chin_z + mouth_dz)
    for k in np.linspace(-1, 1, 30):
        px = mx + k * 0.0085 * ppm
        py = my + (k * k) * 0.0022 * ppm
        paint(smooth_inside(ell(px, py, 0.0016 * ppm, 0.0013 * ppm), 0.4), hexc("#8A4A44"))
    _save(_new_image("T_Vela_Face_BaseColor", S), arr, path)
    return zc


# =============================================================================
# Материалы для предпросмотра в EEVEE: двухтоновый cel shading
# =============================================================================

def toon_group():
    """Группа нод ToonShade: Color, ShadowTint, Threshold, Softness, Rim, Emission → шейдер."""
    name = "ToonShade"
    ng = bpy.data.node_groups.get(name)
    if ng:
        return ng
    ng = bpy.data.node_groups.new(name, "ShaderNodeTree")
    iface = ng.interface
    iface.new_socket("Color", in_out="INPUT", socket_type="NodeSocketColor")
    iface.new_socket("ShadowTint", in_out="INPUT", socket_type="NodeSocketColor")
    s = iface.new_socket("Threshold", in_out="INPUT", socket_type="NodeSocketFloat"); s.default_value = 0.5
    s = iface.new_socket("Softness", in_out="INPUT", socket_type="NodeSocketFloat"); s.default_value = 0.02
    s = iface.new_socket("Rim", in_out="INPUT", socket_type="NodeSocketFloat"); s.default_value = 0.15
    iface.new_socket("Emission", in_out="INPUT", socket_type="NodeSocketColor")
    iface.new_socket("Shader", in_out="OUTPUT", socket_type="NodeSocketShader")
    N, L = ng.nodes, ng.links
    gi = N.new("NodeGroupInput"); go = N.new("NodeGroupOutput")
    diff = N.new("ShaderNodeBsdfDiffuse")
    s2r = N.new("ShaderNodeShaderToRGB")
    bw = N.new("ShaderNodeRGBToBW")
    # ступенька: smoothstep(threshold - soft, threshold + soft, lum)
    sub = N.new("ShaderNodeMath"); sub.operation = "SUBTRACT"
    add = N.new("ShaderNodeMath"); add.operation = "ADD"
    mr = N.new("ShaderNodeMapRange"); mr.interpolation_type = "SMOOTHSTEP"
    shadow = N.new("ShaderNodeMix"); shadow.data_type = "RGBA"; shadow.blend_type = "MULTIPLY"
    shadow.inputs[0].default_value = 1.0
    mix = N.new("ShaderNodeMix"); mix.data_type = "RGBA"
    # rim: френель по слою
    lw = N.new("ShaderNodeLayerWeight"); lw.inputs[0].default_value = 0.2
    rimstep = N.new("ShaderNodeMapRange"); rimstep.inputs[1].default_value = 0.6; rimstep.inputs[2].default_value = 0.65
    rimmul = N.new("ShaderNodeMath"); rimmul.operation = "MULTIPLY"
    rimadd = N.new("ShaderNodeMix"); rimadd.data_type = "RGBA"; rimadd.blend_type = "ADD"
    emadd = N.new("ShaderNodeMix"); emadd.data_type = "RGBA"; emadd.blend_type = "ADD"; emadd.inputs[0].default_value = 1.0
    em = N.new("ShaderNodeEmission")

    L.new(diff.outputs[0], s2r.inputs[0])
    L.new(s2r.outputs[0], bw.inputs[0])
    L.new(gi.outputs["Threshold"], sub.inputs[0]); L.new(gi.outputs["Softness"], sub.inputs[1])
    L.new(gi.outputs["Threshold"], add.inputs[0]); L.new(gi.outputs["Softness"], add.inputs[1])
    L.new(bw.outputs[0], mr.inputs[0]); L.new(sub.outputs[0], mr.inputs[1]); L.new(add.outputs[0], mr.inputs[2])
    L.new(gi.outputs["Color"], shadow.inputs[6]); L.new(gi.outputs["ShadowTint"], shadow.inputs[7])
    L.new(mr.outputs[0], mix.inputs[0]); L.new(shadow.outputs[2], mix.inputs[6]); L.new(gi.outputs["Color"], mix.inputs[7])
    L.new(lw.outputs[1], rimstep.inputs[0])
    L.new(rimstep.outputs[0], rimmul.inputs[0]); L.new(gi.outputs["Rim"], rimmul.inputs[1])
    L.new(rimmul.outputs[0], rimadd.inputs[0]); L.new(mix.outputs[2], rimadd.inputs[6])
    rimadd.inputs[7].default_value = (1, 1, 1, 1)
    L.new(rimadd.outputs[2], emadd.inputs[6]); L.new(gi.outputs["Emission"], emadd.inputs[7])
    L.new(emadd.outputs[2], em.inputs[0])
    L.new(em.outputs[0], go.inputs[0])
    return ng


def toon_material(name, image=None, color=None, shadow=(0.62, 0.55, 0.62), threshold=0.45,
                  softness=0.02, rim=0.12, emission_image=None, emission_strength=0.0):
    mat = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    mat.use_nodes = True
    N, L = mat.node_tree.nodes, mat.node_tree.links
    N.clear()
    out = N.new("ShaderNodeOutputMaterial")
    g = N.new("ShaderNodeGroup"); g.node_tree = toon_group()
    g.inputs["ShadowTint"].default_value = (*shadow, 1)
    g.inputs["Threshold"].default_value = threshold
    g.inputs["Softness"].default_value = softness
    g.inputs["Rim"].default_value = rim
    g.inputs["Emission"].default_value = (0, 0, 0, 1)
    if image is not None:
        tex = N.new("ShaderNodeTexImage"); tex.image = image; tex.interpolation = "Closest"
        L.new(tex.outputs[0], g.inputs["Color"])
    else:
        g.inputs["Color"].default_value = (*srgb_to_linear(color), 1)
    if emission_image is not None:
        et = N.new("ShaderNodeTexImage"); et.image = emission_image; et.interpolation = "Closest"
        mul = N.new("ShaderNodeMix"); mul.data_type = "RGBA"; mul.blend_type = "MULTIPLY"; mul.inputs[0].default_value = 1.0
        L.new(et.outputs[0], mul.inputs[6]); mul.inputs[7].default_value = (emission_strength,) * 3 + (1,)
        L.new(mul.outputs[2], g.inputs["Emission"])
    L.new(g.outputs[0], out.inputs[0])
    mat.diffuse_color = (*(color or (0.8, 0.8, 0.8)), 1)
    return mat


def outline_material():
    mat = bpy.data.materials.get("M_Vela_Outline") or bpy.data.materials.new("M_Vela_Outline")
    mat.use_nodes = True
    N, L = mat.node_tree.nodes, mat.node_tree.links
    N.clear()
    out = N.new("ShaderNodeOutputMaterial")
    em = N.new("ShaderNodeEmission"); em.inputs[0].default_value = (*srgb_to_linear(hexc("#2A2224")), 1)
    L.new(em.outputs[0], out.inputs[0])
    mat.use_backface_culling = True
    return mat


# =============================================================================
# Геометрия: лофт-кольца, «труба» вдоль пути, пряди волос
# =============================================================================

class Mesh:
    """Накопитель геометрии для одного объекта (bmesh + UV по ячейкам палитры)."""
    def __init__(self, name):
        self.name = name
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new("UVMap")
        self.color_of_face = {}

    def _faces(self, rings, closed=True, cap0=True, cap1=True):
        bm = self.bm
        faces = []
        n = len(rings[0])
        for r0, r1 in zip(rings, rings[1:]):
            rng = range(n) if closed else range(n - 1)
            for i in rng:
                j = (i + 1) % n
                faces.append(bm.faces.new((r0[i], r0[j], r1[j], r1[i])))
        if closed and cap0 and n > 2:
            faces.append(bm.faces.new(list(reversed(rings[0]))))
        if closed and cap1 and n > 2:
            faces.append(bm.faces.new(rings[-1]))
        return faces

    def rings_z(self, profile, segs=12, cap0=True, cap1=True, arc=None, cx=0.0):
        """Вертикальный лофт: profile = [(z, cy, rx, ry_front, ry_back)]. Угол 0 = +X, фронт = -Y.
        arc=(a0, a1) в градусах — незамкнутая полоса (для юбки-панелей)."""
        rings = []
        for z, cy, rx, ryf, ryb in profile:
            ring = []
            count = segs if arc is None else segs + 1
            for i in range(count):
                if arc is None:
                    a = 2 * math.pi * i / segs
                else:
                    a = math.radians(arc[0] + (arc[1] - arc[0]) * i / segs)
                s = math.sin(a)
                ry = ryf if s < 0 else ryb
                ring.append(self.bm.verts.new((cx + rx * math.cos(a), cy + ry * s, z)))
            rings.append(ring)
        return self._faces(rings, closed=arc is None, cap0=cap0, cap1=cap1)

    def sweep(self, points, radii, segs=8, up=Vector((0, 0, 1)), cap0=True, cap1=True, twist=0.0):
        """Труба вдоль ломаной; radii — список (r_w, r_t): ширина по боковой оси, толщина по второй."""
        pts = [Vector(p) for p in points]
        rings = []
        prev_side = None
        for k, p in enumerate(pts):
            if k == 0:
                t = (pts[1] - pts[0]).normalized()
            elif k == len(pts) - 1:
                t = (pts[-1] - pts[-2]).normalized()
            else:
                t = ((pts[k + 1] - pts[k]).normalized() + (pts[k] - pts[k - 1]).normalized()).normalized()
            ref = up if prev_side is None else prev_side
            side = (ref - t * ref.dot(t))
            if side.length < 1e-5:
                side = Vector((1, 0, 0)) - t * t.x
            side.normalize()
            if prev_side is None and abs(up.dot(t)) > 0.95:
                side = (Vector((1, 0, 0)) - t * t.x).normalized()
            prev_side = side
            other = t.cross(side).normalized()
            rw, rt = radii[k]
            ring = []
            for i in range(segs):
                a = 2 * math.pi * i / segs + twist
                ring.append(self.bm.verts.new(p + side * (rw * math.cos(a)) + other * (rt * math.sin(a))))
            rings.append(ring)
        return self._faces(rings, closed=True, cap0=cap0, cap1=cap1)

    def spike(self, base, direction, length, width, thick, flat_axis, bend=Vector((0, 0, 0)),
              rings=5, segs=6, taper=0.85):
        """Прядь волос: сплюснутый изогнутый конус с острым кончиком."""
        base = Vector(base); d = Vector(direction).normalized(); fa = Vector(flat_axis)
        pts, radii = [], []
        for k in range(rings + 1):
            t = k / rings
            pts.append(base + d * (length * t) + Vector(bend) * (t * t))
            f = (1.0 - t) ** taper
            radii.append((max(width * f, 0.0015), max(thick * f, 0.0012)))
        return self.sweep(pts, radii, segs, up=fa, cap0=True, cap1=True)

    def box(self, lo, hi, M=None):
        lo, hi = Vector(lo), Vector(hi)
        res = bmesh.ops.create_cube(self.bm, size=1.0)
        vs = res["verts"]
        size = hi - lo
        bmesh.ops.transform(self.bm, matrix=Matrix.Diagonal((*size, 1.0)), verts=vs)
        bmesh.ops.translate(self.bm, vec=(lo + hi) / 2, verts=vs)
        if M is not None:
            bmesh.ops.transform(self.bm, matrix=M, verts=vs)
        return list({f for v in vs for f in v.link_faces})

    def cyl(self, center, radius, depth, axis="Y", segs=12, M=None):
        res = bmesh.ops.create_cone(self.bm, cap_ends=True, cap_tris=False, segments=segs,
                                    radius1=radius, radius2=radius, depth=depth)
        vs = res["verts"]
        R = {"Z": Matrix.Identity(4), "Y": Matrix.Rotation(math.radians(90), 4, "X"),
             "X": Matrix.Rotation(math.radians(90), 4, "Y")}[axis]
        bmesh.ops.transform(self.bm, matrix=Matrix.Translation(Vector(center)) @ R, verts=vs)
        if M is not None:
            bmesh.ops.transform(self.bm, matrix=M, verts=vs)
        return list({f for v in vs for f in v.link_faces})

    def color(self, faces, key, cells=BODY_CELLS):
        """Все UV граней — в центр ячейки палитры (плоский цвет из атласа)."""
        u, v = cell_uv(cells, key)
        for f in faces:
            if not f.is_valid:
                continue
            for l in f.loops:
                l[self.uv].uv = (u, v)

    def build(self, collection, smooth=True, mat=None, location=(0, 0, 0)):
        bm = self.bm
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        old = bpy.data.objects.get(self.name)
        if old:
            bpy.data.objects.remove(old, do_unlink=True)
        me = bpy.data.meshes.get(self.name)
        if me:
            bpy.data.meshes.remove(me)
        me = bpy.data.meshes.new(self.name)
        bm.to_mesh(me)
        bm.free()
        for p in me.polygons:
            p.use_smooth = smooth
        ob = bpy.data.objects.new(self.name, me)
        collection.objects.link(ob)
        ob.location = location
        if mat is not None:
            me.materials.append(mat)
        return ob


def collection(path):
    """Иерархия коллекций по пути 'Vela/Character'."""
    parent = bpy.context.scene.collection
    col = None
    for name in path.split("/"):
        col = bpy.data.collections.get(name)
        if col is None:
            col = bpy.data.collections.new(name)
            parent.children.link(col)
        elif col.name not in parent.children:
            try:
                parent.children.link(col)
            except RuntimeError:
                pass
        parent = col
    return col


# =============================================================================
# Пропорции (метры)
# =============================================================================

CHIN = 1.17            # низ подбородка
HEAD_H = 0.28          # высота головы → ~5.2 головы при росте 1.48 (+ волосы ≈ 1.5)
EYE_DZ, EYE_DX, MOUTH_DZ = 0.103, 0.053, 0.036
HEAD_C = Vector((0.0, 0.012, CHIN + 0.165))   # центр черепа для волос

SHOULDER = Vector((0.13, 0.0, 1.05))
ELBOW = Vector((0.285, 0.0, 0.905))
WRIST = Vector((0.42, -0.01, 0.775))
HIP = Vector((0.075, 0.0, 0.72))
KNEE = Vector((0.08, -0.008, 0.42))
ANKLE = Vector((0.085, 0.005, 0.11))


def mirror(v, s):
    return Vector((v.x * s, v.y, v.z))


def head_profile():
    # (dz от подбородка, cy, rx, ry_перед, ry_зад)
    rows = [
        (0.000, -0.030, 0.012, 0.012, 0.012),
        (0.018, -0.028, 0.042, 0.030, 0.040),
        (0.050, -0.018, 0.078, 0.070, 0.080),
        (0.085, -0.008, 0.103, 0.096, 0.100),
        (0.120, 0.000, 0.118, 0.110, 0.112),
        (0.160, 0.004, 0.126, 0.117, 0.122),
        (0.200, 0.008, 0.124, 0.116, 0.124),
        (0.235, 0.010, 0.110, 0.104, 0.112),
        (0.262, 0.012, 0.080, 0.077, 0.084),
        (0.280, 0.014, 0.030, 0.030, 0.032),
    ]
    return [(CHIN + dz, cy, rx, rf, rb) for dz, cy, rx, rf, rb in rows]


def build_head(col, face_mat):
    m = Mesh("Head")
    faces = m.rings_z(head_profile(), segs=20)
    # UV: фронтальная проекция на текстуру лица; задние/боковые грани — в пиксель кожи
    zc = CHIN + FACE_SPAN * 0.5 - 0.03
    skin_uv = (0.02, 0.02)
    for f in m.bm.faces:
        n = f.normal if f.normal.length > 0 else Vector((0, -1, 0))
        c = f.calc_center_median()
        front = c.y < 0.0
        for l in f.loops:
            if front:
                co = l.vert.co
                l[m.uv].uv = (0.5 + co.x / FACE_SPAN, min(0.999, 0.5 + (co.z - zc) / FACE_SPAN))
            else:
                l[m.uv].uv = skin_uv
    return m.build(col, mat=face_mat)


def build_body(col, mat):
    m = Mesh("Body")
    # шея
    f = m.rings_z([(1.08, 0.004, 0.034, 0.032, 0.032), (1.20, 0.010, 0.030, 0.028, 0.028)], segs=10, cap0=False, cap1=False)
    m.color(f, "skin")
    # торс: снизу тёмная нижняя юбка/корсет, на груди — светлая блуза
    prof = [
        (0.66, 0.000, 0.100, 0.072, 0.078),
        (0.74, 0.000, 0.118, 0.082, 0.092),
        (0.82, 0.000, 0.104, 0.072, 0.078),
        (0.88, 0.000, 0.090, 0.064, 0.068),
        (0.96, -0.004, 0.104, 0.078, 0.068),
        (1.03, 0.000, 0.114, 0.075, 0.066),
        (1.075, 0.000, 0.102, 0.064, 0.058),
        (1.10, 0.004, 0.045, 0.040, 0.040),
    ]
    for fc in m.rings_z(prof, segs=16):
        m.color([fc], "blouse" if fc.calc_center_median().z > 0.97 else "charcoal")
    for s in (-1, 1):
        # ноги — тёмные колготки целиком
        pts = [mirror(HIP, s), mirror(Vector((0.078, -0.005, 0.58)), s), mirror(KNEE, s),
               mirror(Vector((0.082, 0.0, 0.26)), s), mirror(ANKLE, s)]
        m.color(m.sweep(pts, [(0.066, 0.066), (0.058, 0.058), (0.046, 0.048), (0.049, 0.05), (0.036, 0.036)], segs=10),
                "stocking")
        # руки под рукавами: тёмные нарукавники
        arm = m.sweep([mirror(SHOULDER, s), mirror(ELBOW, s), mirror(WRIST, s)],
                      [(0.036, 0.036), (0.03, 0.03), (0.026, 0.026)], segs=8)
        m.color(arm, "charcoal")
    return m.build(col, mat=mat)


def build_gloves(col, mat):
    """Перчатки без пальцев + кожаные наручи на предплечьях."""
    m = Mesh("Gloves")
    for s in (-1, 1):
        w, e = mirror(WRIST, s), mirror(ELBOW, s)
        d = (w - e).normalized()
        pts = [w - d * 0.01, w + d * 0.03, w + d * 0.07, w + d * 0.1, w + d * 0.118]
        for fc in m.sweep(pts, [(0.03, 0.03), (0.045, 0.023), (0.047, 0.022), (0.043, 0.019), (0.03, 0.016)],
                          segs=8, up=Vector((0, 1, 0))):
            far = (fc.calc_center_median() - w).dot(d)
            m.color([fc], "skin" if far > 0.082 else "charcoal")      # пальцы открыты
        tb = w + d * 0.035 + Vector((0, -0.028, 0))
        thumb = m.sweep([tb, tb + (d * 0.5 + Vector((0, -0.6, 0))).normalized() * 0.03,
                         tb + (d * 0.9 + Vector((0, -0.4, 0))).normalized() * 0.055],
                        [(0.013, 0.013), (0.012, 0.012), (0.009, 0.009)], segs=6)
        for fc in thumb:
            m.color([fc], "skin" if (fc.calc_center_median() - tb).length > 0.04 else "charcoal")
        # наруч: от локтя до запястья, с двумя ремешками и латунными пряжками
        a, b = e + d * 0.035, w + d * 0.004
        m.color(m.sweep([a, a.lerp(b, 0.5), b], [(0.043, 0.041), (0.042, 0.04), (0.037, 0.035)], segs=10), "leather")
        m.color(m.sweep([a - d * 0.004, a + d * 0.012], [(0.047, 0.045), (0.047, 0.045)], segs=10), "leatherd")
        for t in (0.3, 0.72):
            c = a.lerp(b, t)
            m.color(m.sweep([c - d * 0.007, c + d * 0.007], [(0.046, 0.044), (0.046, 0.044)], segs=10), "leatherd")
            M = Matrix.Translation(c + Vector((0, -0.043, 0)))
            m.color(m.box((-0.009, -0.004, -0.008), (0.009, 0.004, 0.008), M), "brass")
    return m.build(col, mat=mat)


def build_boots(col, mat):
    """Кожаные сапоги до колена: отворот, ремни с латунными пряжками, тёмная подошва и каблук."""
    m = Mesh("Boots")
    for s in (-1, 1):
        cx = 0.085 * s
        shaft = m.rings_z([(0.06, 0.0, 0.058, 0.06, 0.058), (0.2, 0.0, 0.054, 0.055, 0.056),
                           (0.33, 0.0, 0.058, 0.058, 0.06)], segs=12, cx=cx, cap1=False)
        m.color(shaft, "leather")
        cuff = m.rings_z([(0.32, 0.0, 0.064, 0.064, 0.066), (0.39, 0.002, 0.07, 0.07, 0.072),
                          (0.39, 0.002, 0.06, 0.06, 0.062)], segs=12, cx=cx, cap0=True, cap1=False)
        m.color(cuff, "leatherd")
        foot = m.sweep([(cx, 0.075, 0.09), (cx, 0.0, 0.09), (cx, -0.09, 0.08), (cx, -0.15, 0.068), (cx, -0.175, 0.058)],
                       [(0.052, 0.064), (0.056, 0.068), (0.05, 0.064), (0.04, 0.054), (0.026, 0.034)], segs=10)
        m.color(foot, "leather")
        m.color(m.box((cx - 0.062, -0.185, 0.0), (cx + 0.062, 0.082, 0.03)), "leatherd")     # подошва
        m.color(m.box((cx - 0.052, 0.025, 0.0), (cx + 0.052, 0.088, 0.06)), "leatherd")      # каблук
        for z in (0.13, 0.24):
            strap = m.rings_z([(z, 0.0, 0.061, 0.062, 0.062), (z + 0.022, 0.0, 0.061, 0.062, 0.062)], segs=12, cx=cx)
            m.color(strap, "leatherd")
            m.color(m.box((cx + s * 0.055, -0.026, z - 0.004), (cx + s * 0.066, -0.004, z + 0.026)), "brass")
        # ремешок через подъём стопы
        M = Matrix.Translation((cx, -0.07, 0.085)) @ Matrix.Rotation(math.radians(-25), 4, "X")
        m.color(m.box((-0.058, -0.012, -0.028), (0.058, 0.012, 0.028), M), "leatherd")
        m.color(m.box((-0.012, -0.018, -0.012), (0.012, -0.008, 0.012), Matrix.Translation((cx + s * 0.03, -0.078, 0.1))), "brass")
    return m.build(col, mat=mat)


def _skirt_radius(z, z0=0.885, flare=1.0):
    t = max(0.0, (z0 - z) / 0.4)
    return 0.1 + 0.075 * t * flare, 0.075 + 0.062 * t * flare, 0.078 + 0.066 * t * flare


def _skirt_panel(m, a0, a1, z_top, z_bot, rect, cols=4, rows=4, out=0.0, hem_curve=0.0):
    """Полотно юбки-табарда по дуге a0..a1 (градусы; 270 = перёд). UV — на прямоугольник атласа."""
    grid = []
    for r in range(rows + 1):
        row = []
        for c in range(cols + 1):
            tc = c / cols
            a = math.radians(a0 + (a1 - a0) * tc)
            z = z_top + (z_bot - z_top) * r / rows
            if r == rows:
                z -= hem_curve * math.sin(math.pi * tc)        # подол дугой/уголком вниз
            rx, ryf, ryb = _skirt_radius(z)
            sa = math.sin(a)
            ry = ryf if sa < 0 else ryb
            row.append(m.bm.verts.new(((rx + out) * math.cos(a), (ry + out) * sa, z)))
        grid.append(row)
    return grid_faces(m, grid, rect)


def build_outfit(col, mat):
    m = Mesh("Outfit")
    # корсет
    m.color(m.rings_z([(0.975, -0.002, 0.112, 0.082, 0.073), (0.93, 0.0, 0.101, 0.075, 0.071),
                       (0.86, 0.0, 0.099, 0.075, 0.077)], segs=16, cap0=False, cap1=False), "charcoal")
    # шнуровка корсета спереди (латунные люверсы)
    for z in (0.89, 0.915, 0.94, 0.962):
        m.color(m.box((-0.016, -0.09, z - 0.004), (0.016, -0.079, z + 0.004)), "leatherd")
    # пышные короткие рукава блузы с манжетой
    for s in (-1, 1):
        sh, el = mirror(SHOULDER, s), mirror(ELBOW, s)
        d = el - sh
        sl = m.sweep([sh + Vector((-0.012 * s, 0, 0.012)), sh + d * 0.35, sh + d * 0.68, sh + d * 0.86],
                     [(0.058, 0.056), (0.074, 0.07), (0.068, 0.064), (0.046, 0.044)], segs=10, cap0=True, cap1=False)
        m.color(sl, "blouse")
        m.color(m.sweep([sh + d * 0.8, sh + d * 0.9], [(0.05, 0.048), (0.05, 0.048)], segs=10), "cream")
    # нижняя юбка (вторичная ткань)
    m.color(m.rings_z([(0.885, 0.0, *_skirt_radius(0.885)), (0.72, 0.0, *_skirt_radius(0.72)),
                       (0.585, 0.0, *_skirt_radius(0.585))], segs=16, cap0=False, cap1=False), "warmgray")
    # табард: кремовые полотна с рунической вышивкой у подола
    T = TABARD_UV
    _skirt_panel(m, 250, 290, 0.885, 0.47, T, cols=4, out=0.006, hem_curve=0.03)      # перёд, длинное
    _skirt_panel(m, 204, 246, 0.885, 0.53, T, cols=4, out=0.004)                     # перёд-справа
    _skirt_panel(m, 294, 336, 0.885, 0.53, T, cols=4, out=0.004)                     # перёд-слева
    _skirt_panel(m, 62, 118, 0.885, 0.5, T, cols=4, out=0.006, hem_curve=0.025)      # спина
    _skirt_panel(m, 122, 172, 0.885, 0.56, T, cols=4, out=0.004)
    _skirt_panel(m, 8, 58, 0.885, 0.56, T, cols=4, out=0.004)
    # короткая мантия на плечах: открыта спереди, с латунной каймой
    mant = [(1.092, 0.006, 0.074, 0.066, 0.066), (1.072, 0.004, 0.128, 0.098, 0.096),
            (1.035, 0.0, 0.162, 0.116, 0.118), (0.975, 0.0, 0.178, 0.126, 0.132), (0.925, 0.0, 0.186, 0.132, 0.14)]
    arc = (-58, 238)
    m.color(m.rings_z(mant, segs=18, arc=arc, cap0=False, cap1=False), "charcoal")
    m.color(m.rings_z([(0.928, 0.0, 0.187, 0.133, 0.141), (0.91, 0.0, 0.19, 0.135, 0.143)], segs=18, arc=arc,
                      cap0=False, cap1=False), "brass")
    ob = m.build(col, mat=mat)
    sol = ob.modifiers.new("Solidify", "SOLIDIFY"); sol.thickness = 0.008; sol.offset = 1.0
    return ob


def _belt_loop(m, z_front, z_back, rx, ry, tilt_x=0.0, h=0.016, key="leather"):
    pts = []
    for k in range(25):
        a = 2 * math.pi * k / 24
        z = (z_front + z_back) / 2 + (z_back - z_front) / 2 * math.sin(a) + tilt_x * math.cos(a)
        pts.append(Vector((rx * math.cos(a), ry * math.sin(a), z)))
    m.color(m.sweep(pts, [(h, 0.005)] * len(pts), segs=6, up=Vector((0, 0, 1)), cap0=False, cap1=False), key)


def build_accessories(col, mat):
    m = Mesh("Accessories")
    # пояс на талии + пряжка
    _belt_loop(m, 0.872, 0.872, 0.104, 0.08)
    m.color(m.box((-0.024, -0.094, 0.857), (0.024, -0.083, 0.889)), "brass")
    m.color(m.box((-0.013, -0.097, 0.865), (0.013, -0.091, 0.881)), "leatherd")
    # второй ремень на бёдрах, наискось (ниже справа)
    _belt_loop(m, 0.79, 0.81, 0.128, 0.103, tilt_x=0.03, h=0.014)
    m.color(m.box((-0.07, -0.115, 0.765), (-0.04, -0.103, 0.792)), "brass")
    # сумки на поясе: кожа, клапан, латунная кнопка
    for x, y, z, rz in [(-0.125, -0.03, 0.775, 15), (0.12, 0.035, 0.795, -25), (-0.05, 0.11, 0.8, 0)]:
        M = Matrix.Translation((x, y, z)) @ Matrix.Rotation(math.radians(rz), 4, "Z")
        m.color(m.box((-0.032, -0.022, -0.04), (0.032, 0.022, 0.03), M), "leather")
        m.color(m.box((-0.034, -0.025, 0.0), (0.034, 0.024, 0.034), M), "leatherd")
        m.color(m.box((-0.007, -0.028, 0.004), (0.007, -0.023, 0.016), M), "brass")
    # магический кристалл на поясе (светится)
    hang = Vector((0.055, -0.106, 0.86))
    m.color(m.box((-0.004, -0.003, -0.05), (0.004, 0.003, 0.0), Matrix.Translation(hang)), "brassd")
    cz = hang.z - 0.085
    m.color(m.cyl((hang.x, hang.y, cz + 0.04), 0.017, 0.012, "Z", 6), "brass")
    m.color(m.cyl((hang.x, hang.y, cz), 0.019, 0.06, "Z", 6), "glow")
    tip = m.bm.verts.new((hang.x, hang.y, cz - 0.05))
    ring = [m.bm.verts.new((hang.x + 0.019 * math.cos(a), hang.y + 0.019 * math.sin(a), cz - 0.03))
            for a in (math.pi * k / 3 for k in range(6))]
    tfaces = [m.bm.faces.new((ring[(k + 1) % 6], ring[k], tip)) for k in range(6)]
    m.color(tfaces, "glow")
    # ремешок на левом бедре
    m.color(m.rings_z([(0.55, -0.002, 0.064, 0.064, 0.064), (0.575, -0.002, 0.063, 0.063, 0.063)], segs=12,
                      cx=0.079, cap0=False, cap1=False), "leather")
    m.color(m.box((0.135, -0.03, 0.548), (0.146, 0.0, 0.578)), "brass")
    # красная заколка на левой стороне чёлки
    for dz, dy in [(0.0, 0.0), (-0.024, 0.008)]:
        M = Matrix.Translation((0.108, -0.072 + dy, CHIN + 0.195 + dz)) @ Matrix.Rotation(math.radians(-35), 4, "Y") \
            @ Matrix.Rotation(math.radians(30), 4, "Z")
        m.color(m.box((-0.006, -0.004, -0.02), (0.006, 0.004, 0.02), M), "red")
    # красный бант на хвосте
    tie = HEAD_C + Vector((0.0, 0.128, 0.075))
    b = tie + Vector((0.0, 0.03, 0.03))
    for s in (-1, 1):
        M = Matrix.Translation(b + Vector((0.035 * s, 0, 0.008))) @ Matrix.Rotation(math.radians(20 * s), 4, "Y")
        m.color(m.box((-0.034, -0.012, -0.018), (0.034, 0.012, 0.018), M), "red")
        M = Matrix.Translation(b + Vector((0.016 * s, 0.006, -0.045))) @ Matrix.Rotation(math.radians(-12 * s), 4, "Y")
        m.color(m.box((-0.009, -0.004, -0.04), (0.009, 0.004, 0.04), M), "red")
    m.color(m.box((-0.012, -0.014, -0.014), (0.012, 0.016, 0.014), Matrix.Translation(b)), "red")
    # брошь-звезда на правом плече мантии
    bc = Vector((-0.112, -0.118, 1.025))
    nrm = Vector((-0.45, -0.89, 0.1)).normalized()
    R = Matrix.Translation(bc) @ Vector((0, 0, 1)).rotation_difference(nrm).to_matrix().to_4x4()
    m.color(m.cyl((0, 0, 0), 0.026, 0.01, "Z", 10, R), "brass")
    for ang in (0, 45, 90, 135):
        Rs = R @ Matrix.Rotation(math.radians(ang), 4, "Z")
        m.color(m.box((-0.03, -0.004, 0.004), (0.03, 0.004, 0.009), Rs), "brassd")
    m.color(m.cyl((0, 0, 0.01), 0.009, 0.006, "Z", 8, R), "red")
    return m.build(col, mat=mat)


def build_scarf(col, mat):
    """Красный шарф-капюшон и вымпел с башней на спине."""
    m = Mesh("Scarf")
    collar = m.rings_z([(1.035, 0.0, 0.125, 0.105, 0.112), (1.07, 0.0, 0.11, 0.092, 0.1),
                        (1.12, 0.006, 0.084, 0.074, 0.086), (1.16, 0.01, 0.072, 0.066, 0.076),
                        (1.182, 0.012, 0.074, 0.068, 0.078)], segs=16, cap0=False, cap1=False)
    m.color(collar, "red")
    # сложенный капюшон за шеей
    hood = m.rings_z([(1.03, 0.095, 0.03, 0.02, 0.02), (1.06, 0.105, 0.085, 0.04, 0.05), (1.11, 0.11, 0.09, 0.045, 0.055),
                      (1.15, 0.108, 0.07, 0.04, 0.045), (1.17, 0.104, 0.03, 0.02, 0.02)], segs=10)
    m.color(hood, "red")
    # концы шарфа спереди справа
    for k, (x0, w) in enumerate([(-0.05, 0.026), (-0.022, 0.022)]):
        top = Vector((x0, -0.1, 1.06 - k * 0.01))
        pts = [top, top + Vector((-0.008, -0.012, -0.06)), top + Vector((-0.004, -0.018, -0.13 + k * 0.03))]
        m.color(m.sweep(pts, [(w, 0.007), (w * 1.1, 0.007), (w * 0.9, 0.006)], segs=6, up=Vector((0, -1, 0))), "red")
    # вымпел на спине: от пояса почти до колен, с эмблемой башни
    top, bottom = Vector((0.0, 0.112, 0.89)), Vector((0.0, 0.19, 0.38))
    rows, cols, half_w = 8, 2, 0.075
    grid = []
    for r in range(rows + 1):
        t = r / rows
        c = top.lerp(bottom, t) + Vector((0, 0.01 * math.sin(t * math.pi), 0))
        hw = half_w * (1.0 + 0.12 * t)
        row = []
        for k in range(cols + 1):
            u = k / cols
            row.append(m.bm.verts.new(c + Vector((-hw + 2 * hw * u, 0, 0))))
        grid.append(row)
    grid_faces(m, grid, BANNER_UV)
    m.color(m.box((-0.085, 0.104, 0.877), (0.085, 0.118, 0.9)), "brass")     # латунная планка крепления
    ob = m.build(col, mat=mat)
    sol = ob.modifiers.new("Solidify", "SOLIDIFY"); sol.thickness = 0.008; sol.offset = 0.0
    return ob


def build_hair(col, mat):
    m = Mesh("Hair")
    pony = m.bm.verts.layers.int.new("pony")     # вершины хвоста: их весим на кости HairTail
    res = bmesh.ops.create_uvsphere(m.bm, u_segments=20, v_segments=12, radius=1.0)
    vs = res["verts"]
    bmesh.ops.transform(m.bm, matrix=Matrix.Translation(HEAD_C + Vector((0, 0.006, 0.008))) @
                        Matrix.Diagonal((0.143, 0.146, 0.15, 1.0)), verts=vs)
    kill = []
    for f in list({f for v in vs for f in v.link_faces}):
        c = f.calc_center_median()
        keep = c.z >= CHIN + 0.2 or (c.y > -0.02 and c.z >= CHIN + 0.08) or (c.y > 0.05 and c.z >= CHIN + 0.02)
        if not keep:
            kill.append(f)
    bmesh.ops.delete(m.bm, geom=kill, context="FACES")
    m.color(list(m.bm.faces), "hair")

    def sp(base, d, length, w, th, flat, bend=(0, 0, 0), key="hair", tag=False):
        faces = m.spike(Vector(base), Vector(d), length, w, th, Vector(flat), Vector(bend))
        m.color(faces, key)
        if tag:
            for f in faces:
                for v in f.verts:
                    v[pony] = 1

    hz = CHIN
    # чёлка: растрёпанные пряди
    bangs = [(-0.1, -0.09, 0.22, (-0.25, -0.25, -1), 0.16, 0.034),
             (-0.066, -0.118, 0.245, (-0.15, -0.4, -1), 0.125, 0.036),
             (-0.025, -0.13, 0.252, (0.05, -0.4, -1), 0.14, 0.038),
             (0.018, -0.13, 0.25, (0.25, -0.4, -1), 0.105, 0.036),
             (0.058, -0.12, 0.24, (0.4, -0.35, -1), 0.12, 0.034),
             (0.094, -0.098, 0.228, (0.5, -0.25, -1), 0.1, 0.03)]
    for x, y, dz, d, L, w in bangs:
        sp((x, y, hz + dz), d, L, w, 0.014, (1, 0, 0), (0, -0.012, 0))
    # боковые пряди вдоль лица (до подбородка)
    for s in (-1, 1):
        sp((0.118 * s, -0.07, hz + 0.19), (0.12 * s, -0.15, -1), 0.19, 0.03, 0.013, (0, 1, 0), (0, -0.01, 0))
        for dz, y, out, L, w in [(0.18, -0.02, 0.5, 0.15, 0.042), (0.14, 0.02, 0.7, 0.13, 0.04)]:
            sp((0.13 * s, y, hz + dz), (out * s, 0.05, -1), L, w, 0.015, (0, 1, 0))
    # короткий «боб» сзади
    for a in range(0, 181, 20):
        r = math.radians(a)
        base = HEAD_C + Vector((0.133 * math.cos(r), 0.135 * math.sin(r) + 0.005, 0.0))
        sp(base, (0.7 * math.cos(r), 0.7 * math.sin(r), -1), 0.14, 0.046, 0.016, (-math.sin(r), math.cos(r), 0))
    for a in range(30, 151, 30):
        r = math.radians(a)
        base = HEAD_C + Vector((0.115 * math.cos(r), 0.125 * math.sin(r), -0.085))
        sp(base, (0.45 * math.cos(r), 0.45 * math.sin(r), -1), 0.09, 0.04, 0.014, (-math.sin(r), math.cos(r), 0))
    # макушка и «ахоге»
    for base, d, L in [((-0.03, 0.02, 0.29), (-0.45, 0.6, 0.22), 0.07), ((0.04, 0.0, 0.288), (0.45, 0.55, 0.18), 0.065),
                       ((-0.07, -0.05, 0.27), (-0.7, -0.4, 0.3), 0.06)]:
        sp((base[0], base[1], hz + base[2]), d, L, 0.03, 0.012, (0, 1, 0) if abs(d[0]) > 0.3 else (1, 0, 0))
    sp((0.005, -0.02, hz + 0.284), (0.15, -0.5, 1.0), 0.1, 0.012, 0.006, (1, 0, 0), (0.0, 0.05, -0.02))
    # высокий хвост: ниспадает назад и вниз
    tie = HEAD_C + Vector((0.0, 0.128, 0.075))
    m.color(m.cyl(tie, 0.026, 0.034, "Y", 10), "hair")
    for dx, dz, L, w in [(-0.3, -0.2, 0.22, 0.046), (0.3, -0.25, 0.21, 0.046), (0.0, 0.1, 0.2, 0.044),
                         (0.0, -0.55, 0.26, 0.05), (-0.18, -0.75, 0.24, 0.042), (0.2, -0.7, 0.23, 0.042),
                         (0.05, -0.95, 0.27, 0.04)]:
        sp(tie + Vector((0, 0.014, 0)), (dx, 1, dz), L, w, 0.018, (1, 0, 0), (0.0, 0.02, -0.14), tag=True)
    return m.build(col, mat=mat)


def stage_character():
    """Персонаж целиком: текстуры, материалы, меши по объектам."""
    os.makedirs(TEX_DIR, exist_ok=True)
    make_body_atlas(os.path.join(TEX_DIR, "T_Vela_Body_BaseColor.png"),
                    os.path.join(TEX_DIR, "T_Vela_Body_Emission.png"))
    make_face_texture(os.path.join(TEX_DIR, "T_Vela_Face_BaseColor.png"), CHIN, EYE_DZ, EYE_DX, MOUTH_DZ)
    body_img = bpy.data.images["T_Vela_Body_BaseColor"]
    body_em = bpy.data.images["T_Vela_Body_Emission"]
    face_img = bpy.data.images["T_Vela_Face_BaseColor"]
    body_mat = toon_material("M_Vela_Body", image=body_img, shadow=(0.66, 0.58, 0.62), threshold=0.42, rim=0.1,
                             emission_image=body_em, emission_strength=1.6)
    face_mat = toon_material("M_Vela_Face", image=face_img, shadow=(0.9, 0.8, 0.82), threshold=0.25, softness=0.08, rim=0.0)
    hair_mat = toon_material("M_Vela_Hair", image=body_img, shadow=(0.72, 0.7, 0.8), threshold=0.5, rim=0.18)

    col = collection("Vela/Character")
    build_body(col, body_mat)
    build_head(col, face_mat)
    build_hair(col, hair_mat)
    build_outfit(col, body_mat)
    build_boots(col, body_mat)
    build_gloves(col, body_mat)
    build_accessories(col, body_mat)
    build_scarf(col, body_mat)


# =============================================================================
# Пушка (Arcane Cannon). Ствол вдоль −Y, начало координат — основная рукоятка.
# =============================================================================

CANNON_BZ = 0.2        # ось корпуса над рукояткой
CANNON_LOC = Vector((0.75, 0.0, 0.9))   # где пушка стоит в сцене для предпросмотра


CANNON_BANNER_UV = (0.2, 0.8, 0.02, 0.48)


def build_cannon(col, mat):
    """Железный ствол с латунными кольцами и рунами, кристалл-ядро в латунной клетке,
    деревянные рукоять и приклад, вымпел. Ось ствола на высоте B над рукояткой, дуло в −Y."""
    B = CANNON_BZ
    C = CANNON_CELLS
    objs = {}

    # ---------- корпус ----------
    m = Mesh("CannonBody")
    m.color(m.cyl((0, -0.6, B), 0.1, 0.62, "Y", 10), "iron", C)          # ствол  −0.91..−0.29
    m.color(m.cyl((0, -0.12, B), 0.128, 0.34, "Y", 10), "iron", C)       # камера −0.29..0.05
    m.color(m.cyl((0, 0.2, B), 0.112, 0.3, "Y", 10), "irond", C)         # казна  0.05..0.35
    m.color(m.cyl((0, 0.4, B), 0.124, 0.1, "Y", 10), "brass", C)         # торцевая крышка
    m.color(m.cyl((0, 0.465, B), 0.075, 0.03, "Y", 10), "brassd", C)
    m.color(m.cyl((0, -0.95, B), 0.132, 0.1, "Y", 10), "brass", C)       # раструб дула
    m.color(m.cyl((0, -0.885, B), 0.115, 0.03, "Y", 10), "brassd", C)
    for y in (-0.78, -0.6, -0.42):                                       # латунные кольца
        m.color(m.cyl((0, y, B), 0.112, 0.03, "Y", 10), "brass", C)
    for y in (-0.285, 0.045):
        m.color(m.cyl((0, y, B), 0.14, 0.04, "Y", 10), "brass", C)
    for y in (0.13, 0.3):
        m.color(m.cyl((0, y, B), 0.12, 0.025, "Y", 10), "brassd", C)
    objs["CannonBody"] = m.build(col, smooth=True, mat=mat)

    # ---------- светящиеся части ----------
    m = Mesh("CannonCore")
    m.color(m.cyl((0, -0.12, B), 0.06, 0.34, "X", 6), "glow", C)         # кристалл поперёк камеры
    for s in (-1, 1):                                                    # острые концы кристалла
        tip = m.bm.verts.new((0.215 * s, -0.12, B))
        ring = [m.bm.verts.new((0.17 * s, -0.12 + 0.06 * math.cos(a), B + 0.06 * math.sin(a)))
                for a in (math.pi * k / 3 for k in range(6))]
        m.color([m.bm.faces.new((ring[k], ring[(k + 1) % 6], tip)) for k in range(6)], "glow", C)
    m.color(m.cyl((0, -0.998, B), 0.1, 0.012, "Y", 12), "glow", C)      # свечение в дуле
    m.color(m.cyl((0, -1.003, B), 0.072, 0.012, "Y", 12), "black", C)
    objs["CannonCore"] = m.build(col, smooth=False, mat=mat)

    # ---------- детали ----------
    m = Mesh("CannonDetails")
    # латунная клетка вокруг кристалла
    for s in (-1, 1):
        m.color(m.cyl((0.135 * s, -0.12, B), 0.078, 0.018, "X", 6), "brassd", C)
    for zs in (1, -1):
        for xs in (1, -1):
            M = Matrix.Translation((0.09 * xs, -0.12, B + 0.09 * zs))
            m.color(m.box((-0.012, -0.17, -0.012), (0.012, 0.17, 0.012), M), "brass", C)
    # руны вдоль ствола (латунная гравировка, с двух сторон)
    pattern = [0.05, 0.025, 0.045, 0.03, 0.05, 0.02, 0.04]
    for s in (-1, 1):
        for k, hgt in enumerate(pattern):
            y = -0.85 + k * 0.06
            M = Matrix.Translation((0.099 * s, y, B)) @ Matrix.Rotation(math.radians(20 * (k % 2 * 2 - 1)), 4, "X")
            m.color(m.box((-0.004, -0.008, -hgt / 2), (0.004, 0.008, hgt / 2), M), "brass", C)
    # ручка для переноски сверху (латунь) — под SupportHand
    for y in (-0.47, -0.17):
        m.color(m.box((-0.018, y - 0.02, B + 0.09), (0.018, y + 0.02, B + 0.205)), "brassd", C)
    m.color(m.box((-0.024, -0.5, B + 0.2), (0.024, -0.14, B + 0.238)), "brass", C)
    # пистолетная рукоятка (здесь начало координат), спусковая скоба
    M = Matrix.Rotation(math.radians(-14), 4, "X")
    m.color(m.box((-0.03, -0.042, -0.1), (0.03, 0.042, B - 0.1), M), "wood", C)
    m.color(m.box((-0.033, -0.046, B - 0.13), (0.033, 0.046, B - 0.1), M), "brass", C)
    m.color(m.box((-0.01, -0.13, -0.015), (0.01, -0.04, 0.0)), "brassd", C)
    m.color(m.box((-0.01, -0.13, -0.015), (0.01, -0.112, B - 0.1)), "brassd", C)
    # деревянный приклад под казной
    M = Matrix.Translation((0, 0.25, B - 0.13)) @ Matrix.Rotation(math.radians(8), 4, "X")
    m.color(m.box((-0.045, -0.13, -0.05), (0.045, 0.15, 0.03), M), "wood", C)
    m.color(m.box((-0.048, 0.13, -0.055), (0.048, 0.16, 0.035), M), "brassd", C)
    # кожаный ремень-перевязь на казне
    m.color(m.cyl((0, 0.22, B), 0.116, 0.04, "Y", 10), "leather", C)
    objs["CannonDetails"] = m.build(col, smooth=True, mat=mat)

    # ---------- вымпел под стволом ----------
    m = Mesh("Banner")
    top_y, top_z = -0.62, B - 0.105
    rows, half = 5, 0.065
    grid = []
    for r in range(rows + 1):
        t = r / rows
        z = top_z - t * 0.3
        yc = top_y + 0.015 * math.sin(t * 2.2)
        grid.append([m.bm.verts.new((0.0, yc - half, z)), m.bm.verts.new((0.0, yc, z)),
                     m.bm.verts.new((0.0, yc + half, z))])
    grid_faces(m, grid, CANNON_BANNER_UV)
    m.color(m.box((-0.012, top_y - 0.075, top_z - 0.008), (0.012, top_y + 0.075, top_z + 0.012)), "brass", C)
    objs["Banner"] = m.build(col, smooth=False, mat=mat)
    sol = objs["Banner"].modifiers.new("Solidify", "SOLIDIFY"); sol.thickness = 0.006

    for key in ("CannonBody",):
        bev = objs[key].modifiers.new("Bevel", "BEVEL")
        bev.width = 0.006; bev.segments = 1; bev.limit_method = "ANGLE"; bev.harden_normals = True

    # ---------- пустышки-сокеты ----------
    def empty(name, loc, parent, size=0.05):
        e = bpy.data.objects.get(name) or bpy.data.objects.new(name, None)
        if e.name not in col.objects:
            col.objects.link(e)
        e.empty_display_type = "ARROWS"; e.empty_display_size = size
        e.parent = parent
        e.location = loc
        return e

    grip = empty("WeaponGrip", CANNON_LOC, None, 0.1)
    for ob in objs.values():
        ob.parent = grip
        ob.location = (0, 0, 0)
    empty("SupportHand", (0.0, -0.32, B + 0.222), grip)
    empty("Muzzle", (0.0, -1.01, B), grip)
    empty("VFX_Origin", (0.0, -0.96, B), grip)
    return grip


def stage_cannon():
    os.makedirs(TEX_DIR, exist_ok=True)
    make_cannon_textures(os.path.join(TEX_DIR, "T_Vela_Cannon_BaseColor.png"),
                         os.path.join(TEX_DIR, "T_Vela_Cannon_Emission.png"))
    mat = toon_material("M_Vela_Cannon", image=bpy.data.images["T_Vela_Cannon_BaseColor"],
                        shadow=(0.62, 0.58, 0.62), threshold=0.42, rim=0.08,
                        emission_image=bpy.data.images["T_Vela_Cannon_Emission"], emission_strength=1.8)
    col = collection("Vela/Weapon")
    for n in ("CannonBody", "CannonCore", "CannonDetails", "Banner", "WeaponGrip", "SupportHand", "Muzzle", "VFX_Origin"):
        o = bpy.data.objects.get(n)
        if o:
            bpy.data.objects.remove(o, do_unlink=True)
    return build_cannon(col, mat)


# =============================================================================
# Скелет (совместим с Unity Humanoid) и веса
# =============================================================================

def bone_table():
    """name: (head, tail, parent). Координаты мира, персонаж в начале координат."""
    tie = HEAD_C + Vector((0.0, 0.128, 0.075))
    t = {
        "Root": ((0, 0, 0), (0, 0, 0.12), None),
        "Hips": ((0, 0, 0.78), (0, 0, 0.86), "Root"),
        "Spine": ((0, 0, 0.86), (0, 0, 0.95), "Hips"),
        "Chest": ((0, 0, 0.95), (0, 0, 1.07), "Spine"),
        "Neck": ((0, 0.004, 1.08), (0, 0.008, 1.17), "Chest"),
        "Head": ((0, 0.008, 1.17), (0, 0.008, 1.45), "Neck"),
        "HairTail_01": (tuple(tie), tuple(tie + Vector((0, 0.09, -0.02))), "Head"),
        "HairTail_02": (tuple(tie + Vector((0, 0.09, -0.02))), tuple(tie + Vector((0, 0.16, -0.1))), "HairTail_01"),
    }
    for side, s in (("L", 1), ("R", -1)):
        sh, el, wr = mirror(SHOULDER, s), mirror(ELBOW, s), mirror(WRIST, s)
        d = (wr - el).normalized()
        t[f"Shoulder_{side}"] = ((0.025 * s, 0.0, 1.055), tuple(sh), "Chest")
        t[f"UpperArm_{side}"] = (tuple(sh), tuple(el), f"Shoulder_{side}")
        t[f"LowerArm_{side}"] = (tuple(el), tuple(wr), f"UpperArm_{side}")
        t[f"Hand_{side}"] = (tuple(wr), tuple(wr + d * 0.11), f"LowerArm_{side}")
        hip, knee, ankle = mirror(HIP, s), mirror(KNEE, s), mirror(ANKLE, s)
        t[f"UpperLeg_{side}"] = (tuple(hip), tuple(knee), "Hips")
        t[f"LowerLeg_{side}"] = (tuple(knee), tuple(ankle), f"UpperLeg_{side}")
        t[f"Foot_{side}"] = (tuple(ankle), (0.085 * s, -0.09, 0.04), f"LowerLeg_{side}")
        t[f"Toes_{side}"] = ((0.085 * s, -0.09, 0.04), (0.085 * s, -0.17, 0.04), f"Foot_{side}")
    # вымпел на спине — три кости вдоль ткани (имена Scarf_* сохранены для анимаций)
    top, bottom = Vector((0.0, 0.112, 0.89)), Vector((0.0, 0.19, 0.38))
    prev = "Hips"
    for i in range(3):
        a, b = top.lerp(bottom, i / 3), top.lerp(bottom, (i + 1) / 3)
        t[f"Scarf_0{i + 1}"] = (tuple(a), tuple(b), prev)
        prev = f"Scarf_0{i + 1}"
    # сокет оружия в правой ладони
    wr, el = mirror(WRIST, -1), mirror(ELBOW, -1)
    d = (wr - el).normalized()
    palm = wr + d * 0.055 + Vector((0.012, 0, 0))
    t["WeaponSocket"] = (tuple(palm), tuple(palm + d * 0.06), "Hand_R")
    return t


def _seg_dist(p, a, b):
    ab = b - a
    t = max(0.0, min(1.0, (p - a).dot(ab) / max(ab.length_squared, 1e-9)))
    return (p - (a + ab * t)).length


def skin(ob, arm, rules, falloff=4.0, keep=3):
    """Веса по расстоянию до сегментов костей.
    rules: список (условие(vertex_co) -> bool, [кости]) — первое подходящее правило задаёт доступные кости."""
    bones = {b.name: (arm.matrix_world @ b.head_local, arm.matrix_world @ b.tail_local) for b in arm.data.bones}
    ob.vertex_groups.clear()
    groups = {}
    mw = ob.matrix_world
    for v in ob.data.vertices:
        co = mw @ v.co
        allowed = None
        for cond, names in rules:
            if cond(co):
                allowed = names
                break
        if not allowed:
            continue
        if len(allowed) == 1:
            ws = [(allowed[0], 1.0)]
        else:
            ws = sorted(((n, 1.0 / (_seg_dist(co, *bones[n]) + 0.008) ** falloff) for n in allowed),
                        key=lambda x: -x[1])[:keep]
            total = sum(w for _, w in ws)
            ws = [(n, w / total) for n, w in ws]
        for n, w in ws:
            if w < 0.01:
                continue
            g = groups.get(n) or ob.vertex_groups.get(n) or ob.vertex_groups.new(name=n)
            groups[n] = g
            g.add([v.index], w, "REPLACE")
    ob.parent = arm
    mod = ob.modifiers.get("Armature") or ob.modifiers.new("Armature", "ARMATURE")
    mod.object = arm
    # модификатор скелета — первым в стеке
    while ob.modifiers.find("Armature") > 0:
        try:
            ob.modifiers.move(ob.modifiers.find("Armature"), 0)
        except Exception:
            with bpy.context.temp_override(object=ob):
                bpy.ops.object.modifier_move_to_index(modifier="Armature", index=0)
            break


def stage_rig():
    col = collection("Vela/Rig")
    old = bpy.data.objects.get("Armature")
    if old:
        bpy.data.objects.remove(old, do_unlink=True)
    data = bpy.data.armatures.get("Armature") or bpy.data.armatures.new("Armature")
    arm = bpy.data.objects.new("Armature", data)
    col.objects.link(arm)
    arm.show_in_front = True
    data.display_type = "STICK"

    bpy.context.view_layer.objects.active = arm
    for o in bpy.context.selected_objects:
        o.select_set(False)
    arm.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    eb = data.edit_bones
    for b in list(eb):
        eb.remove(b)
    table = bone_table()
    for name, (h, t, parent) in table.items():
        b = eb.new(name)
        b.head, b.tail = Vector(h), Vector(t)
        b.roll = 0.0
    for name, (h, t, parent) in table.items():
        if parent:
            eb[name].parent = eb[parent]
            eb[name].use_connect = (Vector(h) - eb[parent].tail).length < 1e-4 and name not in ("Shoulder_L", "Shoulder_R")
    for name in ("WeaponSocket", "Root"):
        eb[name].use_deform = False
    bpy.ops.object.mode_set(mode="OBJECT")

    body_bones = ["Hips", "Spine", "Chest", "Neck", "Head"] + [f"{p}_{s}" for s in "LR" for p in
                  ("Shoulder", "UpperArm", "LowerArm", "Hand", "UpperLeg", "LowerLeg", "Foot", "Toes")]
    torso = ["Hips", "Spine", "Chest", "Neck"]
    arms = [f"{p}_{s}" for s in "LR" for p in ("Shoulder", "UpperArm", "LowerArm", "Hand")]
    legs = [f"{p}_{s}" for s in "LR" for p in ("UpperLeg", "LowerLeg", "Foot", "Toes")]
    tie = HEAD_C + Vector((0.0, 0.128, 0.075))
    O = bpy.data.objects
    always = lambda co: True

    skin(O["Head"], arm, [(always, ["Head"])])
    hair = O["Hair"]
    pony_attr = hair.data.attributes.get("pony")
    pony = {tuple(round(c, 5) for c in hair.data.vertices[i].co) for i, a in enumerate(pony_attr.data) if a.value} \
        if pony_attr else set()
    skin(hair, arm, [(lambda co: tuple(round(c, 5) for c in co) in pony, ["Head", "HairTail_01", "HairTail_02"]),
                     (always, ["Head"])])
    skin(O["Body"], arm, [(lambda co: co.z > 1.15, ["Neck", "Head"]), (always, body_bones)])
    skin(O["Outfit"], arm, [(always, torso + arms + ["UpperLeg_L", "UpperLeg_R"])])
    skin(O["Gloves"], arm, [(always, ["LowerArm_L", "Hand_L", "LowerArm_R", "Hand_R"])])
    skin(O["Boots"], arm, [(always, ["LowerLeg_L", "Foot_L", "Toes_L", "LowerLeg_R", "Foot_R", "Toes_R"])])
    skin(O["Accessories"], arm, [(lambda co: co.z > 1.2, ["Head"]),
                                 (lambda co: co.z > 0.98, ["Chest"]),
                                 (lambda co: co.z < 0.62 and co.x > 0, ["UpperLeg_L"]),
                                 (always, ["Hips", "Spine"])])
    skin(O["Scarf"], arm, [(lambda co: co.z > 0.99 or co.y < 0.05, ["Neck", "Chest"]),
                           (always, ["Hips", "Scarf_01", "Scarf_02", "Scarf_03"])])
    return arm


# =============================================================================
# Контур (inverted hull) для предпросмотра
# =============================================================================

def add_outlines(names, width=0.0035):
    om = outline_material()
    for n in names:
        ob = bpy.data.objects.get(n)
        if ob is None or ob.type != "MESH":
            continue
        if om.name not in [m.name for m in ob.data.materials if m]:
            ob.data.materials.append(om)
        mod = ob.modifiers.get("Outline") or ob.modifiers.new("Outline", "SOLIDIFY")
        mod.thickness = width
        mod.offset = 1.0
        mod.use_flip_normals = True
        mod.use_rim = False
        mod.material_offset = len(ob.data.materials) - 1
        mod.show_render = True


def remove_outlines(names):
    for n in names:
        ob = bpy.data.objects.get(n)
        if ob is None or ob.type != "MESH":
            continue
        mod = ob.modifiers.get("Outline")
        if mod:
            ob.modifiers.remove(mod)
        idx = [i for i, m in enumerate(ob.data.materials) if m and m.name == "M_Vela_Outline"]
        for i in reversed(idx):
            ob.data.materials.pop(index=i)


# =============================================================================
# Предпросмотр: камеры, геройская поза, рендеры
# =============================================================================

CHAR_OBJECTS = ["Body", "Head", "Hair", "Outfit", "Boots", "Gloves", "Accessories", "Scarf"]
WEAPON_OBJECTS = ["CannonBody", "CannonCore", "CannonDetails", "Banner"]


def reset_pose(arm):
    for pb in arm.pose.bones:
        for c in list(pb.constraints):
            pb.constraints.remove(c)
        pb.rotation_mode = "QUATERNION"
        pb.rotation_quaternion = (1, 0, 0, 0)
        pb.rotation_euler = (0, 0, 0)
        pb.location = (0, 0, 0)
        pb.scale = (1, 1, 1)
    bpy.context.view_layer.update()


def camera(name, loc, rot_deg, ortho_scale, col):
    cam = bpy.data.objects.get(name)
    if cam is None:
        cam = bpy.data.objects.new(name, bpy.data.cameras.new(name))
        col.objects.link(cam)
    cam.data.type = "ORTHO"
    cam.data.ortho_scale = ortho_scale
    cam.location = loc
    cam.rotation_euler = Euler([math.radians(a) for a in rot_deg])
    return cam


def look_at_rot(loc, target):
    d = (Vector(target) - Vector(loc)).normalized()
    q = d.to_track_quat("-Z", "Y")
    return [math.degrees(a) for a in q.to_euler()]


def setup_cameras():
    col = collection("Vela/Cameras")
    cz = 0.77
    cams = {
        "Cam_Front": ((0, -4, cz), (90, 0, 0), 1.75),
        "Cam_Back": ((0, 4, cz), (90, 0, 180), 1.75),
        "Cam_Left": ((4, 0, cz), (90, 0, 90), 1.75),
        "Cam_Right": ((-4, 0, cz), (90, 0, -90), 1.75),
        "Cam_Face": ((0, -3, 1.32), (90, 0, 0), 0.5),
    }
    out = {}
    for n, (loc, rot, sc) in cams.items():
        out[n] = camera(n, loc, rot, sc, col)
    tq = Vector((2.0, -3.6, 1.9))
    out["Cam_ThreeQuarter"] = camera("Cam_ThreeQuarter", tq, look_at_rot(tq, (0, 0, 0.85)), 2.0, col)
    wl = CANNON_LOC + Vector((3.0, -1.2, 0.9))
    out["Cam_Weapon"] = camera("Cam_Weapon", wl, look_at_rot(wl, CANNON_LOC + Vector((0, -0.25, 0.2))), 1.9, col)
    return out


def setup_studio():
    sc = bpy.context.scene
    w = sc.world or bpy.data.worlds.new("World"); sc.world = w
    w.use_nodes = True
    bg = next(n for n in w.node_tree.nodes if n.type == "BACKGROUND")
    bg.inputs[0].default_value = (0.62, 0.62, 0.64, 1)
    bg.inputs[1].default_value = 0.6
    col = collection("Vela/Lighting")
    sun = bpy.data.objects.get("Key_Sun")
    if sun is None:
        sun = bpy.data.objects.new("Key_Sun", bpy.data.lights.new("Key_Sun", "SUN"))
        col.objects.link(sun)
    sun.data.energy = 3.0
    sun.data.angle = 0.2
    sun.rotation_euler = (math.radians(50), 0, math.radians(-35))
    sc.view_settings.view_transform = "Standard"
    sc.render.resolution_x = sc.render.resolution_y = 1024
    sc.render.film_transparent = False
    try:
        sc.eevee.taa_render_samples = 32
    except AttributeError:
        pass


def hide(names, state):
    for n in names:
        o = bpy.data.objects.get(n)
        if o:
            o.hide_render = state
            o.hide_viewport = state


def render(cam, filename):
    sc = bpy.context.scene
    sc.camera = cam
    sc.render.filepath = os.path.join(PREVIEW_DIR, filename)
    sc.render.image_settings.file_format = "PNG"
    bpy.ops.render.render(write_still=True)


def hero_pose(arm):
    """Пушка на правом плече, правая рука на рукоятке (IK), левая — на бедре."""
    grip_obj = bpy.data.objects["WeaponGrip"]
    # дуло вперёд-вправо и вверх, задний торец уходит за спину над правым плечом
    grip_obj.rotation_euler = (math.radians(-24), 0, math.radians(-38))
    bpy.context.view_layer.update()
    # опираем низ корпуса на правое плечо: точка корпуса над рукояткой → над плечом
    seat_local = Vector((0.0, -0.05, CANNON_BZ - 0.125))
    shoulder_top = Vector((-0.17, 0.02, 1.1))
    grip_obj.location = shoulder_top - grip_obj.rotation_euler.to_matrix() @ seat_local
    col = collection("Vela/Preview_Helpers")

    def target(name, loc):
        e = bpy.data.objects.get(name) or bpy.data.objects.new(name, None)
        if e.name not in col.objects:
            col.objects.link(e)
        e.location = loc
        return e

    bpy.context.view_layer.update()
    hand_r = target("IK_Hand_R", grip_obj.matrix_world.translation)
    pole_r = target("Pole_R", (-0.45, 0.1, 0.8))
    for side, t, p in (("R", hand_r, pole_r),):
        ik = arm.pose.bones[f"LowerArm_{side}"].constraints.new("IK")
        ik.target = t
        ik.pole_target = p
        ik.chain_count = 2
        ik.pole_angle = math.radians(-90)
    pb = arm.pose.bones
    for n, e in [("UpperLeg_L", (0, 6, 4)), ("UpperLeg_R", (0, -6, -4)), ("Head", (-6, -10, 0)), ("Spine", (0, -4, 0)),
                 ("UpperArm_L", (0, 0, 0)), ("LowerArm_L", (0, 0, 0))]:
        pb[n].rotation_mode = "XYZ"
        pb[n].rotation_euler = Euler([math.radians(a) for a in e])
    bpy.context.view_layer.update()


def wire_overlay(names, on):
    wm = bpy.data.materials.get("M_Wire") or toon_material("M_Wire", color=hexc("#1E1A1C"), rim=0.0)
    for n in names:
        o = bpy.data.objects.get(n)
        if o is None or o.type != "MESH":
            continue
        if on:
            if wm.name not in [m.name for m in o.data.materials if m]:
                o.data.materials.append(wm)
            mod = o.modifiers.new("WirePreview", "WIREFRAME")
            mod.thickness = 0.0012
            mod.use_replace = False
            mod.material_offset = len(o.data.materials) - 1
        else:
            mod = o.modifiers.get("WirePreview")
            if mod:
                o.modifiers.remove(mod)
            idx = [i for i, m in enumerate(o.data.materials) if m and m.name == "M_Wire"]
            for i in reversed(idx):
                o.data.materials.pop(index=i)


def stage_preview():
    os.makedirs(PREVIEW_DIR, exist_ok=True)
    setup_studio()
    cams = setup_cameras()
    arm = bpy.data.objects["Armature"]
    arm.hide_render = True
    reset_pose(arm)
    grip = bpy.data.objects["WeaponGrip"]
    grip.location = CANNON_LOC
    grip.rotation_euler = (0, 0, 0)
    add_outlines(CHAR_OBJECTS + WEAPON_OBJECTS)

    hide(WEAPON_OBJECTS, True)
    render(cams["Cam_Front"], "Front.png")
    render(cams["Cam_Back"], "Back.png")
    render(cams["Cam_Left"], "Left.png")
    render(cams["Cam_Right"], "Right.png")
    render(cams["Cam_Face"], "Face.png")

    remove_outlines(CHAR_OBJECTS)
    wire_overlay(CHAR_OBJECTS, True)
    render(cams["Cam_Front"], "Wireframe.png")
    wire_overlay(CHAR_OBJECTS, False)
    add_outlines(CHAR_OBJECTS)

    hide(WEAPON_OBJECTS, False)
    hide(CHAR_OBJECTS, True)
    render(cams["Cam_Weapon"], "Weapon.png")
    hide(CHAR_OBJECTS, False)

    hero_pose(arm)
    render(cams["Cam_ThreeQuarter"], "HeroPose.png")



# =============================================================================
# Экспорт в FBX (+ копия в проект Unity)
# =============================================================================

UNITY_ASSETS = os.path.abspath(os.path.join(ROOT, "..", "..", "..", "Assets", "_Project", "Isatay"))
UNITY_CHAR_DIR = os.path.join(UNITY_ASSETS, "Art", "Characters", "Vela")


def _tris(ob):
    ev = ob.evaluated_get(bpy.context.evaluated_depsgraph_get())
    me = ev.to_mesh()
    n = sum(len(p.vertices) - 2 for p in me.polygons)
    ev.to_mesh_clear()
    return n


def _select(objs):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.hide_viewport = False
        o.hide_set(False)
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]


def stage_export():
    import shutil
    os.makedirs(EXPORT_DIR, exist_ok=True)
    arm = bpy.data.objects["Armature"]
    reset_pose(arm)
    remove_outlines(CHAR_OBJECTS + WEAPON_OBJECTS)
    hide(CHAR_OBJECTS + WEAPON_OBJECTS, False)
    arm.hide_render = False

    common = dict(apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
                  use_mesh_modifiers=True, mesh_smooth_type="OFF", use_tspace=False, add_leaf_bones=False,
                  bake_anim=False, path_mode="AUTO", embed_textures=False)

    char_objs = [arm] + [bpy.data.objects[n] for n in CHAR_OBJECTS]
    _select(char_objs)
    char_path = os.path.join(EXPORT_DIR, "SM_Vela.fbx")
    bpy.ops.export_scene.fbx(filepath=char_path, use_selection=True, object_types={"ARMATURE", "MESH"},
                             primary_bone_axis="Y", secondary_bone_axis="X", use_armature_deform_only=False,
                             armature_nodetype="NULL", **common)

    grip = bpy.data.objects["WeaponGrip"]
    saved = (grip.location.copy(), grip.rotation_euler.copy())
    grip.location = (0, 0, 0); grip.rotation_euler = (0, 0, 0)
    bpy.context.view_layer.update()
    weapon = [grip] + list(grip.children)
    _select(weapon)
    cannon_path = os.path.join(EXPORT_DIR, "SM_ArcaneCannon.fbx")
    bpy.ops.export_scene.fbx(filepath=cannon_path, use_selection=True, object_types={"EMPTY", "MESH"}, **common)
    grip.location, grip.rotation_euler = saved

    char_tris = sum(_tris(bpy.data.objects[n]) for n in CHAR_OBJECTS)
    weapon_tris = sum(_tris(bpy.data.objects[n]) for n in WEAPON_OBJECTS)
    print(f"[Vela] персонаж: {char_tris} треугольников, пушка: {weapon_tris}")

    # копия в Unity
    os.makedirs(os.path.join(UNITY_CHAR_DIR, "Models"), exist_ok=True)
    os.makedirs(os.path.join(UNITY_CHAR_DIR, "Textures"), exist_ok=True)
    for f in (char_path, cannon_path):
        shutil.copy2(f, os.path.join(UNITY_CHAR_DIR, "Models", os.path.basename(f)))
    for f in os.listdir(TEX_DIR):
        if f.endswith(".png"):
            shutil.copy2(os.path.join(TEX_DIR, f), os.path.join(UNITY_CHAR_DIR, "Textures", f))
    return char_tris, weapon_tris


# =============================================================================
# Запуск
# =============================================================================

def main(stages=None):
    stages = stages or ["character", "cannon", "rig", "preview", "export"]
    funcs = {"character": stage_character, "cannon": stage_cannon, "rig": stage_rig,
             "preview": stage_preview}
    if "stage_export" in globals():
        funcs["export"] = stage_export
    for st in stages:
        print(f"[Vela] stage: {st}")
        funcs[st]()
    os.makedirs(os.path.dirname(BLEND_PATH), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_PATH)


if __name__ == "__main__":
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    st = None
    if "--stages" in argv:
        st = argv[argv.index("--stages") + 1].split(",")
    main(st)
