// Smoke rising from the fire: soft, ragged puffs (procedural noise, no texture) that billow as they rise.
// The underside of a fresh puff picks up the fire's glow; it cools to plain smoke as it climbs.
// Particle colour is the smoke's colour and opacity; the particle's stable random gives each puff its own shape.
Shader "TheSpaceBetween/Fire Smoke"
{
    Properties
    {
        [HDR] _Glow ("Glow From Below", Color) = (1.4, 0.45, 0.1, 1)
        _GlowHeight ("Glow Fades By (age share)", Range(0.01, 1)) = 0.35
        _Detail ("Billow Detail", Range(0.5, 6)) = 2.2
        _Speed ("Billow Speed", Float) = 0.35
        _SoftDistance ("Soft Edge Against Surfaces (m)", Float) = 0.6
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "PreviewType" = "Plane" }

        Pass
        {
            Name "Smoke"
            Tags { "LightMode" = "UniversalForward" }

            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "FireNoise.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Glow;
                half _GlowHeight;
                float _Detail;
                float _Speed;
                float _SoftDistance;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float4 uv : TEXCOORD0; // xy: quad UV, z: stable random, w: age (0..1)
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 uv : TEXCOORD0;
                half4 color : COLOR;
                float4 screenPos : TEXCOORD1;
                half fogFactor : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.color = input.color;
                output.screenPos = ComputeScreenPos(output.positionCS);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 c = (input.uv.xy - 0.5) * 2.0;
                float seed = input.uv.z * 97.3;
                float age = input.uv.w;
                float t = _Time.y * _Speed;

                float n = FireFbm(input.uv.xy * _Detail + float2(seed, seed * 0.37) + float2(0.0, -t));
                float edge = 1.0 - length(c) - (n - 0.5) * 0.9;
                half density = smoothstep(0.0, 0.55, edge) * (0.55 + 0.9 * n);

                float2 screenUV = input.screenPos.xy / input.screenPos.w;
                float scene = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                density *= saturate((scene - input.screenPos.w) / max(_SoftDistance, 0.001));

                half alpha = saturate(density * input.color.a);
                half below = saturate(-c.y * 0.6 + 0.4) * (1.0 - smoothstep(0.0, _GlowHeight, age));
                half3 colour = input.color.rgb + _Glow.rgb * below;
                colour = MixFog(colour, input.fogFactor);
                return half4(colour * alpha, alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
