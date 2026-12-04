using Adilet;
using UnityEditor;
using UnityEngine;

namespace Isatay.EditorTools
{
    /// <summary>
    /// Головоломка этажа 2 — шахматная доска 5×5 «мат в 1 ход» на восточной платформе.
    ///
    /// Позиция (белые снизу, ход белых):          5 | . . k . .
    ///   белые: Кр a1, Л e1, п b2                  4 | . p p p .
    ///   чёрные: Кр c5, п b4, c4, d4               3 | . . . . .
    ///   решение: Лe1–e5# (толкать ладью           2 | . P . . .
    ///   4 раза от белых к чёрным)                 1 | K . . . R
    ///                                                 a b c d e
    /// Белые со стороны моста (север), горизонтали растут к югу, вертикаль a — с востока.
    /// Фигуры: ArtSource/Isatay/Chess (BuildChessPieces.py), материалы — белый и чёрный.
    /// </summary>
    public static partial class IsatayFloor02Builder
    {
        private const string ChessRoot = Root + "/Art/Props/Chess";
        private const float ChessCell = 3f;

        private static readonly (ChessPiece.Kind Kind, bool White, Vector2Int Cell)[] ChessSetup =
        {
            (ChessPiece.Kind.King, true, new(0, 0)),
            (ChessPiece.Kind.Rook, true, new(4, 0)),
            (ChessPiece.Kind.Pawn, true, new(1, 1)),
            (ChessPiece.Kind.King, false, new(2, 4)),
            (ChessPiece.Kind.Pawn, false, new(1, 3)),
            (ChessPiece.Kind.Pawn, false, new(2, 3)),
            (ChessPiece.Kind.Pawn, false, new(3, 3)),
        };

        private static Transform BuildChessBoard(Transform parent, Pad pad, Floor02Puzzle puzzle, Mats m)
        {
            ConfigureChessModels();
            var white = ChessMaterial("M_Chess_White", new Color(0.86f, 0.84f, 0.78f), new Color(0.06f, 0.06f, 0.05f));
            var black = ChessMaterial("M_Chess_Black", new Color(0.07f, 0.07f, 0.085f), Color.black);
            var keyMaterial = ChessMaterial("M_Chess_Key", new Color(0.95f, 0.75f, 0.32f), new Color(0.9f, 0.6f, 0.15f) * 0.8f);

            const float thickness = 0.12f;
            var boardRoot = new GameObject("ChessBoard").transform;
            boardRoot.SetParent(parent, false);
            // Горизонтали растут от моста (север) к югу: локальная +Z доски = мировая −Z
            boardRoot.SetPositionAndRotation(pad.Center + Vector3.up * thickness, Quaternion.Euler(0f, 180f, 0f));

            float half = ChessPuzzle.Size * ChessCell * 0.5f;
            var cells = new GameObject("Cells").transform;
            cells.SetParent(boardRoot, false);
            for (int f = 0; f < ChessPuzzle.Size; f++)
            for (int r = 0; r < ChessPuzzle.Size; r++)
            {
                bool dark = (f + r) % 2 == 0; // a1 — тёмная, как на настоящей доске
                var pos = new Vector3((f - 2) * ChessCell, -thickness * 0.5f, (r - 2) * ChessCell);
                CreateBlock(PrimitiveType.Cube, $"Cell_{(char)('a' + f)}{r + 1}", cells, pos,
                    new Vector3(ChessCell, thickness, ChessCell), dark ? m.FloorDark : m.Floor, true);
            }

            // Рамка и красные угловые фонари (загораются белым, когда мат)
            var glow = new System.Collections.Generic.List<Renderer>();
            foreach (var (x, z, sx, sz) in new[] { (0f, half + 0.2f, half * 2f + 0.8f, 0.4f), (0f, -half - 0.2f, half * 2f + 0.8f, 0.4f),
                                                    (half + 0.2f, 0f, 0.4f, half * 2f), (-half - 0.2f, 0f, 0.4f, half * 2f) })
                CreateBlock(PrimitiveType.Cube, "Frame", boardRoot, new Vector3(x, -0.02f, z), new Vector3(sx, thickness + 0.04f, sz), m.Accent, false);
            foreach (float x in new[] { -half - 0.2f, half + 0.2f })
                foreach (float z in new[] { -half - 0.2f, half + 0.2f })
                {
                    CreateBlock(PrimitiveType.Cube, "Post", boardRoot, new Vector3(x, 0.6f, z), new Vector3(0.6f, 1.2f, 0.6f), m.Pillar, true);
                    var lamp = CreateBlock(PrimitiveType.Cube, "Lamp", boardRoot, new Vector3(x, 1.55f, z), Vector3.one * 0.45f, m.GlowRed, false);
                    lamp.transform.localRotation = Quaternion.Euler(45f, 0f, 45f);
                    AddFloating(lamp, 0.1f, 1.2f, new Vector3(0f, 50f, 0f));
                    glow.Add(lamp.GetComponent<Renderer>());
                }

            // Буквы/цифры не рисуем: сторона белых — со стороны моста, этого достаточно

            var chess = boardRoot.gameObject.AddComponent<ChessPuzzle>();
            var pieces = new ChessPiece[ChessSetup.Length];
            for (int i = 0; i < ChessSetup.Length; i++)
            {
                var (kind, isWhite, cell) = ChessSetup[i];
                pieces[i] = BuildChessPiece(boardRoot, kind, isWhite, cell, isWhite ? white : black);
                if (!isWhite && kind == ChessPiece.Kind.King)
                    BuildKingDeath(boardRoot, pieces[i], black, keyMaterial, puzzle);
            }

            SetFloat(chess, "cellSize", ChessCell);
            SetObjectArray(chess, "pieces", pieces);
            SetObjectArray(chess, "solvedGlow", glow.ToArray());
            SetObject(chess, "solvedMaterial", m.Glow);

            // Камень сброса — у стороны белых, сбоку от моста
            var reset = new GameObject("ChessReset");
            reset.transform.SetParent(boardRoot, false);
            reset.transform.localPosition = new Vector3(-5.5f, -thickness, -half - 2.6f);
            CreateBlock(PrimitiveType.Cube, "Stone", reset.transform, new Vector3(0f, 0.55f, 0f), new Vector3(1.1f, 1.1f, 1.1f), m.FloorDark, true)
                .transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
            var core = CreateBlock(PrimitiveType.Cube, "Core", reset.transform, new Vector3(0f, 1.55f, 0f), Vector3.one * 0.4f, m.Lantern, false);
            core.transform.localRotation = Quaternion.Euler(45f, 0f, 45f);
            AddFloating(core, 0.12f, 1f, new Vector3(0f, 60f, 0f));
            var resetComponent = reset.AddComponent<ChessReset>();
            SetObject(resetComponent, "board", chess);
            SetFloat(resetComponent, "radius", 2.6f);
            SetString(resetComponent, "promptText", "Сбросить доску");

            return boardRoot;
        }

        private static ChessPiece BuildChessPiece(Transform board, ChessPiece.Kind kind, bool isWhite, Vector2Int cell, Material material)
        {
            string side = isWhite ? "White" : "Black";
            var root = new GameObject($"{side}_{kind}_{(char)('a' + cell.x)}{cell.y + 1}");
            root.transform.SetParent(board, false);
            root.transform.localPosition = new Vector3((cell.x - 2) * ChessCell, 0f, (cell.y - 2) * ChessCell);
            // Белые смотрят на чёрных, чёрные — на белых (важно для креста короля)
            root.transform.localRotation = Quaternion.Euler(0f, isWhite ? 0f : 180f, 0f);

            var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{ChessRoot}/Models/SM_Chess_{kind}.fbx");
            if (model != null)
            {
                var body = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
                body.name = "Model";
                foreach (var r in body.GetComponentsInChildren<Renderer>())
                    r.sharedMaterial = material;
            }
            else
                Debug.LogError($"[Isatay] Нет модели фигуры SM_Chess_{kind}.fbx — экспортируй из Blender (BuildChessPieces.py).");

            // Квадратный коллайдер по клетке: о плоскую грань удобно упираться — героиня не соскальзывает,
            // как с круглой капсулы
            float height = kind switch { ChessPiece.Kind.King => 3.2f, ChessPiece.Kind.Rook => 2.5f, _ => 1.9f };
            var collider = root.AddComponent<BoxCollider>();
            collider.size = new Vector3(1.8f, height, 1.8f);
            collider.center = new Vector3(0f, height * 0.5f, 0f);

            var piece = root.AddComponent<ChessPiece>();
            piece.Setup(kind, isWhite, cell);
            EditorUtility.SetDirty(piece);
            return piece;
        }

        /// <summary>Осколки (неактивны до мата) и спрятанный ключ для чёрного короля.</summary>
        private static void BuildKingDeath(Transform board, ChessPiece king, Material black, Material keyMaterial, Floor02Puzzle puzzle)
        {
            var model = king.transform.Find("Model");
            var shardsAsset = AssetDatabase.LoadAssetAtPath<GameObject>($"{ChessRoot}/Models/SM_Chess_KingShards.fbx");
            GameObject shards = null;
            if (shardsAsset != null)
            {
                shards = (GameObject)PrefabUtility.InstantiatePrefab(shardsAsset, king.transform);
                shards.name = "Shards";
                foreach (var r in shards.GetComponentsInChildren<Renderer>())
                    r.sharedMaterial = black;
                shards.SetActive(false);
            }

            var key = new GameObject("ChessKey");
            key.transform.SetParent(board, false);
            key.transform.position = king.transform.position;
            var keyAsset = AssetDatabase.LoadAssetAtPath<GameObject>($"{ChessRoot}/Models/SM_Chess_Key.fbx");
            Transform keyVisual = null;
            if (keyAsset != null)
            {
                var v = (GameObject)PrefabUtility.InstantiatePrefab(keyAsset, key.transform);
                v.name = "KeyVisual";
                v.transform.localPosition = Vector3.up * 1.1f;
                foreach (var r in v.GetComponentsInChildren<Renderer>())
                    r.sharedMaterial = keyMaterial;
                keyVisual = v.transform;
            }
            var keyComponent = key.AddComponent<ChessKey>();
            SetObject(keyComponent, "puzzle", puzzle);
            SetObject(keyComponent, "visual", keyVisual);
            SetFloat(keyComponent, "radius", 2.8f);

            var death = king.gameObject.AddComponent<ChessKingDeath>();
            SetObject(death, "model", model != null ? model.gameObject : null);
            SetObject(death, "shards", shards != null ? shards.transform : null);
            SetObject(death, "key", keyComponent);
        }

        private static void ConfigureChessModels()
        {
            foreach (var kind in new[] { "King", "Rook", "Pawn", "KingShards", "Key" })
            {
                if (AssetImporter.GetAtPath($"{ChessRoot}/Models/SM_Chess_{kind}.fbx") is not ModelImporter importer)
                    continue;
                if (importer.animationType == ModelImporterAnimationType.None && !importer.importAnimation)
                    continue;
                importer.animationType = ModelImporterAnimationType.None;
                importer.importAnimation = false;
                importer.importCameras = false;
                importer.importLights = false;
                importer.SaveAndReimport();
            }
        }

        private static Material ChessMaterial(string name, Color color, Color emission)
        {
            string folder = ChessRoot + "/Materials";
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
    }
}
