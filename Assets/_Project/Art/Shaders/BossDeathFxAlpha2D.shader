// Alpha-blended URP 2D boss spell VFX shader with Dead Cells GlowKey (#FF00FF -> HDR white core + electric cobalt halo)
// and selective HDR boost on pure-white speed-arc cores while preserving opaque pitch-black (#07040C) void crescents.
Shader "DeadCells/BossDeathFxAlpha2D"
{
    Properties
    {
        [MainTexture][NoScaleOffset] _MainTex ("Sprite", 2D) = "white" {}
        [HDR] _GlowInnerColor ("GlowKey Inner Color (#FF00FF core)", Color) = (1.35, 1.35, 1.45, 1)
        [HDR] _GlowOuterColor ("GlowKey Outer Halo Color", Color) = (0.20, 0.05, 1.85, 1)
        _GlowIntensity ("GlowKey Intensity", Range(0, 3)) = 1.0
        _GlowSpread ("GlowKey Spread (texels)", Range(0.5, 4)) = 1.5
        _WhiteHdrBoost ("White Core HDR Boost", Range(1, 3)) = 1.25
        _WhiteThreshold ("White Core Threshold", Range(0.5, 0.99)) = 0.85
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
            "CanUseSpriteAtlas" = "True"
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
                float4 color      : COLOR;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4  color      : COLOR;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_point_clamp);

            // SRP Batcher compliant CBUFFER; texel size derived via GetDimensions (no _ST/_TexelSize properties).
            CBUFFER_START(UnityPerMaterial)
                half4 _GlowInnerColor;
                half4 _GlowOuterColor;
                half _GlowIntensity;
                float _GlowSpread;
                half _WhiteHdrBoost;
                half _WhiteThreshold;
            CBUFFER_END

            half IsMagentaKey(half4 s)
            {
                half3 diff = s.rgb - half3(1.0h, 0.0h, 1.0h);
                return step(dot(diff, diff), 0.008h) * step(0.05h, s.a);
            }

            half SampleGlowKeyHalo(float2 uv, float spreadTexels)
            {
                uint texW = 1u;
                uint texH = 1u;
                _MainTex.GetDimensions(texW, texH);
                float2 texel = 1.0 / max(float2(texW, texH), float2(1.0, 1.0));
                float2 stepCardinal = texel * max(spreadTexels, 0.5);
                float2 stepDiag = stepCardinal * 0.70710678;

                half sum = 0.0h;
                sum += IsMagentaKey(SAMPLE_TEXTURE2D(_MainTex, sampler_point_clamp, uv + float2( stepCardinal.x, 0.0)));
                sum += IsMagentaKey(SAMPLE_TEXTURE2D(_MainTex, sampler_point_clamp, uv + float2(-stepCardinal.x, 0.0)));
                sum += IsMagentaKey(SAMPLE_TEXTURE2D(_MainTex, sampler_point_clamp, uv + float2(0.0,  stepCardinal.y)));
                sum += IsMagentaKey(SAMPLE_TEXTURE2D(_MainTex, sampler_point_clamp, uv + float2(0.0, -stepCardinal.y)));
                sum += IsMagentaKey(SAMPLE_TEXTURE2D(_MainTex, sampler_point_clamp, uv + float2( stepDiag.x,  stepDiag.y))) * 0.7071h;
                sum += IsMagentaKey(SAMPLE_TEXTURE2D(_MainTex, sampler_point_clamp, uv + float2(-stepDiag.x,  stepDiag.y))) * 0.7071h;
                sum += IsMagentaKey(SAMPLE_TEXTURE2D(_MainTex, sampler_point_clamp, uv + float2( stepDiag.x, -stepDiag.y))) * 0.7071h;
                sum += IsMagentaKey(SAMPLE_TEXTURE2D(_MainTex, sampler_point_clamp, uv + float2(-stepDiag.x, -stepDiag.y))) * 0.7071h;
                return saturate((sum / 6.8284h) * 2.2h);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                output.color = input.color * unity_SpriteColor;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_point_clamp, input.uv);
                half glowActive = step(0.001h, _GlowIntensity);
                half haloWeight = 0.0h;

                if (glowActive > 0.5h)
                {
                    haloWeight = SampleGlowKeyHalo(input.uv, _GlowSpread);
                    if (tex.a < 0.001h)
                    {
                        clip(haloWeight - 0.001h);
                        half3 outerRgb = _GlowOuterColor.rgb * _GlowIntensity * input.color.rgb;
                        half outerAlpha = saturate(haloWeight * 0.65h * _GlowIntensity) * input.color.a;
                        return half4(outerRgb, outerAlpha);
                    }
                }
                else
                {
                    clip(tex.a - 0.001h);
                }

                half isMagenta = IsMagentaKey(tex);

                // Boost only near-pure-white high-luminance speed-arc cores; pitch-black #07040C stays 1.0x black.
                half minCh = min(tex.r, min(tex.g, tex.b));
                half whiteEdgeHi = min(_WhiteThreshold + 0.12h, 0.995h);
                half whiteMask = smoothstep(_WhiteThreshold, max(whiteEdgeHi, _WhiteThreshold + 0.005h), minCh);
                half3 baseRgb = tex.rgb * lerp(1.0h, _WhiteHdrBoost, whiteMask);

                half3 rgb = lerp(baseRgb, _GlowInnerColor.rgb, isMagenta);
                if (glowActive > 0.5h)
                {
                    half haloContrib = lerp(haloWeight * 0.50h, 0.20h, isMagenta) * _GlowIntensity;
                    rgb += _GlowOuterColor.rgb * haloContrib;
                }

                rgb *= input.color.rgb;
                half alpha = saturate(tex.a * input.color.a);
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
