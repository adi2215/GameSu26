# Флюгер (NPC, этаж 2)

Высокая фигура в тёмном плаще с капюшоном и чёрной пустотой вместо лица, опирается на кривую трость.
Над головой парят стрела флюгера (чёрная) и крест сторон света. Это отдельные объекты, они крутятся независимо.

- `Scripts/BuildFlyuger.py` — процедурная модель (bmesh, 860 треугольников, flat shading).
  В Blender: `exec` файла → `build()` → `export(scene)`.
  Скрипт пишет `Export/SM_Flyuger.fbx`, копию в `Assets/_Project/Isatay/Art/Characters/Flyuger/Models/` и `Blender/Flyuger.blend`.
- Объекты: `Flyuger_Robe`, `Flyuger_Void`, `Flyuger_Arms`, `Flyuger_Cane`, `Flyuger_Arrow`, `Flyuger_Cross`.
  У стрелы и креста pivot в центре, чтобы они вращались вокруг вертикали.
- Unity: **Tools → Isatay → Build Flyuger Prefab** создаёт материалы (PS1 Lit) и `Prefabs/Flyuger.prefab`
  с компонентами `Adilet.Npc` (реплики) и `Isatay.Weathervane` (вращение; стрела указывает на шахматную доску, после решения головоломки разворачивается к вратам Стража).
- На этаж 2 Флюгер ставится сборщиком `Tools → Isatay → Build Floor 02` (центральная платформа, у моста от Врат).
