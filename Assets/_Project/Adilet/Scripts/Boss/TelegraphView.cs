using UnityEngine;

namespace Adilet
{
    /// <summary>
    /// Рисует опасную зону атаки на полу: тёмный контур + яркая заливка,
    /// которая растёт за время телеграфа. В активной фазе вспыхивает белым.
    /// Ничего не знает о логике атак: только читает состояние BossBrain.
    /// </summary>
    [RequireComponent(typeof(BossBrain))]
    public class TelegraphView : MonoBehaviour
    {
        [SerializeField] private Material outerMaterial;
        [SerializeField] private Material fillMaterial;

        [SerializeField, ColorUsage(false, true)] private Color outerColor = new(0.5f, 0.02f, 0.05f);
        [SerializeField, ColorUsage(false, true)] private Color fillColor = new(3f, 0.25f, 0.3f);
        [SerializeField, ColorUsage(false, true)] private Color activeColor = new(4f, 3.5f, 3.8f);
        [SerializeField] private float groundOffset = 0.03f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private BossBrain _boss;
        private GameObject _root;
        private Renderer _circleOuter, _circleFill, _rectOuter, _rectFill;
        private MaterialPropertyBlock _block;

        private bool _frozen;
        private Vector3 _origin;
        private Quaternion _rotation = Quaternion.identity;

        private void Awake()
        {
            _boss = GetComponent<BossBrain>();
            _block = new MaterialPropertyBlock();

            Material fallback = null;
            if (outerMaterial == null || fillMaterial == null)
                fallback = new Material(Shader.Find("Universal Render Pipeline/Unlit"));

            var outer = outerMaterial != null ? outerMaterial : fallback;
            var fill = fillMaterial != null ? fillMaterial : fallback;

            // Зоны живут в мире отдельно от босса, чтобы не двигаться вместе с рывком
            _root = new GameObject(name + "_Telegraph");
            _circleOuter = CreatePart(PrimitiveType.Cylinder, "CircleOuter", outer);
            _circleFill = CreatePart(PrimitiveType.Cylinder, "CircleFill", fill);
            _rectOuter = CreatePart(PrimitiveType.Cube, "RectOuter", outer);
            _rectFill = CreatePart(PrimitiveType.Cube, "RectFill", fill);

            SetColor(_circleOuter, outerColor);
            SetColor(_rectOuter, outerColor);
            HideAll();
        }

        private void OnDestroy()
        {
            if (_root != null)
                Destroy(_root);
        }

        private void LateUpdate()
        {
            var attack = _boss.CurrentAttack;
            var step = _boss.CurrentStep;

            if (attack == null || (step != AttackStep.Telegraph && step != AttackStep.Active))
            {
                _frozen = false;
                HideAll();
                return;
            }

            // Первый кадр активной фазы — момент удара
            bool impactNow = step == AttackStep.Active && !_frozen;

            // Во время телеграфа зона следует за поворотом босса, в активной фазе замирает
            if (step == AttackStep.Telegraph || !_frozen)
            {
                _origin = _boss.transform.position;
                Vector3 forward = _boss.transform.forward;
                forward.y = 0f;
                _rotation = forward.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(forward) : Quaternion.identity;
                _frozen = step == AttackStep.Active;
            }

            if (impactNow)
                PlayImpact(attack);

            float fill = step == AttackStep.Telegraph ? _boss.StepProgress : 1f;
            Color fillTint = step == AttackStep.Active ? activeColor : fillColor;
            Vector3 lift = Vector3.up * groundOffset;
            Vector3 fillLift = Vector3.up * (groundOffset + 0.005f);

            bool circle = attack.shape == AttackShape.Circle;
            SetVisible(_circleOuter, circle);
            SetVisible(_circleFill, circle);
            SetVisible(_rectOuter, !circle);
            SetVisible(_rectFill, !circle);

            if (circle)
            {
                Vector3 center = _boss.AreaCenterOverride ?? (_origin + _rotation * new Vector3(0f, 0f, attack.forwardOffset));
                float diameter = attack.radius * 2f;
                float fillDiameter = Mathf.Max(0.001f, diameter * fill);

                // Цилиндр Unity высотой 2 м, поэтому по Y масштаб 0.005 = 1 см толщины
                Place(_circleOuter, center + lift, new Vector3(diameter, 0.005f, diameter));
                Place(_circleFill, center + fillLift, new Vector3(fillDiameter, 0.005f, fillDiameter));
                SetColor(_circleFill, fillTint);
            }
            else
            {
                float length = attack.TelegraphLength;
                float fillLength = Mathf.Max(0.001f, length * fill);
                Vector3 start = _origin + _rotation * new Vector3(0f, 0f, attack.forwardOffset);

                Place(_rectOuter, start + _rotation * new Vector3(0f, 0f, length * 0.5f) + lift,
                    new Vector3(attack.width, 0.01f, length));
                Place(_rectFill, start + _rotation * new Vector3(0f, 0f, fillLength * 0.5f) + fillLift,
                    new Vector3(attack.width, 0.01f, fillLength));
                SetColor(_rectFill, fillTint);
            }
        }

        private void PlayImpact(BossAttack attack)
        {
            Vector3 start = _origin + _rotation * new Vector3(0f, 0f, attack.forwardOffset);
            if (attack.shape == AttackShape.Circle && _boss.AreaCenterOverride.HasValue)
                start = _boss.AreaCenterOverride.Value;

            if (attack.shape == AttackShape.Circle)
            {
                ImpactVfx.Ring(start, attack.radius);
                TopDownCamera.Shake(Mathf.Clamp(0.2f + attack.radius * 0.05f, 0.2f, 0.6f));
            }
            else
            {
                ImpactVfx.Dust(start + _rotation * new Vector3(0f, 0f, attack.length * 0.5f), attack.width * 0.5f, 12);
                TopDownCamera.Shake(0.3f);
            }
        }

        private Renderer CreatePart(PrimitiveType type, string partName, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = partName;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(_root.transform, false);

            var renderer = go.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        private void Place(Renderer part, Vector3 position, Vector3 scale)
        {
            part.transform.SetPositionAndRotation(position, _rotation);
            part.transform.localScale = scale;
        }

        private void SetColor(Renderer part, Color color)
        {
            _block.Clear();
            _block.SetColor(BaseColorId, color);
            part.SetPropertyBlock(_block);
        }

        private static void SetVisible(Renderer part, bool visible)
        {
            if (part.gameObject.activeSelf != visible)
                part.gameObject.SetActive(visible);
        }

        private void HideAll()
        {
            SetVisible(_circleOuter, false);
            SetVisible(_circleFill, false);
            SetVisible(_rectOuter, false);
            SetVisible(_rectFill, false);
        }
    }
}
