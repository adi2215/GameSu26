using System;
using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Персонаж с диалогом: подойди и нажми E. Во время разговора управление выключено,
    /// сверху и снизу киношные полосы. После разговора HasTalked = true и событие Finished.
    /// </summary>
    public class Npc : ProximityInteractable
    {
        [SerializeField] private string speakerName = "Хранитель";
        [SerializeField, TextArea(2, 4)] private string[] lines =
        {
            "Ещё один путник..."
        };
        [Tooltip("Повторная реплика после первого разговора. Пусто = повторить весь диалог.")]
        [SerializeField, TextArea(2, 4)] private string[] repeatLines;
        [Tooltip("Визуальная часть: покачивается и поворачивается к игроку.")]
        [SerializeField] private Transform visual;
        [SerializeField] private float lookAtDistance = 9f;

        public event Action Finished;
        public bool HasTalked { get; private set; }

        private Vector3 _visualBase;

        protected override void Awake()
        {
            base.Awake();
            if (string.IsNullOrEmpty(promptText) || promptText == "Взаимодействовать")
                promptText = "Говорить";
            if (visual != null)
                _visualBase = visual.localPosition;
        }

        protected override void Update()
        {
            base.Update();

            if (visual != null)
                visual.localPosition = _visualBase + Vector3.up * (Mathf.Sin(Time.time * 1.3f) * 0.06f);

            if (Player == null)
                return;

            Vector3 delta = Player.transform.position - transform.position;
            delta.y = 0f;
            if (delta.magnitude < lookAtDistance && delta.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(delta),
                    1f - Mathf.Exp(-4f * Time.deltaTime));
        }

        protected override void Interact()
        {
            var toSay = HasTalked && repeatLines != null && repeatLines.Length > 0 ? repeatLines : lines;

            Player.InputEnabled = false;
            GameHud.SetLetterbox(true);
            GameHud.StartDialogue(speakerName, toSay, () =>
            {
                Player.InputEnabled = true;
                GameHud.SetLetterbox(false);
                bool first = !HasTalked;
                HasTalked = true;
                if (first)
                    Finished?.Invoke();
            });
        }
    }
}
