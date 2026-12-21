// Soft additive light pillar that marks a quest region from far away (RegionGreenery beacons).
// The mesh is an open cylinder with uv.y = 0 at the ground and 1 at the top: bright at the foot, fading upwards,
// soft at the silhouette, with slow rising bands.
Shader "Custom/Beacon"
{
    Properties
    {
        _Color ("Color", Color) = (0.3, 0.9, 1, 1)
        _Intensity ("Intensity", Float) = 1
        _Pulse ("Pulse speed", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "IgnoreProjector"="True" }
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            Name "Beacon"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Intensity;
                half _Pulse;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 viewWS : TEXCOORD2;
                float fogCoord : TEXCOORD3;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(posWS);
                o.uv = v.uv;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.viewWS = GetWorldSpaceViewDir(posWS);
                o.fogCoord = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS), view = normalize(i.viewWS);
                float facing = abs(dot(n.xz, normalize(view.xz + 1e-5)));
                float soft = facing * facing;                     // fades at the silhouette
                float h = i.uv.y;
                float fade = pow(saturate(1.0 - h), 1.6) * smoothstep(0.0, 0.03, h);
                float bands = 0.75 + 0.25 * sin(h * 40.0 - _Time.y * 2.0 * _Pulse);
                float pulse = 0.8 + 0.2 * sin(_Time.y * 2.2 * _Pulse);
                half3 c = _Color.rgb * (soft * fade * bands * pulse * _Intensity);
                // haze hides it only partly, so it stays a landmark far away
                float fog = lerp(1.0, ComputeFogIntensity(i.fogCoord), 0.5);
                return half4(c * saturate(fog + 0.25), 1);
            }
            ENDHLSL
        }
    }
}
