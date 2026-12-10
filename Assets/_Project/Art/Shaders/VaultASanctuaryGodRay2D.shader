// Additive cathedral sanctuary god-ray shader with dual-harmonic dust shimmer and soft tapestry center clearance.
// PSO warmup: preloaded via Assets/_Project/Art/Materials/Environment/Mat_VaultA_GodRay.mat.
Shader "DeadCells/VaultASanctuaryGodRay2D"
{
    Properties
    {
        [MainTexture][NoScaleOffset] _MainTex ("Shaft Texture", 2D) = "white" {}
        [MainColor] _Color ("Warm Shaft Tint", Color) = (1.0, 0.90, 0.66, 0.42)
        _ScrollSpeed ("Drift Speed", Float) = 0.08
        _ShimmerStrength ("Shimmer Strength", Range(0, 1)) = 0.24
        _DustSparkle ("Dust Shimmer", Range(0, 1)) = 0.18
        _TapestryClearance ("Portrait Center Clearance", Range(0, 0.85)) = 0.45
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
                float2 worldXY    : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_point_clamp);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _ScrollSpeed;
                half _ShimmerStrength;
                half _DustSparkle;
                half _TapestryClearance;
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
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_point_clamp, input.uv);

                float phaseA = input.uv.x * 16.0 - input.uv.y * 5.0 - _Time.y * _ScrollSpeed * 6.283185;
                float phaseB = input.uv.x * 29.0 + input.uv.y * 11.0 + _Time.y * _ScrollSpeed * 3.7;
                half wave = (half)(sin(phaseA) * 0.65 + sin(phaseB) * 0.35);
                half shimmer = max(0.0h, 0.88h + _ShimmerStrength * wave);

                // Subtle slow dust-mote scintillation inside the sunbeam cone
                float sparkleWave = sin(input.worldXY.x * 4.7 + input.worldXY.y * 3.1 - _Time.y * 1.1)
                                  * sin(input.worldXY.x * 8.3 - input.worldXY.y * 5.9 + _Time.y * 0.7);
                half dust = 1.0h + _DustSparkle * saturate((half)sparkleWave);

                half vFade = smoothstep(0.0h, 0.14h, (half)input.uv.y)
                           * (1.0h - smoothstep(0.88h, 1.0h, (half)input.uv.y));

                // Gently soften the beam across WallTapestry_04 portrait center (world x~190, y~38.0) so faces & crowns stay razor sharp
                float2 toPortrait = (input.worldXY - float2(190.0, 38.0)) / float2(3.7, 4.9);
                half portraitDist = (half)saturate(length(toPortrait));
                half portraitFactor = lerp(1.0h - _TapestryClearance, 1.0h, smoothstep(0.18h, 1.0h, portraitDist));

                half4 col = tex * _Color * input.color;
                col.rgb *= shimmer * dust;
                col.a = saturate(col.a * vFade * portraitFactor);
                return col;
            }
            ENDHLSL
        }
    }

    Fallback Off
}
