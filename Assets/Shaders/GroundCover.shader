// Green plant cover painted over the Mars ground where regions were greened (RegionSystem's mask).
// Drawn with the map's own mesh on top of it (same vertices, so it hugs the ground exactly), lit like the
// ground, with patchy meadow colours and soft, ragged edges from world-space noise.
Shader "Custom/GroundCover"
{
    Properties
    {
        _CoverMask ("Cover Mask (R)", 2D) = "black" {}
        _CoverRect ("Mask rect (minX, minZ, 1/sizeX, 1/sizeZ)", Vector) = (0,0,0.001,0.001)
        _DarkColor ("Dark green", Color) = (0.17, 0.3, 0.1, 1)
        _LightColor ("Light green", Color) = (0.36, 0.54, 0.17, 1)
        _DryColor ("Dry patches", Color) = (0.5, 0.46, 0.23, 1)
        _MaxAlpha ("Max opacity", Range(0,1)) = 0.95
        _GroundMap ("Ground colour (map's texture, for detail)", 2D) = "grey" {}
        _GroundNormal ("Ground normal map", 2D) = "bump" {}
        _GroundDetail ("How much of the ground's light/dark shows", Range(0,1)) = 0.75
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-60" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        ZTest LEqual
        Offset -1, -1

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _CoverMask_ST;
                float4 _CoverRect;
                half4 _DarkColor, _LightColor, _DryColor;
                half _MaxAlpha;
                float4 _GroundMap_ST;
                float4 _GroundNormal_ST;
                half _GroundDetail;
            CBUFFER_END
            TEXTURE2D(_CoverMask); SAMPLER(sampler_CoverMask);
            TEXTURE2D(_GroundMap); SAMPLER(sampler_GroundMap);
            TEXTURE2D(_GroundNormal); SAMPLER(sampler_GroundNormal);

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float fogCoord : TEXCOORD2;
                float2 uv : TEXCOORD3;
                float4 tangentWS : TEXCOORD4;
            };

            float Hash(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), u.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), u.x), u.y);
            }

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.tangentWS = float4(TransformObjectToWorldDir(v.tangentOS.xyz), v.tangentOS.w);
                o.uv = v.uv;
                o.fogCoord = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 xz = i.positionWS.xz;
                float2 uv = (xz - _CoverRect.xy) * _CoverRect.zw;
                float m = SAMPLE_TEXTURE2D(_CoverMask, sampler_CoverMask, uv).r;
                float n1 = Noise(xz * 0.07), n2 = Noise(xz * 0.45 + 17.3), n3 = Noise(xz * 2.3 + 5.1), n4 = Noise(xz * 9.0);
                // ragged, patchy edge; full cover inside
                float edge = m + (n1 - 0.5) * 0.45 + (n2 - 0.5) * 0.22;
                float a = saturate(edge * 2.4 - 0.55) * _MaxAlpha;
                clip(a - 0.004);

                half3 albedo = lerp(_DarkColor.rgb, _LightColor.rgb, saturate(n2 * 1.2 - 0.1));
                albedo = lerp(albedo, _DryColor.rgb, saturate((n1 - 0.62) * 2.5) * 0.6);
                albedo *= 0.82 + 0.3 * n3 * n4 + 0.08 * n4;
                // short turf up close: fine light / dark grain (fades out with distance so it never shimmers)
                // each octave fades out where it gets smaller than a few pixels (screen-space derivative), so it never
                // aliases into streaks or shimmer
                float2 p1 = xz * 6.0 + 3.3, p2 = xz * 17.0 + 9.1, p3 = xz * 2.2 + 23.0;
                float f1 = saturate(1.6 - 2.0 * max(length(ddx(p1)), length(ddy(p1))));
                float f2 = saturate(1.6 - 2.0 * max(length(ddx(p2)), length(ddy(p2))));
                float t1 = Noise(p1), t2 = Noise(p2), t3 = Noise(p3);
                albedo *= 1.0 + (t1 - 0.5) * 0.32 * f1 + (t2 - 0.5) * 0.26 * f2;
                albedo = lerp(albedo, albedo * half3(1.14, 1.08, 0.8), saturate(t3 * 1.7 - 1.0) * 0.55); // sunlit, drier patches
                // thin, browner grass near the edge of the meadow
                albedo = lerp(_DryColor.rgb * 0.85, albedo, saturate(m * 1.6));
                // the ground's own light and dark (ridges, cracks, rocks) shows through the grass
                half3 ground = SAMPLE_TEXTURE2D(_GroundMap, sampler_GroundMap, i.uv * _GroundMap_ST.xy + _GroundMap_ST.zw).rgb;
                half lum = dot(ground, half3(0.3, 0.55, 0.15));
                albedo *= clamp(lerp(1.0, lum / 0.5, _GroundDetail), 0.5, 1.4);

                half3 nTS = UnpackNormal(SAMPLE_TEXTURE2D(_GroundNormal, sampler_GroundNormal, i.uv * _GroundNormal_ST.xy + _GroundNormal_ST.zw));
                float3 nrm = normalize(i.normalWS);
                float3 tan = normalize(i.tangentWS.xyz);
                float3 bit = i.tangentWS.w * GetOddNegativeScale() * cross(nrm, tan);
                float3 n = normalize(TransformTangentToWorld(nTS, half3x3(tan, bit, nrm)));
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
                s.albedo = albedo;
                s.alpha = a;
                s.smoothness = 0.08;
                s.occlusion = 1;
                s.metallic = 0;
                half4 color = UniversalFragmentPBR(input, s);
                color.rgb = MixFog(color.rgb, i.fogCoord);
                return half4(color.rgb, a);
            }
            ENDHLSL
        }
    }
}
