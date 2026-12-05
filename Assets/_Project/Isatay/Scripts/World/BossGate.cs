using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Врата к арене Стража этажа 2. Запечатаны (красная печать), пока не решена головоломка (Floor02Puzzle).
    /// Подойдёшь раньше — подсказка, что врата заперты. Решена — печать гаснет, врата уходят вниз,
    /// камера отъезжает и показывает их, Вела говорит реплику.
    /// </summary>
    public class BossGate : ProximityInteractable
    {
        [SerializeField] private Floor02Puzzle puzzle;
        [SerializeField] private Gate gate;
        [Tooltip("Светящиеся детали печати: при открытии получают материал openMaterial.")]
        [SerializeField] private Renderer[] sealRenderers;
        [SerializeField] private Material openMaterial;
        [SerializeField] private string lockedText = "Врата Стража запечатаны";
        [SerializeField] private string openedHint = "Врата Стража открыты";
        [SerializeField] private string openedLine = "Печать спала… Путь к Стражу открыт.";
        [SerializeField] private float cameraDistance = 30f;
        [SerializeField] private float cameraHold = 2.6f;

        private bool _opened;

        protected override bool CanInteract => !_opened;
        protected override bool IsLocked => !_opened;
        protected override string LockedText => lockedText;
        protected override void Interact() { }

        protected override void Start()
        {
            base.Start();
            if (puzzle == null)
                return;
            if (puzzle.IsSolved)
                Open(false);
            else
                puzzle.Solved += OnSolved;
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (puzzle != null)
                puzzle.Solved -= OnSolved;
        }

        private void OnSolved() => Open(true);

        private void Open(bool show)
        {
            if (_opened)
                return;
            _opened = true;
            if (show)
                GameAudio.Play(Sfx.BarrierDown, transform.position);

            if (gate != null)
                gate.Open();
            if (openMaterial != null)
                foreach (var r in sealRenderers)
                    if (r != null)
                        r.sharedMaterial = openMaterial;

            if (!show)
                return;
            if (gate != null)
                TopDownCamera.PullBack(cameraDistance, cameraHold, gate.transform, 32f, Vector3.zero, 1.4f);
            GameHud.ShowHint(openedHint, 4f);
            if (!string.IsNullOrEmpty(openedLine))
                HeroPortrait.Say(openedLine);
        }
    }
}
