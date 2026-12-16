// Additive HDR procedural storm lightning arc shader for P2_02 spires, zenith strikes, and shard arcs.
// Enforces WCAG 2.3.1 <= 3.0 Hz flash/jitter cap inside the shader and URP 2D SRP Batcher compatibility.
// PSO warmup: prewarmed via Assets/_Project/Settings/PrewarmShaders.shadervariants and GraphicsSettings.
Shader "DeadCells/StormLightningArc2D"
{
    Properties
    {
        [MainTexture][NoScaleOffset] _MainTex ("Mask/Noise", 2D) = "white" {}
        [MainColor][HDR] _CoreColor ("Core Color (HDR)", Color) = (2.15, 1.92, 1.15, 1)
        [HDR] _CoronaColor ("Corona Color (HDR)", Color) = (1.60, 0.34, 0.42, 1)
        _Amplitude ("Bolt Jitter Amplitude", Range(0, 0.35)) = 0.14
        _Segments ("Bolt Segments", Float) = 14.0
        _CoreWidth ("Core Width", Range(0.01, 0.25)) = 0.055
        _CoronaWidth ("Corona Width", Range(0.05, 0.48)) = 0.24
        _JitterHz ("Jitter Hz (WCAG <= 3.0)", Range(0.5, 3.0)) = 2.5
        _Intensity ("Intensity", Range(0, 1)) = 1.0
        _PixelSteps ("Pixel Quantize Steps", Float) = 24.0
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

        Blend SrcAlpha One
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
                float  worldSeed  : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _CoronaColor;
                half  _Amplitude;
                float _Segments;
                half  _CoreWidth;
                half  _CoronaWidth;
                float _JitterHz;
                half  _Intensity;
                float _PixelSteps;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                float worldSeed = floor(TransformObjectToWorld(float3(0.0, 0.0, 0.0)).x * 3.7);
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                output.worldSeed = worldSeed;
                output.color = input.color * unity_SpriteColor;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float clampedHz = clamp(_JitterHz, 0.5, 3.0);
                float stepSeed = floor(_Time.y * clampedHz);
                float phaseSeed = stepSeed * 17.7 + input.worldSeed * 13.37;

                // Crisp Dead Cells pixel-art quantization along bolt length and width.
                float steps = max(_PixelSteps, 1.0);
                float2 qUv = float2(
                    (floor(saturate(input.uv.x) * steps) + 0.5) / steps,
                    (floor(saturate(input.uv.y) * steps) + 0.5) / steps);

                // Unity LineRenderer maps uv.x along bolt length [0,1] and uv.y across width [0,1].
                float lengthT = saturate(qUv.x);
                float seg = lengthT * max(_Segments, 2.0);
                float idx0 = floor(seg);
                float h0 = frac(sin(idx0 * 91.3 + phaseSeed) * 43758.5453) * 2.0 - 1.0;
                float h1 = frac(sin((idx0 + 1.0) * 91.3 + phaseSeed) * 43758.5453) * 2.0 - 1.0;
                float endpointTaper = sin(lengthT * 3.14159265);
                float centerY = 0.5 + lerp(h0, h1, frac(seg)) * (float)_Amplitude * endpointTaper;

                half dist = abs((half)qUv.y - (half)centerY);
                half safeCore = max(_CoreWidth, 0.01h);
                half safeCorona = max(_CoronaWidth, 0.05h);
                half coreMask = 1.0h - smoothstep(max(safeCore * 0.45h, 0.005h), safeCore, dist);
                half coronaMask = pow(max(saturate(1.0h - dist / safeCorona), 1e-4h), max(0.001h, 2.2h));

                half texAlpha = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).a;
                half energy = saturate(_Intensity) * input.color.a * texAlpha;
                half3 rgb = (_CoronaColor.rgb * coronaMask + _CoreColor.rgb * coreMask) * input.color.rgb;
                half alpha = saturate(coronaMask + coreMask) * energy;
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
