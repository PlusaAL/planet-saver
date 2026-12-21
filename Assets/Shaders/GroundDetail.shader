// Fine ground detail over the whole Mars map (2026-12-19: the map was scaled ×2.5, so its single 2048 px texture
// became ~4 m per pixel and the ground looked like smooth plastic up close). Drawn with the map's own mesh on top of
// it (GroundDetail.cs), multiplying the ground's colour (×0.75–1.25) by world-space sand / pebble noise with a little
// fake relief lit from the sun. Every octave fades out by screen derivative (no shimmer), all of it fades with
// distance and fog, so the far terrain keeps its own look. Works for any UV layout (world x,z only).
Shader "Custom/GroundDetail"
{
    Properties
    {
        _Strength ("Strength", Range(0, 1)) = 1
        _FadeEnd ("Fade out by (world units)", Float) = 70
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-70" }
        Blend DstColor SrcColor   // result = 2 · src · dst: src 0.5 keeps the ground as it is
        ZWrite Off
        ZTest LEqual
        Offset -1, -1

        Pass
        {
            Name "Detail"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Strength;
                float _FadeEnd;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float fogCoord : TEXCOORD1; };

            float Hash(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), u.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), u.x), u.y);
            }
            // how much of an octave survives at this pixel (1 = clearly bigger than a pixel, 0 = would alias)
            float Keep(float2 p) { return saturate(1.6 - 2.0 * max(length(ddx(p)), length(ddy(p)))); }

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.fogCoord = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 xz = i.positionWS.xz;
                // 1 world unit ≈ 4.7 m: mottling ~3 m, grit ~1 m, pebbles ~0.3 m, fine sand ~0.1 m
                float2 p1 = xz * 1.6, p2 = xz * 4.3 + 7.1, p3 = xz * 13.0 + 3.7, p4 = xz * 38.0 + 11.3;
                float k1 = Keep(p1), k2 = Keep(p2), k3 = Keep(p3), k4 = Keep(p4);
                float n1 = Noise(p1), n2 = Noise(p2), n3 = Noise(p3), n4 = Noise(p4);
                float c = 1.0 + (n1 - 0.5) * 0.30 * k1 + (n2 - 0.5) * 0.26 * k2 + (n3 - 0.5) * 0.24 * k3 + (n4 - 0.5) * 0.18 * k4;
                // pebbles: dark specks with a light rim
                float peb = saturate((Noise(xz * 9.0 + 21.0) - 0.78) * 6.0) * Keep(xz * 9.0);
                c *= 1.0 - peb * 0.22;
                // fake relief from the mottling and grit, lit by the sun
                float e = 0.08;
                float hx = (Noise(p1 + float2(e * 1.6, 0)) - n1) * k1 + (Noise(p2 + float2(e * 4.3, 0)) - n2) * 0.6 * k2;
                float hz = (Noise(p1 + float2(0, e * 1.6)) - n1) * k1 + (Noise(p2 + float2(0, e * 4.3)) - n2) * 0.6 * k2;
                float3 L = _MainLightPosition.xyz;
                c *= 1.0 + clamp(-(hx * L.x + hz * L.z) * 2.2, -0.14, 0.14);

                float dist = distance(_WorldSpaceCameraPos, i.positionWS);
                float fade = saturate(1.0 - dist / _FadeEnd) * ComputeFogIntensity(i.fogCoord) * _Strength;
                c = lerp(1.0, c, fade);
                return half4(c.xxx * 0.5, 1);
            }
            ENDHLSL
        }
    }
}
