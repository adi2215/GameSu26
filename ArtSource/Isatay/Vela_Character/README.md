# Vela, Arcane Cannoneer

Stylized low-poly semi-chibi character in a DnD-fantasy style (concept: Tower Dungeon Project), with an arcane cannon, built procedurally in Blender (`Scripts/BuildVela.py`) for Unity 6 URP.

**Look:** silver hair with a high ponytail and red bow; red scarf and hood; a dark short mantle with brass trim and a brooch; a cream blouse with puffy sleeves and a corset; a cream tabard with runic embroidery; leather belts, satchels and a glowing orange crystal; fingerless gloves with bracers; dark tights; brown knee boots with buckles; and a red pennant on the back with a tower emblem. **Cannon:** iron barrel, brass bands, orange hex crystal core, wooden grip and stock, and a pennant.

**Palette:** cream `#E3D5C0`, light fabric `#F1ECE4`, charcoal `#3A3336`, leather `#7A5440`, brass `#B88A55`, red accent `#8E3A35`, mauve gray `#8F8389`, arcane orange glow `#F28A2E`.

## Contents

| Path | What it is |
|---|---|
| `Blender/Vela.blend` | Scene: collections `Vela/Character`, `Rig`, `Weapon`, `Reference`, `Cameras`, `Lighting`; toon materials and outlines (Solidify) |
| `Export/SM_Vela.fbx` | Character: armature (28 bones) plus meshes, ~9.0k triangles, A-pose |
| `Export/A_Vela_Anims.fbx` | Animations (Humanoid, 30 fps): Idle, Walk, Run, Jump_Start, Jump_Air, Jump_Land, Shoot, Aim, Attack_A, Attack_B, Dash, Hit, Death, Super_Charge, Super_Fire |
| `Export/SM_ArcaneCannon.fbx` | Cannon: origin at `WeaponGrip`, empties `SupportHand`, `Muzzle`, `VFX_Origin`, ~2.2k triangles |
| `Textures/` | `T_Vela_Body_BaseColor` 1024 (palette atlas plus pennant and tabard canvases), `T_Vela_Body_Emission` 1024 (crystal), `T_Vela_Face_BaseColor` 512, `T_Vela_Cannon_BaseColor` 512, `T_Vela_Cannon_Emission` 512 |
| `Unity/Shaders/` | `ToonCharacter.shader`, `ToonFace.shader`, `ToonWeapon.shader` + shared `VelaToonCommon.hlsl` |
| `Preview/` | Front, Back, Left, Right, HeroPose, Face, Weapon, Wireframe (1024²) |
| `Scripts/BuildVela.py` | Full build: geometry, textures, materials, rig, skinning, cameras, renders, export |
| `Scripts/AnimateVela.py` | Control rig (leg IK, right hand on the cannon), clips, contact sheets `Preview/Anim_*.png`, export of model plus animations |

## Rebuilding

From the terminal (Blender 4.x / 5.x):

```bash
blender --background --python Scripts/BuildVela.py
# or individual stages:
blender --background Blender/Vela.blend --python Scripts/BuildVela.py -- --stages preview,export
```

Then the animations (they rebuild the control rig on top of the skeleton and re-export `SM_Vela.fbx` with the weapon markers):

```bash
blender --background Blender/Vela.blend --python Scripts/AnimateVela.py
```

Stages: `character`, `cannon`, `rig`, `preview`, `export`. The `export` stage writes the FBX files to `Export/` and copies the FBX files and textures into the project at `Assets/_Project/Isatay/Art/Characters/Vela/{Models,Textures}`.

## Unity: import

1. Shaders live at `Assets/_Project/Isatay/Shaders/Vela/` (copies of `Unity/Shaders`).
2. In Unity run **Tools → Isatay → Setup Vela Character**. The script:
   - configures texture import (atlases without mipmaps so color cells don't bleed; the face with mipmaps);
   - creates the materials `M_Vela_Body`, `M_Vela_Hair`, `M_Vela_Face`, `M_Vela_Cannon` in `Art/Characters/Vela/Materials`;
   - configures `SM_Vela.fbx`: Scale 1, **Rig = Humanoid, Create From This Model**, material remap;
   - configures `SM_ArcaneCannon.fbx`: Rig = None, remap to `M_Vela_Cannon`;
   - checks that the avatar is valid and prints the result to the Console;
   - builds `Assets/_Project/Isatay/Prefabs/Vela.prefab` with the cannon on the `WeaponSocket` bone.

### Manual setup (if you don't use the script)

- **Model → Scale Factor 1**, Convert Units on. Character height is about 1.5 m.
- **Rig → Animation Type: Humanoid → Configure…** Bones are named in Unity style (`Hips`, `Spine`, `Chest`, `Neck`, `Head`, `Shoulder_L`, `UpperArm_L`, `LowerArm_L`, `Hand_L`, `UpperLeg_L`, `LowerLeg_L`, `Foot_L`, `Toes_L`, and the same with `_R`), so auto-mapping should fill everything in. Extra bones that are not in the Avatar: `HairTail_01/02`, `Scarf_01–03` (for Dynamic Bone / Magica Cloth / your own spring), `WeaponSocket`, `Root`.
- The model has no finger bones (mitten-style gloves), so leave the Avatar's finger slots empty.
- **Materials → On Demand Remap**: `M_Vela_Body` / `M_Vela_Hair` → `Vela/ToonCharacter` + `T_Vela_Body_BaseColor`, `M_Vela_Face` → `Vela/ToonFace` + `T_Vela_Face_BaseColor`, `M_Vela_Cannon` → `Vela/ToonWeapon` + base color + emission.

## Shaders

All three use the same properties (the SRP Batcher works across all materials):

| Property | Meaning |
|---|---|
| Base Map / Base Color | Texture and tint |
| Shadow Tint | Color multiplied into the albedo in shadow |
| Cel Threshold / Softness | Where the light/shadow boundary falls (half-Lambert) and how wide it is |
| Receive Shadows | Whether cast shadows are accepted (off on the face by default) |
| Ambient Strength | SH / light probe contribution |
| Rim Color / Power / Strength | Rim light; Strength 0 turns it off |
| Emission Map / Color (HDR) / Strength | Glow; on the cannon this is the orange crystal (`#F28A2E`); on the body it is the crystal pendant, which pairs well with URP Bloom |
| Outline Color / Width | Inverted-hull outline in a separate `SRPDefaultUnlit` pass; Width 0 hides it |

Passes: `UniversalForward` (main light plus shadows, additional lights in Forward and Forward+, fog), `Outline`, `ShadowCaster`, `DepthOnly`, `DepthNormals`.

The geometry is low-poly with hard edges, and the outline extrudes along vertex normals, so small gaps can appear at sharp corners. If they bother you, lower Width or set Normals → Calculate with a Smoothing Angle around 60–80° in the FBX import.

## Weapon

- The `SM_ArcaneCannon.fbx` origin is `WeaponGrip` (the grip point of the right hand).
- `SupportHand` is the point for the left hand (two-handed grip IK, e.g. via Animation Rigging Two Bone IK).
- `Muzzle` is the shot origin: the barrel points along its local axis from grip to muzzle.
- `VFX_Origin` is the point for glow/charge effects on the ring.

Attaching in code:

```csharp
// WeaponSocket is a child of Hand_R; it's simpler to keep a reference in a prefab field
var socket = animator.GetComponentsInChildren<Transform>(true).First(t => t.name == "WeaponSocket");
cannon.transform.SetParent(socket, worldPositionStays: false);
cannon.transform.localPosition = Vector3.zero;
// rotation: in Vela.prefab the cannon is already oriented barrel-forward; copy its localRotation
```

`Vela.prefab` already contains the cannon under `WeaponSocket`. If the angle doesn't suit a particular animation, adjust the `ArcaneCannon` localRotation in the prefab.

## Animations

| Clip | Frames | Loop | Notes |
|---|---|---|---|
| Idle | 60 | yes | breathing, weight shifts between the feet, looks around, ponytail and scarf sway |
| Walk | 24 | yes | natural speed ≈ 0.88 m/s |
| Run | 16 | yes | natural speed ≈ 2.66 m/s; faster than that it speeds up; stronger lean and arm pump, the cannon bounces |
| Jump_Start | 7 | no | crouch → push-off |
| Jump_Air | 20 | yes | in the air |
| Jump_Land | 12 | no | landing → returns to the Idle pose |
| Shoot | 14 | no | recoil: kick back and up; plays on the additive `UpperBody` layer over any movement |
| Aim | 40 | yes | cannon on the shoulder, both hands (left hand on the top handle); `Aim` layer over running |
| Attack_A | 12 | no | melee: the cannon swung like a club right → left, step with the left foot |
| Attack_B | 12 | no | melee: left → right backhand, wound up with both hands, step with the right foot |
| Dash | 10 | no | low lunge, cannon tucked, ponytail and scarf trailing |
| Hit | 12 | no | thrown back, head snaps, arm flies up, quick recovery |
| Death | 30 | no (holds) | hit → legs buckle → limp; the cannon drops to the side (in Unity the visual also falls on its back) |
| Super_Charge | 20 | yes | ultimate charge: wide braced stance, cannon level at the hip in both hands, trembling, energy blows hair and scarf back |
| Super_Fire | 12 | yes | ultimate beam: leaning into the recoil, three kicks per loop, everything blown back |

The right hand holds the cannon by IK in Blender (`CTRL_Cannon` → `CTRL_HandR`); the left hand has its own IK (`CTRL_HandL` on the top handle) whose influence is keyed per clip (`_ikL` in the pose: Aim, ultimate, Attack_B wind-up). The cannon's barrel pitch is compensated for torso lean (`level_cannon`), so bracing poses keep it level. Everything is baked into the bones on export.

In Unity (**Tools → Isatay → Setup Vela Character**) the following are created:
- the Humanoid avatar with an explicit fix of the mapping (`Chest` is added — auto-mapping skipped it and Unity dropped all chest rotation; the ponytail is no longer mapped as an eye);
- clips from `A_Vela_Anims.fbx` (avatar copied from `SM_Vela`, root motion off);
- `Animations/AC_Vela.controller` (cleared and rebuilt in place, its GUID and references stay):
  - parameters `Speed`, `LocoScale`, `Grounded`, `Jump`, `Shoot`, `Attack`, `Dash`, `Hit`, `Dead` (set by `Adilet.TestPlayer`), `Swing`, `Super` (set by `VelaActionAnimator`);
  - Base Layer: Idle/Walk/Run blend tree and jumps (tag `Loco`), from Any State by priority — Death, Super_Fire/Super_Charge, Hit, Dash, Attack_A (`Swing` < 0) / Attack_B (`Swing` > 0);
  - `Aim` layer (override, upper-body mask, weight driven by script) and the additive `UpperBody` layer for recoil;
- `Prefabs/Vela.prefab` with the components:
  - `VelaActionAnimator` — for the game hero (TestPlayer): the swing side the same as TestPlayer's slash trail, the ultimate phase from `VelaSuperLaser`, and the Aim layer weight (raised for 0.9 s after each shot). It reads Adilet's private fields read-only via reflection;
  - `VelaAnimator` — for `PlayerController` (the hero builder of Adilet disables it).

**Tools → Isatay → Put Vela Into Open Scene** puts Vela in place of the player capsule in the open scene. It also fits the CharacterController (1.5 m) and the camera. New scenes from Build Playground / Build Dungeon pick up Vela automatically if the prefab is already built.

Mounting the cannon: the bones `WeaponSocket`, `WeaponSocket_Aim` and `WeaponSocket_Up` mark the grip point, the barrel direction and the cannon's up direction in the hand. The prefab script aligns the cannon to them using its empties (`WeaponGrip`, `VFX_Origin → Muzzle`, `SupportHand`), so the cannon in Unity sits exactly as it does in Blender.

## Known limitations

- No facial shape keys: the face is a texture (eyes, brows, mouth). Expressions require separate textures or UV offsets.
- No finger bones (mitten gloves).
- Animations are simple hand keyframes (not mocap); locomotion is in place, moved by `PlayerController`.
- Hair and scarf have bones but no physics.
- Melee attacks, dash, hit, death and ultimate are short procedural clips; there is no IK on the ground and no physics on the cannon on death.
- The first shot after a pause fires from the muzzle at the hip: the Aim layer rises only after the `Shot` event (≈0.08 s).
