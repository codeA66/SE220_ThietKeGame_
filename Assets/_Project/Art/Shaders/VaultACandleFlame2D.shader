// Unlit HDR animated candle-flame overlay shader for VaultA candelabras.
// Uses per-candle arched wick baseline (_CenterWickV - _ArchDrop * |u - 0.5|) so every flame base stays
// 100% pinned to its wick while only the upper flame tips dance and breathe (<= 1.6 Hz) above Bloom threshold (1.05).
// PSO warmup: preloaded via Assets/_Project/Art/Materials/Environment/Mat_VaultA_CandleFlame.mat.
Shader "DeadCells/VaultACandleFlame2D"
{
    Properties
    {
        [MainTexture][NoScaleOffset] _MainTex ("Flame Overlay Sprite", 2D) = "white" {}
        [HDR] _EmissionColor ("HDR Flame Emission", Color) = (1.92, 1.32, 0.56, 1)
        _FlickerSpeed ("Breath Speed (rad/s)", Float) = 4.2
        _FlickerAmount ("Breath Amount", Range(0, 0.35)) = 0.14
        _SwayAmount ("Flame Tip Sway", Range(0, 0.04)) = 0.014
        _CenterWickV ("Center Candle Wick V", Range(0.5, 0.98)) = 0.893
        _ArchDrop ("Outer Candle Arch V Drop", Range(0.0, 0.6)) = 0.340
        _FlameHeightV ("Flame Height V Span", Range(0.02, 0.20)) = 0.072
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "False"
            "DisableBatching" = "True"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            struct Attributes
            {
                float3 positionOS : POSITION;
                half4  color      : COLOR;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS     : SV_POSITION;
                half4  color          : COLOR;
                float2 uv             : TEXCOORD0;
                float  candelabraSeed : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _EmissionColor;
                float _FlickerSpeed;
                half _FlickerAmount;
                float _SwayAmount;
                float _CenterWickV;
                float _ArchDrop;
                float _FlameHeightV;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                float originWorldX = TransformObjectToWorld(float3(0.0, 0.0, 0.0)).x;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                output.candelabraSeed = floor(originWorldX * 0.5) * 3.1;
                output.color = input.color * (half4)unity_SpriteColor;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // Per-candle phase using per-object world seed from Vert so no single flame splits across a world-X boundary
                float candleSlot = min(floor(input.uv.x * 5.0), 4.0) + input.candelabraSeed;
                float t = _Time.y * _FlickerSpeed + candleSlot * 1.93;

                // Exact arched wick baseline: 0.00 right on every wick base, smoothly 1.00 at every flame tip
                float wickV = _CenterWickV - _ArchDrop * abs(input.uv.x - 0.5);
                float tipMask = saturate((input.uv.y - wickV) / max(_FlameHeightV, 0.005));
                float tipCurve = tipMask * tipMask;

                float swayU = (sin(t * 1.15) * 0.65 + sin(t * 2.05 + 1.3) * 0.35) * _SwayAmount * tipCurve;
                float stretchV = (sin(t * 1.42 + 0.6) * 0.5 + 0.5) * 0.006 * tipCurve;
                float2 flameUV = saturate(input.uv + float2(swayU, -stretchV));

                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, flameUV);
                clip(tex.a - 0.001h);

                half breath = max(0.0h, 1.0h + ((half)sin(t) * 0.65h + (half)sin(t * 1.73 + 0.9) * 0.35h) * _FlickerAmount);
                half coreBoost = 1.0h + 0.22h * saturate(1.0h - (half)tipMask);
                half3 rgb = tex.rgb * _EmissionColor.rgb * breath * coreBoost * input.color.rgb;
                half alpha = tex.a * _EmissionColor.a * input.color.a;
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
