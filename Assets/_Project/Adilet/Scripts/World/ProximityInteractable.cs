using UnityEngine;
using UnityEngine.InputSystem;

namespace Adilet
{
    /// <summary>
    /// Основа для всего, с чем игрок взаимодействует, подойдя ближе и нажав E:
    /// показывает подсказку [E] и вызывает Interact(). Если объект «заперт»,
    /// показывает текст LockedText без взаимодействия.
    /// </summary>
    public abstract class ProximityInteractable : MonoBehaviour
    {
        [SerializeField] protected float radius = 3.5f;
        [SerializeField] protected string promptText = "Взаимодействовать";

        protected TestPlayer Player { get; private set; }

        private InputAction _interact;

        protected virtual bool CanInteract => true;
        protected virtual bool IsLocked => false;
        protected virtual string LockedText => null;
        protected virtual Vector3 InteractionPoint => transform.position;

        protected abstract void Interact();

        protected virtual void Awake()
        {
            _interact = TestInput.CreateButton("Interact", "<Keyboard>/e", "<Gamepad>/buttonNorth");
        }

        protected virtual void OnEnable() => _interact?.Enable();
        protected virtual void OnDisable() => _interact?.Disable();
        protected virtual void OnDestroy() => _interact?.Dispose();

        protected virtual void Start()
        {
            Player = FindAnyObjectByType<TestPlayer>();
        }

        protected virtual void Update()
        {
            if (Player == null || !CanInteract || !Player.InputEnabled || GameHud.DialogueActive)
                return;
            if (Time.unscaledTime - GameHud.LastDialogueEndTime < 0.3f)
                return;

            Vector3 delta = Player.transform.position - InteractionPoint;
            delta.y = 0f;
            if (delta.magnitude > radius)
                return;

            if (IsLocked)
            {
                if (!string.IsNullOrEmpty(LockedText))
                    GameHud.SetPrompt(LockedText);
                return;
            }

            GameHud.SetPrompt(promptText);
            if (_interact.WasPressedThisFrame())
                Interact();
        }
    }
}
