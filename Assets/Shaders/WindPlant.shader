// Lit plant material for URP with wind on the GPU: grass, flowers, leaves and trees bend with height
// (the root stays put) and flutter a little. Works with GPU instancing (Graphics.RenderMeshInstanced) and
// ordinary renderers. Global _WindBoost (set by WeatherSystem) makes the wind stronger in storms.
Shader "Custom/WindPlant"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        _BaseColor ("Color", Color) = (1,1,1,1)
        _Smoothness ("Smoothness", Range(0,1)) = 0.2
        _WindStrength ("Wind Strength", Range(0,1)) = 0.12
        _WindSpeed ("Wind Speed", Range(0,5)) = 1.6
        _BendHeight ("Bend Height (mesh units)", Float) = 1
        _BackfaceNormal ("Flip normals on back faces", Float) = 1
        _Translucency ("Light through leaves", Range(0,1)) = 0.25
        _Cutoff ("Alpha cutoff (0 = solid)", Range(0,1)) = 0
        _Lite ("Simple foliage lighting (1 = cheap: wrapped sun + ambient, no specular / extra lights)", Float) = 0
        _UpNormal ("Light like the ground (bend normals towards up, grass)", Range(0,1)) = 0
        _FieldTint ("Meadow patches (same light / dark / dry noise as GroundCover)", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _Smoothness;
            float _WindStrength;
            float _WindSpeed;
            float _BendHeight;
            half _BackfaceNormal;
            half _Translucency;
            half _Cutoff;
            half _Lite;
            half _UpNormal;
            half _FieldTint;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        float _WindBoost; // global, 0 = normal wind

        // the same value noise as Custom/GroundCover, so grass patches match the meadow painted under them
        float PlantHash(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
        float PlantNoise(float2 p)
        {
            float2 i = floor(p), f = frac(p);
            float2 u = f * f * (3.0 - 2.0 * f);
            return lerp(lerp(PlantHash(i), PlantHash(i + float2(1, 0)), u.x), lerp(PlantHash(i + float2(0, 1)), PlantHash(i + float2(1, 1)), u.x), u.y);
        }
        // colour of the meadow patch a plant stands in (1 = unchanged)
        half3 FieldTint(float2 xz)
        {
            float n1 = PlantNoise(xz * 0.07), n2 = PlantNoise(xz * 0.45 + 17.3), n5 = PlantNoise(xz * 1.7 + 41.0);
            half3 t = lerp(half3(0.74, 0.88, 0.7), half3(1.1, 1.08, 0.9), saturate(n2 * 1.2 - 0.1));
            t = lerp(t, half3(1.22, 1.04, 0.62), saturate((n1 - 0.62) * 2.5) * 0.6);   // dry patches
            return t * (0.9 + 0.2 * n5);
        }

        // World-space position of the vertex after the wind moved it.
        float3 WindPosition(float3 positionOS)
        {
            float3 posWS = TransformObjectToWorld(positionOS);
            float3 originWS = TransformObjectToWorld(float3(0, 0, 0));
            float scale = length(float3(UNITY_MATRIX_M._m00, UNITY_MATRIX_M._m10, UNITY_MATRIX_M._m20));
            float h = saturate(positionOS.y / max(_BendHeight, 0.001));
            float bend = h * h;
            float t = _Time.y * _WindSpeed;
            float phase = dot(originWS.xz, float2(1.37, 2.11));
            float gust = 0.55 + 0.45 * sin(t * 0.31 + originWS.x * 0.21 + originWS.z * 0.13);
            float sway = sin(t + phase) * 0.7 + sin(t * 2.27 + phase * 1.7) * 0.3;
            float flutter = sin(t * 6.3 + positionOS.x * 11.0 + positionOS.z * 9.0 + phase) * 0.18 * h;
            float amount = (sway * gust + flutter + 0.35 * gust) * _WindStrength * (1.0 + _WindBoost);
            float2 dir = float2(0.92, 0.39);
            float reach = amount * bend * _BendHeight * scale;
            posWS.xz += dir * reach;
            posWS.y -= abs(reach) * 0.25 * h; // bending shortens a little
            return posWS;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float fogCoord : TEXCOORD3;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.positionWS = WindPosition(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.fogCoord = ComputeFogFactor(o.positionCS.z);
                o.color = v.color;
                if (_FieldTint > 0.001)
                {
                    float3 rootWS = TransformObjectToWorld(float3(0, 0, 0));
                    o.color.rgb *= lerp(half3(1, 1, 1), FieldTint(rootWS.xz), _FieldTint);
                }
                return o;
            }

            half4 frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half4 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                clip(albedo.a - _Cutoff);
                albedo.rgb *= i.color.rgb; // darker at the base of leaves and blades, lighter at the tips
                float3 n = normalize(i.normalWS);
                if (!front && _BackfaceNormal > 0.5) n = -n;
                n = normalize(lerp(n, float3(0, 1, 0), _UpNormal));

                InputData input = (InputData)0;
                input.positionWS = i.positionWS;
                input.positionCS = i.positionCS;
                input.normalWS = n;
                input.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                input.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                input.fogCoord = i.fogCoord;
                input.bakedGI = SampleSH(n);
                input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                input.shadowMask = half4(1, 1, 1, 1);

                SurfaceData s = (SurfaceData)0;
                s.albedo = albedo.rgb;
                s.alpha = 1;
                s.smoothness = _Smoothness;
                s.occlusion = 1;
                s.specular = half3(0, 0, 0);
                s.metallic = 0;

                Light sun = GetMainLight(input.shadowCoord);
                half4 color;
                if (_Lite > 0.5)
                {
                    // thousands of overlapping leaves and blades: soft wrapped sunlight and ambient only
                    half ndl = saturate(dot(n, sun.direction) * 0.75 + 0.25);
                    half3 direct = sun.color * (ndl * sun.shadowAttenuation * sun.distanceAttenuation);
                    color = half4(albedo.rgb * (direct + input.bakedGI), 1);
                }
                else color = UniversalFragmentPBR(input, s);
                // sunlight shining through thin leaves and petals from behind
                half back = saturate(dot(-n, sun.direction)) * sun.shadowAttenuation;
                color.rgb += albedo.rgb * sun.color * back * _Translucency;
                color.rgb = MixFog(color.rgb, i.fogCoord);
                return half4(color.rgb, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                float3 posWS = WindPosition(v.positionOS.xyz);
                float3 nWS = TransformObjectToWorldNormal(v.normalOS);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDir = normalize(_LightPosition - posWS);
            #else
                float3 lightDir = _LightDirection;
            #endif
                float4 cs = TransformWorldToHClip(ApplyShadowBias(posWS, nWS, lightDir));
            #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
            #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                o.positionCS = cs;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a * _BaseColor.a - _Cutoff);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.positionCS = TransformWorldToHClip(WindPosition(v.positionOS.xyz));
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                return o;
            }
            half frag(Varyings i) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a * _BaseColor.a - _Cutoff);
                return i.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float2 uv : TEXCOORD1; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.positionCS = TransformWorldToHClip(WindPosition(v.positionOS.xyz));
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a * _BaseColor.a - _Cutoff);
                return half4(NormalizeNormalPerPixel(i.normalWS), 0);
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
