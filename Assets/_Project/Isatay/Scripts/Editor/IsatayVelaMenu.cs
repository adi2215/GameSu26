using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Isatay.EditorTools
{
    /// <summary>
    /// Tools → Isatay → Setup Vela Character:
    ///   импорт текстур и моделей (Humanoid), материалы, клипы из A_Vela_Anims.fbx,
    ///   Animator Controller (бег, прыжок, выстрел), Prefabs/Vela.prefab с пушкой в руке.
    /// Tools → Isatay → Put Vela Into Open Scene: заменяет капсулу игрока в открытой сцене на Велу.
    /// Оба пункта можно запускать повторно.
    /// </summary>
    internal static class IsatayVelaMenu
    {
        const string Root = "Assets/_Project/Isatay/Art/Characters/Vela";
        const string ModelsDir = Root + "/Models";
        const string TexDir = Root + "/Textures";
        const string MatDir = Root + "/Materials";
        const string AnimDir = Root + "/Animations";
        const string CharacterFbx = ModelsDir + "/SM_Vela.fbx";
        const string CannonFbx = ModelsDir + "/SM_ArcaneCannon.fbx";
        const string AnimFbx = AnimDir + "/A_Vela_Anims.fbx";
        const string ControllerPath = AnimDir + "/AC_Vela.controller";
        const string UpperMaskPath = AnimDir + "/AM_Vela_UpperBody.mask";
        internal const string PrefabPath = "Assets/_Project/Isatay/Prefabs/Vela.prefab";

        // собственная скорость клипов (м/с) — из AnimateVela.py (CLIP_SPEED)
        const float WalkClipSpeed = 0.875f;
        const float RunClipSpeed = 2.66f;
        static readonly string[] LoopClips = { "Idle", "Walk", "Run", "Jump_Air", "Aim", "Super_Charge", "Super_Fire" };

        // габариты Велы для CharacterController и камеры
        const float CharacterHeight = 1.5f;
        const float CharacterRadius = 0.28f;
        static readonly Vector3 CameraPivot = new(0f, 1.25f, 0f);
        const float CameraDistance = 4f;

        [MenuItem("Tools/Isatay/Setup Vela Character", false, 20)]
        static void Setup()
        {
            var shChar = Shader.Find("Vela/ToonCharacter");
            var shFace = Shader.Find("Vela/ToonFace");
            var shWeapon = Shader.Find("Vela/ToonWeapon");
            if (shChar == null || shFace == null || shWeapon == null)
            {
                Debug.LogError("[Vela] Шейдеры Vela/Toon* не найдены (Assets/_Project/Isatay/Shaders/Vela). Проверь Console на ошибки компиляции шейдеров.");
                return;
            }

            // --- текстуры
            ConfigureTexture(TexDir + "/T_Vela_Body_BaseColor.png", mips: false);
            ConfigureTexture(TexDir + "/T_Vela_Cannon_BaseColor.png", mips: false);
            ConfigureTexture(TexDir + "/T_Vela_Cannon_Emission.png", mips: false);
            ConfigureTexture(TexDir + "/T_Vela_Face_BaseColor.png", mips: true);
            ConfigureTexture(TexDir + "/T_Vela_Body_Emission.png", mips: false);
            var texBody = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/T_Vela_Body_BaseColor.png");
            var texFace = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/T_Vela_Face_BaseColor.png");
            var texCannon = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/T_Vela_Cannon_BaseColor.png");
            var texCannonEm = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/T_Vela_Cannon_Emission.png");
            var texBodyEm = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/T_Vela_Body_Emission.png");

            // --- материалы
            IsatayScenesMenu.EnsureFolder(MatDir);
            var mBody = Material("M_Vela_Body", shChar, texBody);
            if (texBodyEm != null)
            {
                // светящийся кристалл на поясе: в карте свечения горит только его ячейка атласа
                mBody.SetTexture("_EmissionMap", texBodyEm);
                mBody.SetColor("_EmissionColor", Color.white);
                mBody.SetFloat("_EmissionStrength", 2f);
            }
            var mHair = Material("M_Vela_Hair", shChar, texBody);
            mHair.SetFloat("_RimStrength", 0.25f);
            var mFace = Material("M_Vela_Face", shFace, texFace);
            var mCannon = Material("M_Vela_Cannon", shWeapon, texCannon);
            mCannon.SetTexture("_EmissionMap", texCannonEm);
            mCannon.SetColor("_EmissionColor", Color.white);   // цвет уже в карте свечения
            mCannon.SetFloat("_EmissionStrength", 2.2f);
            AssetDatabase.SaveAssets();

            // --- модели
            var charImporter = AssetImporter.GetAtPath(CharacterFbx) as ModelImporter;
            var cannonImporter = AssetImporter.GetAtPath(CannonFbx) as ModelImporter;
            if (charImporter == null || cannonImporter == null)
            {
                Debug.LogError($"[Vela] Нет FBX: {CharacterFbx} / {CannonFbx}. Сначала экспортируй из Blender (AnimateVela.py).");
                return;
            }

            CommonModelSettings(charImporter);
            charImporter.importAnimation = false;
            charImporter.animationType = ModelImporterAnimationType.Human;
            charImporter.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            Remap(charImporter, "M_Vela_Body", mBody);
            Remap(charImporter, "M_Vela_Hair", mHair);
            Remap(charImporter, "M_Vela_Face", mFace);
            charImporter.SaveAndReimport();
            FixHumanMapping(charImporter);

            CommonModelSettings(cannonImporter);
            cannonImporter.importAnimation = false;
            cannonImporter.animationType = ModelImporterAnimationType.None;
            Remap(cannonImporter, "M_Vela_Cannon", mCannon);
            cannonImporter.SaveAndReimport();

            var avatar = AssetDatabase.LoadAllAssetsAtPath(CharacterFbx).OfType<Avatar>().FirstOrDefault();
            if (avatar == null || !avatar.isValid || !avatar.isHuman)
            {
                Debug.LogError("[Vela] Humanoid-аватар не собрался — открой SM_Vela.fbx → Rig → Configure… и проверь назначение костей.");
                return;
            }
            Debug.Log("[Vela] Humanoid-аватар OK.");

            // --- анимации и контроллер
            var clips = ImportAnimations(avatar);
            AnimatorController controller = null;
            if (clips != null)
                controller = BuildController(clips);

            BuildPrefab(controller);
        }

        [MenuItem("Tools/Isatay/Put Vela Into Open Scene", false, 21)]
        static void PutIntoOpenScene()
        {
            var player = Object.FindObjectsByType<PlayerController>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault();
            if (player == null)
            {
                EditorUtility.DisplayDialog("Isatay", "В открытой сцене нет объекта с PlayerController.", "OK");
                return;
            }
            if (AttachVela(player.gameObject) == null)
            {
                EditorUtility.DisplayDialog("Isatay", $"Нет {PrefabPath}. Сначала Tools → Isatay → Setup Vela Character.", "OK");
                return;
            }
            EditorSceneManager.MarkSceneDirty(player.gameObject.scene);
            Selection.activeGameObject = player.gameObject;
            Debug.Log("[Vela] Вела поставлена вместо капсулы. Сохрани сцену (Ctrl/Cmd+S).");
        }

        /// <summary>Ставит Vela.prefab визуалом игрока (вместо капсулы) и подгоняет коллайдер и камеру.</summary>
        internal static GameObject AttachVela(GameObject player)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
                return null;

            foreach (var name in new[] { "Visual", "Vela" })
            {
                var old = player.transform.Find(name);
                if (old != null)
                    Object.DestroyImmediate(old.gameObject);
            }

            var cc = player.GetComponent<CharacterController>();
            if (cc != null)
            {
                cc.height = CharacterHeight;
                cc.radius = CharacterRadius;
                cc.center = new Vector3(0f, CharacterHeight * 0.5f, 0f);
                cc.stepOffset = 0.3f;
            }

            var vela = (GameObject)PrefabUtility.InstantiatePrefab(prefab, player.transform);
            vela.name = "Vela";
            // CharacterController парит на skinWidth над полом — опускаем модель на столько же
            vela.transform.localPosition = new Vector3(0f, cc != null ? -cc.skinWidth : 0f, 0f);
            vela.transform.localRotation = Quaternion.identity;

            foreach (var cam in Object.FindObjectsByType<ThirdPersonCamera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                FitCamera(cam);
            return vela;
        }

        internal static void FitCamera(ThirdPersonCamera cam)
        {
            var so = new SerializedObject(cam);
            so.FindProperty("pivotOffset").vector3Value = CameraPivot;
            so.FindProperty("distance").floatValue = CameraDistance;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------------------------------------------------------------------
        // Анимации
        // ---------------------------------------------------------------------

        /// <summary>
        /// Автомаппинг Humanoid пропускает Chest (тогда Unity выбрасывает её вращение — а на ней повороты корпуса
        /// в ударах и ульте) и принимает хвост волос за глаз. Ставим как надо.
        /// </summary>
        static void FixHumanMapping(ModelImporter mi)
        {
            var hd = mi.humanDescription;
            if (hd.human == null || hd.human.Length == 0)
                return;
            var bones = hd.human.Where(h => h.humanName is not ("Chest" or "UpperChest" or "LeftEye" or "RightEye" or "Jaw")).ToList();
            bones.Add(new HumanBone { humanName = "Chest", boneName = "Chest", limit = new HumanLimit { useDefaultValues = true } });
            hd.human = bones.ToArray();
            mi.humanDescription = hd;
            mi.SaveAndReimport();
        }

        static Dictionary<string, AnimationClip> ImportAnimations(Avatar avatar)
        {
            var ai = AssetImporter.GetAtPath(AnimFbx) as ModelImporter;
            if (ai == null)
            {
                Debug.LogWarning($"[Vela] Нет {AnimFbx} — префаб будет без анимаций.");
                return null;
            }

            ai.globalScale = 1f;
            ai.useFileScale = true;
            ai.materialImportMode = ModelImporterMaterialImportMode.None;
            ai.importBlendShapes = false;
            ai.importCameras = false;
            ai.importLights = false;
            ai.importAnimation = true;
            ai.preserveHierarchy = true;   // в файле один корень (Armature) — без этого Unity его схлопнет и иерархия не совпадёт с SM_Vela
            ai.animationType = ModelImporterAnimationType.Human;
            ai.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
            ai.sourceAvatar = avatar;
            ai.clipAnimations = new ModelImporterClipAnimation[0];
            ai.SaveAndReimport();

            // takes из Blender называются "Armature|Vela_Walk" → клип "Walk"
            var clipsSettings = new List<ModelImporterClipAnimation>();
            foreach (var c in ai.defaultClipAnimations)
            {
                int i = c.takeName.LastIndexOf("Vela_");
                if (i < 0)
                    continue;
                c.name = c.takeName.Substring(i + 5);
                c.loopTime = LoopClips.Contains(c.name);
                c.loopPose = false;          // первый и последний кадр в Blender уже совпадают
                c.lockRootRotation = true;   // всё на месте: двигает PlayerController, не root motion
                c.lockRootHeightY = true;
                c.lockRootPositionXZ = true;
                c.keepOriginalOrientation = true;
                c.keepOriginalPositionY = true;
                c.keepOriginalPositionXZ = true;
                clipsSettings.Add(c);
            }
            ai.clipAnimations = clipsSettings.ToArray();
            ai.SaveAndReimport();

            var clips = AssetDatabase.LoadAllAssetsAtPath(AnimFbx).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__"))
                .ToDictionary(c => c.name, c => c);
            var need = new[] { "Idle", "Walk", "Run", "Jump_Start", "Jump_Air", "Jump_Land", "Shoot", "Aim",
                "Attack_A", "Attack_B", "Dash", "Hit", "Death", "Super_Charge", "Super_Fire" };
            var missing = need.Where(n => !clips.ContainsKey(n)).ToArray();
            if (missing.Length > 0)
            {
                Debug.LogError($"[Vela] В {AnimFbx} нет клипов: {string.Join(", ", missing)}. Есть: {string.Join(", ", clips.Keys)}");
                return null;
            }
            Debug.Log($"[Vela] Клипы: {string.Join(", ", clips.Keys)}");
            return clips;
        }

        /// <summary>
        /// AC_Vela. Параметры: Speed, LocoScale, Grounded, Jump, Shoot — бег/прыжок/выстрел;
        /// Attack, Dash, Hit, Dead — их выставляет Adilet.TestPlayer; Swing и Super — VelaActionAnimator.
        /// Слои: Base (всё тело) → Aim (верх тела, override, вес ведёт VelaActionAnimator) → UpperBody (отдача, additive).
        /// </summary>
        static AnimatorController BuildController(Dictionary<string, AnimationClip> clips)
        {
            // Контроллер не удаляем, а очищаем на месте: иначе префаб и сцены, уже загруженные в редактор,
            // держат ссылку на удалённый объект и Вела остаётся без аниматора до перезапуска
            var ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (ac == null)
                ac = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            else
            {
                foreach (var sub in AssetDatabase.LoadAllAssetsAtPath(ControllerPath))
                    if (sub != null && sub != ac)
                        Object.DestroyImmediate(sub, true);
                ac.parameters = new AnimatorControllerParameter[0];
                ac.layers = new AnimatorControllerLayer[0];
                ac.AddLayer("Base Layer");
            }
            ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ac.AddParameter("LocoScale", AnimatorControllerParameterType.Float);
            ac.AddParameter("Grounded", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Jump", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("Shoot", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("Swing", AnimatorControllerParameterType.Float);
            ac.AddParameter("Dash", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("Dead", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Super", AnimatorControllerParameterType.Int);
            var ps = ac.parameters;
            foreach (var p in ps)
            {
                if (p.name == "LocoScale") p.defaultFloat = 1f;
                if (p.name == "Grounded") p.defaultBool = true;
                if (p.name == "Swing") p.defaultFloat = -1f;
            }
            ac.parameters = ps;

            // --- Base Layer: бег + прыжок (тег Loco — поверх них можно целиться) и действия всем телом
            var sm = ac.layers[0].stateMachine;
            var loco = ac.CreateBlendTreeInController("Locomotion", out var tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            tree.AddChild(clips["Idle"], 0f);
            tree.AddChild(clips["Walk"], WalkClipSpeed);
            tree.AddChild(clips["Run"], RunClipSpeed);
            loco.speedParameter = "LocoScale";
            loco.speedParameterActive = true;
            loco.tag = "Loco";
            sm.defaultState = loco;

            var jStart = State(sm, "Jump_Start", clips["Jump_Start"], new Vector3(300, 0));
            var jAir = State(sm, "Jump_Air", clips["Jump_Air"], new Vector3(550, 80));
            var jLand = State(sm, "Jump_Land", clips["Jump_Land"], new Vector3(300, 160));
            jStart.tag = jAir.tag = jLand.tag = "Loco";

            Transition(loco, jStart, 0.05f).AddCondition(AnimatorConditionMode.If, 0, "Jump");
            Transition(loco, jAir, 0.15f).AddCondition(AnimatorConditionMode.IfNot, 0, "Grounded");
            Transition(jStart, jAir, 0.1f, exitTime: 0.9f);
            Transition(jStart, jLand, 0.05f, exitTime: 0.5f).AddCondition(AnimatorConditionMode.If, 0, "Grounded");
            Transition(jAir, jStart, 0.05f).AddCondition(AnimatorConditionMode.If, 0, "Jump");
            Transition(jAir, jLand, 0.05f).AddCondition(AnimatorConditionMode.If, 0, "Grounded");
            Transition(jLand, jStart, 0.05f).AddCondition(AnimatorConditionMode.If, 0, "Jump");
            Transition(jLand, loco, 0.2f, exitTime: 0.55f);

            var death = State(sm, "Death", clips["Death"], new Vector3(-250, 300));
            var fire = State(sm, "Super_Fire", clips["Super_Fire"], new Vector3(-250, 220));
            var charge = State(sm, "Super_Charge", clips["Super_Charge"], new Vector3(-250, 140));
            var hit = State(sm, "Hit", clips["Hit"], new Vector3(50, 300));
            var dash = State(sm, "Dash", clips["Dash"], new Vector3(300, 300));
            var attackA = State(sm, "Attack_A", clips["Attack_A"], new Vector3(550, 260));
            var attackB = State(sm, "Attack_B", clips["Attack_B"], new Vector3(550, 340));

            // Из любого состояния; порядок — приоритет (смерть важнее всего, потом ульта, урон, рывок, удар)
            Any(sm, death, 0.08f, self: false).AddCondition(AnimatorConditionMode.If, 0, "Dead");
            var anyFire = Any(sm, fire, 0.06f, self: false);
            anyFire.AddCondition(AnimatorConditionMode.Equals, 2, "Super");
            anyFire.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead");
            var anyCharge = Any(sm, charge, 0.1f, self: false);
            anyCharge.AddCondition(AnimatorConditionMode.Equals, 1, "Super");
            anyCharge.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead");
            foreach (var (state, trigger, blend) in new[] { (hit, "Hit", 0.03f), (dash, "Dash", 0.04f) })
            {
                var t = Any(sm, state, blend, self: true);
                t.AddCondition(AnimatorConditionMode.If, 0, trigger);
                t.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead");
                t.AddCondition(AnimatorConditionMode.Equals, 0, "Super");
            }
            // Сторона удара — как у дуги-следа TestPlayer: Swing < 0 справа налево, > 0 слева направо
            foreach (var (state, mode) in new[] { (attackA, AnimatorConditionMode.Less), (attackB, AnimatorConditionMode.Greater) })
            {
                var t = Any(sm, state, 0.04f, self: true);
                t.AddCondition(AnimatorConditionMode.If, 0, "Attack");
                t.AddCondition(mode, 0f, "Swing");
                t.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead");
                t.AddCondition(AnimatorConditionMode.Equals, 0, "Super");
            }

            // Возвраты
            Transition(death, loco, 0.1f).AddCondition(AnimatorConditionMode.IfNot, 0, "Dead");
            foreach (var s in new[] { charge, fire })
            {
                var t = Transition(s, loco, 0.22f);
                t.AddCondition(AnimatorConditionMode.Equals, 0, "Super");
                t.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead");
            }
            Transition(hit, loco, 0.12f, exitTime: 0.75f);
            Transition(dash, loco, 0.14f, exitTime: 0.55f);
            Transition(attackA, loco, 0.12f, exitTime: 0.85f);
            Transition(attackB, loco, 0.12f, exitTime: 0.85f);

            // --- Маска верха тела
            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(UpperMaskPath);
            if (mask == null)
            {
                mask = new AvatarMask();
                AssetDatabase.CreateAsset(mask, UpperMaskPath);
            }
            for (var part = (AvatarMaskBodyPart)0; part < AvatarMaskBodyPart.LastBodyPart; part++)
            {
                bool upper = part is AvatarMaskBodyPart.Body or AvatarMaskBodyPart.Head
                    or AvatarMaskBodyPart.LeftArm or AvatarMaskBodyPart.RightArm
                    or AvatarMaskBodyPart.LeftFingers or AvatarMaskBodyPart.RightFingers;
                mask.SetHumanoidBodyPartActive(part, upper);
            }
            EditorUtility.SetDirty(mask);

            // --- Aim: пушка на плече двумя руками поверх бега (override, вес 0 — его поднимает VelaActionAnimator)
            ac.AddLayer("Aim");
            // --- UpperBody: отдача выстрела поверх любого движения (additive, ноги не трогает)
            ac.AddLayer("UpperBody");
            var layers = ac.layers;
            layers[1].blendingMode = AnimatorLayerBlendingMode.Override;
            layers[1].defaultWeight = 0f;
            layers[1].avatarMask = mask;
            layers[2].blendingMode = AnimatorLayerBlendingMode.Additive;
            layers[2].defaultWeight = 1f;
            layers[2].avatarMask = mask;
            ac.layers = layers;

            var asm = ac.layers[1].stateMachine;
            asm.defaultState = State(asm, "Aim", clips["Aim"], new Vector3(300, 0));

            var usm = ac.layers[2].stateMachine;
            var empty = usm.AddState("Empty", new Vector3(300, 0));
            usm.defaultState = empty;
            var shoot = State(usm, "Shoot", clips["Shoot"], new Vector3(300, 120));
            var any = usm.AddAnyStateTransition(shoot);
            any.duration = 0f;
            any.hasExitTime = false;
            any.canTransitionToSelf = true;
            any.AddCondition(AnimatorConditionMode.If, 0, "Shoot");
            Transition(shoot, empty, 0.05f, exitTime: 1f);

            EditorUtility.SetDirty(ac);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Vela] Animator Controller: {ControllerPath}");
            return ac;
        }

        static AnimatorStateTransition Any(AnimatorStateMachine sm, AnimatorState to, float duration, bool self)
        {
            var t = sm.AddAnyStateTransition(to);
            t.duration = duration;
            t.hasFixedDuration = true;
            t.hasExitTime = false;
            t.canTransitionToSelf = self;
            return t;
        }

        static AnimatorState State(AnimatorStateMachine sm, string name, Motion motion, Vector3 pos)
        {
            var s = sm.AddState(name, pos);
            s.motion = motion;
            return s;
        }

        static AnimatorStateTransition Transition(AnimatorState from, AnimatorState to, float duration, float exitTime = -1f)
        {
            var t = from.AddTransition(to);
            t.duration = duration;
            t.hasFixedDuration = true;
            t.hasExitTime = exitTime >= 0f;
            if (t.hasExitTime)
                t.exitTime = exitTime;
            return t;
        }

        // ---------------------------------------------------------------------
        // Префаб
        // ---------------------------------------------------------------------

        static void BuildPrefab(RuntimeAnimatorController controller)
        {
            var charModel = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterFbx);
            var cannonModel = AssetDatabase.LoadAssetAtPath<GameObject>(CannonFbx);

            var vela = (GameObject)PrefabUtility.InstantiatePrefab(charModel);
            vela.name = "Vela";
            var animator = vela.GetComponent<Animator>();
            if (animator == null)
                animator = vela.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.runtimeAnimatorController = controller;
            if (vela.GetComponent<VelaAnimator>() == null)
                vela.AddComponent<VelaAnimator>();
            if (vela.GetComponent<VelaActionAnimator>() == null)
                vela.AddComponent<VelaActionAnimator>();

            var socket = Find(vela.transform, "WeaponSocket");
            var socketAim = Find(vela.transform, "WeaponSocket_Aim");
            var socketUp = Find(vela.transform, "WeaponSocket_Up");
            if (socket == null)
            {
                Debug.LogError("[Vela] В SM_Vela.fbx нет кости WeaponSocket.");
                Object.DestroyImmediate(vela);
                return;
            }

            var cannon = (GameObject)PrefabUtility.InstantiatePrefab(cannonModel);
            cannon.name = "ArcaneCannon";
            var grip = Find(cannon.transform, "WeaponGrip") ?? cannon.transform;
            var muzzle = Find(cannon.transform, "Muzzle");
            var vfx = Find(cannon.transform, "VFX_Origin");
            var support = Find(cannon.transform, "SupportHand");

            // Ориентация по точкам, без угадывания осей костей после FBX:
            // ось ствола (VFX_Origin → Muzzle) и «верх» пушки совмещаем с маркерами сокета,
            // которые в Blender стоят ровно там, где ствол и верх у пушки в руке.
            if (socketAim != null && socketUp != null && muzzle != null && vfx != null && support != null)
            {
                var from = Quaternion.LookRotation(muzzle.position - vfx.position, support.position - grip.position);
                var to = Quaternion.LookRotation(socketAim.position - socket.position, socketUp.position - socket.position);
                cannon.transform.rotation = to * Quaternion.Inverse(from) * cannon.transform.rotation;
            }
            else
            {
                Debug.LogWarning("[Vela] Нет маркеров WeaponSocket_Aim/Up или пустышек пушки — пушка поставлена без поворота.");
            }
            cannon.transform.position += socket.position - grip.position;
            cannon.transform.SetParent(socket, worldPositionStays: true);

            IsatayScenesMenu.EnsureFolder("Assets/_Project/Isatay/Prefabs");
            PrefabUtility.SaveAsPrefabAsset(vela, PrefabPath, out var ok);
            Object.DestroyImmediate(vela);
            if (ok)
            {
                Debug.Log($"[Vela] Префаб: {PrefabPath}. Чтобы играть Велой: Tools → Isatay → Put Vela Into Open Scene.");
                EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            }
        }

        // ---------------------------------------------------------------------
        // Импорт
        // ---------------------------------------------------------------------

        static void CommonModelSettings(ModelImporter mi)
        {
            mi.globalScale = 1f;
            mi.useFileScale = true;
            mi.importBlendShapes = false;
            mi.importCameras = false;
            mi.importLights = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
        }

        static void Remap(ModelImporter mi, string sourceName, Material target)
        {
            mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), sourceName), target);
        }

        static void ConfigureTexture(string path, bool mips)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) { Debug.LogWarning($"[Vela] Нет текстуры: {path}"); return; }
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = true;
            ti.mipmapEnabled = mips;   // палитровые атласы без mip — цвета соседних ячеек не смешиваются вдали
            ti.filterMode = FilterMode.Bilinear;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.SaveAndReimport();
        }

        static Material Material(string name, Shader shader, Texture2D baseMap)
        {
            var path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = shader;
            m.SetTexture("_BaseMap", baseMap);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Transform Find(Transform root, string name)
        {
            return root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);
        }
    }
}
