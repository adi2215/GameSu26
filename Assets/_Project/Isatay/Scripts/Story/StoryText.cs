using System;
using System.Collections.Generic;
using System.Reflection;
using Adilet;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Isatay
{
    /// <summary>
    /// ВСЕ сюжетные тексты игры в одном месте. Подставляет их в сериализованные поля компонентов при загрузке сцены
    /// (reflection, как GameAudioHooks), поэтому сцены и скрипты Адилета не трогаем: тексты в них остаются «старыми»,
    /// а игрок видит эти. Правишь реплику, правь здесь.
    ///
    /// Сюжет. Вела: искательница приключений. Души Башни: прежние искатели, павшие по дороге наверх. Они не могут уйти,
    /// пока живой не примет то, что они не успели, и зовут Велу наследницей: наследие это их недоделанный путь и остаток силы
    /// (сбор душ и дары это принятие наследства). Но принявший наследие становится сильнее и тяжелее, а Стражи этажей
    /// это те, кто принял слишком много и остался. Дверь на вершине открыта для того, кто несёт достаточно.
    /// Тон: мрачная сказка, коротко, тихо, без шуток.
    ///
    /// Не покрыто (строки зашиты в код Адилета, нужен его файл): две реплики Велы на лифте и балконе в Floor03Finale.cs.
    /// </summary>
    public class StoryText : MonoBehaviour
    {
        // ----- Этаж 1: подножие Башни ------------------------------------------------------------------

        public static readonly string[] KeeperLines =
        {
            "А… ещё одна. Давно живые не доходили до Врат.",
            "Башню строили, чтобы дотянуться до неба. Небо ответило, и теперь зовёт таких, как ты.",
            "Каждый этаж это целый мир, белый и пустой, и у каждого есть свой Страж. Бей, уходи рывком, стреляй, иного языка Башня не знает.",
            "Павшие не исчезли. Они ждут того, кто дойдёт дальше, и отдают ему всё, что не успели. Это зовут наследием.",
            "Берёшь наследие, становишься сильнее. И тяжелее. Страж каждого этажа когда-то тоже шёл за ним.",
            "Иди, наследница. Врата откроются тому, кто решился. Я свой выбор сделал у порога.",
        };

        public static readonly string[] KeeperRepeat = { "Врата ждут. Ступай, пока ты ещё легка." };

        // ----- Этаж 2: развилки над бездной ------------------------------------------------------------

        public static readonly string[] FlyugerLines =
        {
            "Ш-ш-ш... Ветер принёс путницу. Давно он не приносил ничего живого.",
            "Я Флюгер. Когда-то я шёл наверх, как ты. Присел передохнуть и забыл, куда смотрел.",
            "Стрела над моей головой ловит ветер. Крест помнит стороны света. Иногда они спорят.",
            "На востоке, за мостами, стоит каменная доска. Белым нужен один ход, чтобы чёрный король пал. Фигуры тяжёлые, но поддаются, если толкать.",
            "Поставишь мат, и печать на южных вратах спадёт.",
            "За ними ждёт Страж этажа. Он держит чужие души и зовёт это заботой. Ветер оттуда холодный... Не спеши.",
        };

        public static readonly string[] FlyugerRepeat =
        {
            "Смотри на мою стрелу, она знает дорогу. Сначала к доске, потом к Стражу.",
        };

        // ----- Правила подстановки ---------------------------------------------------------------------

        private sealed class Rule
        {
            public Type Type;
            public string Field;
            public object Value;                 // string или string[]
            public string MatchField, MatchValue; // применять только к компоненту, у которого MatchField == MatchValue
            public int Id;
            public FieldInfo Info;
        }

        private static readonly List<Rule> Rules = new();

        private static void Set(Type type, string field, string value, string matchField = null, string matchValue = null) =>
            Add(type, field, value, matchField, matchValue);

        private static void Set(Type type, string field, string[] value, string matchField = null, string matchValue = null) =>
            Add(type, field, value, matchField, matchValue);

        private static void Add(Type type, string field, object value, string matchField, string matchValue) =>
            Rules.Add(new Rule { Type = type, Field = field, Value = value, MatchField = matchField, MatchValue = matchValue, Id = Rules.Count });

        private static void BuildRules()
        {
            if (Rules.Count > 0)
                return;

            // --- Этаж 1
            // Призрак-проводник (GhostGuide) намеренно не трогаем: его реплики остаются оригинальными.

            Set(typeof(IntroDirector), "arrivalLine", "Столько следов у подножия… и ни одного обратно.");

            Set(typeof(Npc), "lines", KeeperLines, "speakerName", "Хранитель");
            Set(typeof(Npc), "repeatLines", KeeperRepeat, "speakerName", "Хранитель");

            Set(typeof(SuperTutorial), "line", "Чья-то сила проснулась в пушке… Сейчас!");

            Set(typeof(BossEncounter), "victoryTitle", "ДУША ОСВОБОЖДЕНА", "bossTitle", "СЛИЗЕНЬ");

            Set(typeof(SoulGifts), "subheader", "Души отдают тебе своё наследие. Выбери, что принять");
            Set(typeof(SoulGifts), "tutorialText", "Души отдают наследие. Нажми TAB и выбери, что принять");

            Set(typeof(TowerLift), "cardsSubheader", "Они отдают тебе наследие. Выбери, что принять");
            Set(typeof(TowerLift), "ghostLines", new[]
            {
                "Души Башни: «Мы не дошли. Дойди ты.»",
                "«Возьми нашу силу. Победи Стражей и отпусти нас»",
            });
            Set(typeof(TowerLift), "rideLines", new[]
            {
                "Башня поднимает тебя над облаками…",
                "Вдали виднеются другие башни. Другие Стражи. Другие павшие.",
            });

            // --- Этаж 2
            Set(typeof(Npc), "lines", FlyugerLines, "speakerName", "Флюгер");
            Set(typeof(Npc), "repeatLines", FlyugerRepeat, "speakerName", "Флюгер");

            Set(typeof(Floor02Arrival), "arrivalLine", "Мосты расходятся во все стороны. Кто-то выбрал не тот.");
            Set(typeof(BossGate), "openedLine", "Печать спала… За вратами чужие души и тот, кто их держит.");
            Set(typeof(ChessPuzzle), "solvedSubtitle", "Король пал, и печать тоже");
            Set(typeof(Floor02Lift), "rideLines", new[]
            {
                "Круг поднимается сквозь своды Башни…",
                "Наверху свет. Третий ярус. Чем выше, тем меньше следов.",
            });

            // --- Этаж 3
            Set(typeof(AngelBoss), "victoryTitle", "СЕРАФИМ ОСВОБОЖДЁН", "subtitle", "Страж вершины");
            Set(typeof(EndingScreen), "tagline", "Вела вошла в свет, неся наследие павших");
        }

        // ----- Подстановка -----------------------------------------------------------------------------

        private const BindingFlags AnyField = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        private readonly HashSet<long> _done = new();
        private readonly Dictionary<Type, List<Rule>> _byType = new();
        private float _timer;

        /// <summary>Сколько полей подставлено (для проверки).</summary>
        public int PatchedCount => _done.Count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<StoryText>() != null)
                return;
            var go = new GameObject("StoryText (Isatay)");
            DontDestroyOnLoad(go);
            go.AddComponent<StoryText>();
        }

        private void Awake()
        {
            BuildRules();
            foreach (var rule in Rules)
            {
                rule.Info = rule.Type.GetField(rule.Field, AnyField);
                if (rule.Info == null)
                {
                    Debug.LogWarning($"[StoryText] нет поля {rule.Type.Name}.{rule.Field}, реплика не будет подставлена");
                    continue;
                }
                if (!_byType.TryGetValue(rule.Type, out var list))
                    _byType[rule.Type] = list = new List<Rule>();
                list.Add(rule);
            }
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Scan();

        private void Update()
        {
            // Часть объектов появляется позже загрузки сцены (префаб финала, лифт на этаж 3), досматриваем раз в секунду
            _timer -= Time.unscaledDeltaTime;
            if (_timer > 0f)
                return;
            _timer = 1f;
            Scan();
        }

        private void Scan()
        {
            foreach (var pair in _byType)
            {
                var found = FindObjectsByType(pair.Key, FindObjectsInactive.Include, FindObjectsSortMode.None);
                foreach (var obj in found)
                {
                    foreach (var rule in pair.Value)
                    {
                        long key = ((long)obj.GetInstanceID() << 8) ^ rule.Id;
                        if (_done.Contains(key))
                            continue;
                        if (rule.MatchField != null)
                        {
                            var matchInfo = pair.Key.GetField(rule.MatchField, AnyField);
                            if (matchInfo == null || (matchInfo.GetValue(obj) as string) != rule.MatchValue)
                                continue;
                        }
                        rule.Info.SetValue(obj, rule.Value is string[] lines ? lines.Clone() : rule.Value);
                        _done.Add(key);
                    }
                }
            }
        }
    }
}
