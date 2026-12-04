// Призрак (Adilet): плоский спрайт, всегда повёрнутый к камере. Форма рисуется прямо в шейдере
// (без текстур): круглая белая голова, на макушке огонёк, тонкая контурная линия, мягкий ореол,
// два вытянутых овальных глазка. Тела нет.
// Квад-меш строится в Ghost.cs в «единицах головы»: радиус головы = 1, центр головы = (0, 0).
//
// Огонёк живёт как пламя:
//   • по нему снизу вверх бегут волны (_Sway, _SwaySpeed), он вытягивается и опадает, «дышит» толщиной (_Flicker);
//   • края струятся вверх (_Ripple);
//   • с кончика по очереди отрываются куски и улетают вверх, тая (_BlobRate, _BlobSize);
//   • при движении пружинисто отстаёт: середина (_Motion.x) быстрее, кончик (_Motion.z) медленнее.
// Голова поворачивается по ходу полёта (_Motion.w): глазки едут по шару к краю и сужаются. Глазки моргают (_Look.z).
// _Phase, _Look и _Motion у каждого призрака свои (MaterialPropertyBlock).
Shader "Adilet/Ghost"
{
    Properties
    {
        _Color ("Fill (alpha = плотность)", Color) = (1, 1, 1, 0.93)
        _CoreColor ("Inner Shade", Color) = (0.85, 0.875, 0.93, 1)
        _LineColor ("Outline", Color) = (0.62, 0.66, 0.76, 1)
        _EyeColor ("Eyes", Color) = (0.07, 0.08, 0.12, 1)
        _GlowColor ("Halo Color", Color) = (0.88, 0.93, 1, 1)
        _HaloStrength ("Halo", Range(0, 1)) = 0.28
        _LineWidth ("Outline Width", Range(0, 0.15)) = 0.05
        _WispLength ("Wisp Length", Range(0.3, 1.2)) = 0.9
        _Sway ("Wisp Sway", Range(0, 0.6)) = 0.3
        _SwaySpeed ("Wisp Speed", Range(0, 8)) = 3
        _Flicker ("Wisp Flicker", Range(0, 0.4)) = 0.14
        _Ripple ("Wisp Edge Ripple", Range(0, 0.5)) = 0.2
        _BlobRate ("Breakaway Pieces / sec", Range(0, 2)) = 0.6
        _BlobSize ("Breakaway Piece Size", Range(0, 0.4)) = 0.24
        _Breath ("Breathing", Range(0, 0.08)) = 0.025
        _Phase ("Phase", Float) = 0
        _Look ("Look (xy глаза, z открыты, w видимость)", Vector) = (0, 0, 1, 1)
        _Motion ("Motion (x изгиб середины, y зеркало -1..1, z изгиб кончика, w поворот головы -1..1)", Vector) = (0, 1, 0, 0)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "Ghost"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _CoreColor;
                half4 _LineColor;
                half4 _EyeColor;
                half4 _GlowColor;
                half _HaloStrength;
                half _LineWidth;
                half _WispLength;
                half _Sway;
                half _SwaySpeed;
                half _Flicker;
                half _Ripple;
                half _BlobRate;
                half _BlobSize;
                half _Breath;
                float _Phase;
                float4 _Look;
                float4 _Motion;
            CBUFFER_END

            // Осевая линия огонька снизу вверх: (x, y, полутолщина). Начинается внутри головы.
            static const float3 kWisp[9] =
            {
                float3(0.10, 0.60, 0.42),
                float3(0.45, 1.20, 0.42),
                float3(0.56, 1.60, 0.35),
                float3(0.30, 1.98, 0.24),
                float3(0.00, 2.25, 0.19),
                float3(0.10, 2.55, 0.16),
                float3(0.35, 2.80, 0.10),
                float3(0.42, 3.00, 0.045),
                float3(0.30, 3.14, 0.0),
            };

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 shape : TEXCOORD0;
                float fog : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.shape = input.positionOS.xy;
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            float SMin(float a, float b, float k)
            {
                float h = saturate(0.5 + 0.5 * (b - a) / k);
                return lerp(b, a, h) - k * h * (1.0 - h);
            }

            // Отрезок с толщиной, плавно меняющейся от ra к rb
            float TaperedSegment(float2 p, float2 a, float2 b, float ra, float rb)
            {
                float2 pa = p - a;
                float2 ba = b - a;
                float h = saturate(dot(pa, ba) / dot(ba, ba));
                return length(pa - ba * h) - lerp(ra, rb, h);
            }

            float Hash(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = Hash(i);
                float b = Hash(i + float2(1, 0));
                float c = Hash(i + float2(0, 1));
                float d = Hash(i + float2(1, 1));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            // Точка осевой линии огонька (xy) и её полутолщина (z).
            // Тот же расчёт повторён в Ghost.cs — оттуда вылетают куски, остающиеся позади.
            float3 WispPoint(int i, float t)
            {
                float3 w = kWisp[i];
                float ft = t * _SwaySpeed;
                // Пламя вытягивается и опадает
                float stretch = 1.0 + _Flicker * (sin(ft * 1.3 + _Phase) * 0.65 + sin(ft * 2.9 + _Phase * 3.0) * 0.35);
                float y = 0.6 + (w.y - 0.6) * _WispLength * stretch;
                float k = saturate((y - 0.8) / 2.2);       // 0 у головы, 1 у кончика
                // Волны бегут вверх по огоньку
                float wave = sin(ft - y * 2.6 + _Phase) * 0.7
                           + sin(ft * 1.9 - y * 4.3 + _Phase * 2.0) * 0.3;
                float x = w.x * _Motion.y
                        - _Motion.w * 0.25 * (1.0 - k)                 // основание уходит назад при повороте
                        + wave * _Sway * k * (0.3 + 0.7 * k)
                        + lerp(_Motion.x, _Motion.z, k) * k;          // отставание: кончик позже середины
                float radius = w.z * (1.0 + _Flicker * 0.8 * sin(ft * 2.0 - y * 3.0 + _Phase));
                return float3(x, y, radius);
            }

            // Расстояние до силуэта (голова + огонёк + отрывающиеся куски), < 0 внутри.
            // pieces — насколько точка принадлежит улетающему куску (0..1, для прозрачности).
            float GhostShape(float2 p, float t, out float pieces)
            {
                float breath = sin(t * 2.4 + _Phase) * _Breath;
                float head = length(p * float2(1.0 - breath, 1.0 + breath)) - 1.0;

                // Края огонька струятся вверх
                float rise = saturate((p.y - 0.9) / 2.0);
                float2 q = p;
                q.x += (ValueNoise(float2(p.x * 2.5 + _Phase, p.y * 2.5 - t * _SwaySpeed * 0.9)) - 0.5) * _Ripple * rise;

                float3 points[9];
                [unroll]
                for (int n = 0; n < 9; n++)
                    points[n] = WispPoint(n, t);

                float wisp = 1e5;
                [unroll]
                for (int i = 0; i < 8; i++)
                    wisp = SMin(wisp, TaperedSegment(q, points[i].xy, points[i + 1].xy, points[i].z, points[i + 1].z), 0.12);

                // Куски отрываются от кончика: сперва слиты с ним, потом отщипываются, улетают и тают
                float body = wisp;
                pieces = 0.0;
                float2 tip = (points[7].xy + points[8].xy) * 0.5;
                [unroll]
                for (int j = 0; j < 2; j++)
                {
                    float c = frac(t * _BlobRate + j * 0.5 + _Phase * 0.37);
                    float2 center = tip + float2(sin(c * 5.0 + j * 2.0 + _Phase) * 0.12, 0.15 + c * 1.1);
                    float r = _BlobSize * sin(PI * (0.15 + 0.85 * c));
                    float blob = length(q - center) - r;
                    wisp = SMin(wisp, blob, max(0.25 * saturate(1.0 - c * 2.5), 0.002));
                    pieces = max(pieces, saturate((body - blob) * 10.0) * c);
                }

                return SMin(head, wisp, 0.2);
            }

            // Глазок: вертикальная «таблетка», при моргании сплющивается в чёрточку,
            // при повороте головы сужается (widthScale), как нарисованный на шаре
            float Eye(float2 p, float2 center, float open, float widthScale)
            {
                float2 q = p - center;
                q.x /= widthScale;
                q.y /= max(open, 0.12);
                q.y -= clamp(q.y, -0.19, 0.19);
                float d = length(q) - 0.085;
                return saturate(0.5 - d / max(fwidth(d) * 1.2, 1e-4));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.shape;
                float t = _Time.y;

                float pieces;
                float d = GhostShape(p, t, pieces);
                float aa = max(fwidth(d) * 1.2, 1e-4);
                float fill = saturate(0.5 - d / aa);
                float outline = saturate(0.5 + (d + _LineWidth) / aa) * fill;

                // Заливка: белая, в середине головы чуть холоднее, сверху-слева светлее, лёгкие «акварельные» пятна
                float yaw = _Motion.w * 0.55;   // поворот головы, радианы
                float core = saturate(1.0 - length(p + float2(0.08 - sin(yaw) * 0.3, 0.12)));
                core = core * core * (3.0 - 2.0 * core);
                float tip = saturate((p.y - 1.0) / 2.3);
                float n = ValueNoise(p * 2.3 + float2(_Phase * 7.0, -t * 0.4));

                half3 color = lerp(_Color.rgb, _CoreColor.rgb, 0.3 * core) * (0.985 + 0.03 * n);
                float highlight = saturate(1.0 - length(p - float2(-0.4, 0.45)) / 0.45);
                color = saturate(color + 0.05 * highlight);
                color = lerp(color, _LineColor.rgb, outline * 0.85);

                half alpha = fill * _Color.a * (1.0 - 0.43 * tip) * (0.92 + 0.16 * n) * (1.0 - 0.45 * pieces);

                // Глазки
                float open = _Look.z;
                float2 look = _Look.xy;
                float angleL = -0.32 + yaw;
                float angleR = 0.32 + yaw;
                float eyes = max(Eye(p, float2(sin(angleL) * 0.94, -0.33) + look, open, max(cos(angleL), 0.2)),
                                 Eye(p, float2(sin(angleR) * 0.94, -0.33) + look, open, max(cos(angleR), 0.2))) * fill;
                color = lerp(color, _EyeColor.rgb, eyes);
                alpha = max(alpha, eyes);

                // Мягкий ореол снаружи
                float halo = exp(-max(d, 0.0) * 7.0) * (1.0 - fill) * _HaloStrength * (1.0 - tip * 0.5);
                color = lerp(_GlowColor.rgb, color, fill);
                alpha = max(alpha, halo);

                color = MixFog(color, input.fog);
                return half4(color, saturate(alpha * _Look.w));
            }
            ENDHLSL
        }
    }
}
