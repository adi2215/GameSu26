using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Random = UnityEngine.Random;

namespace Adilet
{
    /// <summary>
    /// «Бросок судьбы» перед карточками дара (Tab): посреди экрана лоток с костями, как в настольной D&amp;D —
    /// большая двадцатигранная кость из белого камня с тёмными цифрами (20 — голубым свечением) и две тёмные d6 со светлыми точками
    /// (цвета — как во всей игре: холодный белый камень, тёмно-синие панели, светлый голубой акцент).
    /// Пока ждём — кости парят над лотком и медленно кружатся; любая клавиша — бросок: быстрая крутка,
    /// кости падают на лоток, подпрыгивают, замирают и поворачиваются выпавшей гранью к игроку. Вспышка,
    /// крупное число (20 — «КРИТИЧЕСКИЙ УСПЕХ!»), и только потом — карточки. Чистый вайб: на дары не влияет.
    /// Кости — настоящие 3D-модели (меши строятся в коде), снимает их своя камера в маленькую текстуру
    /// (пиксели, как PS1), шейдер — Adilet/DiceFacet. Всё время — без учёта паузы игры (unscaled).
    ///   SoulDiceRoll.Play(() => UpgradeCardsUI.Show(...));
    /// </summary>
    public class SoulDiceRoll : MonoBehaviour
    {
        private enum Phase { Closed, Waiting, Rolling, Settling, Result, Leaving }

        private const float RollTime = 1.6f, SettleTime = 0.45f, ResultTime = 1.35f, LeaveTime = 0.35f;
        private static readonly Vector3 RigPosition = new(0f, -5000f, 0f);
        // Палитра игры: холодный белый камень, тёмно-синие панели, светлый голубой акцент и голубое свечение
        private static readonly Color Backdrop = new(0.035f, 0.042f, 0.075f, 1f);
        private static readonly Color Accent = new(0.85f, 0.9f, 1f, 1f);
        private static readonly Color GlowCyan = new(0.55f, 0.92f, 1f, 1f);
        private static readonly Color FailRed = new(1f, 0.5f, 0.52f, 1f);

        private static SoulDiceRoll _instance;

        private Phase _phase = Phase.Closed;
        private float _phaseTime, _openTime, _flash;
        private Action _onDone;
        private bool _doneCalled;

        private GameObject _rig;
        private Camera _camera;
        private RenderTexture _texture;
        private readonly List<Die> _dice = new();
        private readonly List<Material> _materials = new();
        private Font _font;
        private GUIStyle _titleStyle, _subStyle, _numberStyle, _captionStyle;
        private float _styleScale;

        /// <summary>Бросок идёт (открыт лоток).</summary>
        public static bool IsOpen => _instance != null && _instance._phase != Phase.Closed;

        /// <summary>Показать лоток; onDone — когда кость легла и пора показывать карточки.</summary>
        public static void Play(Action onDone)
        {
            if (_instance == null)
                new GameObject("SoulDiceRoll").AddComponent<SoulDiceRoll>();
            _instance.Begin(onDone);
        }

        private class Die
        {
            public Transform Transform;
            public Material Material;
            public Vector3[] FaceNormals, FaceUps;
            public Vector3 IdleCenter, Rest, Start, AngularAxis;
            public float IdlePhase, IdleRadius, AngularSpeed, RestHeight;
            public bool Orbit;
            public int Result;
            public Quaternion SettleFrom, SettleTo;
        }

        private void Awake() => _instance = this;

        private void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
            if (_texture != null)
                _texture.Release();
            foreach (var m in _materials)
                if (m != null)
                    Destroy(m);
            if (_rig != null)
                Destroy(_rig);
        }

        private void Begin(Action onDone)
        {
            EnsureRig();
            _onDone = onDone;
            _doneCalled = false;
            _rig.SetActive(true);
            _openTime = Time.unscaledTime;
            _flash = 0f;
            foreach (var die in _dice)
                die.Transform.localRotation = Random.rotation;
            SetPhase(Phase.Waiting);
        }

        private void SetPhase(Phase phase)
        {
            _phase = phase;
            _phaseTime = 0f;
        }

        // =====================================================================
        // Логика
        // =====================================================================

        private void Update()
        {
            if (_phase == Phase.Closed || MainMenu.IsPaused)
                return;

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            _phaseTime += dt;
            _flash = Mathf.MoveTowards(_flash, 0f, dt * 2.2f);
            float now = Time.unscaledTime;

            switch (_phase)
            {
                case Phase.Waiting:
                    UpdateIdle(now, dt);
                    if (now - _openTime > 0.4f && AnyKeyPressed())
                        StartRoll();
                    break;

                case Phase.Rolling:
                    UpdateRoll(dt);
                    if (_phaseTime >= RollTime)
                        StartSettle();
                    break;

                case Phase.Settling:
                    UpdateSettle();
                    if (_phaseTime >= SettleTime)
                    {
                        SetPhase(Phase.Result);
                        _flash = 1f;
                        ScreenFx.Pulse(radial: 0.06f, split: 3f, duration: 0.4f);
                    }
                    break;

                case Phase.Result:
                    if (_phaseTime >= ResultTime || (_phaseTime > 0.5f && AnyKeyPressed()))
                    {
                        SetPhase(Phase.Leaving);
                        CallDone();
                    }
                    break;

                case Phase.Leaving:
                    if (_phaseTime >= LeaveTime)
                        Close();
                    break;
            }

            foreach (var die in _dice)
                die.Material.SetFloat("_Flash", die == _dice[0] ? _flash * 0.7f : _flash * 0.35f);
        }

        private static bool AnyKeyPressed()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.anyKey.wasPressedThisFrame && !keyboard.escapeKey.wasPressedThisFrame)
                return true;
            var mouse = Mouse.current;
            if (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame))
                return true;
            var pad = Gamepad.current;
            return pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame ||
                                   pad.buttonWest.wasPressedThisFrame || pad.buttonNorth.wasPressedThisFrame);
        }

        private void UpdateIdle(float now, float dt)
        {
            foreach (var die in _dice)
            {
                Vector3 p = die.IdleCenter;
                if (die.Orbit)
                {
                    float a = die.IdlePhase + now * 0.7f;
                    p += new Vector3(Mathf.Cos(a) * die.IdleRadius, Mathf.Sin(now * 1.3f + die.IdlePhase) * 0.12f, Mathf.Sin(a) * die.IdleRadius * 0.55f);
                }
                else
                {
                    p += Vector3.up * Mathf.Sin(now * 1.6f) * 0.12f;
                }
                die.Transform.localPosition = p;
                die.Transform.localRotation = Quaternion.Euler(new Vector3(23f, 41f, 13f) * dt * (die.Orbit ? 1.8f : 1f)) * die.Transform.localRotation;
            }
        }

        private void StartRoll()
        {
            SetPhase(Phase.Rolling);
            _flash = 0.5f;
            TopDownCamera.Shake(0.15f);
            foreach (var die in _dice)
            {
                die.Start = die.Transform.localPosition;
                die.AngularAxis = Random.onUnitSphere;
                die.AngularSpeed = Random.Range(950f, 1400f);
                die.Result = Random.Range(0, die.FaceNormals.Length);
            }
        }

        private void UpdateRoll(float dt)
        {
            float u = Mathf.Clamp01(_phaseTime / RollTime);
            foreach (var die in _dice)
            {
                // Вперёд к месту, где ляжет: бросок вверх, потом затухающие подскоки по лотку
                float travel = 1f - Mathf.Pow(1f - u, 3f);
                Vector3 flat = Vector3.Lerp(new Vector3(die.Start.x, 0f, die.Start.z), new Vector3(die.Rest.x, 0f, die.Rest.z), travel);
                float drop = (die.Start.y + 0.9f - die.RestHeight) * Mathf.Pow(1f - u, 3f);
                float bounce = Mathf.Abs(Mathf.Sin(u * Mathf.PI * 3.4f)) * 0.9f * Mathf.Exp(-3.2f * u);
                flat.y = die.RestHeight + drop + bounce;
                die.Transform.localPosition = flat;

                float speed = die.AngularSpeed * Mathf.Exp(-2.4f * _phaseTime);
                die.Transform.localRotation = Quaternion.AngleAxis(speed * dt, die.AngularAxis) * die.Transform.localRotation;
                if (bounce < 0.04f && Random.value < 0.15f)
                    die.AngularAxis = Vector3.Slerp(die.AngularAxis, Random.onUnitSphere, 0.5f).normalized; // удар о лоток
            }
        }

        private void StartSettle()
        {
            SetPhase(Phase.Settling);
            Vector3 cameraLocal = _rig.transform.InverseTransformPoint(_camera.transform.position);
            Vector3 cameraUp = _rig.transform.InverseTransformDirection(_camera.transform.up);
            foreach (var die in _dice)
            {
                die.SettleFrom = die.Transform.localRotation;
                Vector3 toCamera = (cameraLocal - die.Rest).normalized;
                // Грань с результатом — к камере, цифра — «головой» вверх
                var face = Quaternion.LookRotation(die.FaceNormals[die.Result], die.FaceUps[die.Result]);
                var goal = Quaternion.LookRotation(toCamera, cameraUp);
                die.SettleTo = goal * Quaternion.Inverse(face);
            }
        }

        private void UpdateSettle()
        {
            float u = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_phaseTime / SettleTime));
            foreach (var die in _dice)
            {
                die.Transform.localRotation = Quaternion.Slerp(die.SettleFrom, die.SettleTo, u);
                Vector3 p = Vector3.Lerp(die.Transform.localPosition, die.Rest, u);
                die.Transform.localPosition = p;
            }
        }

        private void CallDone()
        {
            if (_doneCalled)
                return;
            _doneCalled = true;
            var done = _onDone;
            _onDone = null;
            done?.Invoke();
        }

        private void Close()
        {
            CallDone();
            SetPhase(Phase.Closed);
            if (_rig != null)
                _rig.SetActive(false);
        }

        // =====================================================================
        // Экран
        // =====================================================================

        private void OnGUI()
        {
            if (_phase == Phase.Closed || _texture == null)
                return;
            GUI.depth = -12; // поверх карточек, пока уходим

            float scale = Mathf.Max(0.5f, Screen.height / 1080f);
            EnsureStyles(scale);
            float now = Time.unscaledTime;
            float appear = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((now - _openTime) / 0.35f));
            float leave = _phase == Phase.Leaving ? 1f - Mathf.Clamp01(_phaseTime / LeaveTime) : 1f;
            float alpha = appear * leave;

            bool fx = UiStylize.Begin();
            try
            {
                var previous = GUI.color;

                // Затемнение
                Fill(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0.01f, 0.01f, 0.03f, 0.72f * alpha));

                // Лоток
                float size = Mathf.Min(Screen.height * 0.56f, Screen.width * 0.48f) * Mathf.Lerp(0.92f, 1f, appear);
                var tray = new Rect((Screen.width - size) * 0.5f, Screen.height * 0.5f - size * 0.5f + 24f * scale, size, size);
                float border = Mathf.Max(2f, 3f * scale);
                Fill(new Rect(tray.x - 10f * scale, tray.y - 10f * scale, tray.width + 20f * scale, tray.height + 20f * scale), new Color(0.02f, 0.015f, 0.04f, 0.95f * alpha));
                GUI.color = new Color(1f, 1f, 1f, alpha);
                GUI.DrawTexture(tray, _texture, ScaleMode.StretchToFill, false);
                GUI.color = previous;
                Frame(tray, border, new Color(Accent.r, Accent.g, Accent.b, 0.8f * alpha));
                Frame(new Rect(tray.x - 7f * scale, tray.y - 7f * scale, tray.width + 14f * scale, tray.height + 14f * scale), Mathf.Max(1f, 1.5f * scale),
                    new Color(Accent.r, Accent.g, Accent.b, 0.3f * alpha));
                foreach (var corner in new[] { new Vector2(tray.x, tray.y), new Vector2(tray.xMax, tray.y), new Vector2(tray.x, tray.yMax), new Vector2(tray.xMax, tray.yMax) })
                    Diamond(corner, 9f * scale, new Color(Accent.r, Accent.g, Accent.b, alpha));

                // Заголовок
                var title = new Rect(0f, tray.y - 118f * scale, Screen.width, 70f * scale);
                Outlined(title, Spaced("БРОСОК СУДЬБЫ"), _titleStyle, new Color(1f, 1f, 1f, alpha), 2.5f * scale);

                // Подпись снизу
                var sub = new Rect(0f, tray.yMax + 22f * scale, Screen.width, 40f * scale);
                switch (_phase)
                {
                    case Phase.Waiting:
                        float pulse = 0.6f + 0.4f * Mathf.Sin(now * 4f);
                        Outlined(sub, "Нажми любую клавишу — бросить кости", _subStyle, new Color(Accent.r, Accent.g, Accent.b, alpha * pulse), 2f * scale);
                        break;
                    case Phase.Rolling:
                    case Phase.Settling:
                        Outlined(sub, "Кости катятся…", _subStyle, new Color(Accent.r, Accent.g, Accent.b, alpha * 0.8f), 2f * scale);
                        break;
                    default:
                        DrawResult(tray, sub, scale, alpha);
                        break;
                }

                GUI.color = previous;
            }
            finally
            {
                if (fx)
                    UiStylize.End(_phase == Phase.Rolling && _phaseTime < 0.15f ? 0.5f : 0f);
            }
        }

        private void DrawResult(Rect tray, Rect sub, float scale, float alpha)
        {
            int value = _dice[0].Result + 1;
            float t = _phase == Phase.Result ? _phaseTime : ResultTime;
            float pop = 1f + 0.35f * Mathf.Exp(-6f * t) * Mathf.Cos(t * 18f);
            bool crit = value == 20, fail = value == 1;
            Color color = crit ? GlowCyan : fail ? FailRed : Color.white;
            color.a = alpha;

            float h = 150f * scale * pop;
            var numberRect = new Rect(0f, tray.y - h * 0.5f + 8f * scale, Screen.width, h);
            int baseSize = _numberStyle.fontSize;
            _numberStyle.fontSize = Mathf.RoundToInt(baseSize * pop);
            Outlined(numberRect, value.ToString(), _numberStyle, color, 4f * scale);
            _numberStyle.fontSize = baseSize;

            string caption = crit ? "КРИТИЧЕСКИЙ УСПЕХ!" : fail ? "Провал… но дар всё равно твой" : value >= 15 ? "Удача на твоей стороне" : "Души Башни сделали выбор";
            Outlined(sub, caption, crit ? _titleStyle : _captionStyle, color, 2f * scale);
        }

        private void EnsureStyles(float scale)
        {
            if (_titleStyle != null && Mathf.Approximately(scale, _styleScale))
                return;
            _styleScale = scale;
            if (_font == null)
                _font = Font.CreateDynamicFontFromOSFont(new[] { "Georgia", "Cambria", "Palatino Linotype", "Times New Roman", "Arial" }, 48);

            GUIStyle Make(int size, FontStyle style)
            {
                var s = new GUIStyle(GUI.skin.label)
                {
                    font = _font,
                    fontSize = Mathf.RoundToInt(size * scale),
                    fontStyle = style,
                    alignment = TextAnchor.MiddleCenter,
                    wordWrap = false,
                };
                return s;
            }

            _titleStyle = Make(46, FontStyle.Bold);
            _subStyle = Make(26, FontStyle.Italic);
            _captionStyle = Make(30, FontStyle.Italic);
            _numberStyle = Make(120, FontStyle.Bold);
        }

        private static string Spaced(string text) => string.Join(" ", text.ToCharArray());

        private static void Fill(Rect rect, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
        }

        private static void Frame(Rect rect, float width, Color color)
        {
            Fill(new Rect(rect.x, rect.y, rect.width, width), color);
            Fill(new Rect(rect.x, rect.yMax - width, rect.width, width), color);
            Fill(new Rect(rect.x, rect.y, width, rect.height), color);
            Fill(new Rect(rect.xMax - width, rect.y, width, rect.height), color);
        }

        private static void Diamond(Vector2 center, float radius, Color color)
        {
            var matrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(45f, center);
            Fill(new Rect(center.x - radius * 0.5f, center.y - radius * 0.5f, radius, radius), color);
            GUI.matrix = matrix;
        }

        private static void Outlined(Rect rect, string text, GUIStyle style, Color color, float width)
        {
            GUI.color = Color.white; // иначе текст красится цветом последней рамки
            style.normal.textColor = new Color(0.02f, 0.02f, 0.05f, 0.8f * color.a);
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI * 0.25f;
                GUI.Label(new Rect(rect.x + Mathf.Cos(a) * width, rect.y + Mathf.Sin(a) * width, rect.width, rect.height), text, style);
            }
            style.normal.textColor = color;
            GUI.Label(rect, text, style);
        }

        // =====================================================================
        // Сцена с костями: лоток, d20, две d6, своя камера в маленькую текстуру
        // =====================================================================

        private void EnsureRig()
        {
            if (_rig != null)
                return;

            var shader = Shader.Find("Adilet/DiceFacet") ?? Shader.Find("Adilet/PS1 Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            Material MakeMaterial(Texture2D texture, Color rim)
            {
                var m = new Material(shader) { name = "Dice" };
                m.SetTexture("_BaseMap", texture);
                m.SetColor("_BaseColor", Color.white);
                if (m.HasProperty("_RimColor"))
                    m.SetColor("_RimColor", rim);
                if (m.HasProperty("_WorldUV"))
                    m.SetFloat("_WorldUV", 0f);
                _materials.Add(m);
                return m;
            }

            _rig = new GameObject("SoulDiceRig");
            _rig.transform.position = RigPosition;
            DontDestroyOnLoad(gameObject);
            _rig.transform.SetParent(transform, true);

            // Лоток: тёмный бархат с золотым кольцом
            var tray = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(tray.GetComponent<Collider>());
            tray.name = "Tray";
            tray.transform.SetParent(_rig.transform, false);
            tray.transform.localPosition = new Vector3(0f, -0.12f, 0f);
            tray.transform.localScale = new Vector3(6.8f, 0.12f, 6.8f);
            var trayMaterial = MakeMaterial(FeltTexture(), new Color(0.35f, 0.45f, 0.7f));
            trayMaterial.SetFloat("_RimStrength", 0.15f);
            tray.GetComponent<Renderer>().sharedMaterial = trayMaterial;

            // d20 — посередине, крупная
            var d20 = new Die
            {
                Material = MakeMaterial(D20Texture(), new Color(0.65f, 0.85f, 1f)),
                IdleCenter = new Vector3(0f, 1.25f, 0.1f),
                Rest = new Vector3(0f, 0.8f, 0.15f),
                RestHeight = 0.8f,
            };
            d20.Transform = CreateDie("D20", BuildD20(0.8f, out d20.FaceNormals, out d20.FaceUps), d20.Material);
            _dice.Add(d20);

            // Две d6 — кружат вокруг
            var d6Texture = D6Texture();
            for (int i = 0; i < 2; i++)
            {
                var d6 = new Die
                {
                    Material = MakeMaterial(d6Texture, new Color(0.55f, 0.82f, 1f)),
                    IdleCenter = new Vector3(0f, 1.05f, 0.1f),
                    IdleRadius = 1.9f,
                    IdlePhase = i * Mathf.PI,
                    Orbit = true,
                    Rest = i == 0 ? new Vector3(-1.65f, 0.31f, -0.45f) : new Vector3(1.6f, 0.31f, 0.5f),
                    RestHeight = 0.31f,
                };
                d6.Transform = CreateDie("D6_" + i, BuildD6(0.31f, out d6.FaceNormals, out d6.FaceUps), d6.Material);
                _dice.Add(d6);
            }

            // Камера: сверху-спереди, в маленькую текстуру (пиксели как PS1)
            _texture = new RenderTexture(208, 208, 16, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point, name = "SoulDice" };
            var cameraGo = new GameObject("DiceCamera");
            cameraGo.transform.SetParent(_rig.transform, false);
            cameraGo.transform.localPosition = new Vector3(0f, 3.1f, -6.3f);
            cameraGo.transform.LookAt(_rig.transform.TransformPoint(new Vector3(0f, 0.45f, 0f)));
            _camera = cameraGo.AddComponent<Camera>();
            _camera.targetTexture = _texture;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = Backdrop;
            _camera.fieldOfView = 34f;
            _camera.nearClipPlane = 0.2f;
            _camera.farClipPlane = 30f;
            _camera.allowHDR = false;
            _camera.allowMSAA = false;
            _camera.depth = -50f;

            _rig.SetActive(false);
        }

        private Transform CreateDie(string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_rig.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            return go.transform;
        }

        // ---- Меши -------------------------------------------------------------

        /// <summary>Двадцатигранник: у каждой грани свой треугольник в атласе (число 1…20), нормаль и «верх» цифры.</summary>
        private static Mesh BuildD20(float radius, out Vector3[] normals, out Vector3[] ups)
        {
            float p = (1f + Mathf.Sqrt(5f)) * 0.5f;
            Vector3[] v =
            {
                new(-1, p, 0), new(1, p, 0), new(-1, -p, 0), new(1, -p, 0),
                new(0, -1, p), new(0, 1, p), new(0, -1, -p), new(0, 1, -p),
                new(p, 0, -1), new(p, 0, 1), new(-p, 0, -1), new(-p, 0, 1),
            };
            for (int i = 0; i < v.Length; i++)
                v[i] = v[i].normalized * radius;
            int[] f =
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11,
                1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9,
                4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };

            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            normals = new Vector3[20];
            ups = new Vector3[20];
            for (int face = 0; face < 20; face++)
            {
                Vector3 a = v[f[face * 3]], b = v[f[face * 3 + 1]], c = v[f[face * 3 + 2]];
                Vector3 center = (a + b + c) / 3f;
                // Лицевая сторона — наружу (по часовой, если смотреть снаружи)
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), center) < 0f)
                    (b, c) = (c, b);
                normals[face] = center.normalized;
                ups[face] = (a - center).normalized; // вершина a — «верх» цифры

                int column = face % 4, row = face / 4;
                Vector2 Cell(float x, float y) => new((column + x) / 4f, (row + y) / 5f);
                int start = vertices.Count;
                vertices.Add(a); uvs.Add(Cell(0.5f, 0.92f));
                vertices.Add(b); uvs.Add(Cell(0.92f, 0.17f));
                vertices.Add(c); uvs.Add(Cell(0.08f, 0.17f));
                triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
            }

            var mesh = new Mesh { name = "D20" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Кубик: грани 1…6 (противоположные дают 7), у каждой — своя клетка атласа 3 × 2.</summary>
        private static Mesh BuildD6(float half, out Vector3[] normals, out Vector3[] ups)
        {
            // Значение грани → нормаль и «верх»
            normals = new[] { Vector3.up, Vector3.right, Vector3.forward, Vector3.back, Vector3.left, Vector3.down };
            ups = new[] { Vector3.forward, Vector3.up, Vector3.up, Vector3.up, Vector3.up, Vector3.back };

            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            for (int face = 0; face < 6; face++)
            {
                Vector3 n = normals[face], u = ups[face];
                Vector3 r = Vector3.Cross(u, -n); // «вправо», если смотреть на грань снаружи
                Vector3 center = n * half;
                int column = face % 3, row = face / 3;
                Vector2 Cell(float x, float y) => new((column + x) / 3f, (row + y) / 2f);
                Vector3 bl = center - r * half - u * half, tl = center - r * half + u * half;
                Vector3 tr = center + r * half + u * half, br = center + r * half - u * half;
                int start = vertices.Count;
                vertices.Add(bl); uvs.Add(Cell(0.02f, 0.02f));
                vertices.Add(tl); uvs.Add(Cell(0.02f, 0.98f));
                vertices.Add(tr); uvs.Add(Cell(0.98f, 0.98f));
                vertices.Add(br); uvs.Add(Cell(0.98f, 0.02f));
                bool flip = Vector3.Dot(Vector3.Cross(tl - bl, tr - bl), n) < 0f;
                if (!flip)
                {
                    triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
                    triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 3);
                }
                else
                {
                    triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 1);
                    triangles.Add(start); triangles.Add(start + 3); triangles.Add(start + 2);
                }
            }

            var mesh = new Mesh { name = "D6" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // ---- Текстуры ----------------------------------------------------------

        private static readonly string[] Digits =
        {
            "111101101101111", "010110010010111", "111001111100111", "111001111001111", "101101111001001",
            "111100111001111", "111100111101111", "111001001001001", "111101111101111", "111101111001111",
        };

        private static float Noise(int x, int y, int seed)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + seed * 144665;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
            }
        }

        private static Texture2D NewTexture(int width, int height, string name) =>
            new(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = name };

        /// <summary>Атлас d20: 4 × 5 клеток по 64 px, в каждой — треугольник белого камня, гравированный край и тёмное число (20 — голубое).</summary>
        private static Texture2D D20Texture()
        {
            const int cell = 64;
            var texture = NewTexture(cell * 4, cell * 5, "D20Faces");
            var ivory = new Color(0.9f, 0.92f, 0.95f);      // белый камень, как стены Башни
            var engraved = new Color(0.64f, 0.68f, 0.76f);
            var ink = new Color(0.1f, 0.12f, 0.2f);          // тёмно-синие цифры
            var goldInk = new Color(0.12f, 0.62f, 0.88f);    // 20 — голубое свечение
            for (int face = 0; face < 20; face++)
            {
                int ox = (face % 4) * cell, oy = (face / 4) * cell;
                for (int y = 0; y < cell; y++)
                for (int x = 0; x < cell; x++)
                {
                    float shade = 1f + (Noise(x + ox, y + oy, 3) - 0.5f) * 0.08f;
                    float u = (x + 0.5f) / cell, v = (y + 0.5f) / cell;
                    // Расстояние до краёв треугольника (верх 0.5,0.92; низ 0.08…0.92 на 0.17) — гравированная кромка
                    float edgeBottom = v - 0.17f;
                    float edgeLeft = (u - 0.08f) * 0.75f / 0.42f - (v - 0.17f);
                    float edgeRight = (0.92f - u) * 0.75f / 0.42f - (v - 0.17f);
                    float inner = Mathf.Min(edgeBottom, Mathf.Min(edgeLeft * 0.5f, edgeRight * 0.5f));
                    Color c = ivory * shade;
                    if (inner > 0.03f && inner < 0.055f)
                        c = engraved;
                    texture.SetPixel(ox + x, oy + y, c);
                }

                // Число по центру треугольника (центр — y ≈ 0.42 клетки), шрифт 3 × 5, масштаб 3
                int number = face + 1;
                string text = number.ToString();
                const int pixel = 3, glyphW = 3 * pixel, gap = 3;
                int width = text.Length * glyphW + (text.Length - 1) * gap;
                int left = ox + (cell - width) / 2, bottom = oy + Mathf.RoundToInt(cell * 0.42f) - 7;
                Color color = number == 20 ? goldInk : ink;
                for (int k = 0; k < text.Length; k++)
                {
                    string glyph = Digits[text[k] - '0'];
                    for (int gy = 0; gy < 5; gy++)
                    for (int gx = 0; gx < 3; gx++)
                    {
                        if (glyph[gy * 3 + gx] != '1')
                            continue;
                        for (int py = 0; py < pixel; py++)
                        for (int px = 0; px < pixel; px++)
                            texture.SetPixel(left + k * (glyphW + gap) + gx * pixel + px, bottom + (4 - gy) * pixel + py, color);
                    }
                }
                if (number == 6 || number == 9) // точка-подчёркивание, как на настоящих костях
                    for (int px = 0; px < pixel; px++)
                    for (int py = 0; py < 2; py++)
                        texture.SetPixel(left + width + 2 + px, bottom + py, color);
            }
            texture.Apply();
            return texture;
        }

        /// <summary>Атлас d6: 3 × 2 клетки по 48 px — тёмный сланец с фаской и светлые голубые точки.</summary>
        private static Texture2D D6Texture()
        {
            const int cell = 48;
            var texture = NewTexture(cell * 3, cell * 2, "D6Faces");
            var obsidian = new Color(0.16f, 0.18f, 0.25f);
            var bevel = new Color(0.3f, 0.33f, 0.43f);
            var pip = new Color(0.82f, 0.95f, 1f);
            Vector2[][] layouts =
            {
                new[] { new Vector2(0.5f, 0.5f) },
                new[] { new Vector2(0.27f, 0.73f), new Vector2(0.73f, 0.27f) },
                new[] { new Vector2(0.27f, 0.73f), new Vector2(0.5f, 0.5f), new Vector2(0.73f, 0.27f) },
                new[] { new Vector2(0.27f, 0.27f), new Vector2(0.27f, 0.73f), new Vector2(0.73f, 0.27f), new Vector2(0.73f, 0.73f) },
                new[] { new Vector2(0.27f, 0.27f), new Vector2(0.27f, 0.73f), new Vector2(0.5f, 0.5f), new Vector2(0.73f, 0.27f), new Vector2(0.73f, 0.73f) },
                new[] { new Vector2(0.27f, 0.25f), new Vector2(0.27f, 0.5f), new Vector2(0.27f, 0.75f), new Vector2(0.73f, 0.25f), new Vector2(0.73f, 0.5f), new Vector2(0.73f, 0.75f) },
            };
            for (int face = 0; face < 6; face++)
            {
                int ox = (face % 3) * cell, oy = (face / 3) * cell;
                for (int y = 0; y < cell; y++)
                for (int x = 0; x < cell; x++)
                {
                    float shade = 1f + (Noise(x + ox, y + oy, 5) - 0.5f) * 0.12f;
                    bool edge = x < 3 || y < 3 || x >= cell - 3 || y >= cell - 3;
                    Color c = (edge ? bevel : obsidian) * shade;
                    var uv = new Vector2((x + 0.5f) / cell, (y + 0.5f) / cell);
                    foreach (var p in layouts[face])
                        if ((uv - p).magnitude < 0.095f)
                            c = (uv - p).magnitude < 0.06f ? pip : pip * 0.6f;
                    texture.SetPixel(ox + x, oy + y, c);
                }
            }
            texture.Apply();
            return texture;
        }

        /// <summary>Бархат лотка: тёмно-синий ворс, светлое кольцо по краю и тонкое внутреннее.</summary>
        private static Texture2D FeltTexture()
        {
            const int size = 128;
            var texture = NewTexture(size, size, "DiceFelt");
            var felt = new Color(0.13f, 0.15f, 0.24f);
            var gold = new Color(0.72f, 0.84f, 1f);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size - 0.5f, v = (y + 0.5f) / size - 0.5f;
                float r = Mathf.Sqrt(u * u + v * v);
                float n = Noise(x, y, 7) * 0.6f + Noise(x / 2, y / 2, 8) * 0.4f;
                Color c = felt * (0.85f + n * 0.3f) * Mathf.Lerp(1.15f, 0.75f, r * 2f);
                if (r > 0.44f && r < 0.47f)
                    c = gold * (0.85f + n * 0.25f);
                else if (r > 0.31f && r < 0.318f)
                    c = Color.Lerp(c, gold, 0.45f);
                texture.SetPixel(x, y, c);
            }
            texture.Apply();
            return texture;
        }
    }
}
