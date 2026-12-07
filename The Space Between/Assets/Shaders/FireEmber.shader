// Embers and sparks thrown up by the fire: a small hot dot, added to the scene, bright enough to bloom.
// The particle colour (alpha included) is how hot and how far gone the ember is.
Shader "TheSpaceBetween/Fire Ember"
{
    Properties
    {
        [HDR] _Colour ("Colour", Color) = (6, 2.6, 0.7, 1)
        _Sharpness ("Sharpness", Range(0.5, 6)) = 2.2
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "PreviewType" = "Plane" }

        Pass
        {
            Name "Ember"
            Tags { "LightMode" = "UniversalForward" }

            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Colour;
                half _Sharpness;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                half fogFactor : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.color = input.color;
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 c = (input.uv - 0.5) * 2.0;
                half dot01 = pow(saturate(1.0 - dot(c, c)), _Sharpness);
                half3 light = _Colour.rgb * input.color.rgb * input.color.a * dot01;
                light = MixFogColor(light, half3(0.0, 0.0, 0.0), input.fogFactor);
                return half4(light, 0.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
