// Um brilho aditivo suave (bola de cristal acesa): mais forte no centro da esfera, some nas bordas.
// _Level (0..1) liga e desliga o brilho; sem luz, só a cor.
Shader "Jamlloween/AdditiveGlow"
{
    Properties
    {
        _Color ("Cor", Color) = (0.35, 0.9, 1, 1)
        _Level ("Nível", Range(0, 1)) = 0
        _Intensity ("Intensidade", Float) = 1.5
        _Falloff ("Queda nas bordas", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend One One
        ZWrite Off
        Cull Back

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Level;
                half _Intensity;
                half _Falloff;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 viewWS : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.viewWS = GetWorldSpaceViewDir(positionWS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half facing = saturate(dot(normalize(i.normalWS), normalize(i.viewWS)));
                half core = pow(facing, _Falloff);
                return half4(_Color.rgb * core * _Level * _Intensity, 1);
            }
            ENDHLSL
        }
    }
}
