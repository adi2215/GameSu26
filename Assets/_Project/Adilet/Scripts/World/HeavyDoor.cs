using System;
using System.Collections;
using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Огромные тяжёлые двустворчатые врата. Открываются по E (можно потребовать сначала
    /// поговорить с NPC). Открытие медленное: гул (тряска), пыль сверху и снизу,
    /// из щели бьёт свет. Створки — дочерние объекты «петель» leftHinge / rightHinge.
    /// </summary>
    public class HeavyDoor : ProximityInteractable
    {
        [SerializeField] private Transform leftHinge;
        [SerializeField] private Transform rightHinge;
        [SerializeField] private float openAngle = 95f;
        [SerializeField] private float openDuration = 6f;
        [SerializeField] private float doorHeight = 28f;
        [SerializeField] private float doorWidth = 10f;
        [Tooltip("Если задан — врата заперты, пока с ним не поговорили.")]
        [SerializeField] private Npc requiredNpc;
        [SerializeField] private string lockedText = "Врата не поддаются. Поговори с Хранителем.";
        [Tooltip("Свет за вратами (включается при открытии).")]
        [SerializeField] private GameObject innerLight;

        [Header("Камера при открытии")]
        [Tooltip("Камера отъезжает назад, чтобы были видны огромные створки.")]
        [SerializeField] private float cameraDistance = 38f;
        [SerializeField] private float cameraPitch = 24f;
        [SerializeField] private float cameraHold = 3.6f;

        public event Action Opened;
        public bool IsOpen { get; private set; }

        private bool _opening;

        protected override bool CanInteract => !_opening && !IsOpen;
        protected override bool IsLocked => requiredNpc != null && !requiredNpc.HasTalked;
        protected override string LockedText => lockedText;

        protected override void Awake()
        {
            base.Awake();
            if (promptText == "Взаимодействовать")
                promptText = "Открыть врата";
            if (innerLight != null)
                innerLight.SetActive(false);
        }

        protected override void Interact()
        {
            StartCoroutine(OpenRoutine());
        }

        private IEnumerator OpenRoutine()
        {
            _opening = true;
            Player.InputEnabled = false;
            GameHud.SetLetterbox(true);
            if (innerLight != null)
                innerLight.SetActive(true);

            // Камера отъезжает назад: видны врата целиком
            int shot = TopDownCamera.PlayShot(cameraPitch, cameraDistance, focus: transform,
                focusOffset: Vector3.up * (doorHeight * 0.3f), sharpness: 1.1f);

            // Первый удар: створки сдвинулись с места
            TopDownCamera.Shake(0.6f);
            ScreenFx.Pulse(radial: 0.12f, split: 6f, chromatic: 0.5f, duration: 0.6f, worldCenter: transform.position);
            DustBurst(24);

            Quaternion leftClosed = leftHinge.localRotation;
            Quaternion rightClosed = rightHinge.localRotation;
            Quaternion leftOpen = leftClosed * Quaternion.Euler(0f, -openAngle, 0f);
            Quaternion rightOpen = rightClosed * Quaternion.Euler(0f, openAngle, 0f);

            float time = 0f;
            float dustTimer = 0f;
            bool controlReturned = false;

            while (time < openDuration)
            {
                time += Time.deltaTime;
                float t = Mathf.Clamp01(time / openDuration);
                float eased = t * t * (3f - 2f * t);

                leftHinge.localRotation = Quaternion.Slerp(leftClosed, leftOpen, eased);
                rightHinge.localRotation = Quaternion.Slerp(rightClosed, rightOpen, eased);

                // Постоянный гул, сильнее в середине
                TopDownCamera.Shake(0.04f * Mathf.Sin(t * Mathf.PI) * Time.deltaTime * 60f * 0.2f);

                dustTimer -= Time.deltaTime;
                if (dustTimer <= 0f)
                {
                    dustTimer = 0.12f;
                    DustBurst(3);
                }

                // Управление и камеру возвращаем, когда щель уже видна — можно идти навстречу свету
                if (!controlReturned && time > cameraHold)
                {
                    controlReturned = true;
                    Player.InputEnabled = true;
                    GameHud.SetLetterbox(false);
                    TopDownCamera.ClearShot(1.2f, shot);
                }

                yield return null;
            }

            leftHinge.localRotation = leftOpen;
            rightHinge.localRotation = rightOpen;
            TopDownCamera.Shake(0.4f);
            DustBurst(16);

            if (!controlReturned)
            {
                Player.InputEnabled = true;
                GameHud.SetLetterbox(false);
                TopDownCamera.ClearShot(1.2f, shot);
            }

            _opening = false;
            IsOpen = true;
            Opened?.Invoke();
        }

        private void DustBurst(int count)
        {
            Vector3 bottom = transform.position;
            ImpactVfx.Dust(bottom, doorWidth * 0.5f, count);
            ImpactVfx.Dust(bottom + Vector3.up * doorHeight * UnityEngine.Random.Range(0.4f, 1f), doorWidth * 0.4f, Mathf.Max(1, count / 3));
        }
    }
}
