// The Mars map's ground (2026-12-20: the single 2048 px map texture over ~9 km looked blurry, smeared and plastic).
// The map's own colour and normal map stay as the large-scale look (sampled softly, so their streaks don't show);
// on top come three tiling layers painted by GroundTextures.cs: wind-rippled sand, gravel and layered rock. Each has
// a height in its albedo alpha, used to blend the layers (pebbles poke out of sand, sand fills rock cracks). Rock
// takes over on steep slopes and in macro patches, gravel in other patches (Ground_Macro). Every layer is sampled
// at a near scale and a far scale (×4.7, turned), so no tiling pattern shows; the near scale fades out by distance.
// Rock is projected from the side on slopes (no stretching). URP lit: shadows, fog, extra lights.
Shader "Custom/MarsGround"
{
    Properties
    {
        _BaseMap ("Map colour", 2D) = "white" {}
        _BumpMap ("Map normal", 2D) = "bump" {}
        _MapNormalStrength ("Map normal strength", Range(0, 2)) = 1
        _MapBlur ("Map colour softness (mip bias)", Range(0, 6)) = 2.5
        _SandAlb ("Sand", 2D) = "white" {}
        _SandNrm ("Sand normal", 2D) = "bump" {}
        _GravelAlb ("Gravel", 2D) = "white" {}
        _GravelNrm ("Gravel normal", 2D) = "bump" {}
        _RockAlb ("Rock", 2D) = "white" {}
        _RockNrm ("Rock normal", 2D) = "bump" {}
        _Macro ("Macro (R gravel, G rock, B tint, A dunes)", 2D) = "gray" {}
        _Tiles ("Tile sizes (sand, gravel, rock, macro) world units", Vector) = (0.5, 0.6, 2.0, 64)
        _NearFade ("Near scale fades out by (units)", Float) = 30
        _DetailNormal ("Detail normal strength", Range(0, 2)) = 1
        _MapColour ("How much the map colours the layers", Range(0, 1)) = 0.75
        _Smoothness ("Smoothness", Range(0, 1)) = 0.08
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _Tiles;
            float _MapNormalStrength, _MapBlur, _NearFade, _DetailNormal, _MapColour, _Smoothness;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            TEXTURE2D(_SandAlb); TEXTURE2D(_SandNrm);
            TEXTURE2D(_GravelAlb); TEXTURE2D(_GravelNrm);
            TEXTURE2D(_RockAlb); TEXTURE2D(_RockNrm);
            SAMPLER(sampler_SandAlb);
            TEXTURE2D(_Macro); SAMPLER(sampler_Macro);

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 tangentWS : TEXCOORD2;
                float2 uv : TEXCOORD3;
                float fogCoord : TEXCOORD4;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.tangentWS = float4(TransformObjectToWorldDir(v.tangentOS.xyz), v.tangentOS.w * GetOddNegativeScale());
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.fogCoord = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            // one layer at one projection: albedo (a = height) and a normal in the projection's plane space
            struct Sample { half4 alb; half3 nrm; };

            Sample Tex(TEXTURE2D_PARAM(alb, s), TEXTURE2D_PARAM(nrm, ns), float2 uv)
            {
                Sample r;
                r.alb = SAMPLE_TEXTURE2D(alb, s, uv);
                r.nrm = UnpackNormal(SAMPLE_TEXTURE2D(nrm, ns, uv));
                return r;
            }

            // near + far scale of a layer on the ground plane (far one turned ~37° so the patterns don't line up)
            Sample Layer(TEXTURE2D_PARAM(alb, s), TEXTURE2D_PARAM(nrm, ns), float2 xz, float tile, float nearW, float farMul, float bigMul)
            {
                const float2x2 rot = float2x2(0.8, -0.6, 0.6, 0.8);
                Sample f = Tex(TEXTURE2D_ARGS(alb, s), TEXTURE2D_ARGS(nrm, ns), mul(rot, xz) / (tile * farMul) + 0.37);
                f.nrm.xy = mul(transpose(rot), f.nrm.xy);
                // a third, much bigger scale (turned the other way) breaks up the repeats seen from afar
                // (colour and height only: its relief would be too soft to see, and this saves a sample per layer)
                half4 g = SAMPLE_TEXTURE2D(alb, s, mul(transpose(rot), xz) / (tile * bigMul) + 0.71);
                half lg = max(dot(g.rgb, 0.333), 0.05);
                f.alb.rgb *= lerp(1.0, g.rgb / lg, 0.55);
                f.alb.a = f.alb.a * 0.6 + g.a * 0.4;
                if (nearW <= 0.001) return f;
                Sample n = Tex(TEXTURE2D_ARGS(alb, s), TEXTURE2D_ARGS(nrm, ns), xz / tile);
                Sample r;
                // near detail rides on the far layer (colour × relative brightness, normals added)
                r.alb.rgb = lerp(f.alb.rgb, n.alb.rgb * 0.55 + f.alb.rgb * 0.45, nearW);
                r.alb.a = lerp(f.alb.a, n.alb.a * 0.6 + f.alb.a * 0.4, nearW);
                r.nrm = normalize(half3(f.nrm.xy * (1 - nearW * 0.5) + n.nrm.xy * nearW, f.nrm.z * n.nrm.z));
                return r;
            }

            // height blend: the higher layer (plus its weight) wins with a soft edge
            float3 HeightWeights(float3 w, float3 h)
            {
                float3 t = h + w * 1.6;
                float m = max(t.x, max(t.y, t.z)) - 0.22;
                float3 b = max(t - m, 0) * step(0.0001, w);
                return b / max(b.x + b.y + b.z, 1e-4);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 nGeo = normalize(i.normalWS);
                float3 pos = i.positionWS;
                float2 xz = pos.xz;
                float dist = distance(_WorldSpaceCameraPos, pos);
                float nearW = saturate(1.0 - dist / _NearFade);
                nearW *= nearW;

                // large-scale look from the map (softened colour, its relief from the normal map)
                half3 mapCol = SAMPLE_TEXTURE2D_BIAS(_BaseMap, sampler_BaseMap, i.uv, _MapBlur).rgb;
                half3 mapN = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv), _MapNormalStrength);
                float3 bitan = cross(nGeo, i.tangentWS.xyz) * i.tangentWS.w;
                float3 nMap = normalize(mapN.x * i.tangentWS.xyz + mapN.y * bitan + mapN.z * nGeo);

                half4 macro = SAMPLE_TEXTURE2D(_Macro, sampler_Macro, xz / _Tiles.w);
                half4 macro2 = SAMPLE_TEXTURE2D(_Macro, sampler_Macro, xz / (_Tiles.w * 5.3) + 0.21);
                float slope = 1.0 - nMap.y;

                // where each layer lies
                float rockW = saturate(smoothstep(0.16, 0.42, slope) + (macro.g * 0.6 + macro2.g * 0.4 - 0.6) * 3.0);
                float gravelW = saturate((macro.r * 0.65 + macro2.r * 0.35 - 0.44) * 3.0) * (1 - rockW);
                float sandW = saturate(1 - rockW - gravelW);
                // tiny shares are dropped (those layers are not sampled below)
                rockW *= step(0.01, rockW); gravelW *= step(0.01, gravelW); sandW *= step(0.01, sandW);
                if (rockW + gravelW + sandW < 0.01) sandW = 1;

                // only layers that are there get sampled (most of the map is plain sand)
                Sample none; none.alb = half4(0, 0, 0, 0); none.nrm = half3(0, 0, 1);
                Sample sand = none, grav = none, rock = none;
                UNITY_BRANCH if (sandW > 0.01)
                    sand = Layer(TEXTURE2D_ARGS(_SandAlb, sampler_SandAlb), TEXTURE2D_ARGS(_SandNrm, sampler_SandAlb), xz, _Tiles.x, nearW, 4.7, 23.0);
                UNITY_BRANCH if (gravelW > 0.01)
                    grav = Layer(TEXTURE2D_ARGS(_GravelAlb, sampler_SandAlb), TEXTURE2D_ARGS(_GravelNrm, sampler_SandAlb), xz, _Tiles.y, nearW, 1.9, 3.7);

                // rock: from above on flat ground, from the side on slopes (whichever side faces more)
                float side = saturate((slope - 0.22) * 3.5) * step(0.01, rockW);
                UNITY_BRANCH if (rockW > 0.01)
                {
                Sample rockTop = none;
                UNITY_BRANCH if (side < 0.999)
                    rockTop = Layer(TEXTURE2D_ARGS(_RockAlb, sampler_SandAlb), TEXTURE2D_ARGS(_RockNrm, sampler_SandAlb), xz, _Tiles.z, nearW, 4.7, 19.0);
                rock = rockTop;
                UNITY_BRANCH if (side > 0.001)
                {
                    // walls: both side projections, blended by which way the slope faces (no seams)
                    float2 bw = abs(nMap.xz) + 0.05;
                    bw /= bw.x + bw.y;
                    Sample sx = Layer(TEXTURE2D_ARGS(_RockAlb, sampler_SandAlb), TEXTURE2D_ARGS(_RockNrm, sampler_SandAlb), pos.zy, _Tiles.z, nearW, 4.7, 19.0);
                    Sample sz = Layer(TEXTURE2D_ARGS(_RockAlb, sampler_SandAlb), TEXTURE2D_ARGS(_RockNrm, sampler_SandAlb), pos.xy, _Tiles.z, nearW, 4.7, 19.0);
                    half4 sa = sx.alb * bw.x + sz.alb * bw.y;
                    half3 sn = normalize(sx.nrm * bw.x + sz.nrm * bw.y);
                    rock.alb = lerp(rockTop.alb, sa, side);
                    rock.nrm = normalize(lerp(rockTop.nrm, sn, side));
                }
                }

                float3 w = HeightWeights(float3(sandW, gravelW, rockW), float3(sand.alb.a, grav.alb.a, rock.alb.a));
                half3 alb = sand.alb.rgb * w.x + grav.alb.rgb * w.y + rock.alb.rgb * w.z;
                half3 dn = normalize(sand.nrm * w.x + grav.nrm * w.y + rock.nrm * w.z);
                float h = sand.alb.a * w.x + grav.alb.a * w.y + rock.alb.a * w.z;

                // the map tints the layers (keeps its regional colours), plus a little macro colour play
                // (the layers' own brightness rides on the map's, so its light and dark areas stay)
                half lumA = max(dot(alb, half3(0.299, 0.587, 0.114)), 0.02);
                half3 tinted = mapCol * (lumA / 0.36);
                // sand takes the map's colour fully, pebbles and rock keep more of their own (grey, dark basalt)
                alb = lerp(alb, tinted, _MapColour * (w.x + 0.45 * w.y + 0.55 * w.z));
                alb = lerp(dot(alb, half3(0.299, 0.587, 0.114)).xxx, alb, 0.86);   // a little less saturated
                alb *= 0.9 + 0.2 * macro.b;
                alb = lerp(alb, alb * half3(1.06, 0.97, 0.9), saturate((macro2.a - 0.5) * 2.0)); // warmer dune fields

                // detail normal on top of the map's relief (ground-plane tangents: x east, y north)
                float3 t = normalize(float3(1, 0, 0) - nMap * nMap.x);
                float3 b = normalize(cross(t, nMap));
                b *= sign(dot(b, float3(0, 0, 1)) + 1e-4);
                // ripples and pebbles stronger in some areas than others, and calmer far away (no regular stripes)
                float far = saturate(dist / 160.0);
                float relief = _DetailNormal * lerp(0.35, 1.25, saturate(macro2.b * 1.4 - 0.2)) * (1.0 - 0.8 * far) * (0.8 + 0.4 * (w.y + w.z));
                float3 n = normalize(nMap + (dn.x * t + dn.y * b) * relief);

                InputData input = (InputData)0;
                input.positionWS = pos;
                input.positionCS = i.positionCS;
                input.normalWS = n;
                input.viewDirectionWS = GetWorldSpaceNormalizeViewDir(pos);
                input.shadowCoord = TransformWorldToShadowCoord(pos);
                input.fogCoord = i.fogCoord;
                input.bakedGI = SampleSH(n);
                input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                input.shadowMask = half4(1, 1, 1, 1);

                SurfaceData s = (SurfaceData)0;
                s.albedo = alb;
                s.alpha = 1;
                s.metallic = 0;
                s.specular = half3(0, 0, 0);
                s.smoothness = _Smoothness * (0.6 + 0.8 * w.z);   // worn rock a touch shinier than sand
                s.occlusion = lerp(0.55, 1.0, saturate(h * 1.6));   // crevices between pebbles and in cracks
                half4 color = UniversalFragmentPBR(input, s);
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
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            float4 vert(Attributes v) : SV_POSITION
            {
                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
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
                return cs;
            }
            half4 frag() : SV_Target { return 0; }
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
            float4 vert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
            half frag(float4 positionCS : SV_POSITION) : SV_Target { return positionCS.z; }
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
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }
            half4 frag(Varyings i) : SV_Target { return half4(NormalizeNormalPerPixel(i.normalWS), 0); }
            ENDHLSL
        }
    }
}
