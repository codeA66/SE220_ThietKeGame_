// Lit-hybrid Boss Death metamorphosis dissolve shader for Sequence E awakening & Sequence F disintegration.
// Pure URP 2D HLSL with byte-identical UnityPerMaterial CBUFFER across Universal2D and NormalsRendering passes.
// PSO warmup: prewarmed via Assets/_Project/Settings/PrewarmShaders.shadervariants and GraphicsSettings.
Shader "DeadCells/BossMetamorphosisDissolve2D"
{
    Properties
    {
        [MainTexture][NoScaleOffset] _MainTex ("Sprite", 2D) = "white" {}
        [MainColor] _FleshColor ("Flesh / Core Accent", Color) = (0.851, 0.655, 0.290, 1)
        [HDR] _EdgeColorInner ("Inner Burn Edge (HDR)", Color) = (2.10, 1.48, 0.42, 1)
        [HDR] _EdgeColorOuter ("Outer Burn Edge (HDR)", Color) = (1.65, 0.28, 0.34, 1)
        _DissolveAmount ("Dissolve Amount", Range(0, 1)) = 0
        _EdgeWidth ("Edge Width", Range(0.01, 0.35)) = 0.12
        _NoiseScale ("Pixel Grid Scale", Float) = 24.0
        _DissolveHeight ("Dissolve Reference Height (u)", Float) = 9.75
        _VerticalBias ("Vertical Sweep Bias", Range(0, 1)) = 0.35
        _SelfLitWeight ("Self-Lit Weight", Range(0, 1)) = 0.48
        _Flash ("Flash (0-1, set via MPB)", Range(0, 1)) = 0
        _FlashColor ("Flash Color", Color) = (1, 1, 1, 1)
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
                float2 posOS      : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_MaskTex);
            SAMPLER(sampler_MaskTex);
            TEXTURE2D(_NormalMap);
            SAMPLER(sampler_NormalMap);

            // Identical CBUFFER layout across passes for URP 2D SRP Batcher compatibility.
            CBUFFER_START(UnityPerMaterial)
                half4 _FleshColor;
                half4 _EdgeColorInner;
                half4 _EdgeColorOuter;
                half  _DissolveAmount;
                half  _EdgeWidth;
                float _NoiseScale;
                float _DissolveHeight;
                half  _VerticalBias;
                half  _SelfLitWeight;
                half  _Flash;
                half4 _FlashColor;
            CBUFFER_END

            half IsMagentaKey(half4 s)
            {
                half3 diff = s.rgb - half3(1.0h, 0.0h, 1.0h);
                return step(dot(diff, diff), 0.008h) * step(0.05h, s.a);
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
                output.posOS = input.positionOS.xy;
                output.color = input.color * unity_SpriteColor;
                return output;
            }

            half ComputeDissolveEdgeDistance(float2 posOS, out half edgeT)
            {
                // Evaluate noise and vertical sweep in sprite object space so multi-column/row sheets stay uniform.
                float safeHeight = max(_DissolveHeight, 0.5);
                float2 normPos = posOS / safeHeight;
                float2 cell = floor(normPos * max(_NoiseScale, 1.0));
                float n = frac(sin(dot(cell, float2(127.1, 311.7))) * 43758.5453);
                half dissolveField = saturate((half)lerp(n, (n * 0.65 + saturate(normPos.y) * 0.35), (float)_VerticalBias));
                half safeWidth = max(_EdgeWidth, 0.01h);
                half threshold = saturate(_DissolveAmount) * (1.0h + safeWidth);
                half edgeDist = dissolveField - threshold;
                edgeT = 1.0h - saturate(edgeDist / safeWidth);
                return edgeDist;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 albedo = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                clip(albedo.a - 0.001h);

                half edgeT;
                half edgeDist = ComputeDissolveEdgeDistance(input.posOS, edgeT);
                clip(edgeDist);

                half isMagenta = IsMagentaKey(albedo);
                albedo.rgb = lerp(albedo.rgb, _FleshColor.rgb, isMagenta);
                albedo *= input.color;

                half4 mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv);
                half3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, input.uv));

                SurfaceData2D surfaceData;
                InputData2D inputData;
                InitializeSurfaceData(albedo.rgb, albedo.a, mask, normalTS, surfaceData);
                InitializeInputData(input.uv, input.lightingUV, inputData);

                half4 lit = CombinedShapeLightShared(surfaceData, inputData);
                half3 finalRgb = lerp(lit.rgb, albedo.rgb, saturate(_SelfLitWeight));

                half edgePow = pow(max(saturate(edgeT), 1e-4h), max(0.001h, 1.6h));
                half isEdge = step(0.001h, _DissolveAmount) * step(0.001h, edgeT);
                half3 edgeHdr = lerp(_EdgeColorOuter.rgb, _EdgeColorInner.rgb, edgePow);
                finalRgb = lerp(finalRgb, edgeHdr, isEdge);
                finalRgb = lerp(finalRgb, _FlashColor.rgb, saturate(_Flash));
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
                half4 color  : COLOR;
                float2 posOS : TEXCOORD4;
            };

            // Normals2DCommon.hlsl already declares _MainTex, sampler_MainTex, _NormalMap, sampler_NormalMap.
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Normals2DCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _FleshColor;
                half4 _EdgeColorInner;
                half4 _EdgeColorOuter;
                half  _DissolveAmount;
                half  _EdgeWidth;
                float _NoiseScale;
                float _DissolveHeight;
                half  _VerticalBias;
                half  _SelfLitWeight;
                half  _Flash;
                half4 _FlashColor;
            CBUFFER_END

            Varyings NormalsRenderingVertex(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings output = CommonNormalsVertex(input);
                output.color = input.color * unity_SpriteColor;
                output.posOS = input.positionOS.xy;
                return output;
            }

            half4 NormalsRenderingFragment(Varyings input) : SV_Target
            {
                SetUpSpriteInstanceProperties();

                half4 mainTex = input.color * SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                clip(mainTex.a - 0.001h);

                float safeHeight = max(_DissolveHeight, 0.5);
                float2 normPos = input.posOS / safeHeight;
                float2 cell = floor(normPos * max(_NoiseScale, 1.0));
                float n = frac(sin(dot(cell, float2(127.1, 311.7))) * 43758.5453);
                half dissolveField = saturate((half)lerp(n, (n * 0.65 + saturate(normPos.y) * 0.35), (float)_VerticalBias));
                half safeWidth = max(_EdgeWidth, 0.01h);
                half threshold = saturate(_DissolveAmount) * (1.0h + safeWidth);
                clip(dissolveField - threshold);

                half3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, input.uv));
                return NormalsRenderingShared(mainTex, normalTS, input.tangentWS.xyz, input.bitangentWS.xyz, input.normalWS.xyz);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
