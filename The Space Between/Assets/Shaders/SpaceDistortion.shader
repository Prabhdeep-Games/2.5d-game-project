// A place where the space bends inward, as if seen through warped glass: what is behind it is pulled toward the middle and
// turned, with slow ripples, a darker centre and a faint, broken glass edge. It reads the camera's opaque texture (on in
// PC_RPAsset), like Heat Haze, so it bends walls, floors and the player but not other see-through effects.
//
// Two uses, chosen by Whole View. Off: a round patch on a quad standing in the level; Amount is how far it has formed. On:
// the quad covers the whole screen wherever it stands, and twists the view around the object's own position; Amount is how
// far the view has gone in. Used by the Inverted Side Quest in Level 4.
Shader "TheSpaceBetween/Space Distortion"
{
    Properties
    {
        _Amount ("Amount", Range(0, 1)) = 1
        _Pull ("Pull Inward", Range(0, 4)) = 1.9
        _Twist ("Twist (radians)", Range(-8, 8)) = 1.7
        _Ripple ("Ripple", Range(0, 0.4)) = 0.1
        _Speed ("Ripple Speed", Float) = 0.5
        _Darken ("Darker Centre", Range(0, 1)) = 0.45
        _Edge ("Glass Edge", Range(0, 1)) = 0.1
        _EdgeColor ("Glass Edge Colour", Color) = (0.82, 0.83, 0.8, 1)
        [Toggle] _WholeView ("Whole View", Float) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("Depth Test", Float) = 4
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+50" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "PreviewType" = "Plane" }

        Pass
        {
            Name "Distortion"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest [_ZTest]
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "FireNoise.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Amount;
                float _Pull;
                float _Twist;
                float _Ripple;
                float _Speed;
                float _Darken;
                float _Edge;
                float4 _EdgeColor;
                float _WholeView;
                float _ZTest;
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
                float4 screenPos : TEXCOORD1;
                nointerpolation float2 centre : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                if (_WholeView > 0.5)
                {
                    float2 corner = input.uv * 2.0 - 1.0;
                    output.positionCS = float4(corner.x, corner.y * _ProjectionParams.x, UNITY_NEAR_CLIP_VALUE, 1.0);
                }

                output.uv = input.uv;
                output.screenPos = ComputeScreenPos(output.positionCS);
                float4 origin = ComputeScreenPos(TransformObjectToHClip(float3(0.0, 0.0, 0.0)));
                output.centre = origin.xy / origin.w;
                return output;
            }

            float2 Turned(float2 v, float angle)
            {
                float s, c;
                sincos(angle, s, c);
                return float2(v.x * c - v.y * s, v.x * s + v.y * c);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 toSquare = float2(_ScaledScreenParams.x / _ScaledScreenParams.y, 1.0);
                float2 screenUV = input.screenPos.xy / input.screenPos.w;

                if (_WholeView > 0.5)
                {
                    float t = _Amount;
                    float2 centre = lerp(input.centre, 0.5, t);
                    float2 off = (screenUV - centre) * toSquare;
                    float r = length(off);
                    float2 from = Turned(off, t * _Twist * exp(-r * 2.6)) * (1.0 - 0.35 * t) * (1.0 + _Pull * t * exp(-r * 6.0));
                    half3 seen = SampleSceneColor(centre + from / toSquare);
                    float hole = lerp(1.0, saturate(r / (0.02 + 0.3 * t * t)), smoothstep(0.0, 0.3, t));
                    return half4(seen * hole, smoothstep(0.0, 0.1, t));
                }

                float2 patchUV = (input.uv - 0.5) * 2.0;
                float radius = length(patchUV) / max(_Amount, 0.001);
                clip(1.0 - radius);
                float2 dir = patchUV / max(length(patchUV), 0.0001);
                float inside = smoothstep(0.0, 1.0, 1.0 - radius) * _Amount;

                // Slow rings, uneven around the patch, strongest toward its rim.
                float uneven = FireValueNoise(dir * 1.7 + float2(4.3, _Time.y * _Speed * 0.35)) * 6.0;
                float ring = sin(radius * 24.0 + uneven - _Time.y * _Speed * 2.0);
                float band = saturate(1.0 - abs(radius - 0.72) / 0.28);
                float scale = 1.0 + _Pull * inside + _Ripple * ring * band * _Amount;

                float2 offset = (screenUV - input.centre) * toSquare;
                float2 bentOffset = Turned(offset, _Twist * inside * inside) * scale;
                half3 bent = SampleSceneColor(input.centre + bentOffset / toSquare);
                bent *= 1.0 - _Darken * inside;

                // The edge of the glass: only parts of a rim, and never a whole ring.
                float rim = radius - 0.8 - 0.05 * (FireValueNoise(dir * 2.6 + 9.1) - 0.5);
                float broken = smoothstep(0.45, 0.8, FireValueNoise(dir * 2.1 + float2(17.2, _Time.y * _Speed * 0.15)));
                bent += _EdgeColor.rgb * (_Edge * broken * exp(-rim * rim * 1400.0) * _Amount);

                return half4(bent, smoothstep(1.0, 0.9, radius));
            }
            ENDHLSL
        }
    }

    Fallback Off
}
