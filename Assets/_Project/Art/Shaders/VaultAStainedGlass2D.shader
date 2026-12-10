// URP 2D normal-mapped stained-glass window shader: stone arch & lead tracery receive dynamic 2D lighting
// while luminous warm/jewel stained-glass panes emit selective HDR sunlight bloom with gentle cloud shimmer.
// PSO warmup: preloaded via Assets/_Project/Art/Materials/Environment/Mat_VaultA_StainedGlass.mat.
Shader "DeadCells/VaultAStainedGlass2D"
{
    Properties
    {
        [MainTexture][NoScaleOffset] _MainTex ("Window Sprite", 2D) = "white" {}
        [NoScaleOffset] _MaskTex ("Mask", 2D) = "white" {}
        [NoScaleOffset] _NormalMap ("Normal Map", 2D) = "bump" {}
        [MainColor] _Color ("Tint", Color) = (1, 1, 1, 1)
        [HDR] _GlassEmissionColor ("Glass HDR Tint", Color) = (1.42, 1.18, 0.78, 1)
        _GlassThreshold ("Glass Luminance Threshold", Range(0.2, 0.9)) = 0.56
        _ShimmerSpeed ("Sunlight Drift Speed", Float) = 0.45
        _ShimmerAmount ("Sunlight Shimmer", Range(0, 0.35)) = 0.10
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
            SAMPLER(sampler_point_clamp);
            TEXTURE2D(_MaskTex);
            SAMPLER(sampler_MaskTex);
            TEXTURE2D(_NormalMap);
            SAMPLER(sampler_NormalMap);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _GlassEmissionColor;
                half _GlassThreshold;
                float _ShimmerSpeed;
                half _ShimmerAmount;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                output.lightingUV = half2(ComputeScreenPos(output.positionCS / max(output.positionCS.w, 1e-4)).xy);
                output.color = input.color * _Color * unity_SpriteColor;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 albedo = SAMPLE_TEXTURE2D(_MainTex, sampler_point_clamp, input.uv);
                clip(albedo.a - 0.001h);
                albedo *= input.color;

                half4 mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv);
                half3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, input.uv));

                SurfaceData2D surfaceData;
                InputData2D inputData;
                InitializeSurfaceData(albedo.rgb, albedo.a, mask, normalTS, surfaceData);
                InitializeInputData(input.uv, input.lightingUV, inputData);

                half4 lit = CombinedShapeLightShared(surfaceData, inputData);

                // Identify luminous glass panes (warm sunlit gold/amber OR saturated jewel panes) vs stone & dark leadwork
                half lum = dot(albedo.rgb, half3(0.2126h, 0.7152h, 0.0722h));
                half maxC = max(albedo.r, max(albedo.g, albedo.b));
                half minC = min(albedo.r, min(albedo.g, albedo.b));
                half chroma = maxC - minC;
                half warmBias = saturate((albedo.r - albedo.b) * 1.4h);
                half glassScore = lum * 0.72h + chroma * 0.55h + warmBias * 0.18h;
                // Keep outer sandstone arch perimeter (far from window interior) non-emissive
                float2 centered = (input.uv - float2(0.5, 0.48)) / float2(0.36, 0.42);
                half insideWindow = 1.0h - smoothstep(0.88h, 1.08h, (half)length(centered));
                half glassMask = smoothstep(_GlassThreshold, _GlassThreshold + 0.16h, glassScore) * insideWindow;

                half shimmer = 1.0h + _ShimmerAmount * (half)sin(_Time.y * _ShimmerSpeed * 6.283185 + input.uv.x * 5.0 - input.uv.y * 3.0);
                half3 emissiveGlass = albedo.rgb * _GlassEmissionColor.rgb * shimmer;
                half3 finalRgb = lerp(lit.rgb, emissiveGlass, glassMask);

                return half4(finalRgb, albedo.a);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "NormalsRendering" }

            HLSLPROGRAM
            #pragma vertex NormalsVert
            #pragma fragment NormalsFrag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 color      : COLOR;
                float2 uv         : TEXCOORD0;
                float4 tangent    : TANGENT;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4  color      : COLOR;
                float2 uv         : TEXCOORD0;
                half3  normalWS   : TEXCOORD1;
                half3  tangentWS  : TEXCOORD2;
                half3  bitangentWS: TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_point_clamp);
            TEXTURE2D(_NormalMap);
            SAMPLER(sampler_NormalMap);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _GlassEmissionColor;
                half _GlassThreshold;
                float _ShimmerSpeed;
                half _ShimmerAmount;
            CBUFFER_END

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/NormalsRenderingShared.hlsl"

            Varyings NormalsVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                output.color = input.color * _Color * unity_SpriteColor;
                output.normalWS = half3(0, 0, -1);
                output.tangentWS = half3(1, 0, 0);
                output.bitangentWS = half3(0, 1, 0);
                return output;
            }

            half4 NormalsFrag(Varyings input) : SV_Target
            {
                half4 mainTex = SAMPLE_TEXTURE2D(_MainTex, sampler_point_clamp, input.uv);
                clip(mainTex.a - 0.001h);
                half3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, input.uv));
                return NormalsRenderingShared(mainTex * input.color, normalTS, input.tangentWS, input.bitangentWS, input.normalWS);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
