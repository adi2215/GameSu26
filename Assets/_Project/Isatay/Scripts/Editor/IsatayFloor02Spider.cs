using System;
using System.Collections.Generic;
using System.IO;
using Adilet;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Isatay.EditorTools
{
    /// <summary>
    /// Босс этажа 2 — «Инкубатор»: паук с процедурными ногами (SpiderLegs), мозг — Adilet.BossBrain,
    /// души в сотах брюшка (CagedSoul), встреча на арене за вратами Стража (SpiderEncounter).
    /// Модель: ArtSource/Isatay/Spider_Boss/Scripts/BuildSpiderBoss.py → Art/Bosses/Spider/Models/SM_SpiderBoss.fbx
    /// (+ SpiderBoss_Sockets.json — тазики, клыки и соты в координатах Unity).
    /// </summary>
    public static partial class IsatayFloor02Builder
    {
        private const string SpiderRoot = Root + "/Art/Bosses/Spider";
        private const string SpiderModelPath = SpiderRoot + "/Models/SM_SpiderBoss.fbx";
        private const string SpiderSocketsPath = SpiderRoot + "/Models/SpiderBoss_Sockets.json";
        private const string SpiderDataFolder = Root + "/Data/Bosses/Spider";
        // Модель в Blender — для паука масштаба 1 (~11 м); в игре корпус и ноги уменьшены (корень — нет: хитбоксы Адилета в метрах)
        private const float SpiderScale = 0.75f;

        [Serializable]
        private class SpiderSockets
        {
            public float femur, tibia;
            public SpiderHip[] hips;
            public Vector3[] fangs;
            public Vector3 abdomenCenter;
            public SpiderCell[] cells;
        }

        [Serializable] private class SpiderHip { public string name; public Vector3 position; }
        [Serializable] private class SpiderCell { public Vector3 position, normal; }

        private struct SpiderMats
        {
            public Material Bone, Chitin, Glass, Eye, Claw, Ember, Web, Thread, SoulBolt, Tether;
        }

        /// <summary>Паук, арена (полоса здоровья, сброс) и встреча. Возвращает корень паука.</summary>
        private static BossBrain BuildSpiderBoss(Mats m, TestPlayer player)
        {
            var sockets = LoadSpiderSockets();
            if (sockets == null)
                return null;
            var sm = SpiderMaterials();
            ConfigureSpiderModel(sm);

            Pad arena = Pads[BossArenaPad];
            Vector3 center = arena.Center;
            // Вход на арену — со стороны центральной платформы (+Z)
            Vector3 toEntrance = Pads[CenterPad].Center - center;
            toEntrance.y = 0f;
            toEntrance.Normalize();
            Quaternion faceEntrance = Quaternion.LookRotation(toEntrance);

            var boss = BuildSpider(center, faceEntrance, sockets, sm, m, player);

            var bossSpawn = CreateMarker("Spider_Spawn", null, center, faceEntrance);
            var playerSpawn = CreateMarker("Spider_PlayerSpawn", null, center + toEntrance * (arena.Radius - 3f), Quaternion.LookRotation(-toEntrance));

            var arenaGo = new GameObject("SpiderArena");
            var bossArena = arenaGo.AddComponent<BossArena>();
            SetObject(bossArena, "boss", boss);
            SetObject(bossArena, "player", player);
            SetObject(bossArena, "playerSpawn", playerSpawn);
            SetObject(bossArena, "bossSpawn", bossSpawn);
            SetBool(bossArena, "autoStart", false);
            SetBool(bossArena, "showDebugPanel", false);
            SetString(bossArena, "bossTitle", "АРАХНИД-ИНКУБАТОР");
            SetBool(bossArena, "showOverlay", false); // полосу босса рисует GameplayHud
            SetFloat(bossArena, "killPlaneY", FloorY - 40f);
            bossSpawn.SetParent(arenaGo.transform, true);
            playerSpawn.SetParent(arenaGo.transform, true);

            // Освобождённые души — обычные призраки Адилета
            var freed = new GameObject("FreedSoul (Template)");
            freed.transform.SetParent(arenaGo.transform, false);
            freed.SetActive(false);
            var ghost = freed.AddComponent<Ghost>();
            SetObject(ghost, "bodyMaterial", m.Ghost);
            SetObject(ghost, "scrapMaterial", null);
            SetObject(ghost, "shadowMaterial", null);
            SetFloat(ghost, "size", 0.75f);
            SetFloat(ghost, "wanderRadius", 0.6f);
            SetFloat(ghost, "curiosityRadius", 0f);
            foreach (var soul in boss.GetComponentsInChildren<CagedSoul>(true))
                SetObject(soul, "ghostTemplate", freed);

            // Зона встречи — сразу за вратами, внутри арены
            var gate = FindBossGateLeaf();
            var encounterGo = new GameObject("SpiderEncounter");
            encounterGo.transform.SetParent(arenaGo.transform, false);
            encounterGo.transform.SetPositionAndRotation(center + toEntrance * (arena.Radius - 4.5f) + Vector3.up * 1.5f, faceEntrance);
            encounterGo.AddComponent<BoxCollider>().size = new Vector3(14f, 5f, 3f);
            var encounter = encounterGo.AddComponent<SpiderEncounter>();
            SetObject(encounter, "arena", bossArena);
            SetObject(encounter, "boss", boss);
            SetObject(encounter, "spider", boss.GetComponent<SpiderBoss>());
            SetObject(encounter, "player", player);
            SetObject(encounter, "entryGate", gate);
            SetObject(encounter, "landing", bossSpawn);
            SetObject(encounter, "threadMaterial", sm.Thread);

            // Лифт на этаж 3 — круг в центре логова, просыпается после победы
            BuildFloor02Lift(arenaGo.transform, center, encounter, m);

            // Стена логова — кольцо вокруг арены (проход только у врат). По ней карабкается паук (SpiderClimbAttack),
            // и она же не даёт никого скинуть в пропасть
            float wallInner = arena.Radius + 0.9f;
            float entranceYaw = Mathf.Atan2(toEntrance.x, toEntrance.z) * Mathf.Rad2Deg;
            BuildLairWall(arenaGo.transform, center, wallInner, entranceYaw, m);

            var centerMarker = new GameObject("ArenaCenter").transform;
            centerMarker.SetParent(arenaGo.transform, false);
            centerMarker.position = center;
            var spiderBoss = boss.GetComponent<SpiderBoss>();
            SetObject(spiderBoss, "arenaCenter", centerMarker);
            SetFloat(spiderBoss, "wallRadius", wallInner);
            SetFloat(spiderBoss, "entranceAngle", entranceYaw);
            SetFloat(spiderBoss, "gapHalfAngle", 55f); // у врат за спиной камера — туда паук не лезет, чтобы не закрыть кадр

            // Отход на стену: паук лечится, пока жив выводок паучат
            var spiderling = BuildSpiderlingTemplate(arenaGo.transform, sockets, sm, m);
            var brood = boss.gameObject.AddComponent<SpiderBrood>();
            SetObject(brood, "template", spiderling);
            SetObject(brood, "tetherMaterial", sm.Tether);

            // Здоровье — три части-«сохранения»: после гибели героини паук восстанавливается лишь до начала текущей
            boss.gameObject.AddComponent<BossCheckpoints>();

            boss.gameObject.SetActive(false); // спустится сверху на нити
            return boss;
        }

        private const float LairWallHeight = 14f;
        private const float LairGapHalfAngle = 10f;
        private const float LairFloorDepth = 1.8f;   // ширина пола под стеной по радиусу (1.7 м внутрь + 0.1 м под стену)

        /// <summary>Кольцевая стена логова: тёмная кладка с бирюзовыми щелями и паутиной. Ближняя к камере часть растворяется.</summary>
        private static void BuildLairWall(Transform parent, Vector3 center, float innerRadius, float entranceYaw, Mats m)
        {
            var root = new GameObject("LairWall").transform;
            root.SetParent(parent, false);
            var wallMat = FadedCopy(AssetDatabase.LoadAssetAtPath<Material>(AdiletMaterials + "M_F1_Wall.mat"), "M_F2_LairWall", 15f);
            var web = AssetDatabase.LoadAssetAtPath<Material>(SpiderRoot + "/Materials/M_Spider_Thread.mat");
            const int segments = 56;
            const float thickness = 1.6f, below = 4f;
            float chord = 2f * Mathf.PI * (innerRadius + thickness * 0.5f) / segments + 0.35f;
            var rng = new System.Random(77);
            for (int i = 0; i < segments; i++)
            {
                float yaw = (i + 0.5f) * 360f / segments;
                if (Mathf.Abs(Mathf.DeltaAngle(yaw, entranceYaw)) < LairGapHalfAngle)
                    continue;
                var rot = Quaternion.Euler(0f, yaw, 0f);
                Vector3 dir = rot * Vector3.forward;
                var seg = CreateBlock(PrimitiveType.Cube, "Wall_" + i, root, Vector3.zero,
                    new Vector3(chord, LairWallHeight + below, thickness), wallMat, true);
                seg.transform.SetPositionAndRotation(center + dir * (innerRadius + thickness * 0.5f) + Vector3.up * ((LairWallHeight - below) * 0.5f), rot);

                // Пол под стеной: меш палубы (цилиндр-многогранник) кончается раньше стены, и между ними оставалась
                // щель ~1 м, в которую героиня проваливалась. Плита закрывает её: уходит под палубу и под стену,
                // сверху на 3 см ниже палубы (без мерцания)
                var floorTile = CreateBlock(PrimitiveType.Cube, "Floor_" + i, root, Vector3.zero,
                    new Vector3(chord, 0.75f, LairFloorDepth), m.FloorDark, true);
                floorTile.transform.SetPositionAndRotation(center + dir * (innerRadius - LairFloorDepth * 0.5f + 0.1f) + Vector3.down * 0.405f, rot);

                // Бирюзовые щели (в тон брюшку) и рваные нити паутины по стене
                if (i % 5 == 0)
                {
                    var slit = CreateBlock(PrimitiveType.Cube, "Slit", seg.transform, Vector3.zero, Vector3.one, m.Glow, false);
                    slit.transform.SetPositionAndRotation(center + dir * (innerRadius - 0.03f) + Vector3.up * (3f + (i % 3) * 2.5f), rot);
                    slit.transform.localScale = new Vector3(0.3f / chord, 3.5f / (LairWallHeight + below), 0.05f / thickness);
                }
                if (web != null && i % 3 == 1)
                {
                    var strand = CreateBlock(PrimitiveType.Cube, "Web", seg.transform, Vector3.zero, Vector3.one, web, false);
                    float h = 4f + (float)rng.NextDouble() * 8f;
                    strand.transform.SetPositionAndRotation(center + dir * (innerRadius - 0.04f) + Vector3.up * h,
                        rot * Quaternion.Euler(0f, 0f, -40f + (float)rng.NextDouble() * 80f));
                    strand.transform.localScale = new Vector3(0.06f / chord, (3f + (float)rng.NextDouble() * 4f) / (LairWallHeight + below), 0.02f / thickness);
                }
            }
            // Карниз по верху стены
            for (int i = 0; i < segments; i++)
            {
                float yaw = (i + 0.5f) * 360f / segments;
                if (Mathf.Abs(Mathf.DeltaAngle(yaw, entranceYaw)) < LairGapHalfAngle)
                    continue;
                var rot = Quaternion.Euler(0f, yaw, 0f);
                var cap = CreateBlock(PrimitiveType.Cube, "Cornice_" + i, root, Vector3.zero,
                    new Vector3(chord, 0.6f, thickness + 0.8f), wallMat, false);
                cap.transform.SetPositionAndRotation(center + rot * Vector3.forward * (innerRadius + thickness * 0.5f - 0.3f) + Vector3.up * LairWallHeight, rot);
            }
        }

        private static Gate FindBossGateLeaf()
        {
            var lockComponent = Object.FindAnyObjectByType<BossGate>();
            if (lockComponent == null)
                return null;
            return new SerializedObject(lockComponent).FindProperty("gate").objectReferenceValue as Gate;
        }

        private static BossBrain BuildSpider(Vector3 position, Quaternion rotation, SpiderSockets s, SpiderMats sm, Mats m, TestPlayer player)
        {
            var meshes = LoadSpiderParts();
            var root = new GameObject("Boss_Incubator");
            root.transform.SetPositionAndRotation(position, rotation);

            var controller = root.AddComponent<CharacterController>();
            controller.center = new Vector3(0f, 2.7f, 0.6f) * SpiderScale;
            controller.height = 5.4f * SpiderScale;
            controller.radius = 2.6f * SpiderScale;
            controller.stepOffset = 0.6f;

            var health = root.AddComponent<Health>();
            SetEnum(health, "team", (int)Team.Enemy);
            SetFloat(health, "maxHealth", 150f);

            // Корпус: его поднимает и наклоняет SpiderLegs по высоте ступней
            var body = new GameObject("Body").transform;
            body.SetParent(root.transform, false);
            body.localPosition = new Vector3(0f, 2.7f * SpiderScale, 0f);
            body.localScale = Vector3.one * SpiderScale;

            var thorax = SpiderPart("Thorax", meshes, "Spider_Thorax", body, Vector3.zero);
            var abdomen = SpiderPart("Abdomen", meshes, "Spider_Abdomen", body, Vector3.zero);
            var fangL = SpiderPart("Fang_L", meshes, "Spider_Fang", thorax, s.fangs[0]);
            var fangR = SpiderPart("Fang_R", meshes, "Spider_Fang", thorax, s.fangs.Length > 1 ? s.fangs[1] : Vector3.Scale(s.fangs[0], new Vector3(-1f, 1f, 1f)));

            // По брюшку бьют — у него свой коллайдер (головогрудь закрывает CharacterController)
            var abdomenCollider = abdomen.gameObject.AddComponent<CapsuleCollider>();
            abdomenCollider.direction = 2;
            abdomenCollider.center = new Vector3(0f, 1.4f, -3.6f);
            abdomenCollider.radius = 2.3f;
            abdomenCollider.height = 7.2f;

            var abdomenCenter = new GameObject("AbdomenCenter").transform;
            abdomenCenter.SetParent(abdomen, false);
            abdomenCenter.localPosition = s.abdomenCenter;

            // Души внутри полого брюшка
            var souls = new List<CagedSoul>();
            var soulRoot = new GameObject("Souls").transform;
            soulRoot.SetParent(abdomen, false);
            for (int i = 0; i < s.cells.Length; i++)
            {
                var cell = s.cells[i];
                var go = new GameObject($"Soul_{i:00}");
                go.transform.SetParent(soulRoot, false);
                go.transform.localPosition = cell.position + cell.normal * 0.05f;
                var soul = go.AddComponent<CagedSoul>();
                SetObject(soul, "bodyMaterial", m.Ghost);
                SetVector3(soul, "outwardLocal", cell.normal);
                SetFloat(soul, "size", 0.5f);
                souls.Add(soul);
            }

            // Искры душ: кружат внутри брюшка (в его локальных осях — летят вместе с пауком)
            var motes = CreateParticles("SoulMotes", abdomenCenter, Vector3.zero, m.GlowParticle, false);
            var motesMain = motes.main;
            motesMain.simulationSpace = ParticleSystemSimulationSpace.Local;
            motesMain.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 3f);
            motesMain.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.25f);
            motesMain.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.16f);
            motesMain.startColor = new ParticleSystem.MinMaxGradient(new Color(0.45f, 0.85f, 1f, 0.8f), new Color(0.8f, 0.97f, 1f, 0.9f));
            motesMain.maxParticles = 120;
            motesMain.gravityModifier = 0f;
            var motesEmission = motes.emission;
            motesEmission.rateOverTime = 26f;
            var motesShape = motes.shape;
            motesShape.shapeType = ParticleSystemShapeType.Sphere;
            motesShape.radius = 1f;
            motesShape.scale = new Vector3(1.6f, 1.1f, 2.3f);   // ~ внутренность брюшка (локально, до масштаба паука)
            var motesNoise = motes.noise;
            motesNoise.enabled = true;
            motesNoise.strength = 0.35f;
            motesNoise.frequency = 0.4f;
            var motesColor = motes.colorOverLifetime;
            motesColor.enabled = true;
            motesColor.color = FadeGradient(0.2f, 0.7f);

            // Красное свечение снизу
            var ember = new GameObject("EmberLight").AddComponent<Light>();
            ember.transform.SetParent(body, false);
            ember.transform.localPosition = new Vector3(0f, -1.6f, -1.5f);
            ember.type = LightType.Point;
            ember.color = new Color(1f, 0.25f, 0.1f);
            ember.range = 9f;
            ember.intensity = 5f;
            ember.shadows = LightShadows.None;

            var shadow = CreateBlock(PrimitiveType.Quad, "GroundShadow", root.transform, new Vector3(0f, 0.04f, -1.2f * SpiderScale),
                new Vector3(8f, 11f, 1f) * SpiderScale, m.BlobShadow, false);
            shadow.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            var spiderLegs = BuildSpiderLegs(root.transform, body, meshes, s, SpiderScale);
            SetFloat(spiderLegs, "stepThreshold", 1.25f);
            SetFloat(spiderLegs, "stepHeight", 0.75f);
            SetFloat(spiderLegs, "tuckLift", 1.2f);

            // Хитбоксы атак и мозг Адилета
            var circleHitbox = SpiderHitbox<CapsuleCollider>("Hitbox_Circle", root.transform);
            var boxHitbox = SpiderHitbox<BoxCollider>("Hitbox_Box", root.transform);
            var brain = root.AddComponent<BossBrain>();
            SetObject(brain, "circleHitbox", circleHitbox);
            SetObject(brain, "boxHitbox", boxHitbox);
            SetObject(brain, "target", player.transform);
            SetFloat(brain, "moveSpeed", 3.6f);
            SetFloat(brain, "turnSpeed", 110f);
            SetFloat(brain, "stoppingDistance", 4.4f);
            SetFloat(brain, "minTimeBetweenAttacks", 0.6f);
            SetFloat(brain, "phaseChangeDuration", 2f);

            var attacks = CreateSpiderAttacks();
            var brainSo = new SerializedObject(brain);
            var phases = brainSo.FindProperty("phases");
            phases.arraySize = 2;
            FillSpiderPhase(phases.GetArrayElementAtIndex(0), "Плетение", 1f, 1f, 1f,
                attacks["Stab"], attacks["Slam"], attacks["WebSpit"], attacks["WallClimb"], attacks["WebSnare"], attacks["WebMortar"]);
            FillSpiderPhase(phases.GetArrayElementAtIndex(1), "Ярость арахнида-инкубатора", 0.5f, 1.25f, 1.2f,
                attacks["Stab"], attacks["Slam"], attacks["WebSpitRage"], attacks["Leap"], attacks["SoulBurst"], attacks["WallClimbRage"], attacks["WebSnareRage"], attacks["WebMortarRage"]);
            brainSo.ApplyModifiedPropertiesWithoutUndo();

            var telegraph = root.AddComponent<TelegraphView>();
            SetObject(telegraph, "outerMaterial", AssetDatabase.LoadAssetAtPath<Material>(AdiletMaterials + "M_Telegraph_Outer.mat"));
            SetObject(telegraph, "fillMaterial", AssetDatabase.LoadAssetAtPath<Material>(AdiletMaterials + "M_Telegraph_Fill.mat"));

            var spider = root.AddComponent<SpiderBoss>();
            SetObject(spider, "legs", spiderLegs);
            SetObject(spider, "thorax", thorax);
            SetObject(spider, "abdomen", abdomen);
            SetObject(spider, "fangLeft", fangL);
            SetObject(spider, "fangRight", fangR);
            SetObject(spider, "abdomenCenter", abdomenCenter);
            SetObjectArray(spider, "souls", souls.ToArray());
            SetObject(spider, "glassMaterial", sm.Glass);
            SetObject(spider, "webMaterial", sm.Web);
            SetObject(spider, "threadMaterial", sm.Thread);
            SetObject(spider, "soulBoltMaterial", sm.SoulBolt);
            SetObject(spider, "emberLight", ember);
            SetObject(spider, "soulMotes", motes);
            // Стенка внутри брюшка — тёмная бирюза: на её фоне видны души
            SetColor(spider, "glassGlow", new Color(0.12f, 0.45f, 0.6f));
            SetFloat(spider, "glassIntensity", 0.55f);
            return brain;
        }

        private const float SpiderlingScale = 0.15f;

        /// <summary>Паучонок (неактивный шаблон): та же модель, что у матери, ~1.5 м, брюшко тлеет красным. Два выстрела.</summary>
        private static Spiderling BuildSpiderlingTemplate(Transform parent, SpiderSockets s, SpiderMats sm, Mats m)
        {
            const float k = SpiderlingScale;
            var meshes = LoadSpiderParts();
            var root = new GameObject("Spiderling (Template)");
            root.transform.SetParent(parent, false);
            root.SetActive(false);

            var health = root.AddComponent<Health>();
            SetEnum(health, "team", (int)Team.Enemy);
            SetFloat(health, "maxHealth", 12f);   // выстрел героини — 6

            // По нему стреляют (снаряды не видят триггеры) и бьют мечом (кинематическое тело — для триггеров)
            var collider = root.AddComponent<CapsuleCollider>();
            collider.center = new Vector3(0f, 0.75f, -0.1f);
            collider.height = 1.5f;
            collider.radius = 0.6f;
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            var body = new GameObject("Body").transform;
            body.SetParent(root.transform, false);
            body.localPosition = new Vector3(0f, 2.7f * k, 0f);
            body.localScale = Vector3.one * k;
            var thorax = SpiderPart("Thorax", meshes, "Spider_Thorax", body, Vector3.zero);
            SpiderPart("Abdomen", meshes, "Spider_Abdomen", body, Vector3.zero);
            SpiderPart("Fang_L", meshes, "Spider_Fang", thorax, s.fangs[0]);
            SpiderPart("Fang_R", meshes, "Spider_Fang", thorax, s.fangs.Length > 1 ? s.fangs[1] : Vector3.Scale(s.fangs[0], new Vector3(-1f, 1f, 1f)));

            var shadow = CreateBlock(PrimitiveType.Quad, "GroundShadow", root.transform, new Vector3(0f, 0.04f, -1.2f * k),
                new Vector3(8f, 11f, 1f) * k, m.BlobShadow, false);
            shadow.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            var legs = BuildSpiderLegs(root.transform, body, meshes, s, k);
            SetFloat(legs, "stepThreshold", 0.3f);
            SetFloat(legs, "stepTime", 0.11f);
            SetFloat(legs, "stepHeight", 0.18f);
            SetFloat(legs, "predict", 0.15f);
            SetFloat(legs, "teleportDistance", 3f);
            SetFloat(legs, "probeHeight", 1.2f);
            SetFloat(legs, "bobAmount", 0.03f);
            SetFloat(legs, "tuckLift", 0.25f);

            // Брюшко выводка — тлеющее красное (у матери внутри души)
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] == sm.Glass)
                    {
                        mats[i] = sm.Ember;
                        changed = true;
                    }
                if (changed)
                    r.sharedMaterials = mats;
                if (r.GetComponent<Collider>() is { } c && c != collider)
                    Object.DestroyImmediate(c);
            }

            var ling = root.AddComponent<Spiderling>();
            SetObject(ling, "legs", legs);
            return ling;
        }

        /// <summary>Тазики на корпусе, сегменты ног отдельно (их ставит IK), SpiderLegs с размерами под масштаб.</summary>
        private static SpiderLegs BuildSpiderLegs(Transform root, Transform body, Dictionary<string, (Mesh mesh, Material[] mats)> meshes,
            SpiderSockets s, float scale)
        {
            // Ноги: тазики — на корпусе, сегменты — отдельно (их ставит IK)
            var legsRoot = new GameObject("Legs").transform;
            legsRoot.SetParent(root, false);
            var legs = new List<SpiderLegs.Leg>();
            Vector3 thoraxCenter = new(0f, 0f, 1.15f);
            foreach (var hip in s.hips)
            {
                var hipT = new GameObject("Hip_" + hip.name).transform;
                hipT.SetParent(body, false);
                hipT.localPosition = hip.position;

                var femur = SpiderPart("Femur_" + hip.name, meshes, "Spider_Femur", legsRoot, Vector3.zero);
                var tibia = SpiderPart("Tibia_" + hip.name, meshes, "Spider_Tibia", legsRoot, Vector3.zero);
                femur.localScale = tibia.localScale = Vector3.one * scale;

                int pair = hip.name[1] - '1';                       // 0 — передняя пара … 3 — задняя
                bool left = hip.name[0] == 'L';
                Vector3 outward = hip.position - thoraxCenter;
                outward.y = 0f;
                outward.Normalize();
                float reach = pair switch { 0 => 4.7f, 3 => 4.9f, _ => 4.3f };
                Vector3 rest = new Vector3(hip.position.x, 0f, hip.position.z) + outward * reach;
                if (pair == 0) rest.z += 0.6f;
                if (pair == 3) rest.z -= 0.6f;

                legs.Add(new SpiderLegs.Leg
                {
                    name = hip.name,
                    hip = hipT,
                    femur = femur,
                    tibia = tibia,
                    restLocal = rest * scale,
                    group = (pair % 2 == 0) == left ? 0 : 1,  // L1 R2 L3 R4 / R1 L2 R3 L4
                });
            }

            var spiderLegs = root.gameObject.AddComponent<SpiderLegs>();
            SetObject(spiderLegs, "body", body);
            SetFloat(spiderLegs, "femurLength", s.femur * scale);
            SetFloat(spiderLegs, "tibiaLength", s.tibia * scale);
            SetFloat(spiderLegs, "bodyHeight", 2.7f * scale);
            var so = new SerializedObject(spiderLegs);
            var legsProp = so.FindProperty("legs");
            legsProp.arraySize = legs.Count;
            for (int i = 0; i < legs.Count; i++)
            {
                var e = legsProp.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("name").stringValue = legs[i].name;
                e.FindPropertyRelative("hip").objectReferenceValue = legs[i].hip;
                e.FindPropertyRelative("femur").objectReferenceValue = legs[i].femur;
                e.FindPropertyRelative("tibia").objectReferenceValue = legs[i].tibia;
                e.FindPropertyRelative("restLocal").vector3Value = legs[i].restLocal;
                e.FindPropertyRelative("group").intValue = legs[i].group;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            PoseLegsInEditor(root, legs, s, scale);
            return spiderLegs;
        }

        /// <summary>Поставить ноги в позу покоя прямо в редакторе (чтобы паук в сцене не стоял с ногами в куче).</summary>
        private static void PoseLegsInEditor(Transform root, List<SpiderLegs.Leg> legs, SpiderSockets s, float scale)
        {
            foreach (var leg in legs)
            {
                Vector3 hip = leg.hip.position;
                Vector3 foot = root.TransformPoint(leg.restLocal);
                Vector3 dir = (foot - hip).normalized;
                float a = s.femur * scale, b = s.tibia * scale;
                float d = Mathf.Min(Vector3.Distance(hip, foot), (a + b) * 0.999f);
                float along = (a * a - b * b + d * d) / (2f * d);
                float h = Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
                Vector3 pole = Vector3.up - dir * Vector3.Dot(Vector3.up, dir);
                pole.Normalize();
                Vector3 knee = hip + dir * along + pole * h;
                leg.femur.SetPositionAndRotation(hip, Quaternion.LookRotation(knee - hip, pole));
                leg.tibia.SetPositionAndRotation(knee, Quaternion.LookRotation(hip + dir * d - knee, pole));
            }
        }

        private static Transform SpiderPart(string name, Dictionary<string, (Mesh mesh, Material[] mats)> parts, string key,
            Transform parent, Vector3 localPosition)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            if (parts.TryGetValue(key, out var part))
            {
                go.AddComponent<MeshFilter>().sharedMesh = part.mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterials = part.mats;
            }
            else
                Debug.LogWarning("[Isatay] В SM_SpiderBoss.fbx нет меша " + key);
            return go.transform;
        }

        private static Dictionary<string, (Mesh, Material[])> LoadSpiderParts()
        {
            var result = new Dictionary<string, (Mesh, Material[])>();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(SpiderModelPath);
            if (model == null)
                return result;
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                var r = filter.GetComponent<MeshRenderer>();
                result[filter.gameObject.name] = (filter.sharedMesh, r != null ? r.sharedMaterials : Array.Empty<Material>());
            }
            return result;
        }

        private static SpiderSockets LoadSpiderSockets()
        {
            if (!File.Exists(SpiderSocketsPath))
            {
                Debug.LogError("[Isatay] Нет " + SpiderSocketsPath + " — запусти BuildSpiderBoss.py в Blender.");
                return null;
            }
            return JsonUtility.FromJson<SpiderSockets>(File.ReadAllText(SpiderSocketsPath));
        }

        private static Hitbox SpiderHitbox<T>(string name, Transform parent) where T : Collider
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var collider = go.AddComponent<T>();
            collider.isTrigger = true;
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            var hitbox = go.AddComponent<Hitbox>();
            SetEnum(hitbox, "ownerTeam", (int)Team.Enemy);
            return hitbox;
        }

        private static void FillSpiderPhase(SerializedProperty phase, string name, float threshold, float move, float speed,
            params BossAttack[] attacks)
        {
            phase.FindPropertyRelative("name").stringValue = name;
            phase.FindPropertyRelative("healthThreshold").floatValue = threshold;
            phase.FindPropertyRelative("moveSpeedMultiplier").floatValue = move;
            phase.FindPropertyRelative("attackSpeedMultiplier").floatValue = speed;
            var list = phase.FindPropertyRelative("attacks");
            list.arraySize = attacks.Length;
            for (int i = 0; i < attacks.Length; i++)
                list.GetArrayElementAtIndex(i).objectReferenceValue = attacks[i];
        }

        // ---------------------------------------------------------------------
        // Атаки (ассеты в Data/Bosses/Spider — правь там, сборщик не перезаписывает числа, если ассет уже есть)
        // ---------------------------------------------------------------------

        private static Dictionary<string, BossAttack> CreateSpiderAttacks()
        {
            EnsureFolder(SpiderDataFolder);
            var result = new Dictionary<string, BossAttack>
            {
                ["Stab"] = SpiderAttackAsset<SpiderAttack>("Spider_Stab", a =>
                {
                    a.pose = SpiderPose.Stab;
                    Ranges(a, 0f, 7.5f, 2.2f, 1.3f);
                    Timings(a, 0.85f, 0.18f, 0.9f);
                    a.damage = 22f;
                    a.shape = AttackShape.Rectangle;
                    a.width = 3f;
                    a.length = 5f;
                    a.forwardOffset = 1.8f;
                    a.lungeDistance = 0.8f;
                    a.telegraphTurnSpeed = 120f;
                }),
                ["Slam"] = SpiderAttackAsset<SpiderAttack>("Spider_Slam", a =>
                {
                    a.pose = SpiderPose.Slam;
                    Ranges(a, 0f, 6.5f, 4f, 1f);
                    Timings(a, 1.15f, 0.2f, 1.2f);
                    a.damage = 30f;
                    a.shape = AttackShape.Circle;
                    a.radius = 4f;
                    a.forwardOffset = 3.4f;
                    a.telegraphTurnSpeed = 60f;
                }),
                ["WebSpit"] = SpiderAttackAsset<SpiderWebSpitAttack>("Spider_WebSpit", a =>
                {
                    a.pose = SpiderPose.Spit;
                    Ranges(a, 6f, 24f, 3.5f, 1f);
                    Timings(a, 0.75f, 0.1f, 0.7f);
                    a.damage = 0f;
                    a.shape = AttackShape.Rectangle;
                    a.width = 2.2f;
                    a.length = 14f;
                    a.forwardOffset = 3f;
                    a.count = 5;
                    a.spreadAngle = 46f;
                    a.volleys = 1;
                }),
                ["WebSpitRage"] = SpiderAttackAsset<SpiderWebSpitAttack>("Spider_WebSpitRage", a =>
                {
                    a.pose = SpiderPose.Spit;
                    Ranges(a, 6f, 24f, 3.2f, 1f);
                    Timings(a, 0.7f, 0.1f, 0.7f);
                    a.damage = 0f;
                    a.shape = AttackShape.Rectangle;
                    a.width = 3f;
                    a.length = 14f;
                    a.forwardOffset = 3f;
                    a.count = 7;
                    a.spreadAngle = 70f;
                    a.volleys = 2;
                }),
                ["Leap"] = SpiderAttackAsset<SpiderLeapAttack>("Spider_Leap", a =>
                {
                    a.pose = SpiderPose.Leap;
                    Ranges(a, 8f, 20f, 6f, 1.3f);
                    Timings(a, 1.4f, 0.15f, 1.3f);
                    a.damage = 28f;
                    a.shape = AttackShape.Circle;
                    a.radius = 5f;
                    a.forwardOffset = 0f;
                }),
                ["WallClimb"] = SpiderAttackAsset<SpiderClimbAttack>("Spider_WallClimb", a =>
                {
                    a.pose = SpiderPose.Climb;
                    Ranges(a, 0f, 60f, 14f, 0.9f);
                    Timings(a, 5f, 0.15f, 1.2f);
                    a.damage = 26f;
                    a.shape = AttackShape.Circle;
                    a.radius = 4.5f;
                    a.forwardOffset = 0f;
                    a.trackTargetDuringTelegraph = false;
                    a.spitAt = new[] { 0.45f };
                }),
                ["WallClimbRage"] = SpiderAttackAsset<SpiderClimbAttack>("Spider_WallClimbRage", a =>
                {
                    a.pose = SpiderPose.Climb;
                    Ranges(a, 0f, 60f, 10f, 1.2f);
                    Timings(a, 5.2f, 0.15f, 1.1f);
                    a.damage = 30f;
                    a.shape = AttackShape.Circle;
                    a.radius = 5f;
                    a.forwardOffset = 0f;
                    a.trackTargetDuringTelegraph = false;
                    a.crawlSpeed = 9f;
                    a.spitAt = new[] { 0.32f, 0.5f, 0.66f };
                    a.spitCount = 5;
                    a.spitSpread = 34f;
                }),
                ["WebSnare"] = SpiderAttackAsset<SpiderWebSnareAttack>("Spider_WebSnare", a =>
                {
                    a.pose = SpiderPose.Spit;
                    Ranges(a, 5f, 22f, 8f, 1f);
                    Timings(a, 1f, 0.1f, 0.9f);
                    a.damage = 0f;
                    a.shape = AttackShape.Rectangle;
                    a.width = 1.6f;
                    a.length = 22f;
                    a.forwardOffset = 2.5f;
                    a.telegraphTurnSpeed = 140f;
                    a.rootTime = 1.4f;
                }),
                ["WebSnareRage"] = SpiderAttackAsset<SpiderWebSnareAttack>("Spider_WebSnareRage", a =>
                {
                    a.pose = SpiderPose.Spit;
                    Ranges(a, 5f, 22f, 6.5f, 1.1f);
                    Timings(a, 0.85f, 0.1f, 0.8f);
                    a.damage = 0f;
                    a.shape = AttackShape.Rectangle;
                    a.width = 1.6f;
                    a.length = 22f;
                    a.forwardOffset = 2.5f;
                    a.telegraphTurnSpeed = 160f;
                    a.strandSpeed = 40f;
                    a.rootTime = 1.7f;
                }),
                ["WebMortar"] = SpiderAttackAsset<SpiderWebMortarAttack>("Spider_WebMortar", a =>
                {
                    a.pose = SpiderPose.Spit;
                    Ranges(a, 4f, 30f, 6f, 1f);
                    Timings(a, 1.5f, 0.1f, 0.8f);
                    a.damage = 0f;
                    a.shape = AttackShape.Circle;
                    a.radius = 2f;
                    a.forwardOffset = 0f;
                    a.globs = 3;
                    a.scatter = 4.5f;
                }),
                ["WebMortarRage"] = SpiderAttackAsset<SpiderWebMortarAttack>("Spider_WebMortarRage", a =>
                {
                    a.pose = SpiderPose.Spit;
                    Ranges(a, 4f, 30f, 5f, 1.1f);
                    Timings(a, 1.4f, 0.1f, 0.7f);
                    a.damage = 0f;
                    a.shape = AttackShape.Circle;
                    a.radius = 2.2f;
                    a.forwardOffset = 0f;
                    a.globs = 6;
                    a.scatter = 5.5f;
                    a.globDamage = 16f;
                    a.patchLife = 11f;
                }),
                ["SoulBurst"] = SpiderAttackAsset<SpiderSoulBurstAttack>("Spider_SoulBurst", a =>
                {
                    a.pose = SpiderPose.Burst;
                    Ranges(a, 0f, 14f, 7f, 1f);
                    Timings(a, 1.2f, 0.1f, 1f);
                    a.damage = 0f;
                    a.shape = AttackShape.Circle;
                    a.radius = 3f;
                    a.forwardOffset = -2.5f;
                    a.trackTargetDuringTelegraph = false;
                }),
            };
            AssetDatabase.SaveAssets();
            return result;
        }

        private static T SpiderAttackAsset<T>(string name, Action<T> fill) where T : BossAttack
        {
            string path = SpiderDataFolder + "/" + name + ".asset";
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null)
                return asset;
            asset = ScriptableObject.CreateInstance<T>();
            fill(asset);
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        private static void Ranges(BossAttack a, float min, float max, float cooldown, float weight)
        {
            a.minRange = min;
            a.maxRange = max;
            a.cooldown = cooldown;
            a.weight = weight;
        }

        private static void Timings(BossAttack a, float telegraph, float active, float recovery)
        {
            a.telegraphTime = telegraph;
            a.activeTime = active;
            a.recoveryTime = recovery;
        }

        // ---------------------------------------------------------------------
        // Модель и материалы
        // ---------------------------------------------------------------------

        private static SpiderMats SpiderMaterials()
        {
            return new SpiderMats
            {
                Bone = SpiderMaterial("M_Spider_Bone", new Color(0.52f, 0.47f, 0.39f), Color.black),
                Chitin = SpiderMaterial("M_Spider_Chitin", new Color(0.17f, 0.12f, 0.1f), Color.black),
                Claw = SpiderMaterial("M_Spider_Claw", new Color(0.07f, 0.055f, 0.05f), Color.black),
                Glass = SpiderMaterial("M_Spider_Glass", new Color(0.05f, 0.13f, 0.17f), new Color(0.12f, 0.45f, 0.6f) * 0.6f),
                Eye = SpiderMaterial("M_Spider_Eye", new Color(0.6f, 0.05f, 0.03f), new Color(1f, 0.08f, 0.04f) * 3f),
                Ember = SpiderMaterial("M_Spider_Ember", new Color(0.5f, 0.1f, 0.05f), new Color(1f, 0.25f, 0.08f) * 2f),
                Web = SpiderMaterial("M_Spider_Web", new Color(0.85f, 0.87f, 0.9f), new Color(0.5f, 0.52f, 0.55f)),
                SoulBolt = SpiderMaterial("M_Spider_SoulBolt", new Color(0.3f, 0.75f, 0.85f), new Color(0.3f, 0.85f, 1f) * 1.3f),
                Thread = SpiderUnlit("M_Spider_Thread", new Color(0.9f, 0.92f, 0.95f)),
                Tether = SpiderUnlit("M_Spider_Tether", new Color(1f, 0.38f, 0.22f)),
            };
        }

        private static Material SpiderMaterial(string name, Color color, Color emission)
        {
            string folder = SpiderRoot + "/Materials";
            EnsureFolder(folder);
            string path = folder + "/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            var shader = Shader.Find("Adilet/PS1 Lit");
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            mat.SetColor("_BaseColor", color);
            mat.SetColor("_EmissionColor", emission);
            mat.SetFloat("_WorldUV", 0f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material SpiderUnlit(string name, Color color)
        {
            string folder = SpiderRoot + "/Materials";
            EnsureFolder(folder);
            string path = folder + "/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>Материалы FBX (SP_*) подменяются нашими M_Spider_*; анимации и камеры не импортируются.</summary>
        private static void ConfigureSpiderModel(SpiderMats sm)
        {
            if (AssetImporter.GetAtPath(SpiderModelPath) is not ModelImporter importer)
            {
                Debug.LogError("[Isatay] Нет модели " + SpiderModelPath);
                return;
            }
            var map = new Dictionary<string, Material>
            {
                ["SP_Bone"] = sm.Bone, ["SP_Chitin"] = sm.Chitin, ["SP_Glass"] = sm.Glass,
                ["SP_Eye"] = sm.Eye, ["SP_Claw"] = sm.Claw, ["SP_Ember"] = sm.Ember,
            };
            bool dirty = importer.animationType != ModelImporterAnimationType.None || importer.importAnimation
                         || importer.importCameras || importer.importLights;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            var existing = importer.GetExternalObjectMap();
            foreach (var (source, material) in map)
            {
                var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), source);
                if (existing.TryGetValue(id, out var current) && current == material)
                    continue;
                importer.AddRemap(id, material);
                dirty = true;
            }
            if (dirty)
                importer.SaveAndReimport();
        }
    }
}
