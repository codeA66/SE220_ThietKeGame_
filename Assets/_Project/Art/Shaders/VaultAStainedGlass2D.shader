// URP 2D normal-mapped stained-glass cathedral shader (official Lit2DCommon + Normals2DCommon passes).
// Carved stone arches, piers & lead tracery receive full dynamic 2D normal-mapped lighting while selective
// stained-glass panes (warm gold, deep ruby jewels, AND twilight sapphire lancets) emit gentle HDR sunlight/moonlight shimmer.
// Mode 0 (_GlassMode < 0.5): Rose Skylight (warm gold + ruby + sapphire inside pointed gothic arch).
// Mode 1 (_GlassMode >= 0.5): Cathedral Backdrop (selective twilight sapphire side-bay lancets & oculi only).
// PSO warmup: preloaded via Mat_VaultA_StainedGlass.mat and Mat_VaultA_CathedralBackdrop.mat.
Shader "DeadCells/VaultAStainedGlass2D"
{
    Properties
    {
        [MainTexture][NoScaleOffset] _MainTex ("Window Sprite", 2D) = "white" {}
        [NoScaleOffset] _MaskTex ("Mask", 2D) = "white" {}
        [NoScaleOffset] _NormalMap ("Normal Map", 2D) = "bump" {}
        [MainColor] _Color ("Tint", Color) = (1, 1, 1, 1)
        [HDR] _GlassEmissionColor ("Glass HDR Tint", Color) = (1.36, 1.12, 0.78, 1)
        _GlassThreshold ("Glass Classification Threshold", Range(0.15, 0.9)) = 0.48
        _ShimmerSpeed ("Sunlight Drift Speed", Float) = 0.35
        _ShimmerAmount ("Sunlight Shimmer", Range(0, 0.35)) = 0.10
        _GlassMode ("Mode (0=Skylight, 1=SapphireBays)", Float) = 0.0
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

        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex LitVert
            #pragma fragment LitFrag

            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"

            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY
            #pragma multi_compile _ SKINNED_SPRITE

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_LIT_OUTPUTS
                half4 color : COLOR;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Lit2DCommon.hlsl"

            SAMPLER(sampler_point_clamp);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _GlassEmissionColor;
                half _GlassThreshold;
                float _ShimmerSpeed;
                half _ShimmerAmount;
                half _GlassMode;
            CBUFFER_END

            Varyings LitVert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = CommonLitVertex(input);
                o.color = input.color * _Color * (half4)unity_SpriteColor;
                return o;
            }

            half4 LitFrag(Varyings input) : SV_Target
            {
                half4 rawTex = SAMPLE_TEXTURE2D(_MainTex, sampler_point_clamp, input.uv);
                clip(rawTex.a - 0.001h);
                half4 albedo = rawTex * input.color;

                half4 mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv);
                half3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, input.uv));

                SurfaceData2D surfaceData;
                InputData2D inputData;
                InitializeSurfaceData(albedo.rgb, albedo.a, mask, normalTS, surfaceData);
                InitializeInputData(input.uv, input.lightingUV, inputData);

                half4 lit = CombinedShapeLightShared(surfaceData, inputData);

                // Perceptual-space chroma & luminance so deep ruby & twilight sapphire glass classify cleanly in Linear HDR
                half3 percep = sqrt(max(albedo.rgb, half3(0.0001h, 0.0001h, 0.0001h)));
                half pLum = dot(percep, half3(0.2126h, 0.7152h, 0.0722h));
                half pMax = max(percep.r, max(percep.g, percep.b));
                half pMin = min(percep.r, min(percep.g, percep.b));
                half pSat = (pMax - pMin) / max(pMax, 0.001h);

                half glassMask = 0.0h;
                if (_GlassMode < 0.5h)
                {
                    // Mode 0: Pointed Gothic Rose Skylight interior (preserves apex + lower lancets, excludes sandstone voussoirs)
                    half dx = abs((half)input.uv.x - 0.5h);
                    // Pointed gothic arch boundary in UV space (sill v >= 0.095, spring v = 0.45, apex v = 0.87, halfW = 0.345)
                    half archT = saturate(dx / 0.345h);
                    half archMaxV = 0.875h - 0.425h * archT * archT;
                    half insideX = 1.0h - smoothstep(0.325h, 0.355h, dx);
                    half insideTop = 1.0h - smoothstep(archMaxV - 0.025h, archMaxV + 0.015h, (half)input.uv.y);
                    half insideBot = smoothstep(0.090h, 0.115h, (half)input.uv.y);
                    half insideArch = insideX * insideTop * insideBot;

                    // Select luminous gold panes, ruby jewel medallions, AND sapphire border panes while rejecting neutral stone & dark lead
                    half goldScore = smoothstep(0.56h, 0.72h, pLum) * smoothstep(0.24h, 0.38h, pSat);
                    half rubyScore = smoothstep(0.20h, 0.34h, percep.r - max(percep.g, percep.b)) * smoothstep(0.30h, 0.42h, percep.r);
                    half blueScore = smoothstep(0.10h, 0.20h, percep.b - percep.r) * smoothstep(0.26h, 0.40h, percep.b);
                    half combined = saturate(max(goldScore, max(rubyScore, blueScore * 0.94h)));
                    glassMask = smoothstep(_GlassThreshold * 0.45h, _GlassThreshold * 0.45h + 0.22h, combined) * insideArch;
                }
                else
                {
                    // Mode 1: Cathedral Backdrop — strictly select twilight sapphire side-bay lancets & oculi (b >> r, outside central shrine)
                    half inSideBays = smoothstep(0.20h, 0.24h, abs((half)input.uv.x - 0.5h))
                                    * smoothstep(0.15h, 0.20h, (half)input.uv.y)
                                    * (1.0h - smoothstep(0.82h, 0.88h, (half)input.uv.y));
                    half blueDom = percep.b - max(percep.r, percep.g * 0.90h);
                    half blueLum = smoothstep(0.20h, 0.36h, percep.b);
                    glassMask = smoothstep(0.075h, 0.155h, blueDom) * blueLum * inSideBays;
                }

                half shimmer = 1.0h + _ShimmerAmount * (half)sin(_Time.y * _ShimmerSpeed * 6.283185 + input.uv.x * 5.0 - input.uv.y * 3.0);
                half3 emissiveGlass = albedo.rgb * _GlassEmissionColor.rgb * shimmer;
                half3 finalRgb = lerp(lit.rgb, max(lit.rgb, emissiveGlass), glassMask);

                return half4(finalRgb, albedo.a);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "NormalsRendering" }

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex NormalsVert
            #pragma fragment NormalsFrag

            #pragma multi_compile_instancing
            #pragma multi_compile _ SKINNED_SPRITE

            struct Attributes
            {
                COMMON_2D_NORMALS_INPUTS
                half4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_NORMALS_OUTPUTS
                half4 color : COLOR;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Normals2DCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _GlassEmissionColor;
                half _GlassThreshold;
                float _ShimmerSpeed;
                half _ShimmerAmount;
                half _GlassMode;
            CBUFFER_END

            Varyings NormalsVert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = CommonNormalsVertex(input);
                o.color = input.color * _Color * (half4)unity_SpriteColor;
                return o;
            }

            half4 NormalsFrag(Varyings input) : SV_Target
            {
                SetUpSpriteInstanceProperties();
                return CommonNormalsFragment(input, input.color);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
