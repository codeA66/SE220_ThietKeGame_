// Additive cathedral sanctuary god-ray shader with dual-harmonic dust shimmer and configurable rounded-box
// portrait clearance (_PortraitBounds = center XY, halfSize ZW) so WallTapestry_04 stays razor sharp.
// PSO warmup: preloaded via Assets/_Project/Art/Materials/Environment/Mat_VaultA_GodRay.mat.
Shader "DeadCells/VaultASanctuaryGodRay2D"
{
    Properties
    {
        [MainTexture][NoScaleOffset] _MainTex ("Shaft Texture", 2D) = "white" {}
        [MainColor] _Color ("Warm Shaft Tint", Color) = (1.0, 0.90, 0.66, 0.36)
        _ScrollSpeed ("Drift Speed", Float) = 0.08
        _ShimmerStrength ("Shimmer Strength", Range(0, 1)) = 0.24
        _DustSparkle ("Dust Shimmer", Range(0, 1)) = 0.18
        _TapestryClearance ("Portrait Interior Clearance", Range(0, 0.95)) = 0.86
        _PortraitBounds ("Portrait Center XY, HalfSize ZW", Vector) = (190.0, 37.6, 4.05, 5.45)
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
                half4  color      : COLOR;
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
                float4 _PortraitBounds;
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
                output.color = input.color * (half4)unity_SpriteColor;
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

                // Smooth organic fade at top skylight mouth & bottom floor dissipation (zero hard horizontal line!)
                half vFade = smoothstep(0.0h, 0.18h, (half)input.uv.y)
                           * (1.0h - smoothstep(0.76h, 0.99h, (half)input.uv.y));

                // Rounded-box SDF clearance over WallTapestry_04 so faces, crowns & dark oil background stay razor sharp
                float2 halfExt = max(_PortraitBounds.zw, float2(0.1, 0.1));
                float2 q = abs(input.worldXY - _PortraitBounds.xy) - (halfExt - float2(0.55, 0.55));
                float sdf = length(max(q, float2(0.0, 0.0))) + min(max(q.x, q.y), 0.0) - 0.55;
                half outsidePortrait = (half)smoothstep(-0.35, 1.35, sdf);
                half portraitFactor = lerp(1.0h - _TapestryClearance, 1.0h, outsidePortrait);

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
