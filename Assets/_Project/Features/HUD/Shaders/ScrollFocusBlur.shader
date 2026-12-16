// Two-pass separable Gaussian focus blur for the Power Scroll choice overlay (URP 2D / WebGL2 safe).
// Pass 0 (UI RawImage draw): vertical 5-tap separable blur + cool slate-blue tint & vertex color alpha.
// Pass 1 (offscreen Graphics.Blit): horizontal 5-tap separable blur on a 1/4-res RenderTexture.
// PSO warmup: prewarmed via Assets/_Project/Settings/PrewarmShaders.shadervariants and GraphicsSettings.
Shader "DeadCells/UI/Scroll Focus Blur"
{
    Properties
    {
        [PerRendererData][MainTexture] _MainTex ("Captured frame", 2D) = "black" {}
        [MainColor] _TintColor ("Focus Tint", Color) = (0.64, 0.72, 0.83, 1)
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
        }

        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha

        HLSLINCLUDE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_TexelSize;
                half4 _TintColor;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 color      : COLOR;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4  color      : COLOR;
                float2 uv         : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                output.color = (half4)input.color;
                return output;
            }

            half3 SampleClamped(float2 uv, float2 minUv, float2 maxUv)
            {
                return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, clamp(uv, minUv, maxUv)).rgb;
            }
        ENDHLSL

        // Pass 0: Separable Vertical 5-tap Gaussian blur + focus tint (used directly by UI RawImage).
        Pass
        {
            Name "ScrollFocusBlurVerticalUI"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragVertical

            half4 FragVertical(Varyings input) : SV_Target
            {
                float2 texel = abs(_MainTex_TexelSize.xy);
                float2 minUv = texel * 0.5;
                float2 maxUv = max(minUv, 1.0 - minUv);
                float stepY = texel.y * 1.75;

                half3 sum = SampleClamped(input.uv, minUv, maxUv) * 0.227027h;
                sum += SampleClamped(input.uv + float2(0.0, stepY), minUv, maxUv) * 0.316216h;
                sum += SampleClamped(input.uv - float2(0.0, stepY), minUv, maxUv) * 0.316216h;
                sum += SampleClamped(input.uv + float2(0.0, stepY * 2.0), minUv, maxUv) * 0.070270h;
                sum += SampleClamped(input.uv - float2(0.0, stepY * 2.0), minUv, maxUv) * 0.070270h;

                half3 tinted = sum * _TintColor.rgb * input.color.rgb;
                return half4(tinted, input.color.a * _TintColor.a);
            }
            ENDHLSL
        }

        // Pass 1: Separable Horizontal 5-tap Gaussian blur (invoked via Graphics.Blit on 1/4-res RT).
        Pass
        {
            Name "ScrollFocusBlurHorizontal"
            Blend Off
            ZTest Always

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragHorizontal

            half4 FragHorizontal(Varyings input) : SV_Target
            {
                float2 texel = abs(_MainTex_TexelSize.xy);
                float2 minUv = texel * 0.5;
                float2 maxUv = max(minUv, 1.0 - minUv);
                float stepX = texel.x * 1.75;

                half3 sum = SampleClamped(input.uv, minUv, maxUv) * 0.227027h;
                sum += SampleClamped(input.uv + float2(stepX, 0.0), minUv, maxUv) * 0.316216h;
                sum += SampleClamped(input.uv - float2(stepX, 0.0), minUv, maxUv) * 0.316216h;
                sum += SampleClamped(input.uv + float2(stepX * 2.0, 0.0), minUv, maxUv) * 0.070270h;
                sum += SampleClamped(input.uv - float2(stepX * 2.0, 0.0), minUv, maxUv) * 0.070270h;
                return half4(sum, 1.0h);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
