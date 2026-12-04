using UnityEditor;
using UnityEngine;

namespace Adilet.EditorTools
{
    /// <summary>
    /// Часть сборки этажа 1: призраки (души Башни), главное меню «Dungeon Tower» и музыка.
    /// Призраки бродят по этажу; в зале Стража — высоко и пугливо (освобождаются после победы);
    /// выключенный призрак-образец лежит у лифта — его копии отдают силу на остановке.
    /// </summary>
    public static partial class AdiletSetupMenu
    {
        private struct GhostMaterials
        {
            public Material Body, Scrap, Shadow;
        }

        // Обрывки пламени, остающиеся позади призрака в полёте (частицы Adilet/GhostScrap). Выключены:
        // оставлены только куски, отрывающиеся от кончика огонька (их рисует шейдер). true — вернуть.
        private static readonly bool GhostTrailScraps = false;

        // Белые, с едва заметной разницей оттенка
        private static readonly Color[] GhostTints =
        {
            new(1f, 1f, 1f, 0.93f),
            new(0.98f, 0.98f, 1f, 0.93f),
            new(1f, 0.99f, 0.97f, 0.93f),
        };

        private static GhostMaterials CreateGhostMaterials(Materials m)
        {
            return new GhostMaterials
            {
                // Голова, огонёк и глазки рисует сам шейдер (см. Art/Shaders/Ghost.shader)
                Body = GetMaterial("M_FX_Ghost", "Adilet/Ghost", mat =>
                {
                    mat.SetColor("_Color", GhostTints[0]);
                    mat.SetColor("_CoreColor", new Color(0.85f, 0.875f, 0.93f, 1f));
                    mat.SetColor("_LineColor", new Color(0.62f, 0.66f, 0.76f, 1f));
                    mat.SetColor("_EyeColor", new Color(0.07f, 0.08f, 0.12f, 1f));
                    mat.SetColor("_GlowColor", new Color(0.88f, 0.93f, 1f, 1f));
                    mat.SetFloat("_HaloStrength", 0.28f);
                    mat.SetFloat("_LineWidth", 0.05f);
                    mat.SetFloat("_WispLength", 0.9f);
                    mat.SetFloat("_Sway", 0.3f);
                    mat.SetFloat("_SwaySpeed", 3f);
                    mat.SetFloat("_Flicker", 0.14f);
                    mat.SetFloat("_Ripple", 0.2f);
                    mat.SetFloat("_BlobRate", 0.6f);
                    mat.SetFloat("_BlobSize", 0.24f);
                    mat.SetFloat("_Breath", 0.025f);
                    mat.renderQueue = 3000;
                }),
                // Обрывки огонька, остающиеся позади (частицы)
                Scrap = GetMaterial("M_FX_GhostScrap", "Adilet/GhostScrap", mat =>
                {
                    mat.SetColor("_Color", GhostTints[0]);
                    mat.SetColor("_LineColor", new Color(0.62f, 0.66f, 0.76f, 1f));
                    mat.SetColor("_GlowColor", new Color(0.88f, 0.93f, 1f, 1f));
                    mat.SetFloat("_HaloStrength", 0.3f);
                    mat.SetFloat("_LineWidth", 0.12f);
                    mat.SetFloat("_Wobble", 0.15f);
                    mat.renderQueue = 3000;
                }),
                Shadow = m.BlobShadow,
            };
        }

        private static Ghost CreateGhost(Transform parent, string name, Vector3 anchor, float radius, Vector2 heights,
            GhostMaterials g, int tint, float curiosity = 7f, float size = 0.85f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = anchor;

            var ghost = go.AddComponent<Ghost>();
            SetObject(ghost, "bodyMaterial", g.Body);
            SetObject(ghost, "scrapMaterial", GhostTrailScraps ? g.Scrap : null);
            SetObject(ghost, "shadowMaterial", g.Shadow);
            SetFloat(ghost, "size", size);
            SetColor(ghost, "tint", GhostTints[tint % GhostTints.Length]);
            SetFloat(ghost, "wanderRadius", radius);
            SetVector2(ghost, "heightRange", heights);
            SetFloat(ghost, "curiosityRadius", curiosity);
            return ghost;
        }

        /// <summary>Призрака можно собрать: подлетит, вселится, +1 душа в копилку (SoulPickup).</summary>
        private static Ghost Collectible(Ghost ghost)
        {
            ghost.gameObject.AddComponent<SoulPickup>();
            return ghost;
        }

        /// <summary>Расставить призраков по этажу. Возвращает выключенный образец для лифта.</summary>
        private static Ghost BuildGhosts(Materials m, Vector3 bossHallCenter, float topHeight)
        {
            var g = CreateGhostMaterials(m);
            var root = new GameObject("Ghosts").transform;
            var low = new Vector2(1.4f, 3.2f);
            int n = 0;

            // Снаружи: у Хранителя и вдоль дороги (души можно собрать — SoulPickup)
            Collectible(CreateGhost(root, "Ghost_Plaza_A", new Vector3(9f, 0f, -70f), 3f, low, g, n++));
            Collectible(CreateGhost(root, "Ghost_Plaza_B", new Vector3(-4f, 0f, -80f), 4f, low, g, n++));
            Collectible(CreateGhost(root, "Ghost_Plaza_C", new Vector3(14f, 0f, -82f), 3f, low, g, n++));
            Collectible(CreateGhost(root, "Ghost_Road_A", new Vector3(-5f, 0f, -112f), 4f, low, g, n++));
            Collectible(CreateGhost(root, "Ghost_Road_B", new Vector3(6f, 0f, -100f), 4f, low, g, n++));

            // Проводник у начала моста: после первой реплики героини покажет управление (WASD, E) и доведёт до Хранителя
            var guide = CreateGhost(root, "Ghost_Guide", new Vector3(3.5f, 0f, -126f), 1.5f, low, g, 0);
            guide.gameObject.AddComponent<GhostGuide>();

            // Внутри: зал обучения, комната кристаллов, мост (тоже собираются)
            Collectible(CreateGhost(root, "Ghost_Hall_A", new Vector3(-6f, 0f, -50f), 4f, low, g, n++));
            Collectible(CreateGhost(root, "Ghost_Hall_B", new Vector3(7f, 0f, -40f), 4f, low, g, n++));
            Collectible(CreateGhost(root, "Ghost_Hall_C", new Vector3(0f, 0f, -35f), 3f, low, g, n++));
            Collectible(CreateGhost(root, "Ghost_Melee_A", new Vector3(-8f, 0f, -25f), 3f, low, g, n++));
            Collectible(CreateGhost(root, "Ghost_Melee_B", new Vector3(8f, 0f, -14f), 3f, low, g, n++));
            Collectible(CreateGhost(root, "Ghost_Bridge_A", new Vector3(-7f, 0f, 0f), 3f, new Vector2(0.5f, 3f), g, n++));
            Collectible(CreateGhost(root, "Ghost_Bridge_B", new Vector3(7f, 0f, 5f), 3f, new Vector2(0.5f, 3f), g, n++));

            // Зал Стража: души, которых он держит, — высоко у стен и не подлетают (освободятся после победы)
            for (int i = 0; i < 4; i++)
            {
                float angle = (45f + i * 90f) * Mathf.Deg2Rad;
                var anchor = bossHallCenter + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * 15f;
                CreateGhost(root, "Ghost_Captive_" + i, anchor, 3f, new Vector2(4.5f, 7.5f), g, n++, 0f);
            }

            // Наверху у Врат второго этажа
            Collectible(CreateGhost(root, "Ghost_Top_A", new Vector3(-3f, topHeight, 56f), 2f, new Vector2(1.5f, 3.5f), g, n++));
            Collectible(CreateGhost(root, "Ghost_Top_B", new Vector3(3f, topHeight, 58f), 2f, new Vector2(1.5f, 3.5f), g, n++));

            // Образец для лифта (выключен)
            var template = CreateGhost(root, "Ghost_LiftTemplate", new Vector3(0f, -50f, 66f), 2f, low, g, 0, 0f, 0.75f);
            template.gameObject.SetActive(false);
            return template;
        }

        /// <summary>Главное меню поверх общего плана и музыка.</summary>
        private static void BuildMainMenu(IntroDirector intro)
        {
            var menuGo = new GameObject("MainMenu");
            var menu = menuGo.AddComponent<MainMenu>();
            SetObject(intro, "mainMenu", menu);

            var musicGo = new GameObject("Music");
            musicGo.AddComponent<AudioSource>();
            musicGo.AddComponent<MusicPlayer>();
        }

        private static void SetVector2(Object target, string field, Vector2 value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).vector2Value = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetColor(Object target, string field, Color value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).colorValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
