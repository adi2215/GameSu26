"""
Vela — анимации (Blender 4.x / 5.x).

Запуск после BuildVela.py (нужен готовый Vela.blend со скелетом):
    blender --background Blender/Vela.blend --python Scripts/AnimateVela.py

Что делает:
  1. Риг управления поверх скелета Humanoid (кости CTRL_*, не деформирующие):
       - IK ног на CTRL_Foot_L/R + полюса коленей, стопа копирует вращение контроллера;
       - пушка на правом плече: CTRL_Cannon (дочерняя к Chest) → CTRL_HandR → IK + Copy Rotation правой руки;
       - маркеры WeaponSocket / WeaponSocket_Aim / WeaponSocket_Up: по ним Unity ставит пушку в руку
         точно так же, как она стоит здесь (без угадывания осей костей после FBX).
  2. Клипы (30 fps): Idle, Walk, Run, Jump_Start, Jump_Air, Jump_Land, Shoot. Ходьба/бег на месте.
  3. Экспорт: SM_Vela.fbx (модель, bind pose) и A_Vela_Anims.fbx (все клипы), копия в Unity.
  4. Превью: Preview/Anim_<Clip>.png — раскадровка каждого клипа.
"""
import math
import os
import sys

import bpy
from mathutils import Matrix, Quaternion, Vector

_here = os.path.dirname(os.path.abspath(globals().get("__file__", "")) or ".")
if "stage_export" not in globals():   # запуск отдельно: подтягиваем BuildVela (пути, палитра, хелперы)
    _b = {"__name__": "vela_build", "__file__": os.path.join(_here, "BuildVela.py"),
          "VELA_ROOT": globals().get("VELA_ROOT", os.path.dirname(_here))}
    exec(compile(open(os.path.join(_here, "BuildVela.py")).read(), "BuildVela.py", "exec"), _b)
    for _k, _v in _b.items():
        if not _k.startswith("__"):
            globals().setdefault(_k, _v)

FPS = 30
ANIM_FBX = "A_Vela_Anims.fbx"

# Как пушка лежит на плече (в координатах персонажа: вперёд = -Y, влево = +X, вверх = +Z)
CARRY_GRIP = Vector((-0.2, -0.13, 0.94))   # рукоятка у правого плеча, чуть впереди
CARRY_PITCH = -14.0                          # дуло вверх
CARRY_ROLL = -14.0                           # верх пушки наклонён наружу, от головы
CARRY_YAW = 4.0                              # дуло чуть внутрь

CTRL = ("CTRL_Cannon", "CTRL_HandR", "CTRL_Elbow_R", "CTRL_Foot_L", "CTRL_Foot_R", "CTRL_Knee_L", "CTRL_Knee_R")
MARKERS = ("WeaponSocket_Aim", "WeaponSocket_Up")


def _deg(a):
    return math.radians(a)


def carry_matrix():
    rot = (Matrix.Rotation(_deg(CARRY_YAW), 3, "Z") @ Matrix.Rotation(_deg(CARRY_PITCH), 3, "X")
           @ Matrix.Rotation(_deg(CARRY_ROLL), 3, "Y"))
    return Matrix.Translation(CARRY_GRIP) @ rot.to_4x4()


def _edit(arm):
    bpy.context.view_layer.objects.active = arm
    for o in bpy.context.selected_objects:
        o.select_set(False)
    arm.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    return arm.data.edit_bones


def _object_mode():
    bpy.ops.object.mode_set(mode="OBJECT")
    bpy.context.view_layer.update()


def _calibrate_pole(arm, bone, error, step=5):
    c = arm.pose.bones[bone].constraints["IK"]
    best = None
    for a in range(-180, 180, step):
        c.pole_angle = _deg(a)
        bpy.context.view_layer.update()
        e = error()
        if best is None or e < best[0]:
            best = (e, a)
    c.pole_angle = _deg(best[1])
    bpy.context.view_layer.update()
    return best


def setup_controls(arm):
    """Строит CTRL-кости, констрейнты и маркеры оружия. Повторный вызов пересобирает всё."""
    reset_pose(arm)
    arm.animation_data_clear()

    # --- убрать прошлую версию рига и вернуть сокет к исходному виду
    eb = _edit(arm)
    for n in CTRL + MARKERS:
        if n in eb:
            eb.remove(eb[n])
    _object_mode()
    for n in ("IK_Hand_R", "IK_Hand_L", "Pole_R", "Pole_L", "_TmpTarget", "_TmpPole"):
        o = bpy.data.objects.get(n)
        if o:
            bpy.data.objects.remove(o, do_unlink=True)

    pb = arm.pose.bones
    D = carry_matrix()
    grip = D.translation.copy()

    # --- 1. естественная поза правой руки на рукоятке: IK по позиции, кисть продолжает предплечье
    col = collection("Vela/Rig")

    def empty(name, loc):
        e = bpy.data.objects.new(name, None)
        col.objects.link(e)
        e.location = loc
        return e

    shoulder = pb["UpperArm_R"].head.copy()
    pole_pos = shoulder + Vector((-0.3, 0.12, -0.28))
    tgt, pole = empty("_TmpTarget", grip), empty("_TmpPole", pole_pos)
    ik = pb["LowerArm_R"].constraints.new("IK")
    ik.name = "IK"
    ik.target, ik.pole_target, ik.chain_count = tgt, pole, 2
    sock_off = arm.data.bones["WeaponSocket"].head_local - arm.data.bones["Hand_R"].head_local
    for _ in range(6):   # запястье = рукоятка − смещение ладони (зависит от ориентации кисти)
        hand_rest_rot = arm.data.bones["Hand_R"].matrix_local.to_3x3()
        hand_pose_rot = pb["Hand_R"].matrix.to_3x3()
        off = hand_pose_rot @ hand_rest_rot.inverted() @ sock_off
        tgt.location = grip - off
        _calibrate_pole(arm, "LowerArm_R", lambda: (pb["LowerArm_R"].head - pole_pos).length, step=10)
    elbow_angle = math.degrees(ik.pole_angle)
    H_carry = pb["Hand_R"].matrix.copy()
    wrist_err = (pb["LowerArm_R"].tail - tgt.location).length
    pb["LowerArm_R"].constraints.remove(ik)
    for o in (tgt, pole):
        bpy.data.objects.remove(o, do_unlink=True)
    bpy.context.view_layer.update()

    # --- 2. кости управления и маркеры
    eb = _edit(arm)
    H_rest = eb["Hand_R"].matrix.copy()
    for n in ("Root", "WeaponSocket"):
        eb[n].use_deform = True     # экспорт только деформирующих костей: CTRL_* не попадут в FBX

    def bone(name, parent, head=None, tail=None, roll=0.0, matrix=None, length=0.08):
        b = eb.new(name)
        if matrix is not None:
            b.head, b.tail = (0, 0, 0), (0, length, 0)
            b.matrix = matrix
        else:
            b.head, b.tail, b.roll = Vector(head), Vector(tail), roll
        b.parent = eb[parent] if parent else None
        b.use_deform = False
        return b

    bone("CTRL_Cannon", "Chest", matrix=D, length=0.12)
    bone("CTRL_HandR", "CTRL_Cannon", matrix=H_carry, length=0.08)
    bone("CTRL_Elbow_R", "Chest", head=pole_pos, tail=pole_pos + Vector((0, 0, 0.05)))
    for side, s in (("L", 1), ("R", -1)):
        f = eb[f"Foot_{side}"]
        bone(f"CTRL_Foot_{side}", "Root", head=f.head.copy(), tail=f.tail.copy(), roll=f.roll)
        knee = eb[f"LowerLeg_{side}"].head.copy() + Vector((0.02 * s, -0.4, 0))
        bone(f"CTRL_Knee_{side}", f"CTRL_Foot_{side}", head=knee, tail=knee + Vector((0, 0, 0.05)))

    # сокет: в покое кисть стоит иначе, чем на рукоятке → пересчитываем точки через H_rest · H_carry⁻¹
    to_rest = H_rest @ H_carry.inverted()
    Drot = D.to_3x3()
    aim_dir = Drot @ Vector((0, -1, 0))     # ствол — локальная −Y пушки
    up_dir = Drot @ Vector((0, 0, 1))
    p_grip = to_rest @ grip
    p_aim = to_rest @ (grip + aim_dir * 0.1)
    p_up = to_rest @ (grip + up_dir * 0.1)
    s = eb["WeaponSocket"]
    s.head, s.tail = p_grip, p_aim
    s.align_roll(p_up - p_grip)
    for name, p in (("WeaponSocket_Aim", p_aim), ("WeaponSocket_Up", p_up)):
        m = eb.new(name)
        m.head, m.tail = p, p + (p - p_grip).normalized() * 0.03
        m.parent = s
        m.use_deform = True
    _object_mode()

    # --- 3. констрейнты
    def ik_c(bone_name, target, pole_bone, angle):
        c = pb[bone_name].constraints.new("IK")
        c.name = "IK"
        c.target, c.subtarget = arm, target
        c.pole_target, c.pole_subtarget = arm, pole_bone
        c.chain_count = 2
        c.pole_angle = _deg(angle)
        return c

    def copy_rot(bone_name, target):
        c = pb[bone_name].constraints.new("COPY_ROTATION")
        c.name = "CopyRot"
        c.target, c.subtarget = arm, target
        c.target_space = c.owner_space = "WORLD"
        return c

    ik_c("LowerArm_R", "CTRL_HandR", "CTRL_Elbow_R", elbow_angle)
    copy_rot("Hand_R", "CTRL_HandR")
    leg_angles = {}
    for side in "LR":
        ik_c(f"LowerLeg_{side}", f"CTRL_Foot_{side}", f"CTRL_Knee_{side}", 0)
        copy_rot(f"Foot_{side}", f"CTRL_Foot_{side}")
        rest_x = arm.data.bones[f"UpperLeg_{side}"].matrix_local.col[0].to_3d()
        knee_rest = arm.data.bones[f"LowerLeg_{side}"].head_local.copy()
        pb["Hips"].location = (arm.data.bones["Hips"].matrix_local.to_3x3().inverted() @ Vector((0, 0, -0.06)))

        def err():
            x = pb[f"UpperLeg_{side}"].matrix.col[0].to_3d()
            knee = pb[f"LowerLeg_{side}"].head
            return (1 - x.dot(rest_x)) + (5.0 if knee.y > knee_rest.y else 0.0)

        leg_angles[side] = _calibrate_pole(arm, f"LowerLeg_{side}", err)
        pb["Hips"].location = (0, 0, 0)
    for b in pb:
        b.rotation_mode = "QUATERNION"
    bpy.context.view_layer.update()

    # --- 4. пушка в сцене следует за сокетом (как в Unity)
    gobj = bpy.data.objects["WeaponGrip"]
    gobj.parent = None
    gobj.matrix_world = arm.matrix_world @ D
    bpy.context.view_layer.update()
    mw = gobj.matrix_world.copy()
    gobj.parent, gobj.parent_type, gobj.parent_bone = arm, "BONE", "WeaponSocket"
    gobj.matrix_world = mw
    bpy.context.view_layer.update()

    hand_err = (pb["Hand_R"].matrix.translation - H_carry.translation).length
    print(f"[Vela anim] wrist err {wrist_err:.4f}, hand err {hand_err:.4f}, elbow pole {elbow_angle:.0f}°, "
          f"legs {leg_angles}")
    return D


# =============================================================================
# Клипы
# =============================================================================
# Спецификация позы: {кость: {"loc": (dx, dy, dz) в осях персонажа, "rot": [(ось 'X'/'Y'/'Z', градусы), ...]}}
# Вращения задаются вокруг осей персонажа (X — влево, Y — назад, Z — вверх) и переводятся в локальные оси кости.
#   X+: наклон вперёд (корпус/голова), нога/рука назад;   Z+: поворот влево;   Y+: левая рука вниз.

KEYED = ["Hips", "Spine", "Chest", "Neck", "Head", "HairTail_01", "HairTail_02",
         "Scarf_01", "Scarf_02", "Scarf_03", "Shoulder_L", "UpperArm_L", "LowerArm_L", "Hand_L",
         "Toes_L", "Toes_R", "CTRL_Cannon", "CTRL_Foot_L", "CTRL_Foot_R"]
AXES = {"X": Vector((1, 0, 0)), "Y": Vector((0, 1, 0)), "Z": Vector((0, 0, 1))}


def sn(x):
    return math.sin(2 * math.pi * x)


def cs(x):
    return math.cos(2 * math.pi * x)


def smooth(e0, e1, x):
    t = max(0.0, min(1.0, (x - e0) / (e1 - e0))) if e1 != e0 else float(x >= e1)
    return t * t * (3 - 2 * t)


def lerp(a, b, t):
    return a + (b - a) * t


def P(spec, bone, loc=None, **rot):
    """Добавить в позу: смещение и/или вращения (X=.., Y=.., Z=..) — суммируются с уже заданными."""
    e = spec.setdefault(bone, {"loc": Vector(), "rot": []})
    if loc is not None:
        e["loc"] = e["loc"] + Vector(loc)
    for ax, ang in rot.items():
        if abs(ang) > 1e-6:
            e["rot"].append((ax, ang))
    return spec


def apply_pose(arm, spec, frame=None):
    pb = arm.pose.bones
    for name in KEYED:
        b = pb[name]
        rest = arm.data.bones[name].matrix_local.to_3x3()
        inv = rest.inverted()
        e = spec.get(name, {"loc": Vector(), "rot": []})
        q = Quaternion()
        for ax, ang in e["rot"]:
            q = q @ Quaternion((inv @ AXES[ax]).normalized(), _deg(ang))
        b.rotation_quaternion = q
        b.location = inv @ e["loc"]
        if frame is not None:
            b.keyframe_insert("rotation_quaternion", frame=frame, group=name)
            b.keyframe_insert("location", frame=frame, group=name)


# стопа: голеностоп в (0, 0.005, 0.11) от пола, носок (подушечка) смещён на (0, -0.095, -0.07)
BALL = Vector((0, -0.095, -0.07))


def foot_roll(pitch):
    """Подъём на носок: вращаем вокруг голеностопа и сдвигаем так, чтобы подушечка стояла на месте."""
    if pitch <= 0:
        return Vector()
    r = Matrix.Rotation(_deg(pitch), 3, "X") @ BALL
    return BALL - r


def foot_cycle(p, stride, stance, lift, kick=0.0):
    """Нога на цикле p∈[0,1): опора (стопа едет назад по полу) → перенос (дуга вперёд).
    Возвращает (смещение, наклон стопы, сгиб пальцев)."""
    p %= 1.0
    if p < stance:
        t = p / stance
        y = -stride / 2 + stride * t
        pitch = -12 * (1 - smooth(0, 0.18, t)) + 24 * smooth(0.65, 1.0, t)
        z = 0.0
    else:
        t = (p - stance) / (1 - stance)
        y = stride / 2 - stride * smooth(0.05, 0.95, t) + kick * math.sin(math.pi * min(1, t * 1.6))
        z = lift * math.sin(math.pi * t) ** 0.9
        pitch = lerp(24, -12, smooth(0.0, 0.85, t))
    off = Vector((0, y, z)) + foot_roll(pitch)
    toes = -pitch * 0.8 if (pitch > 0 and p < stance) else 0.0
    return off, pitch, toes


def secondary(spec, p, amp=1.0, freq=1, lift=0.0, side=0.0):
    """Хвост волос и шарф: качание с запаздыванием по фазе."""
    P(spec, "HairTail_01", X=-lift * 0.6 + 4 * amp * sn(freq * p - 0.12), Z=5 * amp * sn(p - 0.1) + side)
    P(spec, "HairTail_02", X=-lift * 0.4 + 6 * amp * sn(freq * p - 0.25), Z=7 * amp * sn(p - 0.22) + side * 1.4)
    for i, n in enumerate(("Scarf_01", "Scarf_02", "Scarf_03")):
        P(spec, n, X=-lift * (0.3 + 0.2 * i) + (2 + 2 * i) * amp * sn(freq * p - 0.1 * (i + 1)),
          Y=(1 + i) * amp * sn(p - 0.15 * (i + 1)))
    return spec


def base_stance(spec, crouch=0.012):
    P(spec, "Hips", loc=(0, 0, -crouch))
    P(spec, "CTRL_Foot_L", loc=(0.012, 0, 0), Z=6)
    P(spec, "CTRL_Foot_R", loc=(-0.012, 0, 0), Z=-6)
    P(spec, "UpperArm_L", Y=10)
    P(spec, "LowerArm_L", X=-12)
    return spec


def pose_idle(p):
    s = base_stance({})
    P(s, "Hips", loc=(0, 0, -0.004 * (1 - cs(p)) * 0.5), Z=1.5 * sn(p))
    P(s, "Spine", X=1.0 * sn(p - 0.05))
    P(s, "Chest", X=-1.8 * sn(p))                 # дыхание
    P(s, "Neck", X=0.8 * sn(p + 0.1))
    P(s, "Head", X=1.2 * sn(p + 0.25), Z=2.0 * sn(p + 0.4))
    P(s, "UpperArm_L", Y=2.5 * sn(p - 0.1), X=2 * sn(p + 0.2))
    P(s, "LowerArm_L", X=-3 * (0.5 - 0.5 * cs(p - 0.15)))
    P(s, "CTRL_Cannon", loc=(0, 0, 0.004 * sn(p - 0.15)), X=0.8 * sn(p - 0.2))
    return secondary(s, p, amp=0.6)


def pose_locomotion(p, run):
    if run:
        stride, stance, lift, kick = 0.54, 0.38, 0.16, 0.06
        crouch, bob, lean = 0.075, 0.022, 9
        arm_sw, elbow, yaw = 30, -55, 9
    else:
        stride, stance, lift, kick = 0.42, 0.6, 0.075, 0.0
        crouch, bob, lean = 0.042, 0.012, 3.5
        arm_sw, elbow, yaw = 16, -14, 6
    s = {}
    for side, ph in (("L", p), ("R", p + 0.5)):
        off, pitch, toes = foot_cycle(ph, stride, stance, lift, kick)
        P(s, f"CTRL_Foot_{side}", loc=off, X=pitch)
        P(s, f"Toes_{side}", X=toes)
    low = stance * 0.5 if run else 0.1          # самая низкая точка — середина опоры
    P(s, "Hips", loc=(0, 0, -crouch - bob * cs(2 * (p - low))), Z=-yaw * cs(p), Y=2.5 * sn(p) * (1 if run else 0.6))
    P(s, "Spine", X=lean * 0.6, Z=yaw * 0.5 * cs(p))
    P(s, "Chest", X=lean * 0.4 + 1.5 * cs(2 * (p - low)), Z=yaw * 0.6 * cs(p))
    P(s, "Head", X=-lean * 0.8 - 1.5 * cs(2 * (p - low)), Z=yaw * 0.4 * cs(p))
    # левая рука — в противофазе с левой ногой
    P(s, "UpperArm_L", X=arm_sw * cs(p), Y=12)
    P(s, "LowerArm_L", X=elbow - 10 * max(0.0, -cs(p)))
    P(s, "CTRL_Cannon", loc=(0, 0, 0.008 * cs(2 * (p - low - 0.08))), X=(2.5 if run else 1.2) * cs(2 * (p - low - 0.1)))
    return secondary(s, p, amp=1.6 if run else 1.0, freq=2, lift=14 if run else 4, side=0)


def pose_jump_start(f, n):
    t = f / n
    crouch = math.sin(math.pi * smooth(0, 0.75, t)) * 0.09 * (1 - smooth(0.5, 1, t))
    ext = smooth(0.45, 1.0, t)
    s = base_stance({}, crouch=0.012 * (1 - ext))
    P(s, "Hips", loc=(0, 0, -crouch + 0.02 * ext))
    P(s, "Spine", X=10 * crouch / 0.09 - 4 * ext)
    P(s, "Head", X=-6 * crouch / 0.09)
    for side in "LR":
        pitch = 28 * ext
        P(s, f"CTRL_Foot_{side}", loc=Vector((0, 0, 0.05 * ext)) + foot_roll(pitch), X=pitch)
    P(s, "UpperArm_L", X=25 * crouch / 0.09 - 30 * ext, Y=-15 * ext)
    P(s, "CTRL_Cannon", loc=(0, 0, -0.03 * crouch / 0.09))
    return secondary(s, 0, amp=0, lift=-10 * crouch / 0.09 + 14 * ext)


def pose_jump_air(p):
    s = {}
    P(s, "Hips", loc=(0, 0, 0.0), X=5)
    P(s, "CTRL_Foot_L", loc=(0.01, -0.07, 0.17 + 0.012 * sn(p)), X=18)
    P(s, "CTRL_Foot_R", loc=(-0.01, 0.07, 0.1 + 0.012 * sn(p + 0.3)), X=28)
    P(s, "Spine", X=1.5 * sn(p))
    P(s, "Head", X=-5)
    P(s, "UpperArm_L", X=-25 + 4 * sn(p), Y=-22)
    P(s, "LowerArm_L", X=-25)
    P(s, "CTRL_Cannon", loc=(0, 0, 0.01), X=2)
    return secondary(s, p, amp=0.8, lift=18)


def pose_jump_land(f, n):
    t = f / n
    hit = math.sin(math.pi * smooth(0.0, 0.6, t)) * (1 - smooth(0.3, 1.0, t)) + (1 - smooth(0, 0.15, t)) * 0.3
    rec = smooth(0.25, 1.0, t)
    s = base_stance({}, crouch=0.012)
    P(s, "Hips", loc=(0, 0, -0.1 * hit))
    P(s, "Spine", X=12 * hit)
    P(s, "Head", X=-8 * hit)
    P(s, "UpperArm_L", X=-20 * hit, Y=-18 * hit)
    P(s, "LowerArm_L", X=-15 * hit)
    P(s, "CTRL_Cannon", loc=(0, 0, -0.035 * hit), X=4 * hit)
    # к концу клипа поза совпадает с Idle(0)
    idle0 = pose_idle(0.0)
    for k in ("HairTail_01", "HairTail_02", "Scarf_01", "Scarf_02", "Scarf_03"):
        s.pop(k, None)
    secondary(s, 0, amp=0, lift=-16 * hit * (1 - rec))
    _blend_into(s, idle0, rec)
    return s


def pose_shoot(f, n):
    t = f / n
    r = smooth(0, 0.12, t) * (1 - smooth(0.12, 1.0, t)) ** 1.6     # резкий удар, плавный возврат
    s = pose_idle(0.0)
    P(s, "CTRL_Cannon", loc=(0, 0.06 * r, 0.012 * r), X=-4 * r)
    P(s, "Chest", X=-3.5 * r, Z=3 * r)
    P(s, "Spine", X=-1.5 * r)
    P(s, "Head", X=3 * r, Z=-2 * r)
    P(s, "Hips", loc=(0, 0.012 * r, -0.012 * r))
    P(s, "UpperArm_L", X=-8 * r, Y=-6 * r)
    P(s, "HairTail_01", X=-8 * r)
    P(s, "HairTail_02", X=-10 * r)
    P(s, "Scarf_02", X=-5 * r)
    P(s, "Scarf_03", X=-8 * r)
    return s


def _blend_into(spec, target, t):
    """Плавно уводит spec в target (умножаем вращения на (1-t), добавляем target·t)."""
    for name in set(spec) | set(target):
        a = spec.get(name, {"loc": Vector(), "rot": []})
        b = target.get(name, {"loc": Vector(), "rot": []})
        spec[name] = {"loc": a["loc"] * (1 - t) + b["loc"] * t,
                      "rot": [(ax, v * (1 - t)) for ax, v in a["rot"]] + [(ax, v * t) for ax, v in b["rot"]]}


# имя: (кадров, зациклен, функция(кадр, n) -> поза)
CLIPS = {
    "Idle": (60, True, lambda f, n: pose_idle(f / n)),
    "Walk": (24, True, lambda f, n: pose_locomotion(f / n, run=False)),
    "Run": (16, True, lambda f, n: pose_locomotion(f / n, run=True)),
    "Jump_Start": (7, False, pose_jump_start),
    "Jump_Air": (20, True, lambda f, n: pose_jump_air(f / n)),
    "Jump_Land": (12, False, pose_jump_land),
    "Shoot": (14, False, pose_shoot),
}
# собственная скорость клипов (м/с) — для blend tree в Unity
CLIP_SPEED = {"Walk": 0.42 / (0.6 * 24 / FPS), "Run": 0.54 / (0.38 * 16 / FPS)}


def _set_action(arm, action):
    ad = arm.animation_data or arm.animation_data_create()
    ad.action = action
    if hasattr(ad, "action_slot") and getattr(action, "slots", None) and len(action.slots):
        ad.action_slot = action.slots[0]


def build_clips(arm):
    sc = bpy.context.scene
    sc.render.fps = FPS
    actions = []
    for name, (n, loop, fn) in CLIPS.items():
        act_name = f"Vela_{name}"
        old = bpy.data.actions.get(act_name)
        if old:
            bpy.data.actions.remove(old)
        act = bpy.data.actions.new(act_name)
        act.use_fake_user = True
        _set_action(arm, act)
        for f in range(n + 1):
            apply_pose(arm, fn(f, n), frame=f)
        act.use_frame_range = True
        act.frame_start, act.frame_end = 0, n
        act.use_cyclic = loop
        actions.append(act)
    _set_action(arm, actions[0])
    sc.frame_start, sc.frame_end = 0, CLIPS["Idle"][0]
    print(f"[Vela anim] clips: {', '.join(a.name for a in actions)}; speeds {CLIP_SPEED}")
    return actions


def play(arm, clip, frame):
    _set_action(arm, bpy.data.actions[f"Vela_{clip}"])
    bpy.context.scene.frame_set(frame)


# =============================================================================
# Превью: раскадровка клипа (сбоку и в три четверти)
# =============================================================================

def contact_sheet(arm, clip, cams=("Cam_Left", "Cam_ThreeQuarter"), count=6, size=280, out=None):
    import numpy as np
    sc = bpy.context.scene
    n = CLIPS[clip][0]
    frames = [round(i * n / count) for i in range(count)] if CLIPS[clip][1] else \
             [round(i * n / (count - 1)) for i in range(count)]
    r = sc.render
    saved = (r.resolution_x, r.resolution_y, r.resolution_percentage, r.filepath, sc.camera, sc.frame_current)
    r.resolution_x = r.resolution_y = size
    r.resolution_percentage = 100
    tmp = os.path.join(bpy.app.tempdir or "/tmp", "vela_cs.png")
    sheet = np.zeros((size * len(cams), size * count, 4), dtype=np.float32)
    for ci, cam in enumerate(cams):
        sc.camera = bpy.data.objects[cam]
        for fi, f in enumerate(frames):
            play(arm, clip, f)
            r.filepath = tmp
            bpy.ops.render.render(write_still=True)
            img = bpy.data.images.load(tmp, check_existing=False)
            px = np.array(img.pixels[:], dtype=np.float32).reshape(size, size, 4)
            bpy.data.images.remove(img)
            y0 = (len(cams) - 1 - ci) * size
            sheet[y0:y0 + size, fi * size:(fi + 1) * size] = px
    out = out or os.path.join(PREVIEW_DIR, f"Anim_{clip}.png")
    im = bpy.data.images.new("_vela_sheet", sheet.shape[1], sheet.shape[0], alpha=True)
    im.pixels = sheet.ravel()
    im.filepath_raw = out
    im.file_format = "PNG"
    im.save()
    bpy.data.images.remove(im)
    r.resolution_x, r.resolution_y, r.resolution_percentage, r.filepath, sc.camera, f0 = saved
    sc.frame_set(f0)
    return out


# =============================================================================
# Экспорт
# =============================================================================

def _mute(arm, state):
    for b in arm.pose.bones:
        for c in b.constraints:
            c.mute = state
    bpy.context.view_layer.update()


def export_with_anims(arm):
    import shutil
    os.makedirs(EXPORT_DIR, exist_ok=True)
    remove_outlines(CHAR_OBJECTS + WEAPON_OBJECTS)
    hide(CHAR_OBJECTS + WEAPON_OBJECTS, False)
    common = dict(apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
                  use_mesh_modifiers=True, mesh_smooth_type="OFF", use_tspace=False, add_leaf_bones=False,
                  path_mode="AUTO", embed_textures=False, primary_bone_axis="Y", secondary_bone_axis="X",
                  use_armature_deform_only=True, armature_nodetype="NULL")
    ad = arm.animation_data
    active = ad.action if ad else None

    # 1) модель: bind pose, без анимации и без влияния IK
    if ad:
        ad.action = None
    _mute(arm, True)
    for b in arm.pose.bones:
        b.rotation_quaternion = (1, 0, 0, 0)
        b.location = (0, 0, 0)
    bpy.context.view_layer.update()
    # имена мешей не должны совпадать с костями (меш "Head" vs кость "Head" ломает Humanoid в Unity)
    meshes = [bpy.data.objects[n] for n in CHAR_OBJECTS]
    for o in meshes:
        o.name = f"Vela_{o.name}"
    try:
        _select([arm] + meshes)
        char_path = os.path.join(EXPORT_DIR, "SM_Vela.fbx")
        bpy.ops.export_scene.fbx(filepath=char_path, use_selection=True, object_types={"ARMATURE", "MESH"},
                                 bake_anim=False, **common)
    finally:
        for o, n in zip(meshes, CHAR_OBJECTS):
            o.name = n

    # 2) анимации: только скелет, каждый action — отдельный take (констрейнты запекаются)
    _mute(arm, False)
    _select([arm])
    anim_path = os.path.join(EXPORT_DIR, ANIM_FBX)
    bpy.ops.export_scene.fbx(filepath=anim_path, use_selection=True, object_types={"ARMATURE"},
                             bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False,
                             bake_anim_use_all_actions=True, bake_anim_force_startend_keying=True,
                             bake_anim_step=1.0, bake_anim_simplify_factor=0.0, **common)
    if ad:
        _set_action(arm, active or bpy.data.actions["Vela_Idle"])

    # 3) пушка: рукоятка в начале координат
    grip = bpy.data.objects["WeaponGrip"]
    saved = (grip.parent, grip.parent_type, grip.parent_bone, grip.matrix_parent_inverse.copy(), grip.matrix_basis.copy())
    grip.parent = None
    grip.matrix_world = Matrix.Identity(4)
    bpy.context.view_layer.update()
    _select([grip] + list(grip.children))
    bpy.ops.export_scene.fbx(filepath=os.path.join(EXPORT_DIR, "SM_ArcaneCannon.fbx"), use_selection=True,
                             object_types={"EMPTY", "MESH"}, bake_anim=False,
                             **{k: v for k, v in common.items() if k not in ("primary_bone_axis", "secondary_bone_axis",
                                                                           "use_armature_deform_only", "armature_nodetype")})
    grip.parent, grip.parent_type, grip.parent_bone = saved[0], saved[1], saved[2]
    grip.matrix_parent_inverse = saved[3]
    grip.matrix_basis = saved[4]
    bpy.context.view_layer.update()

    # 4) копия в Unity
    unity_models = os.path.join(UNITY_CHAR_DIR, "Models")
    unity_anims = os.path.join(UNITY_CHAR_DIR, "Animations")
    os.makedirs(unity_models, exist_ok=True)
    os.makedirs(unity_anims, exist_ok=True)
    shutil.copy2(char_path, os.path.join(unity_models, "SM_Vela.fbx"))
    shutil.copy2(os.path.join(EXPORT_DIR, "SM_ArcaneCannon.fbx"), os.path.join(unity_models, "SM_ArcaneCannon.fbx"))
    shutil.copy2(anim_path, os.path.join(unity_anims, ANIM_FBX))
    unity_tex = os.path.join(UNITY_CHAR_DIR, "Textures")
    os.makedirs(unity_tex, exist_ok=True)
    for f in os.listdir(TEX_DIR):
        if f.endswith(".png"):
            shutil.copy2(os.path.join(TEX_DIR, f), os.path.join(unity_tex, f))
    print(f"[Vela anim] exported {char_path}, {anim_path} → {UNITY_CHAR_DIR}")


def render_previews(arm):
    """Статичные превью (Front/Back/Left/Right/Face/Wireframe/Weapon) в A-позе и HeroPose — стойка из Idle."""
    os.makedirs(PREVIEW_DIR, exist_ok=True)
    cams = {n: bpy.data.objects[n] for n in ("Cam_Front", "Cam_Back", "Cam_Left", "Cam_Right", "Cam_Face",
                                             "Cam_Weapon", "Cam_ThreeQuarter")}
    ad = arm.animation_data
    active = ad.action if ad else None
    grip = bpy.data.objects["WeaponGrip"]
    saved = (grip.parent, grip.parent_type, grip.parent_bone, grip.matrix_parent_inverse.copy(), grip.matrix_basis.copy())

    if ad:
        ad.action = None
    _mute(arm, True)
    for b in arm.pose.bones:
        b.rotation_quaternion = (1, 0, 0, 0)
        b.location = (0, 0, 0)
    grip.parent = None
    grip.matrix_world = Matrix.Translation(CANNON_LOC)
    arm.hide_render = True
    bpy.context.view_layer.update()
    add_outlines(CHAR_OBJECTS + WEAPON_OBJECTS)

    hide(WEAPON_OBJECTS, True)
    for cam, fn in (("Cam_Front", "Front"), ("Cam_Back", "Back"), ("Cam_Left", "Left"), ("Cam_Right", "Right"),
                    ("Cam_Face", "Face")):
        render(cams[cam], fn + ".png")
    remove_outlines(CHAR_OBJECTS)
    wire_overlay(CHAR_OBJECTS, True)
    render(cams["Cam_Front"], "Wireframe.png")
    wire_overlay(CHAR_OBJECTS, False)
    add_outlines(CHAR_OBJECTS)
    hide(WEAPON_OBJECTS, False)
    hide(CHAR_OBJECTS, True)
    render(cams["Cam_Weapon"], "Weapon.png")
    hide(CHAR_OBJECTS, False)

    # обратно: пушка в руке, стойка из Idle
    grip.parent, grip.parent_type, grip.parent_bone = saved[0], saved[1], saved[2]
    grip.matrix_parent_inverse = saved[3]
    grip.matrix_basis = saved[4]
    _mute(arm, False)
    _set_action(arm, active or bpy.data.actions["Vela_Idle"])
    play(arm, "Idle", 0)
    render(cams["Cam_ThreeQuarter"], "HeroPose.png")


def main_anim(previews=True):
    arm = bpy.data.objects["Armature"]
    setup_controls(arm)
    build_clips(arm)
    if previews:
        render_previews(arm)
        for clip in CLIPS:
            contact_sheet(arm, clip)
    export_with_anims(arm)
    play(arm, "Idle", 0)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_PATH)


if __name__ == "__main__":
    main_anim()
