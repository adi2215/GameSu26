using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace Adilet
{
    /// <summary>
    /// URP Renderer Feature (Render Graph): один полноэкранный проход после
    /// встроенного пост-процессинга. Параметры берёт из Volume (StylizedPost).
    /// </summary>
    public class StylizedPostFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader shader;
        [SerializeField] private RenderPassEvent passEvent = RenderPassEvent.AfterRenderingPostProcessing;

        private Material _material;
        private StylizedPostPass _pass;

        public override void Create()
        {
            CoreUtils.Destroy(_material);
            _material = null;
            _pass = null;

            if (shader == null)
                shader = Shader.Find("Hidden/Adilet/StylizedPost");
            if (shader == null)
            {
                Debug.LogWarning("[StylizedPostFeature] Не найден шейдер Hidden/Adilet/StylizedPost.");
                return;
            }

            _material = CoreUtils.CreateEngineMaterial(shader);
            _pass = new StylizedPostPass(_material) { renderPassEvent = passEvent };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (_pass == null)
                return;

            var cameraType = renderingData.cameraData.cameraType;
            if (cameraType == CameraType.Preview || cameraType == CameraType.Reflection)
                return;

            // Эффект только для камер с включённым Post Processing
            if (!renderingData.cameraData.postProcessEnabled)
                return;

            renderer.EnqueuePass(_pass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(_material);
            _material = null;
            _pass = null;
        }

        private sealed class StylizedPostPass : ScriptableRenderPass
        {
            private static readonly int SizeId = Shader.PropertyToID("_StylizedSize");
            private static readonly int PixelId = Shader.PropertyToID("_PixelParams");
            private static readonly int RadialId = Shader.PropertyToID("_RadialParams");
            private static readonly int SplitId = Shader.PropertyToID("_SplitParams");
            private static readonly int ToneId = Shader.PropertyToID("_ToneParams");
            private static readonly int Tone2Id = Shader.PropertyToID("_ToneParams2");
            private static readonly int ToneColorId = Shader.PropertyToID("_ToneColor");
            private static readonly int CrtId = Shader.PropertyToID("_CrtParams");
            private static readonly int FadeId = Shader.PropertyToID("_FadeParams");
            private static readonly int FadeColorId = Shader.PropertyToID("_FadeColor");
            private static readonly int ImpactId = Shader.PropertyToID("_ImpactParams");
            private static readonly int Impact2Id = Shader.PropertyToID("_ImpactParams2");

            private readonly Material _material;

            public StylizedPostPass(Material material)
            {
                _material = material;
                profilingSampler = new ProfilingSampler("Adilet Stylized Post");
                // Нужна промежуточная текстура, чтобы читать цвет камеры (не backbuffer)
                requiresIntermediateTexture = true;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var settings = VolumeManager.instance.stack.GetComponent<StylizedPost>();
                if (settings == null || !settings.IsActive())
                    return;

                var resourceData = frameData.Get<UniversalResourceData>();
                if (resourceData.isActiveTargetBackBuffer)
                    return;

                TextureHandle source = resourceData.activeColorTexture;
                if (!source.IsValid())
                    return;

                // Описание берём у текущего цвета камеры, меняем только нужное
                TextureDesc desc = renderGraph.GetTextureDesc(source);
                desc.name = "_AdiletStylizedPost";
                desc.clearBuffer = false;
                TextureHandle destination = renderGraph.CreateTexture(desc);

                // Размер цели рендера (учитывает Render Scale)
                var cameraData = frameData.Get<UniversalCameraData>();
                float width = Mathf.Max(1, cameraData.cameraTargetDescriptor.width);
                float height = Mathf.Max(1, cameraData.cameraTargetDescriptor.height);

                _material.SetVector(SizeId, new Vector4(width, height, 1f / width, 1f / height));
                // Размер пикселя: из виртуального разрешения (как PS1) или задан напрямую
                int pixelSize = settings.targetHeight.value > 0
                    ? Mathf.Max(1, Mathf.RoundToInt(height / settings.targetHeight.value))
                    : settings.pixelSize.value;

                _material.SetVector(PixelId, new Vector4(
                    pixelSize,
                    settings.colorLevels.value,
                    settings.ditherStrength.value,
                    settings.pixelMask.value));

                Vector2 center = settings.radialCenter.value;
                _material.SetVector(RadialId, new Vector4(
                    center.x, center.y,
                    settings.radialBlur.value,
                    settings.radialSamples.value));

                float angle = settings.rgbSplitAngle.value * Mathf.Deg2Rad;
                float split = settings.rgbSplit.value;
                _material.SetVector(SplitId, new Vector4(
                    Mathf.Cos(angle) * split / width,
                    Mathf.Sin(angle) * split / height,
                    0f, 0f));

                _material.SetVector(ToneId, new Vector4(
                    (float)settings.toneMode.value,
                    settings.toneScale.value,
                    settings.toneStrength.value,
                    settings.toneThreshold.value));
                _material.SetVector(Tone2Id, new Vector4(settings.toneEdgeMask.value, 0f, 0f, 0f));
                _material.SetVector(CrtId, new Vector4(settings.scanlines.value, settings.ditherScale.value, 0f, 0f));
                _material.SetVector(FadeId, new Vector4(settings.whiteFade.value, 0f, 0f, 0f));
                _material.SetColor(FadeColorId, settings.fadeColor.value);
                Vector2 impactCenter = settings.impactCenter.value;
                _material.SetVector(ImpactId, new Vector4(
                    settings.impactFrame.value,
                    settings.impactInvert.value ? 1f : 0f,
                    settings.impactLow.value,
                    settings.impactLines.value));
                _material.SetVector(Impact2Id, new Vector4(impactCenter.x, impactCenter.y, settings.impactHigh.value, 0f));
                // SetColor сам переводит цвет в линейное пространство
                _material.SetColor(ToneColorId, settings.toneColor.value);

                // source привязывается к _BlitTexture автоматически
                var blitParams = new RenderGraphUtils.BlitMaterialParameters(source, destination, _material, 0);
                renderGraph.AddBlitPass(blitParams, passName: "Adilet Stylized Post");

                // Дальше по кадру используется уже обработанная картинка
                resourceData.cameraColor = destination;
            }
        }
    }
}
