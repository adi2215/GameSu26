# Серафим — босс этажа 3

Каменный обруч-12-угольник с крестом и золотым ядром. Внутри три обруча крутятся гироскопом, над обручем нимб,
по бокам шесть перьевых крыльев (верхняя, средняя и нижняя пары). Модель процедурная (low-poly, PS1).

## Сборка модели

В Blender (через MCP или консоль Python):

```python
ns = {}; exec(open("ArtSource/Isatay/Seraph/Scripts/BuildSeraph.py").read(), ns)
scene = ns["build"](); ns["export"](scene)
```

Скрипт создаёт отдельную сцену `Seraph`, текущий файл не трогает. Результат:

- `Blender/Seraph.blend` — исходник;
- `Export/SM_Seraph.fbx` — модель, копия в `Assets/_Project/Isatay/Art/Bosses/Seraph/Models`.

Части (отдельные меши): `Seraph_Frame`, `Seraph_Bronze`, `Seraph_Inlays`, `Seraph_Core`, `Seraph_HoopA/B/C`,
`Seraph_Halo`, `Seraph_Wing_UR/UL/MR/ML/LR/LL`. Pivot крыльев — в точке крепления к обручу.

## В игре

1. **Tools → Isatay → Build Seraph Prefab** (`IsatayBuildSeraph.cs`) — материалы PS1 Lit и префаб
   `Assets/_Project/Isatay/Resources/IsatayModels/SeraphModel.prefab` (нимб — `HaloFloat`, свет ядра).
2. `Scripts/Boss/Seraph/SeraphSkin.cs` сам цепляется к каждому `Adilet.AngelBoss` (код Адилета не тронут):
   выключает старый облик (октаэдр, пояс, нимб, ромбы) и ставит модель внутрь его `Visual`.
   - модель лицом к героине, наклон 24° к камере;
   - обручи крутятся вокруг разных осей, крылья машут; на замахе мечей — быстрее, шире, ярче;
   - вспышка свечения при попадании, в гневе (фаза 2) всё быстрее.
