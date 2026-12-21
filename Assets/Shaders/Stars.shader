// Night sky stars: small additive points on a dome near the far clip plane, no fog, hidden behind terrain.
// _Visibility (0..1) fades them in at night (DayNightCycle).
Shader "Custom/Stars"
{
    Properties
    {
        _Visibility ("Visibility", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-200" "RenderPipeline"="UniversalPipeline" }
        Blend One One
        ZWrite Off
        Cull Off
        Pass
        {
            Name "Stars"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half _Visibility;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv * 2 - 1;
                o.color = v.color;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half d = saturate(1 - dot(i.uv, i.uv));
                half twinkle = 0.75 + 0.25 * sin(_Time.y * (2.0 + i.color.a * 5.0) + i.color.a * 40.0);
                return half4(i.color.rgb * d * d * twinkle * _Visibility, 0);
            }
            ENDHLSL
        }
    }
}
