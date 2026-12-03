# Башня — папка Адилета (этаж 01): полное описание

> Обновлено: 3 декабря 2026 · Папка: `Assets/_Project/Adilet` · Namespace: `Adilet`
> Для кого: Исатай (и любой ИИ-ассистент, которому вы дадите этот файл — готовый промпт в разделе 14).

---

## 0. Коротко (если нет времени читать всё)

- **Игра:** экшен с видом сверху под углом про подъём по огромной Башне. Каждый этаж — гигантское бело-серое «мегаструктурное» пространство, в конце этажа — **босс-головоломка**.
- **Кто что делает:** Адилет делает этаж 1 (`Assets/_Project/Adilet`, namespace `Adilet`). Исатай делает этаж 2 (`Assets/_Project/Isatay`, namespace `Isatay`). Общего Core пока **нет**, каждый работает в своей папке.
- **Что уже играется:** вертикальный срез этажа 1: пролог с видом на Башню → белый переход → NPC «Хранитель» → огромная тяжёлая дверь → обучение (бег, рывок, удар, стрельба) → босс **Слизень** (желейный куб, глотает и выплёвывает игрока). Плюс отдельная тест-сцена для боссов.
- **Как запустить:** открыть `Assets/_Project/Adilet/Scenes/Adilet_Floor01.unity` → Play.
- **Главная ловушка:** сцены Адилета **генерируются кодом** (меню `Tools/Adilet/...`). Ручные правки в сцене пропадут при пересборке. Правки нужно делать в билдере (раздел 12).
- **Чего нет:** переход между этажами (лифт), меню, пауза, сохранения, звук, анимации, модели, нормальный UI. Полный список — раздел 11.

---

## 1. Идея игры

**Сеттинг.** D&D-фэнтези, Вавилонская башня, мегаструктура, пустота (void). Это не тесный «tower dungeon» из коридоров: каждый этаж Башни — огромное светлое пространство с парящими обломками, колоннами и монолитами. Масштаб давит, игрок маленький.

**Герой.** Semi-Chibi персонаж. Камера сверху под углом, слева-сбоку (как в Hyper Light Drifter). Бой быстрый: бег, рывок с неуязвимостью, удар ближнего боя, выстрел.

**Цикл одного этажа:**
1. Прибытие на этаж.
2. Исследование и обучение механике этажа.
3. Дверь или головоломка.
4. Арена и **Страж этажа** (босс).
5. Лифт на следующий этаж.

**Боссы — главное в игре.** Босс — это головоломка (как в RGB: EXECUTION): у каждого свои правила, телеграфы атак и фазы. Победа = понять, как он устроен. Пример этажа 1: Слизень прыгает и давит, может проглотить игрока (надо вырываться), выплёвывает его с тяжёлыми экранными эффектами, на 50% HP впадает в «Бешенство».

**Референсы:** Hyper Light Drifter, NieR, RGB: EXECUTION, Crystar, Motorslice. Основа — D&D.

**Лор (то, что говорит Хранитель):** Башня, её этажи и Стражи этажей, испытание для входящего, врата. Тексты лежат в `Floor01Builder.cs` → `BuildKeeper`.

---

## 2. Визуальный стиль

- **PS1 + пиксели + дизеринг:** виртуальное разрешение 270 строк, PS1-матрица дизеринга 4×4, ограничение количества цветов, штриховка или скринтон в тенях, лёгкие сканлайны.
- **Геометрия в стиле PS1:** «дрожание» вершин, освещение по вершинам (Гуро), текстуры в мировых координатах (одинаковая плотность пикселей на любом кубе).
- **Палитра:** белый и серый, низкая насыщенность. Акценты: тёплый свет, красное свечение (опасность), полупрозрачное желе.
- **Ощущение удара:** radial blur, RGB split, хроматическая аберрация, motion blur, искажение линзы, белая вспышка, тряска камеры, hit-stop.
- **Документ со стилем:** Claude Doc «Стиль игры — теги и референсы» у Адилета. Он приватный, Адилет должен поделиться ссылкой.

---

## 3. Команда и правила работы

| | Адилет | Исатай |
|---|---|---|
| Папка | `Assets/_Project/Adilet` | `Assets/_Project/Isatay` |
| Namespace | `Adilet` | `Isatay` |
| Этаж | 1: вход в Башню, обучение, Слизень | 2 (папка пока пустая: Art, Prefabs, Scenes, Scripts) |

**Правила:**
1. Работаешь **только в своей папке**. Чужие файлы не правишь: нужна правка — попроси автора.
2. Во всех своих скриптах — свой namespace.
3. **Общие файлы** меняете только договорившись: `Packages/manifest.json`, `ProjectSettings/*`, `Assets/Settings/*` (там URP-ассеты, в том числе `PC_Renderer.asset`), `.gitignore`.
4. asmdef-файлов нет, всё компилируется в одну сборку (Assembly-CSharp). Поэтому классы Адилета **видны** из кода Исатая (`using Adilet;`). Как с этим быть, решите вдвоём:
   - **Вариант A — использовать как есть, только чтение.** Быстро, но если Адилет поменяет API, у Исатая может сломаться.
   - **Вариант B — скопировать нужное к себе** и сменить namespace на `Isatay`. Независимо, но код дублируется.
5. **Git:** перед работой делай `pull`. Коммить `.meta` вместе с файлами. Сцены Адилета большие (YAML 2–5 МБ), их перезаписывает билдер — конфликты в них решай пересборкой, а не ручным merge.

---

## 4. Техническая база

- **Unity 6.0 (6000.0.66f2).** Проект создавали в 6.3 и откатили на 6.0. Предупреждение `Missing types referenced from UniversalRenderPipelineGlobalSettings` — безвредное последствие отката, не обращай внимания.
- Из `manifest.json` удалены `com.unity.adaptiveperformance` и `com.unity.vectorgraphics`: в 6.0 они не резолвились.
- **URP 17, Forward+, Render Graph**, Linear color space.
- **Только новый Input System** (Active Input Handling = Input System Package). Старый `Input.GetKey` не работает. Файла `.inputactions` нет: все действия создаются в коде через `TestInput`.
- **В PC_Renderer включён SSAO.** У своих шейдеров делай проходы `DepthOnly` и `DepthNormals`, иначе SSAO даст артефакты.
- **Renderer Feature «Adilet Stylized Post»** добавлен в PC_Renderer (меню `3. Setup Stylized Post-Processing`). Пока в сцене нет Volume с override `StylizedPost`, он ничего не делает, так что сценам Исатая не мешает. **Не удаляйте его.** Если переключить Quality на уровень с другим renderer-ом, фичи там не будет.
- **UI сделан на IMGUI (`OnGUI`) — это временно.** Кириллица рисуется системным шрифтом.

---

## 5. Как запустить

1. Сделать `git pull`, открыть проект в Unity 6000.0.66f2, дождаться компиляции.
2. **Этаж 1:** открыть `Assets/_Project/Adilet/Scenes/Adilet_Floor01.unity` → Play.
   - Если сцена сломана или устарела: меню `Tools/Adilet/Build Floor 01 (Intro → Tutorial → Slime)` пересоздаст её.
   - Пролог пропускается клавишей Esc / Space / Enter. Чтобы при разработке он не играл совсем, сними галочку `Play Intro` у объекта с `IntroDirector` (при пересборке галочка вернётся).
3. **Тест боссов:** открыть `Adilet_BossTest.unity` или выполнить `Tools/Adilet/0. Build Boss Test Scene`. В сцене:
   - игрок;
   - манекен (HP 200);
   - тестовый голем `Boss_TestGolem` (HP 300, атаки Slam / Sweep / Charge / Shockwave);
   - парящая мегаструктура.
4. **Отдельные кнопки** — добавляют объект в любую открытую сцену:

| Меню | Что делает |
|---|---|
| `Tools/Adilet/1. Create Test Player` | Игрок + `TopDownCamera` на Main Camera |
| `Tools/Adilet/2. Create Training Dummy` | Манекен для ударов |
| `Tools/Adilet/3. Setup Stylized Post-Processing` | Volume с PS1-стилем + добавляет фичу в renderer |

Объекты из этих кнопок ссылаются на скрипты и материалы Адилета (см. правило 4 в разделе 3).

---

## 6. Управление

| Действие | Клавиатура / мышь | Геймпад (не тестировался) |
|---|---|---|
| Бег | WASD | Левый стик |
| Рывок (i-frames) | Space / Left Shift | Кнопка South |
| Удар ближнего боя (к курсору) | ЛКМ | Кнопка West |
| Выстрел (к курсору) | ПКМ | Правый триггер |
| Говорить / открыть | E | Кнопка North |
| Следующая реплика | E / Space / Enter / ЛКМ | Кнопка South |
| Вырваться из Слизня | Быстро жать Space (рывок) | — |
| Вращать камеру (только по горизонтали) | Зажать СКМ и вести мышь | Правый стик |
| Двигать камеру | Alt + СКМ | — |
| Повернуть камеру на 45° | Z / X | Левый бампер (влево) |
| Зум | Колесо мыши | — |
| Сбросить камеру | C | Нажатие правого стика |
| Пропустить пролог | Esc / Space / Enter | Start / South |

**Отладка** (клавиши F1–F4 и R работают, только когда босс активен):

| Клавиша | Действие |
|---|---|
| F1 | Начать бой |
| F2 | Следующая фаза |
| F3 | Убить босса |
| F4 | Бессмертие игрока |
| R | Сбросить арену |
| F12 | Показать / скрыть отладочную панель |

> Раньше поворот камеры был на Q/E. Его перенесли на Z/X, потому что E — это «Говорить/Открыть».

---

## 7. Что готово (по системам)

Все пути ниже — от `Assets/_Project/Adilet/`.

### 7.1 Бой — `Scripts/Combat/`
| Файл | Что это |
|---|---|
| `Team.cs` | `Neutral / Player / Enemy`, чтобы свои не били своих |
| `DamageInfo.cs` | Структура удара: Amount, Source, SourceTeam, HitPoint, Direction |
| `IDamageable.cs` | Интерфейс «можно ударить»: `Team`, `IsAlive`, `TakeDamage(in DamageInfo)` |
| `Health.cs` | HP, команда, неуязвимость; события `Damaged`, `HealthChanged`, `Died`; `Heal`, `ResetHealth` |
| `Hitbox.cs` | Триггер-зона урона: `Activate(damage)`, `Deactivate()`, событие `Hit`. Игнорирует владельца, свою команду и триггеры |
| `Projectile.cs` | Снаряд: `Projectile.Spawn(...)` (SphereCast, след, искры при попадании) |

### 7.2 Игрок и камера — `Scripts/Player/`
- **`TestPlayer.cs`** — временный игрок-заглушка (капсула).
  - Состояния: Normal, Attacking, Dashing, HitStun, Held (проглочен), Launched (выплюнут), Dead.
  - Бег 8.5 м/с с разгоном и торможением.
  - Рывок 5 м за 0.16 с с неуязвимостью; рывком можно прервать восстановление после удара.
  - Удар к курсору с выпадом, чередование замахов, след клинка, буфер ввода.
  - Выстрел с перезарядкой 0.22 с.
  - Hit-stop через `Time.timeScale` (0.02).
  - API: `InputEnabled`, `ResetPlayer`, `Teleport`, `Hold`, `Release`, `Launch`, `ConsumeStruggle`, `IsHeld`, `IsDashing`, `IsDead`, `Health`.
  - Параметры Animator (используются, если Animator есть): `Speed`, `Attack`, `Dash`, `Hit`, `Dead`.
- **`TopDownCamera.cs`** — основная камера.
  - Наклон 40°, поворот 45°, дистанция 18, FOV 35, упреждение по движению.
  - Вращение только по горизонтали (`allowPitchControl = false`).
  - Статические методы: `TopDownCamera.Shake(amount)`, `SnapToTarget()`, `SetTarget()`, `ResetView()`.
- **`TestInput.cs`** — создание действий Input System в коде: `CreateMove()`, `CreateButton(...)`, `CreateValue(...)`.
- **`OrbitCamera.cs`** — старая камера, **не используется** (можно удалить).

### 7.3 Фреймворк боссов — `Scripts/Boss/`
- **`BossBrain.cs`** — мозг босса.
  - Машина состояний на обычных C#-классах: `Idle → Chase → Attack → PhaseChange → Dead` (файлы в `Boss/States/`).
  - **Фазы** (`BossPhase`): порог HP, свой набор атак, множители скорости движения и скорости атак.
  - **Выбор атаки:** по дистанции, кулдауну и весу.
  - Хитбоксы: капсула для круга, коробка для прямоугольника.
  - Полёт (`BeginFlight` / `SetFlightPosition` / `EndFlight`) — для прыжков.
  - `AreaCenterOverride` — центр зоны удара не у босса (например, место приземления).
  - События: `StateChanged`, `TelegraphStarted`, `AttackStarted`, `AttackEnded`, `PhaseChanged`, `Defeated`.
  - Команды: `StartFight`, `ForceNextPhase`, `Kill`, `ResetBoss`, `SetTarget`.
- **`Data/BossAttack.cs`** — атака как **ScriptableObject** (меню `Create → Adilet → Boss Attack`).
  - Тайминги: telegraph / active / recovery.
  - Дистанции, кулдаун, вес, урон.
  - Форма зоны: Circle или Rectangle.
  - Наведение во время телеграфа, выпад, триггер Animator.
  - **Хуки для своей логики:** `OnTelegraphStart`, `OnTelegraphTick`, `OnActiveStart`, `OnActiveTick`, `OnRecoveryTick`, `OnEnd`. От этого класса наследуются особые атаки.
- **`TelegraphView.cs`** — круг или прямоугольник на земле, который заполняется до удара. В момент удара — белая вспышка, кольцо, пыль, тряска камеры.

### 7.4 Слизень — `Scripts/Boss/Slime/`
- **`SlimeController.cs`** — «тело» Слизня.
  - Сжатие и растяжение, желейное колыхание (шейдер `Jelly`, параметр `_WobbleAmount`).
  - Тень на земле во время прыжка.
  - Захват игрока (`TryCapture`), выплёвывание (`Spit`) с тяжёлыми эффектами `ScreenFx`, рёв (`Roar`).
  - Подсказка «жми Space, чтобы вырваться».
- **`JumpSlamAttack.cs`** — прыжок к игроку и удар при приземлении.
- **`SwallowAttack.cs`** — прыжок, затем попытка проглотить: держит, наносит урон тиками и выплёвывает.
- **`SpitAttack.cs`** — веер желейных снарядов.
- **Данные** (`Data/Floor01/`): `Slime_Jump`, `Slime_Swallow`, `Slime_Spit`, `Slime_Quake`.
- **Баланс:** HP 450.
  - Фаза «Голод»: Jump, Swallow, Spit.
  - Фаза «Бешенство» (с 50% HP): добавляется Quake, движение ×1.3, атаки ×1.25.

### 7.5 Арена и сюжет
- **`Arena/BossArena.cs`** — управляет боем.
  - Полоска HP босса (видна только во время боя), отладочные клавиши, kill plane.
  - Автосброс через 3 с после смерти игрока; событие `Defeated`.
  - `AutoStart` = бой начинается сам (тест-сцена); в Floor01 бой запускает `BossEncounter`.
- **`Story/IntroDirector.cs`** — пролог:
  - из белого — вид на Башню издалека, медленный пролёт камеры, титр «БАШНЯ / Пролог»;
  - белый переход → игрок у Башни (`Arrive()`);
  - туман меняется между видом издалека и геймплеем.
- **`Story/BossEncounter.cs`** — появление босса:
  1. игрок входит в зону → входные ворота закрываются;
  2. растёт тень, Слизень падает с 45 м, удар и эффекты;
  3. титр «СЛИЗЕНЬ / Страж Врат» → бой.
  - Победа: титр «ЭТАЖ ПРОЙДЕН», открываются выходные ворота.

### 7.6 Мир — `Scripts/World/`
| Файл | Что это |
|---|---|
| `ProximityInteractable.cs` | База для «подойди и нажми E»: подсказка, блокировка (`IsLocked`, `LockedText`) |
| `Npc.cs` | Диалог: имя, реплики, повторные реплики, `HasTalked`, событие `Finished` |
| `HeavyDoor.cs` | Огромная двустворчатая дверь: петли, угол 95°, открывается 6 с, свет изнутри. Заперта, пока не поговоришь с `requiredNpc` |
| `Gate.cs` | Ворота, которые опускаются и поднимаются: `Open()` / `Close()` |
| `TargetGate.cs` | Открывает `Gate`, когда все цели уничтожены |
| `BreakableTarget.cs` | Кристалл-мишень с `Health` |
| `TutorialZone.cs` | Зона: показывает подсказку и ставит чекпоинт |
| `FallRespawn.cs` | Упал ниже Y = −15 → возврат на чекпоинт, урон от падения не убивает |
| `FloatingObject.cs` | Парящие обломки (покачивание и вращение) |

### 7.7 UI, эффекты, рендер, утилиты
- **`UI/GameHud.cs`** (IMGUI, временно). Статические методы: `ShowHint`, `ClearHint`, `SetPrompt`, `ShowTitle`, `StartDialogue(speaker, lines, onEnd)`, `SetLetterbox`, `DialogueActive`.
- **`Vfx/ImpactVfx.cs`**: `ImpactVfx.Hit(point, dir, color)`, `Dust(point, radius, count)`, `Ring(center, radius)`.
- **`Rendering/StylizedPost.cs`** — VolumeComponent со всеми PS1-эффектами:
  - разрешение: `targetHeight`, `pixelSize`, `pixelMask`;
  - тени: `toneMode` (Off / Bayer / Halftone / Crosshatch), `toneScale`, `toneStrength`, `toneThreshold`, `toneEdgeMask`, `toneColor`;
  - цвет и дизеринг: `colorLevels`, `ditherStrength`, `ditherScale`, `scanlines`;
  - удары: `radialBlur`, `radialCenter`, `radialSamples`, `rgbSplit`, `rgbSplitAngle`;
  - переходы: `whiteFade`, `fadeColor`.
- **`Rendering/StylizedPostFeature.cs`** — Renderer Feature на Render Graph, рисует шейдер `Hidden/Adilet/StylizedPost`.
- **`Rendering/ScreenFx.cs`** — Volume с приоритетом 100 поверх профиля сцены: `ScreenFx.Pulse(radial, split, chromatic, motion, lens, white, duration, worldCenter)`, `SetWhite`, `FadeWhite`, `WhiteSettled`.
- **`Rendering/HitFlashVolume.cs`** — короткая вспышка при ударе: `HitFlashVolume.PulseAll(strength)`.
- **`Util/MeshUtil.cs`** — `CreateRoundedCube(...)`, меш скруглённого куба для Слизня.
- **`Debug/TrainingDummy.cs`** — манекен для ударов.

### 7.8 Шейдеры — `Art/Shaders/`
| Шейдер | Назначение |
|---|---|
| `PS1Lit.shader` (`Adilet/PS1 Lit`) | Основной шейдер геометрии. Параметры: `_SnapResolution` (дрожание, 0 = выкл), `_AffineStrength` (плывущие текстуры; сейчас 0, иначе текстуры «плывут»), `_WorldUV` / `_WorldUVScale`, `_LightSteps`, `_CameraFadeDistance` (стены растворяются дизерингом у камеры). Есть проходы DepthOnly и DepthNormals |
| `Jelly.shader` (`Adilet/Jelly`) | Полупрозрачное желе: задние грани, передние грани, колыхание, rim |
| `SoftParticle.shader` (`Adilet/SoftParticle`) | Дым и пыль, режим следа, аддитивный режим |
| `StylizedPost.shader` (`Hidden/Adilet/StylizedPost`) | Вся пост-обработка |

### 7.9 Редакторские билдеры — `Scripts/Editor/`
- **`AdiletSetupMenu.cs`** (`partial class`) — тест-сцена боссов и кнопки 1–3. Создаёт процедурные текстуры (`T_StoneTiles`, `T_Bricks`, `T_Rock`, `T_Panel`), материалы, профили Volume и атаки голема.
- **`Floor01Builder.cs`** — строит **всю** сцену этажа 1: материалы `M_F1_*`, Башню, вид издалека, площадь, дверь, обучение, Слизня, частицы, профиль `Adilet_Floor01Profile`.

### 7.10 Сгенерированные ассеты
- `Scenes/Adilet_Floor01.unity`, `Scenes/Adilet_BossTest.unity`
- `Settings/Adilet_StylizedProfile.asset`, `Adilet_HitFlashProfile.asset`, `Adilet_Floor01Profile.asset`
- `Data/BossTest/*` (атаки голема), `Data/Floor01/*` (атаки Слизня)
- `Art/Materials/*`, `Art/Textures/*`, `Art/Meshes/RoundedCube.asset`

---

## 8. Как всё связано

### 8.1 Сценарий этажа 1 (по шагам)
```
IntroDirector ── белый экран → пролёт камеры → титр → белый переход → Arrive()
      ↓
Площадь: Npc «Хранитель» (E) ── Finished ──► HeavyDoor разблокирована
      ↓
HeavyDoor (E) ── открывается 6 с ──► зал обучения
      ↓
TutorialZone ── подсказки «бег / рывок / удар / стрельба» + чекпоинты
      ↓
3 кристалла (BreakableTarget, ближний бой) ──► TargetGate ──► Gate_Melee открыт
      ↓
мост + 3 мишени для стрельбы ──► TargetGate ──► Gate_Bridge открыт
      ↓
BossEncounter (зона) ── Gate_Bridge закрывается, Слизень падает ──► BossArena.StartFight
      ↓
бой (BossBrain + SlimeController) ── Defeated ──► титр «ЭТАЖ ПРОЙДЕН», открывается выходной Gate
      ↓
платформа лифта (пока без функции)
```

### 8.2 Поток урона
```
TestPlayer ── ЛКМ ──► Hitbox.Activate ─┐
TestPlayer ── ПКМ ──► Projectile.Spawn ┼──► IDamageable.TakeDamage(DamageInfo)
BossBrain  ── атака ─► Hitbox ─────────┘            │
                                                Health
                       Damaged / HealthChanged / Died
                                                    │
        BossBrain (смена фазы), BreakableTarget, TrainingDummy, BossArena (HP-бар, сброс)
```

### 8.3 Поток атаки босса
```
BossBrain.TryPickAttack → BossAttackState
   Telegraph: OnTelegraphStart / OnTelegraphTick   → TelegraphView рисует зону
   Active:    OnActiveStart / OnActiveTick, Hitbox → TelegraphView: вспышка + ImpactVfx + Shake
   Recovery:  OnRecoveryTick → OnEnd
Особые атаки (JumpSlam / Swallow / Spit) — это наследники BossAttack.
В хуках они берут boss.GetComponent<SlimeController>() и вызывают его методы.
```

### 8.4 Глобальные статические API (можно вызывать откуда угодно)
| Вызов | Что делает |
|---|---|
| `ScreenFx.Pulse(radial, split, chromatic, motion, lens, white, duration, worldCenter)` | Удар по экрану |
| `ScreenFx.FadeWhite(target, duration)` / `SetWhite(v)` / `WhiteSettled` | Белые переходы |
| `TopDownCamera.Shake(amount)` | Тряска камеры |
| `ImpactVfx.Hit / Dust / Ring` | Искры, пыль, кольцо |
| `HitFlashVolume.PulseAll(strength)` | Вспышка при ударе |
| `GameHud.ShowHint / SetPrompt / ShowTitle / StartDialogue / SetLetterbox` | Интерфейс |

Если в сцене нет соответствующего объекта (`ScreenFx`, `GameHud`, `ImpactVfx`), вызовы молча ничего не делают.

---

## 9. Карта этажа 1 (координаты)

- Центр Башни (0, 0, 0), кольцо стен радиусом 60. Дверь на z = −60: 2 створки 5 × 28 м.
- **Снаружи:**
  - точка прибытия (0, 0, −130);
  - дорога z −140…−86;
  - площадь z −86…−60;
  - Хранитель (5.5, 0, −76);
  - статуи x ±14, z −66.
- **Обучение:**
  - зал z −60…−31;
  - комната ближнего боя z −31…−9: 3 кристалла по 30 HP;
  - `Gate_Melee` z −8.6;
  - мост z −9…12.6;
  - мишени для стрельбы (−13, 0, −3), (13, 0, 3), (−12, 0, 8), по 20 HP;
  - `Gate_Bridge` z 11.4 (он же входные ворота арены).
- **Арена:**
  - центр (0, 0, 33), радиус 21;
  - спавн игрока (0, 0, 17), спавн босса (0, 0, 37);
  - выходные ворота z 54.2, за ними платформа лифта.
- **Камера пролога:** летит от (−80, 35, −380) к (−50, 26, −300) и смотрит на (0, 150, 0).
- **Профиль Floor01:**
  - контраст 14, насыщенность −30;
  - Crosshatch: порог 0.15, сила 0.4;
  - targetHeight 270, colorLevels 20, dither 1.2, scanlines 0.1;
  - RGB split 0, хроматика 0.1.

---

## 10. Как сделать…

**…новую атаку босса без кода.** `Create → Adilet → Boss Attack`, настрой тайминги, форму и урон. Добавь ассет в список атак нужной фазы в `BossBrain`.

**…атаку с особой логикой.** Сделай класс-наследник `BossAttack`, переопредели нужные хуки (`OnActiveStart` и т. д.) и добавь `[CreateAssetMenu]`. Образец — `JumpSlamAttack.cs`.

**…нового босса.**
1. Объект с `Health` (team = Enemy), `BossBrain`, `Rigidbody` и коллайдером.
2. Фазы и атаки в `BossBrain`.
3. Компонент «тела» по образцу `SlimeController`: слушает события `BossBrain`, отвечает за визуал и особые механики.
4. `BossArena` со ссылками на босса, игрока и точки спавна.
5. Появление босса — по образцу `BossEncounter`.

Образец сборки кодом — `Floor01Builder.BuildSlime`.

**…поменять текст диалога или подсказок.** Тексты задаются в `Floor01Builder.cs` (`BuildKeeper` и функции обучения). Меняешь там → пересобираешь сцену. Если поменять только в инспекторе, при пересборке правка пропадёт.

**…настроить вид.**
- Общий вид — Volume-профиль `Settings/Adilet_Floor01Profile.asset` (компонент `StylizedPost` и стандартные override-ы URP).
- Дрожание и плывущие текстуры — параметры материала `PS1Lit`.
- **Не забудь** продублировать значения в билдере, иначе пересборка их перезапишет.

**…свой этаж (для Исатая).**
1. Создай сцену в `Assets/_Project/Isatay/Scenes`.
2. По желанию: кнопки 1 и 3 дадут игрока, камеру и PS1-стиль (с оговоркой про зависимость от папки Адилета).
3. Своего босса пиши в namespace `Isatay` — по образцу из раздела «…нового босса».

---

## 11. Что НЕ сделано / известные проблемы

**Не сделано:**
- [ ] **Переход между этажами:** лифт, загрузка следующей сцены, Persistent-сцена с аддитивной загрузкой, сервис переходов. Сейчас каждая сцена самостоятельная, платформа лифта ничего не делает.
- [ ] **Головоломка двери.** Сейчас «ключ» — это разговор с Хранителем.
- [ ] Главное меню, пауза, экран Game Over, сохранения, настройки.
- [ ] **Звук и музыка** — нет совсем.
- [ ] **Анимации:** Animator-параметры предусмотрены, но анимаций нет (процедурные заглушки).
- [ ] **Модели:** везде примитивы. Нет Semi-Chibi героя, Хранителя и нормальной модели Слизня.
- [ ] **UI на IMGUI** — временный, надо переделать (UI Toolkit или uGUI).
- [ ] Геймпад привязан, но **не тестировался**.
- [ ] Баланс и производительность не проверялись.
- [ ] D&D-элементы (характеристики, кубики, классы) — не начаты.

**Не проверено вживую:** открытие двери, ворота обучения, стрельба по мишеням, весь бой со Слизнем и его эффекты. Подтверждено скриншотами только начало: пролог, дорога, площадь, Хранитель, подсказка «[E] Открыть врата».

**Технические долги:**
- Hit-stop меняет глобальный `Time.timeScale` — может конфликтовать с будущей паузой.
- `OrbitCamera.cs` устарела, можно удалить.
- `TestPlayer` — заглушка; настоящего персонажа пока не делали (так договорились).

---

## 12. Подводные камни

1. **Сцены генерируются кодом.** `Build Floor 01` и `Build Boss Test Scene` создают сцену заново, и ручные правки в ней пропадают. Правь билдер (`Scripts/Editor/*.cs`) или договорись, что сцена дальше живёт вручную, а билдер больше не запускается.
2. **При пересборке перезаписываются материалы и Volume-профили.** Ассеты атак (`Data/*`), если уже есть, **не перезаписываются**: твои настройки атак сохраняются.
3. **Наслоение поверхностей.** Пол собран из кусков встык, без перекрытий. Если положить плоскость поверх другой плоскости, будет z-fighting и тёмные полосы от SSAO.
4. **Плывущие и растягивающиеся текстуры.** На полу и стенах `_SnapResolution = 0` и `_AffineStrength = 0`. Включишь — текстуры начнут плавать при движении камеры.
5. **Клавиша E занята взаимодействием.** Новые действия на E не вешай.
6. **Один Input System.** Через старый `Input.*` ничего работать не будет.
7. **Свои шейдеры при SSAO** требуют проходов DepthOnly и DepthNormals.

---

## 13. Предлагаемые следующие шаги (обсудить)

1. Проверить вживую весь этаж 1 и Слизня, починить найденное.
2. Договориться о переходе между этажами: кто делает лифт и Persistent-сцену (это общий код — нужна общая папка или решение «кто владелец»).
3. Звук: удары, прыжок Слизня, дверь, эмбиент.
4. Модель и анимации героя; замена `TestPlayer`.
5. Головоломка двери этажа 1.
6. UI на нормальном фреймворке.

---

## 14. Готовый промпт для ИИ-ассистента

Скопируй блок ниже в чат с ИИ и приложи этот README (и нужные скрипты).

```text
Ты — senior Unity-разработчик и помогаешь команде из двух человек (Адилет и Исатай) делать игру «Башня».

ИГРА: экшен с видом сверху под углом (камера сверху-слева, как Hyper Light Drifter) про подъём по Вавилонской
башне в D&D-фэнтези. Каждый этаж — огромное бело-серое мегаструктурное пространство с парящими обломками;
в конце этажа — Страж (босс-головоломка в духе RGB: EXECUTION: телеграфы, фазы, особые правила).
Цикл этажа: прибытие → обучение/исследование → дверь/головоломка → арена → босс → лифт наверх.
Стиль: PS1 + пикселизация (270 строк) + дизеринг 4x4 + штриховка в тенях; сильные эффекты удара
(radial blur, RGB split, хроматика, белая вспышка, тряска, hit-stop). Рефы: HLD, NieR, RGB: EXECUTION, Crystar, Motorslice.

ТЕХНИКА: Unity 6.0 (6000.0.66f2), URP 17, Forward+, Render Graph, Linear, ТОЛЬКО новый Input System
(действия создаются в коде через Adilet.TestInput, файла .inputactions нет). В PC_Renderer включён SSAO
(своим шейдерам нужны проходы DepthOnly и DepthNormals). UI пока IMGUI. asmdef нет.

ПРАВИЛА КОМАНДЫ: Адилет работает только в Assets/_Project/Adilet (namespace Adilet, этаж 1).
Исатай — только в Assets/_Project/Isatay (namespace Isatay, этаж 2). Общего Core нет.
Чужую папку не правим. Общие файлы (Packages/manifest.json, ProjectSettings, Assets/Settings/*) — только по договорённости.

ЧТО ЕСТЬ У АДИЛЕТА (см. README):
- Бой: Team, DamageInfo, IDamageable, Health (события Damaged/HealthChanged/Died), Hitbox, Projectile.Spawn.
- Игрок-заглушка TestPlayer (бег, рывок с i-frames, удар к курсору, выстрел, hit-stop, Hold/Release/Launch).
- Камера TopDownCamera (вращение только по горизонтали, Z/X поворот на 45°, static Shake).
- Фреймворк боссов: BossBrain (машина состояний Idle/Chase/Attack/PhaseChange/Dead, фазы по HP, выбор атаки
  по дистанции/кулдауну/весу, полёт, AreaCenterOverride, события); BossAttack — ScriptableObject с хуками
  OnTelegraphStart/Tick, OnActiveStart/Tick, OnRecoveryTick, OnEnd; TelegraphView; BossArena; BossEncounter.
- Босс Слизень: SlimeController + JumpSlamAttack, SwallowAttack, SpitAttack (наследники BossAttack).
- Мир: ProximityInteractable, Npc, HeavyDoor, Gate, TargetGate, BreakableTarget, TutorialZone, FallRespawn.
- Сюжет: IntroDirector (пролог с белым переходом).
- Глобальные API: ScreenFx.Pulse/FadeWhite, TopDownCamera.Shake, ImpactVfx.Hit/Dust/Ring,
  HitFlashVolume.PulseAll, GameHud.ShowHint/SetPrompt/ShowTitle/StartDialogue.
- Рендер: VolumeComponent StylizedPost + StylizedPostFeature (Render Graph), шейдеры Adilet/PS1 Lit, Adilet/Jelly,
  Adilet/SoftParticle.
- Сцены Adilet_Floor01 и Adilet_BossTest ГЕНЕРИРУЮТСЯ кодом (Tools/Adilet/...) — правки делать в билдерах
  (Scripts/Editor/Floor01Builder.cs, AdiletSetupMenu.cs), иначе они пропадут при пересборке.

НЕ СДЕЛАНО: переход между этажами (лифт, Persistent-сцена, аддитивная загрузка), головоломка двери,
меню/пауза/сохранения/Game Over, звук, анимации, модели (везде примитивы), нормальный UI, проверка геймпада,
баланс. Бой со Слизнем не проверен вживую. Hit-stop через глобальный Time.timeScale.

КАК МНЕ ПОМОГАТЬ:
- Пиши код только в папке и namespace того, кто спрашивает. Не меняй чужие файлы — предложи, что попросить у автора.
- Используй новый Input System, URP Render Graph API (Unity 6), без устаревших API.
- Сначала коротко объясни план, потом давай код целыми файлами с путями.
- Новых боссов делай по образцу BossBrain + BossAttack (ScriptableObject) + «тело» как SlimeController.
- Не усложняй игрока: TestPlayer — заглушка, настоящего персонажа пока не делаем.
- Пиши комментарии и тексты интерфейса на русском.
```
