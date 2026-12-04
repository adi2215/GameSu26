# Шахматные фигуры (головоломка этажа 2)

Король, ладья и пешка размером с героиню: 3.2 м, 2.5 м и 1.9 м, основание радиусом 0.95 м (клетка доски 3 м). Low-poly, flat shading.
Ещё два FBX: `SM_Chess_KingShards` (король, расколотый на 13 закрытых осколков; pivot у каждого в центре) и `SM_Chess_Key` (ключ ~1.3 м).

- `Scripts/BuildChessPieces.py` — процедурные модели. В Blender: `exec` → `build()` → `export(scene)`.
  Скрипт пишет `Export/SM_Chess_{King,Rook,Pawn}.fbx`, копии в `Assets/_Project/Isatay/Art/Props/Chess/Models/` и `Blender/ChessPieces.blend`.
- Цвет задаётся в Unity двумя материалами: `Art/Props/Chess/Materials/M_Chess_White` и `M_Chess_Black` (шейдер Adilet/PS1 Lit).
- Доску, расстановку и логику собирает `IsatayFloor02Chess.cs` (`Tools → Isatay → Build Floor 02`).
  Скрипты: `ChessPuzzle` (толкание и проверка мата), `ChessPiece`, `ChessReset` (камень сброса).

Задача: мат в 1 ход на доске 5×5. Решение: ладья e1–e5.
При мате чёрный король раскалывается (`ChessKingDeath`), из него выпадает ключ (`ChessKey`). Подобрать ключ (E) — головоломка решена, врата Стража открываются.
Ключ — материал `M_Chess_Key`.
