// Unlit HDR animated candle-flame overlay shader for VaultA candelabras.
// Drives organic flame-tip sway and gentle <= 1.6 Hz warm HDR breathing above URP Bloom threshold (1.05).
// PSO warmup: preloaded via Assets/_Project/Art/Materials/Environment/Mat_VaultA_CandleFlame.mat.
Shader "DeadCells/VaultACandleFlame2D"
{
    Properties
    {
        [MainTexture][NoScaleOffset] _MainTex ("Flame Overlay Sprite", 2D) = "white" {}
        [HDR] _EmissionColor ("HDR Flame Emission", Color) = (1.88, 1.28, 0.54, 1)
        _FlickerSpeed ("Breath Speed (rad/s)", Float) = 4.2
        _FlickerAmount ("Breath Amount", Range(0, 0.35)) = 0.14
        _SwayAmount ("Flame Tip Sway", Range(0, 0.06)) = 0.015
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
                float2 worldXY    : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_point_clamp);

            CBUFFER_START(UnityPerMaterial)
                half4 _EmissionColor;
                float _FlickerSpeed;
                half _FlickerAmount;
                float _SwayAmount;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                float3 posWS = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                output.worldXY = posWS.xy;
                output.color = input.color * unity_SpriteColor;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // Per-candle horizontal phase based on world X so all 5 candles dance organically out of sync
                float candlePhase = input.worldXY.x * 7.3;
                float t = _Time.y * _FlickerSpeed + candlePhase;
                float tipMask = saturate((input.uv.y - 0.55) * 2.2);
                float swayU = (sin(t * 1.15) * 0.65 + sin(t * 2.05 + 1.3) * 0.35) * _SwayAmount * tipMask;
                float2 flameUV = saturate(input.uv + float2(swayU, 0.0));

                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_point_clamp, flameUV);
                clip(tex.a - 0.001h);

                half breath = max(0.0h, 1.0h + ((half)sin(t) * 0.65h + (half)sin(t * 1.73 + 0.9) * 0.35h) * _FlickerAmount);
                half3 rgb = tex.rgb * _EmissionColor.rgb * breath * input.color.rgb;
                half alpha = tex.a * _EmissionColor.a * input.color.a;
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
