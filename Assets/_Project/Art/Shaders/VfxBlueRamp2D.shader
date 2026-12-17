// Unlit URP 2D luminance-to-blue ramp shader for recoloring baked red VFX sprites (e.g. enemy blood)
// on the GPU without RenderTexture/ReadPixels readback or duplicate textures. SRP Batcher clean.
Shader "DeadCells/VfxBlueRamp2D"
{
    Properties
    {
        [MainTexture][NoScaleOffset] _MainTex ("Sprite", 2D) = "white" {}
        _BlueDark ("Blue Dark", Color) = (0.03, 0.15, 0.55, 1)
        _BlueMid ("Blue Mid", Color) = (0.10, 0.45, 1.0, 1)
        _BlueLight ("Blue Light", Color) = (0.62, 0.88, 1.0, 1)
        _HdrScale ("HDR Scale", Float) = 1.0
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

            CBUFFER_START(UnityPerMaterial)
                half4 _BlueDark;
                half4 _BlueMid;
                half4 _BlueLight;
                half _HdrScale;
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
                output.color = input.color * unity_SpriteColor;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_point_clamp, input.uv);
                clip(tex.a - 0.001h);

                // Match VfxRecolor peak-channel perceptual value remapping across the 3-stop blue ramp.
                half peak = saturate(max(tex.r, max(tex.g, tex.b)));
                #if !defined(UNITY_COLORSPACE_GAMMA)
                half value = saturate(pow(max(peak, 1e-4h), 1.0h / 2.2h)) * step(1e-4h, peak);
                #else
                half value = peak;
                #endif

                half lowT = saturate(value / 0.55h);
                half highT = saturate((value - 0.55h) / 0.45h);
                half3 ramp = lerp(lerp(_BlueDark.rgb, _BlueMid.rgb, lowT), _BlueLight.rgb, highT);

                half3 rgb = ramp * input.color.rgb * max(_HdrScale, 0.0h);
                half alpha = tex.a * input.color.a;
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
