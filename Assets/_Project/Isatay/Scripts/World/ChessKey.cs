using Adilet;
using UnityEngine;

namespace Isatay
{
    /// <summary>
    /// Ключ из чёрного короля. Скрыт, пока король жив; при мате вылетает вверх, падает на клетку короля,
    /// парит и крутится. E — взять: головоломка решена (Floor02Puzzle.Solve), врата Стража открываются.
    /// </summary>
    public class ChessKey : ProximityInteractable
    {
        [SerializeField] private Floor02Puzzle puzzle;
        [SerializeField] private Transform visual;
        [SerializeField] private float popHeight = 3.2f;
        [SerializeField] private float flightTime = 0.9f;
        [SerializeField] private float hoverHeight = 1.1f;
        [SerializeField] private string pickupHint = "Ключ от врат Стража";

        private enum State { Hidden, Flying, Waiting, Taken }

        private State _state = State.Hidden;
        private Vector3 _from, _to;
        private float _t;

        protected override bool CanInteract => _state == State.Waiting;

        protected override void Awake()
        {
            base.Awake();
            if (string.IsNullOrEmpty(promptText) || promptText == "Взаимодействовать")
                promptText = "Взять ключ";
            if (visual != null)
                visual.gameObject.SetActive(false);
        }

        public void Drop(Vector3 from, Vector3 ground)
        {
            if (_state != State.Hidden)
                return;
            _state = State.Flying;
            _from = from;
            _to = ground + Vector3.up * hoverHeight;
            transform.position = ground;
            _t = 0f;
            if (visual != null)
            {
                visual.gameObject.SetActive(true);
                visual.position = from;
            }
        }

        protected override void Update()
        {
            base.Update();
            if (visual == null)
                return;

            switch (_state)
            {
                case State.Flying:
                    _t = Mathf.Min(1f, _t + Time.deltaTime / flightTime);
                    Vector3 p = Vector3.Lerp(_from, _to, _t);
                    p.y += Mathf.Sin(_t * Mathf.PI) * popHeight;
                    visual.position = p;
                    visual.Rotate(0f, 720f * Time.deltaTime, 360f * Time.deltaTime, Space.World);
                    if (_t >= 1f)
                    {
                        _state = State.Waiting;
                        visual.rotation = Quaternion.Euler(0f, visual.eulerAngles.y, 0f);
                        ImpactVfx.Dust(transform.position, 1.2f, 10);
                        ImpactVfx.Hit(_to, Vector3.up, new Color(1f, 0.85f, 0.4f), 16);
                        TopDownCamera.Shake(0.15f);
                        GameAudio.Play(Sfx.BallBounce, _to, 0.8f, 0.9f);
                    }
                    break;

                case State.Waiting:
                    visual.position = _to + Vector3.up * (Mathf.Sin(Time.time * 2f) * 0.15f);
                    visual.Rotate(0f, 90f * Time.deltaTime, 0f, Space.World);
                    break;
            }
        }

        protected override void Interact()
        {
            _state = State.Taken;
            ImpactVfx.Ring(transform.position, 3f);
            ImpactVfx.Hit(visual.position, Vector3.up, new Color(1f, 0.85f, 0.4f), 30);
            ScreenFx.Pulse(radial: 0.15f, chromatic: 0.4f, white: 0.15f, duration: 0.5f, worldCenter: visual.position);
            visual.gameObject.SetActive(false);
            GameAudio.Play(Sfx.UpgradeChosen, 0.8f);
            GameHud.ShowHint(pickupHint, 3f);
            if (puzzle != null)
                puzzle.Solve();
        }
    }
}
