using Adilet;
using UnityEditor;
using UnityEngine;

namespace Isatay.EditorTools
{
    /// <summary>
    /// Раскладка этажа 2: центральная платформа и развилки мостов к другим платформам.
    ///
    ///                  Врата (север, z = 50)
    ///                     │ мост
    ///   [СЗ: обелиск +7]  │
    ///          ╲          │
    ///     [Запад +3] ═ [ЦЕНТР] ═ [Восток −2]
    ///         │           │            ╲
    ///         │           ▓ ← врата    [Головоломка] ── открывает ──┐
    ///         │           ▓   Стража ◄──────────────────────────────┘
    ///   [ЮЗ: монолит +5]  │               │
    ///         [Юг: логово Инкубатора]   [ЮВ: руины −3]
    ///         (r 23.5 — сколько помещается до стены яруса)
    ///
    /// Высоты — относительно FloorY. Мосты между разными высотами — пологие пандусы (до ~25°).
    /// Чтобы поменять раскладку — правь Pads и Links и пересобери этаж.
    /// </summary>
    public static partial class IsatayFloor02Builder
    {
        private enum Decor { CentralRunes, StoneCircle, Obelisk, Crystal, Fork, Arena, Monolith, Ruins, Puzzle }

        private struct Pad
        {
            public string Name;
            public Vector3 Offset;   // от (0, FloorY, 0)
            public float Radius;
            public Decor Decor;

            public Vector3 Center => new(Offset.x, FloorY + Offset.y, Offset.z);
        }

        private static readonly Pad[] Pads =
        {
            new() { Name = "Platform_Center",    Offset = new(0f, 0f, 22f),     Radius = 18f,  Decor = Decor.CentralRunes },
            new() { Name = "Platform_West",      Offset = new(-33f, 3f, 17f),   Radius = 7f,   Decor = Decor.StoneCircle },
            new() { Name = "Platform_NorthWest", Offset = new(-24f, 7f, 35f),   Radius = 4.5f, Decor = Decor.Obelisk },
            new() { Name = "Platform_East",      Offset = new(31f, -2f, 24f),   Radius = 7f,   Decor = Decor.Crystal },
            // Логово Инкубатора (IsatayFloor02Spider.cs): от края центральной платформы до стены яруса (r 50)
            new() { Name = "Platform_BossArena", Offset = new(0f, 0f, -24.5f),  Radius = 23.5f, Decor = Decor.Arena },
            new() { Name = "Platform_SouthWest", Offset = new(-30f, 5f, -27f),  Radius = 5f,   Decor = Decor.Monolith },
            new() { Name = "Platform_SouthEast", Offset = new(30f, -3f, -27f),  Radius = 5f,   Decor = Decor.Ruins },
            new() { Name = "Platform_Puzzle",    Offset = new(34f, -2f, 0f),    Radius = 12.5f, Decor = Decor.Puzzle }, // шахматная доска 5×5 (IsatayFloor02Chess.cs)
        };

        private const int CenterPad = 0, BossArenaPad = 4, PuzzlePad = 7;

        // Мосты: индексы платформ и ширина
        private static readonly (int A, int B, float Width)[] Links =
        {
            (0, 1, 3.5f), (1, 2, 3f), (0, 3, 3.5f),
            (0, 4, 4f),   // центр → врата Стража → логово
            (1, 5, 3f),   // запад → монолит
            (3, 7, 3f),   // восток → головоломка
            (7, 6, 3f),   // головоломка → руины
        };

        /// <summary>Все платформы и мосты-развилки. Возвращает точки возврата (по одной на платформу).</summary>
        private static Transform[] BuildPlatforms(Mats m)
        {
            var root = new GameObject("Platforms").transform;
            var checkpoints = new Transform[Pads.Length];
            LoadRuins(m);

            for (int i = 0; i < Pads.Length; i++)
            {
                var pad = Pads[i];
                var padRoot = BuildPad(root, pad, m);
                BuildDecor(padRoot, pad, m);

                // Точка возврата — не в центре (там детали), а ближе к середине этажа, откуда приходят мосты
                Vector3 toward;
                if (pad.Radius > 10f)
                    toward = Vector3.forward * (pad.Radius - 3f); // центральная — у моста от Врат
                else
                {
                    toward = new Vector3(-pad.Offset.x, 0f, -pad.Offset.z).normalized * (pad.Radius * 0.6f);
                    if (toward.sqrMagnitude < 0.01f)
                        toward = Vector3.forward * (pad.Radius * 0.6f);
                }
                checkpoints[i] = CreateMarker("Checkpoint", padRoot, pad.Center + toward, Quaternion.Euler(0f, 180f, 0f));
            }

            var links = new GameObject("Bridges").transform;
            links.SetParent(root, false);
            foreach (var (a, b, width) in Links)
            {
                Pad pa = Pads[a], pb = Pads[b];
                Vector3 flat = pb.Center - pa.Center;
                flat.y = 0f;
                flat.Normalize();
                Vector3 start = pa.Center + flat * (pa.Radius - 0.6f);
                Vector3 end = pb.Center - flat * (pb.Radius - 0.6f);
                BuildLink(links, pa.Name.Replace("Platform_", "") + "_" + pb.Name.Replace("Platform_", ""), start, end, width, m);
            }

            return checkpoints;
        }

        private static Transform BuildPad(Transform parent, Pad pad, Mats m)
        {
            var root = new GameObject(pad.Name).transform;
            root.SetParent(parent, false);
            root.position = pad.Center;
            float r = pad.Radius;

            // Верх ровно на высоте платформы
            CreateBlock(PrimitiveType.Cylinder, "Deck", root, new Vector3(0f, -0.75f, 0f), new Vector3(r * 2f, 0.75f, r * 2f), m.Floor, true);
            CreateBlock(PrimitiveType.Cylinder, "Rim", root, new Vector3(0f, -1.1f, 0f), new Vector3(r * 2f + 1f, 0.6f, r * 2f + 1f), m.FloorDark, false);
            CreateBlock(PrimitiveType.Cylinder, "Underside", root, new Vector3(0f, -3.2f, 0f), new Vector3(r * 1.4f, Mathf.Min(2.5f, r * 0.25f), r * 1.4f), m.Pillar, false);
            CreateBlock(PrimitiveType.Cylinder, "Keel", root, new Vector3(0f, -4f - r * 0.4f, 0f), new Vector3(r * 0.6f, r * 0.35f, r * 0.6f), m.Pillar, false);

            // Светящаяся кромка
            int segments = Mathf.Max(10, Mathf.RoundToInt(r * 1.4f));
            for (int i = 0; i < segments; i++)
            {
                float angle = (i + 0.5f) * Mathf.PI * 2f / segments;
                var seg = CreateBlock(PrimitiveType.Cube, "EdgeGlow_" + i, root, Dir(angle) * (r - 0.35f) + Vector3.up * 0.02f,
                    new Vector3(r * 2f * Mathf.PI / segments * 0.55f, 0.04f, 0.1f), m.Glow, false);
                seg.transform.localRotation = Quaternion.Euler(0f, angle * Mathf.Rad2Deg, 0f);
            }
            return root;
        }

        /// <summary>Мост между двумя точками на краях платформ; если высоты разные — пологий пандус.</summary>
        private static void BuildLink(Transform parent, string name, Vector3 start, Vector3 end, float width, Mats m)
        {
            var root = new GameObject("Bridge_" + name).transform;
            root.SetParent(parent, false);

            Vector3 delta = end - start;
            float length = delta.magnitude;
            var rotation = Quaternion.LookRotation(delta / length, Vector3.up);
            Vector3 mid = (start + end) * 0.5f;

            GameObject Piece(string pieceName, Vector3 local, Vector3 size, Material material, bool collider)
            {
                var go = CreateBlock(PrimitiveType.Cube, pieceName, root, mid + rotation * local, size, material, collider);
                go.transform.rotation = rotation;
                return go;
            }

            // На 2 см ниже платформ: на стыках нет совпадающих плоскостей
            Piece("Deck", new Vector3(0f, -0.77f, 0f), new Vector3(width, 1.5f, length), m.Floor, true);
            Piece("Edge_L", new Vector3(-width * 0.5f - 0.2f, -0.9f, 0f), new Vector3(0.4f, 1.6f, length - 0.4f), m.FloorDark, false);
            Piece("Edge_R", new Vector3(width * 0.5f + 0.2f, -0.9f, 0f), new Vector3(0.4f, 1.6f, length - 0.4f), m.FloorDark, false);
            Piece("Glow_L", new Vector3(-width * 0.5f + 0.3f, 0f, 0f), new Vector3(0.1f, 0.04f, length - 1.2f), m.Glow, false);
            Piece("Glow_R", new Vector3(width * 0.5f - 0.3f, 0f, 0f), new Vector3(0.1f, 0.04f, length - 1.2f), m.Glow, false);

            // Длинные мосты держатся на опорах из бездны
            if (length > 9f)
            {
                Vector3 side = rotation * Vector3.right * (width * 0.5f - 0.5f);
                foreach (float s in new[] { -1f, 1f })
                    CreateBlock(PrimitiveType.Cube, "Strut", root, mid + side * s + Vector3.down * 21.5f,
                        new Vector3(0.7f, 40f, 0.7f), m.Pillar, false);
            }
        }

        // =====================================================================
        // Детали платформ — чтобы каждая развилка вела к чему-то своему
        // =====================================================================

        private static void BuildDecor(Transform root, Pad pad, Mats m)
        {
            float r = pad.Radius;
            switch (pad.Decor)
            {
                case Decor.CentralRunes:
                    CreateBlock(PrimitiveType.Cylinder, "Inlay", root, new Vector3(0f, 0.005f, 0f), new Vector3(13f, 0.005f, 13f), m.FloorDark, false);
                    CreateBlock(PrimitiveType.Cylinder, "InlayCenter", root, new Vector3(0f, 0.01f, 0f), new Vector3(10.5f, 0.005f, 10.5f), m.Floor, false);
                    RuneRing(root, 5.9f, 16, 1f, m);
                    RuinsCenter(root, pad);
                    break;

                case Decor.StoneCircle:
                    // Круг колонн вокруг светящейся руны
                    RuinsStoneCircle(root, pad);
                    RuneRing(root, 2.2f, 8, 0.7f, m);
                    break;

                case Decor.Obelisk:
                    // Смотровая точка — самая высокая платформа: обелиск, над ним парит огонёк
                    RuinsObelisk(root, pad, m);
                    break;

                case Decor.Crystal:
                    // Зиккурат и парящий кристалл
                    RuinsCrystal(root, pad, m);
                    break;

                case Decor.Fork:
                    // Узел развилки: светящаяся звезда-указатель на три стороны
                    for (int i = 0; i < 4; i++)
                    {
                        var line = CreateBlock(PrimitiveType.Cube, "ForkLine_" + i, root, Vector3.up * 0.03f,
                            new Vector3(0.12f, 0.04f, r * 1.4f), m.Glow, false);
                        line.transform.localRotation = Quaternion.Euler(0f, i * 45f, 0f);
                    }
                    CreateBlock(PrimitiveType.Cube, "ForkCore", root, new Vector3(0f, 0.06f, 0f), new Vector3(0.6f, 0.08f, 0.6f), m.Lantern, false)
                        .transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
                    break;

                case Decor.Arena:
                    // Логово Инкубатора: кольцо низких колонн с фонарями (паук — IsatayFloor02Spider.cs)
                    CreateBlock(PrimitiveType.Cylinder, "Inlay", root, new Vector3(0f, 0.005f, 0f), new Vector3(r * 1.3f, 0.005f, r * 1.3f), m.FloorDark, false);
                    RuneRing(root, r * 0.55f, 12, 0.8f, m);
                    RuinsArena(root, pad, m);
                    break;

                case Decor.Monolith:
                    // Опрокинутое кольцо-врата со светящейся трещиной
                    RuinsMonolith(root, pad, m);
                    break;

                case Decor.Puzzle:
                    break; // доску строит BuildChessBoard (IsatayFloor02Chess.cs)

                case Decor.Ruins:
                    // Колонна, обломки, упавшая капитель
                    RuinsSouthEast(root, pad);
                    break;
            }
        }

        /// <summary>
        /// Головоломка (пока заглушка) и запечатанные врата Стража на мосту «развилка → арена».
        /// </summary>
        private static Transform BuildPuzzleAndBossGate(Transform[] checkpoints, Mats m)
        {
            Pad fork = Pads[CenterPad], arena = Pads[BossArenaPad], puzzlePad = Pads[PuzzlePad];
            var puzzleRoot = checkpoints[PuzzlePad].parent;

            var puzzle = new GameObject("Puzzle").AddComponent<Floor02Puzzle>();
            puzzle.transform.SetParent(puzzleRoot, false);

            var board = BuildChessBoard(puzzleRoot, puzzlePad, puzzle, m);

            // Врата: на мосту у самой арены
            Vector3 dir = arena.Center - fork.Center;
            dir.y = 0f;
            dir.Normalize();
            Vector3 gatePos = arena.Center - dir * (arena.Radius + 1.2f);
            var rotation = Quaternion.LookRotation(dir, Vector3.up);
            // Проход во всю ширину моста и в три роста героини
            const float width = 7.2f, height = 8f;
            const float pylonHeight = height + 1.6f, lintelY = pylonHeight + 0.45f;

            var root = new GameObject("BossGate").transform;
            root.SetPositionAndRotation(gatePos, rotation);

            foreach (float side in new[] { -1f, 1f })
                CreateBlock(PrimitiveType.Cube, "Pylon", root, new Vector3(side * (width * 0.5f + 0.6f), pylonHeight * 0.5f, 0f), new Vector3(1.2f, pylonHeight, 1.4f), m.BossDoor, true);
            CreateBlock(PrimitiveType.Cube, "Lintel", root, new Vector3(0f, lintelY, 0f), new Vector3(width + 2.8f, 1.1f, 1.6f), m.BossDoor, true);

            // Створка: пустой корень без масштаба (его двигает Gate), внутри плита и печать.
            // Корень на 0.5 м над мостом — Gate считает «землю» как позицию минус половину масштаба (1 м)
            var leaf = new GameObject("Leaf");
            leaf.transform.SetParent(root, false);
            leaf.transform.localPosition = new Vector3(0f, 0.5f, 0f);
            CreateBlock(PrimitiveType.Cube, "Slab", leaf.transform, new Vector3(0f, height * 0.5f - 0.5f, 0f), new Vector3(width, height, 0.7f), m.BossDoor, true);
            var gate = leaf.AddComponent<Gate>();
            SetVector3(gate, "openOffset", new Vector3(0f, -(height + 0.4f), 0f));
            SetFloat(gate, "duration", 1.8f);
            SetFloat(gate, "dustRadius", 4.5f);

            // Красная печать на створке (с обеих сторон) и над вратами
            var seals = new System.Collections.Generic.List<Renderer>();
            float sealY = height * 0.5f - 0.5f;
            foreach (float face in new[] { -0.38f, 0.38f })
            {
                var vertical = CreateBlock(PrimitiveType.Cube, "SealV", leaf.transform, new Vector3(0f, sealY, face), new Vector3(0.16f, 5.2f, 0.04f), m.GlowRed, false);
                var horizontal = CreateBlock(PrimitiveType.Cube, "SealH", leaf.transform, new Vector3(0f, sealY, face), new Vector3(4f, 0.16f, 0.04f), m.GlowRed, false);
                var diamond = CreateBlock(PrimitiveType.Cube, "SealCore", leaf.transform, new Vector3(0f, sealY, face * 1.06f), new Vector3(1.2f, 1.2f, 0.05f), m.GlowRed, false);
                diamond.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                seals.Add(vertical.GetComponent<Renderer>());
                seals.Add(horizontal.GetComponent<Renderer>());
                seals.Add(diamond.GetComponent<Renderer>());
            }
            foreach (float face in new[] { -0.82f, 0.82f })
                seals.Add(CreateBlock(PrimitiveType.Cube, "LintelSeal", root, new Vector3(0f, lintelY, face), new Vector3(width, 0.1f, 0.05f), m.GlowRed, false).GetComponent<Renderer>());

            var lockComponent = root.gameObject.AddComponent<BossGate>();
            SetObject(lockComponent, "puzzle", puzzle);
            SetObject(lockComponent, "gate", gate);
            SetObjectArray(lockComponent, "sealRenderers", seals.ToArray());
            SetObject(lockComponent, "openMaterial", m.Glow);
            SetFloat(lockComponent, "radius", 5.5f);
            return board;
        }

        /// <summary>
        /// NPC «Флюгер» в самом центре центральной платформы (на InlayCenter, внутри кольца рун).
        /// Стрела над его головой показывает на шахматную доску, а после решения — на врата Стража.
        /// </summary>
        private static void BuildFlyuger(Transform puzzleTarget, Transform player)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(IsatayFlyugerMenu.PrefabPath);
            if (prefab == null)
                prefab = IsatayFlyugerMenu.Build();
            if (prefab == null)
                return;

            Pad center = Pads[CenterPad];
            Vector3 position = center.Center; // центр InlayCenter
            Vector3 look = SpawnPoint - position;
            look.y = 0f;
            var npc = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            npc.transform.SetPositionAndRotation(position, Quaternion.LookRotation(look.normalized, Vector3.up));

            var vane = npc.GetComponent<Weathervane>();
            // Сначала показывает на шахматную доску, после решения — на врата Стража
            SetObject(vane, "pointTarget", puzzleTarget);
            SetObject(vane, "switchWhenSolved", Object.FindAnyObjectByType<Floor02Puzzle>());
            var bossGate = Object.FindAnyObjectByType<BossGate>();
            SetObject(vane, "nextTarget", bossGate != null ? bossGate.transform : null);

            var talk = npc.GetComponent<FlyugerTalk>();
            if (talk != null)
            {
                SetObject(talk, "board", puzzleTarget);
                SetObject(talk, "gate", bossGate != null ? bossGate.transform : null);
                SetObject(talk, "puzzle", Object.FindAnyObjectByType<Floor02Puzzle>());
            }
            SetObject(vane, "player", player);
        }

        private static void RuneRing(Transform root, float radius, int count, float length, Mats m)
        {
            for (int i = 0; i < count; i++)
            {
                float angle = i * Mathf.PI * 2f / count;
                var rune = CreateBlock(PrimitiveType.Cube, "Rune_" + i, root, Dir(angle) * radius + Vector3.up * 0.03f,
                    new Vector3(0.14f, 0.05f, length), m.Glow, false);
                rune.transform.localRotation = Quaternion.Euler(0f, angle * Mathf.Rad2Deg + 90f, 0f);
            }
        }

        /// <summary>
        /// Не ставить фоновые глыбы и колонны там, где платформы и мосты (и чуть ниже/выше них):
        /// иначе они врезаются в пол или висят между камерой и героиней.
        /// </summary>
        private static bool IsNearWalkway(Vector3 position, float size)
        {
            float margin = size + 2f;
            foreach (var pad in Pads)
            {
                Vector3 c = pad.Center;
                if (position.y > c.y - 25f - size && position.y < c.y + 12f + size &&
                    new Vector2(position.x - c.x, position.z - c.z).magnitude < pad.Radius + margin)
                    return true;
            }

            foreach (var (a, b, width) in Links)
            {
                Vector3 pa = Pads[a].Center, pb = Pads[b].Center;
                Vector2 p = new(position.x, position.z), s = new(pa.x, pa.z), e = new(pb.x, pb.z);
                Vector2 se = e - s;
                float t = Mathf.Clamp01(Vector2.Dot(p - s, se) / se.sqrMagnitude);
                float y = Mathf.Lerp(pa.y, pb.y, t);
                if (position.y > y - 25f - size && position.y < y + 12f + size &&
                    (p - (s + se * t)).magnitude < width * 0.5f + margin)
                    return true;
            }

            // Шахта лифта в центре логова: по ней круг едет на этаж 3 — выше пола ничего не висит
            Vector3 lift = Pads[BossArenaPad].Center;
            if (position.y > lift.y - 2f && new Vector2(position.x - lift.x, position.z - lift.z).magnitude < 8f + size)
                return true;

            // Мост от Врат
            return Mathf.Abs(position.x) < BridgeHalfWidth + margin && position.z > BridgeSouthZ - margin &&
                   position.y > FloorY - 25f - size && position.y < FloorY + 12f + size;
        }
    }
}
