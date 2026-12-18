// Lit-hybrid enemy sprite shader: replaces pure magenta (255,0,255) with _FleshColor or Dead Cells GlowKey
// (_GlowInnerColor core + 8-tap _GlowOuterColor electric halo when _GlowIntensity > 0),
// blends URP 2D lighting with a self-lit floor (_SelfLitWeight), and applies _Flash after lighting.
// PSO warmup: prewarmed via Assets/_Project/Settings/PrewarmShaders.shadervariants and GraphicsSettings.
Shader "DeadCells/MobFleshSwapLit2D"
{
    Properties
    {
        [MainTexture][NoScaleOffset] _MainTex ("Sprite", 2D) = "white" {}
        _FleshColor ("Flesh Color (replaces magenta)", Color) = (1, 0, 1, 1)
        _SelfLitWeight ("Self-Lit Weight", Range(0, 1)) = 0.45
        _Flash ("Flash (0-1, set per renderer)", Range(0, 1)) = 0
        _FlashColor ("Flash Color (set per renderer)", Color) = (1, 1, 1, 1)
        [HDR] _GlowInnerColor ("GlowKey Inner Color (#FF00FF core)", Color) = (1.35, 1.35, 1.45, 1)
        [HDR] _GlowOuterColor ("GlowKey Outer Halo Color", Color) = (0.20, 0.05, 1.85, 1)
        _GlowIntensity ("GlowKey Intensity (0 = flat flesh swap)", Range(0, 3)) = 0
        _GlowSpread ("GlowKey Spread (texels)", Range(0.5, 4)) = 1.5
        [NoScaleOffset] _MaskTex ("Mask", 2D) = "white" {}
        [NoScaleOffset] _NormalMap ("Normal Map", 2D) = "bump" {}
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
        }

        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/CombinedShapeLightShared.hlsl"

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
                half2  lightingUV : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_MaskTex);
            SAMPLER(sampler_MaskTex);
            TEXTURE2D(_NormalMap);
            SAMPLER(sampler_NormalMap);

            // Identical layout across passes for 2D SRP Batcher compatibility; no _ST or _TexelSize properties.
            CBUFFER_START(UnityPerMaterial)
                half4 _FleshColor;
                half _SelfLitWeight;
                half _Flash;
                half4 _FlashColor;
                half4 _GlowInnerColor;
                half4 _GlowOuterColor;
                half _GlowIntensity;
                float _GlowSpread;
            CBUFFER_END

            half IsMagentaKey(half4 s)
            {
                // Exact #FF00FF survives sRGB->linear as (1, 0, 1).
                half3 diff = s.rgb - half3(1.0h, 0.0h, 1.0h);
                return step(dot(diff, diff), 0.008h) * step(0.05h, s.a);
            }

            half ComputeMagentaDespill(half4 s)
            {
                // Smoothly removes BC7 #FF00FF boundary pink fringes where R & B both strongly dominate G
                // while staying mutually balanced, preserving Rat fur/pink accents, Grenadier burgundy,
                // Archer cloak, and bright neutral eye glints.
                half rbMin = min(s.r, s.b);
                half rbMax = max(max(s.r, s.b), 1e-4h);
                half magDom = rbMin - s.g;
                half magRatio = magDom / rbMax;
                half rbBalance = 1.0h - abs(s.r - s.b) / rbMax;
                half fringe = smoothstep(0.06h, 0.15h, magDom)
                            * smoothstep(0.45h, 0.70h, magRatio)
                            * smoothstep(0.56h, 0.76h, rbBalance)
                            * step(0.05h, s.a);
                return max(IsMagentaKey(s), fringe);
            }

            half ComputeShieldVioletWeight(half4 s)
            {
                // Remaps ZombieShield muted violet body pixels (~sRGB 140,82,191 -> linear 0.262,0.084,0.521)
                // and their BC7 edges into dark gothic iron-undead flesh/cloth while keeping steel shield
                // highlights (g > r), warm rust/orange rim (r > b), and Rat dark fur (b-r <= 0.082) crisp.
                half bOverR = s.b - s.r;
                half rOverG = s.r - s.g;
                half bOverG = s.b - s.g;
                return smoothstep(0.13h, 0.20h, bOverR)
                     * smoothstep(0.08h, 0.14h, rOverG)
                     * smoothstep(0.26h, 0.36h, bOverG)
                     * step(0.05h, s.a);
            }

            half SampleGlowKeyHalo(float2 uv, float spreadTexels)
            {
                // Derive texel size via GetDimensions to preserve URP 2D SRP Batcher compatibility.
                uint texW = 1u;
                uint texH = 1u;
                _MainTex.GetDimensions(texW, texH);
                float2 texel = 1.0 / max(float2(texW, texH), float2(1.0, 1.0));
                float2 stepCardinal = texel * max(spreadTexels, 0.5);
                float2 stepDiag = stepCardinal * 0.70710678;

                half sum = 0.0h;
                sum += IsMagentaKey(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2( stepCardinal.x, 0.0)));
                sum += IsMagentaKey(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2(-stepCardinal.x, 0.0)));
                sum += IsMagentaKey(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2(0.0,  stepCardinal.y)));
                sum += IsMagentaKey(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2(0.0, -stepCardinal.y)));
                sum += IsMagentaKey(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2( stepDiag.x,  stepDiag.y))) * 0.7071h;
                sum += IsMagentaKey(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2(-stepDiag.x,  stepDiag.y))) * 0.7071h;
                sum += IsMagentaKey(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2( stepDiag.x, -stepDiag.y))) * 0.7071h;
                sum += IsMagentaKey(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2(-stepDiag.x, -stepDiag.y))) * 0.7071h;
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
                output.lightingUV = half2(ComputeScreenPos(output.positionCS / max(output.positionCS.w, 1e-5)).xy);
                output.color = input.color * unity_SpriteColor;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 albedo = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                half glowActive = step(0.001h, _GlowIntensity);
                half haloWeight = 0.0h;
                half safeFlash = saturate(_Flash);

                if (glowActive > 0.5h)
                {
                    haloWeight = SampleGlowKeyHalo(input.uv, _GlowSpread);
                    if (albedo.a < 0.001h)
                    {
                        clip(haloWeight - 0.001h);
                        half3 outerRgb = _GlowOuterColor.rgb * _GlowIntensity * input.color.rgb;
                        outerRgb = lerp(outerRgb, _FlashColor.rgb, safeFlash);
                        half outerAlpha = saturate(haloWeight * 0.65h * _GlowIntensity) * input.color.a;
                        return half4(outerRgb, outerAlpha);
                    }
                }
                else
                {
                    clip(albedo.a - 0.001h);
                }

                half isMagenta = IsMagentaKey(albedo);
                half magentaDespill = ComputeMagentaDespill(albedo);
                half shieldViolet = ComputeShieldVioletWeight(albedo);

                half fringeShade = lerp(saturate(max(albedo.r, albedo.b) * 0.92h + 0.08h), 1.0h, isMagenta);
                half3 fleshTarget = _FleshColor.rgb * fringeShade;
                half3 flatSwapped = lerp(albedo.rgb, fleshTarget, magentaDespill);

                half violetLum = saturate(dot(albedo.rgb, half3(0.2126h, 0.7152h, 0.0722h)) / 0.155h);
                half3 gothicUndead = lerp(half3(0.065h, 0.058h, 0.062h), _FleshColor.rgb * 0.28h, 0.32h) * clamp(violetLum, 0.65h, 1.15h);
                flatSwapped = lerp(flatSwapped, gothicUndead, shieldViolet * (1.0h - magentaDespill));

                half3 glowSwapped = lerp(flatSwapped, _GlowInnerColor.rgb, isMagenta);
                albedo.rgb = lerp(flatSwapped, glowSwapped, glowActive);
                albedo *= input.color;

                half4 mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv);
                half3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, input.uv));

                SurfaceData2D surfaceData;
                InputData2D inputData;
                InitializeSurfaceData(albedo.rgb, albedo.a, mask, normalTS, surfaceData);
                InitializeInputData(input.uv, input.lightingUV, inputData);

                half4 lit = CombinedShapeLightShared(surfaceData, inputData);
                half selfLit = lerp(_SelfLitWeight, 1.0h, isMagenta * glowActive);
                half3 finalRgb = lerp(lit.rgb, albedo.rgb, selfLit);

                if (glowActive > 0.5h)
                {
                    half haloContrib = lerp(haloWeight * 0.48h, 0.22h, isMagenta) * _GlowIntensity;
                    finalRgb += _GlowOuterColor.rgb * haloContrib * input.color.rgb;
                }

                finalRgb = lerp(finalRgb, _FlashColor.rgb, safeFlash);
                return half4(finalRgb, albedo.a);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "NormalsRendering" }

            HLSLPROGRAM
            #pragma vertex NormalsRenderingVertex
            #pragma fragment NormalsRenderingFragment
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            struct Attributes
            {
                COMMON_2D_NORMALS_INPUTS
                float4 color : COLOR;
            };

            struct Varyings
            {
                COMMON_2D_NORMALS_OUTPUTS
                half4 color : COLOR;
            };

            // Normals2DCommon.hlsl declares _MainTex, sampler_MainTex, _NormalMap, sampler_NormalMap.
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Normals2DCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _FleshColor;
                half _SelfLitWeight;
                half _Flash;
                half4 _FlashColor;
                half4 _GlowInnerColor;
                half4 _GlowOuterColor;
                half _GlowIntensity;
                float _GlowSpread;
            CBUFFER_END

            Varyings NormalsRenderingVertex(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings output = CommonNormalsVertex(input);
                output.color = input.color * unity_SpriteColor;
                return output;
            }

            half4 NormalsRenderingFragment(Varyings input) : SV_Target
            {
                SetUpSpriteInstanceProperties();

                half4 mainTex = input.color * SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                clip(mainTex.a - 0.001h);

                half3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, input.uv));
                return NormalsRenderingShared(mainTex, normalTS, input.tangentWS.xyz, input.bitangentWS.xyz, input.normalWS.xyz);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
