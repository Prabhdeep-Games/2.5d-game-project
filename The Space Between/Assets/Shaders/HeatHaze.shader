// Heat shimmer over a fire: the scene behind wobbles as if seen through rising hot air. It reads the camera's
// opaque texture (on in PC_RPAsset), so it bends walls and floors but not other effects, and draws just before
// the other transparent effects so the flames stay on top. Strongest at the bottom of the quad, gone at its edges.
// Fade Starts and Gone At set where, up the quad, the shimmer starts to fade and where it has gone (shares of the
// quad's height). The defaults, 0.35 and 1, are the original fade, so existing materials look the same.
Shader "TheSpaceBetween/Heat Haze"
{
    Properties
    {
        _Strength ("Strength (share of the screen)", Range(0, 0.02)) = 0.004
        _Scale ("Ripple Size (across, up)", Vector) = (2.2, 1.4, 0, 0)
        _Speed ("Rise Speed", Float) = 1.8
        _FadeStart ("Fade Starts (share of the height)", Range(0, 1)) = 0.35
        _FadeEnd ("Gone At (share of the height)", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-20" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "PreviewType" = "Plane" }

        Pass
        {
            Name "Haze"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "FireNoise.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Strength;
                float4 _Scale;
                float _Speed;
                float _FadeStart;
                float _FadeEnd;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float4 screenPos : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.uv = input.uv;
                output.screenPos = ComputeScreenPos(output.positionCS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float t = _Time.y * _Speed;
                float2 p = float2(input.positionWS.x * _Scale.x, input.positionWS.y * _Scale.y);
                float2 wobble = float2(FireValueNoise(p + float2(0.0, -t)), FireValueNoise(p * 1.3 + float2(7.1, -t * 1.2))) - 0.5;

                float sides = smoothstep(0.0, 0.2, input.uv.x) * smoothstep(0.0, 0.2, 1.0 - input.uv.x);
                float rise = smoothstep(0.0, 0.15, input.uv.y) * (1.0 - smoothstep(_FadeStart, max(_FadeEnd, _FadeStart + 0.001), input.uv.y));
                float mask = sides * rise;

                float2 screenUV = input.screenPos.xy / input.screenPos.w;
                half3 bent = SampleSceneColor(screenUV + wobble * 2.0 * _Strength * mask);
                return half4(bent, mask);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
