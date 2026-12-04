# Инкубатор — босс этажа 2

Паук-инкубатор: полое брюшко из костяной решётки, внутри мечутся 18 запертых душ.
Модель процедурная (low-poly, PS1). Ноги разбиты на сегменты (бедро и голень), их ставит процедурный IK в игре.

## Сборка модели

В Blender (через MCP или консоль Python):

```python
ns = {}; exec(open("ArtSource/Isatay/Spider_Boss/Scripts/BuildSpiderBoss.py").read(), ns)
scene = ns["build"](); ns["export"](scene)
```

Скрипт создаёт отдельную сцену `SpiderBoss`, текущий файл не трогает.

Результат:

- `Blender/SpiderBoss.blend` — исходник.
- `Export/SM_SpiderBoss.fbx` — модель; копия лежит в `Assets/_Project/Isatay/Art/Bosses/Spider/Models`.
- `Assets/.../Models/SpiderBoss_Sockets.json` — тазики ног, клыки, центр брюшка и 18 точек душ внутри. Координаты в Unity, относительно стебелька.

## Части (меши в одном FBX)

| Меш | Pivot | Что это |
|---|---|---|
| `Spider_Thorax` | стебелёк | головогрудь, 8 красных глаз, шипы, тазики ног, красное свечение снизу |
| `Spider_Abdomen` | стебелёк | полое брюшко-инкубатор: внешняя хитиновая чаша, светящаяся внутренняя стенка, рёбра-решётка, шипы |
| `Spider_Fang` | основание | хелицера, в игре ставится дважды |
| `Spider_Femur` | тазик | бедро, вдоль +Z Unity, длина 3.4 |
| `Spider_Tibia` | колено | голень с когтем, вдоль +Z Unity, длина 4.3 |

Материалы `SP_Bone`, `SP_Chitin`, `SP_Glass`, `SP_Eye`, `SP_Claw` и `SP_Ember` в Unity подменяются на `M_Spider_*` (сборщик этажа 2).

## В игре

- Сборщик: `Assets/_Project/Isatay/Scripts/Editor/IsatayFloor02Spider.cs`. Он вызывается из **Tools/Isatay/Build Floor 02**.
- Масштаб: корпус и ноги уменьшены до 0.75 (`SpiderScale`).
- Скрипты: `Assets/_Project/Isatay/Scripts/Boss/`:
  - `SpiderLegs` — IK и походка;
  - `SpiderBoss` — позы, клыки, соты и смерть;
  - `CagedSoul` — души внутри брюшка;
  - `SpiderEncounter` — спуск на нити и победа;
  - атаки `Spider*Attack`, включая `SpiderClimbAttack` — подъём на стену логова.
- Мозг босса — `Adilet.BossBrain` (без изменений в коде Адилета).
