// Additive diagonal god-ray light shaft shader with dual-harmonic dust shimmer,
// soft Gaussian-like lateral edge feathering, vertical taper, and optional world-Y floor melt.
Shader "DeadCells/AdditiveGodRay2D"
{
    Properties
    {
        [MainTexture][NoScaleOffset] _MainTex ("Shaft Texture", 2D) = "white" {}
        [MainColor] _Color ("Warm Shaft Tint", Color) = (1.0, 0.92, 0.68, 0.26)
        _ScrollSpeed ("Scroll Speed", Float) = 0.14
        _ShimmerStrength ("Shimmer Strength", Range(0, 1)) = 0.20
        _EdgeSoftness ("Lateral Edge Feather", Range(0.01, 0.48)) = 0.24
        _FloorClipY ("Floor Dissipation World Y", Float) = -9999.0
        _FloorFadeHeight ("Floor Dissipation Band", Range(0.05, 6.0)) = 2.0
        _ProceduralMode ("0=Texture 1=VolumetricShaft 2=FloorBounce", Float) = 0.0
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
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _ScrollSpeed;
                half _ShimmerStrength;
                half _EdgeSoftness;
                float _FloorClipY;
                float _FloorFadeHeight;
                half _ProceduralMode;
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
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);

                // Branchless analytical volumetric shaft (mode 1) and floor bounce pool (mode 2) for infinite-DPI smoothness
                float halfCone = lerp(0.42, 0.22, input.uv.y);
                float shaftDx = (input.uv.x - 0.5) / max(0.05, halfCone);
                float shaftDx2 = shaftDx * shaftDx;
                float shaftCore = exp(-2.85 * shaftDx2);
                float shaftHalo = 0.44 * exp(-1.05 * shaftDx2);
                float radialArg = shaftDx * 3.14159265;
                float filaments = 0.78 + 0.14 * cos(radialArg * 2.6 + 0.35) + 0.08 * cos(radialArg * 5.2 - 0.80);
                half shaftDensity = saturate((half)((shaftCore * 0.72 + shaftHalo * 0.48) * filaments * 0.86));

                float bounceDx = (input.uv.x - 0.5) / 0.44;
                float bounceDy = (input.uv.y - 0.38) / 0.50;
                half bounceDensity = saturate((half)(exp(-2.35 * (bounceDx * bounceDx + bounceDy * bounceDy)) * 0.78));

                half isShaft = step(0.5h, _ProceduralMode) * (1.0h - step(1.5h, _ProceduralMode));
                half isBounce = step(1.5h, _ProceduralMode);
                half isTex = 1.0h - saturate(isShaft + isBounce);
                half4 baseSample = tex * isTex
                                 + half4(1.0h, 1.0h, 1.0h, shaftDensity) * isShaft
                                 + half4(1.0h, 1.0h, 1.0h, bounceDensity) * isBounce;

                // Dual-harmonic atmospheric shimmer + subtle floating dust scintillation
                float t = _Time.y * _ScrollSpeed;
                float phaseA = input.uv.x * 14.0 - input.uv.y * 5.0 - t * 6.283185;
                float phaseB = input.uv.x * 27.0 + input.uv.y * 9.5 + t * 3.85;
                half wave = (half)(sin(phaseA) * 0.62 + sin(phaseB) * 0.38);
                half shimmer = max(0.0h, 0.88h + _ShimmerStrength * wave);

                float dustWave = sin(input.worldXY.x * 3.9 + input.worldXY.y * 2.7 - _Time.y * 0.95)
                               * sin(input.worldXY.x * 7.1 - input.worldXY.y * 4.9 + _Time.y * 0.62);
                half dust = 1.0h + 0.14h * saturate((half)dustWave);

                // Silky lateral edge feathering + top skylight & bottom dissipation taper
                half edgeW = clamp(_EdgeSoftness, 0.01h, 0.48h);
                half hFade = smoothstep(0.0h, edgeW, (half)input.uv.x)
                           * (1.0h - smoothstep(1.0h - edgeW, 1.0h, (half)input.uv.x));
                half vFade = smoothstep(0.0h, 0.26h, (half)input.uv.y)
                           * (1.0h - smoothstep(0.80h, 1.0h, (half)input.uv.y));

                // World-space floor melt (default _FloorClipY = -9999 keeps legacy scene rays untouched)
                float floorBand = max(0.05, _FloorFadeHeight);
                half floorFade = (half)smoothstep(_FloorClipY, _FloorClipY + floorBand, input.worldXY.y);

                half4 col = baseSample * _Color * input.color;
                col.rgb *= shimmer * dust;
                col.a = saturate(col.a * hFade * vFade * floorFade);
                return col;
            }
            ENDHLSL
        }
    }

    Fallback Off
}
