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
                // Remaps ZombieShield muted violet body pixels (~sRGB 140,82,191 -> linear 0.267,0.082,0.530)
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

            half ComputeShieldBrightArmorWeight(half4 s)
            {
                // Detects ZombieShield overbright ice-cyan armor/bone highlights (sRGB 160,203,238; 151,255,246;
                // 96,198,255 -> linear max(g,b) >= 0.85 with strong cool B/G lead over R) that otherwise clip to
                // pure white chalk blotches under URP 2D point lights + ACES PostExposure. Excludes Grenadier
                // (max 0.415), DeadArcher (max 0.426), and Rat neutral eye glints (r > g).
                half bOverR = s.b - s.r;
                half gOverR = s.g - s.r;
                half coolPeak = max(s.g, s.b);
                return smoothstep(0.18h, 0.30h, bOverR)
                     * smoothstep(0.14h, 0.24h, gOverR)
                     * smoothstep(0.46h, 0.58h, coolPeak)
                     * step(0.05h, s.a);
            }

            half ComputeShieldSteelRimWeight(half4 s)
            {
                // Gently shades ZombieShield pale blue-grey shield rim (sRGB 115,159,173 -> linear 0.173,0.354,0.426)
                // into forged dark gunmetal while leaving Grenadier/DeadArcher darker steel (r <= 0.089) untouched.
                return smoothstep(0.11h, 0.16h, s.r)
                     * smoothstep(0.12h, 0.20h, s.b - s.r)
                     * smoothstep(0.10h, 0.18h, s.g - s.r)
                     * smoothstep(0.32h, 0.40h, s.b)
                     * (1.0h - ComputeShieldBrightArmorWeight(s))
                     * step(0.05h, s.a);
            }

            half2 ComputePixelBevelAndEdge(float2 uv, half4 center)
            {
                // 4-tap texel-space pixel-art bevel & crease shading for flat-diffuse Dead Cells enemy sprites
                // lacking paired normal maps. Derives texel size via GetDimensions to preserve SRP Batcher.
                uint texW = 1u;
                uint texH = 1u;
                _MainTex.GetDimensions(texW, texH);
                float2 texel = 1.0 / max(float2(texW, texH), float2(1.0, 1.0));

                half4 sUp    = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2(0.0,  texel.y));
                half4 sDown  = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2(0.0, -texel.y));
                half4 sLeft  = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2(-texel.x, 0.0));
                half4 sRight = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2( texel.x, 0.0));
                half4 sUp2   = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2(0.0,  texel.y * 2.0));
                half4 sDown2 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2(0.0, -texel.y * 2.0));

                half aUp    = step(0.25h, sUp.a);
                half aDown  = step(0.25h, sDown.a);
                half aLeft  = step(0.25h, sLeft.a);
                half aRight = step(0.25h, sRight.a);
                half aUp2   = step(0.25h, sUp2.a);
                half aDown2 = step(0.25h, sDown2.a);

                half silhouetteEdge = saturate(4.0h - (aUp + aDown + aLeft + aRight));

                half dUp    = length(center.rgb - sUp.rgb) * aUp;
                half dDown  = length(center.rgb - sDown.rgb) * aDown;
                half dLeft  = length(center.rgb - sLeft.rgb) * aLeft;
                half dRight = length(center.rgb - sRight.rgb) * aRight;
                half maxDiff = max(max(dUp, dDown), max(dLeft, dRight));
                half regionSeam = smoothstep(0.10h, 0.26h, maxDiff);

                half topSurface = saturate((1.0h - aUp) + smoothstep(0.12h, 0.28h, dUp) * 0.75h + (1.0h - aUp2) * 0.35h);
                half botSurface = saturate((1.0h - aDown) + smoothstep(0.12h, 0.28h, dDown) * 0.75h + (1.0h - aDown2) * 0.35h);

                half bevel = 1.0h
                           + 0.18h * topSurface * (1.0h - botSurface)
                           - 0.26h * botSurface
                           - 0.16h * regionSeam
                           - 0.18h * silhouetteEdge;
                bevel = clamp(bevel, 0.56h, 1.24h);

                half outlineMask = saturate(silhouetteEdge + topSurface * 0.45h * (1.0h - botSurface));
                return half2(bevel, outlineMask);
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
                half shieldBrightArmor = ComputeShieldBrightArmorWeight(albedo);
                half shieldSteelRim = ComputeShieldSteelRimWeight(albedo);
                half2 bevelAndEdge = ComputePixelBevelAndEdge(input.uv, albedo);
                half pixelBevel = bevelAndEdge.x;
                half outlineMask = bevelAndEdge.y;

                half fringeShade = lerp(saturate(max(albedo.r, albedo.b) * 0.92h + 0.08h), 1.0h, isMagenta);
                half3 fleshTarget = _FleshColor.rgb * fringeShade;
                half3 flatSwapped = lerp(albedo.rgb, fleshTarget, magentaDespill);

                // ZombieShield violet body -> dark gothic iron-undead slate preserving luminance & bevel contrast (never flat brown).
                half violetLum = saturate(dot(albedo.rgb, half3(0.2126h, 0.7152h, 0.0722h)) / 0.145h);
                half3 gothicUndead = lerp(half3(0.036h, 0.038h, 0.052h), _FleshColor.rgb * 0.14h, 0.20h)
                                   * clamp(violetLum, 0.58h, 1.20h);
                flatSwapped = lerp(flatSwapped, gothicUndead, shieldViolet * (1.0h - magentaDespill));

                // ZombieShield overbright ice-cyan armor/bone highlights -> shaded tarnished pewter-bone (never pure white blotches).
                half brightArmorLum = saturate(dot(albedo.rgb, half3(0.2126h, 0.7152h, 0.0722h)));
                half3 tarnishedBoneSteel = half3(0.115h, 0.126h, 0.146h) * (0.68h + 0.50h * brightArmorLum);
                flatSwapped = lerp(flatSwapped, tarnishedBoneSteel, shieldBrightArmor * (1.0h - magentaDespill));

                // ZombieShield pale steel rim -> forged dark gunmetal iron.
                half3 forgedSteelRim = albedo.rgb * half3(0.42h, 0.48h, 0.54h);
                flatSwapped = lerp(flatSwapped, forgedSteelRim, shieldSteelRim * (1.0h - magentaDespill));

                // Apply pixel-art top-light / bottom-shadow / crease bevel and cap non-emissive peak albedo <= 0.58 linear (~0.78 sRGB).
                half nonGlowCore = 1.0h - isMagenta * glowActive;
                flatSwapped *= lerp(1.0h, pixelBevel, 0.88h * nonGlowCore);
                half maxFlatChan = max(max(flatSwapped.r, flatSwapped.g), flatSwapped.b);
                half softCeiling = maxFlatChan > 0.58h ? (0.58h / max(maxFlatChan, 1e-4h)) : 1.0h;
                flatSwapped *= lerp(1.0h, softCeiling, nonGlowCore);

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

                // Preserve internal pixel-art shading & dark folds during warm amber-gold attack telegraphs
                // (never flattening the sprite into a solid ochre capsule) while keeping hit flashes punchy.
                half pixelLuma = saturate(dot(finalRgb, half3(0.2126h, 0.7152h, 0.0722h)) * 1.55h);
                half flashMax = max(max(_FlashColor.r, _FlashColor.g), _FlashColor.b);
                half flashMin = min(min(_FlashColor.r, _FlashColor.g), _FlashColor.b);
                half isTelegraph = smoothstep(0.18h, 0.35h, flashMax - flashMin);

                half bevelNorm = saturate((pixelBevel - 0.56h) / 0.68h);
                half telegraphShade = (0.30h + 0.70h * pixelLuma) * lerp(0.70h, 1.24h, bevelNorm);
                half telegraphBlend = min(safeFlash * 0.64h, 0.38h);
                half3 telegraphRgb = lerp(finalRgb, _FlashColor.rgb * telegraphShade, telegraphBlend);
                telegraphRgb += _FlashColor.rgb * (outlineMask * safeFlash * 0.36h);

                half hitShade = 0.55h + 0.45h * pixelLuma;
                half3 hitFlashRgb = lerp(finalRgb, _FlashColor.rgb * hitShade, min(safeFlash, 0.75h));

                finalRgb = lerp(hitFlashRgb, telegraphRgb, isTelegraph);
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
