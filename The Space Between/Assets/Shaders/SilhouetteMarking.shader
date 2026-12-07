// A figure drawn as a flat dark silhouette, except for one marking: wherever its texture is ochre (the stripes on the
// protagonist's jacket sleeves), the texture shows through. Used for the figure in the Central Core containment chamber,
// so the one thing that can be read on it is the same marking the protagonist wears, and nothing else (no face, no hair,
// no clothes) identifies it.
//
// Ochre is picked out by hue, saturation and brightness, with soft edges so the stripes are not jagged. Unlit: the
// figure stays a silhouette whatever light falls on it. Opaque, with depth passes so it sorts like any other body.
Shader "TheSpaceBetween/Silhouette Marking"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        _SilhouetteColor ("Silhouette Colour", Color) = (0.05, 0.05, 0.06, 1)
        [HDR] _MarkTint ("Marking Tint", Color) = (1, 1, 1, 1)
        _HueCenter ("Ochre Hue", Range(0, 1)) = 0.088
        _HueWidth ("Hue Width", Range(0.005, 0.2)) = 0.03
        _MinSaturation ("Lowest Saturation", Range(0, 1)) = 0.5
        _MinValue ("Lowest Brightness", Range(0, 1)) = 0.35
        _Softness ("Edge Softness", Range(0.001, 0.3)) = 0.06
        _MarkStrength ("Marking Strength", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _SilhouetteColor;
            half4 _MarkTint;
            half _HueCenter;
            half _HueWidth;
            half _MinSaturation;
            half _MinValue;
            half _Softness;
            half _MarkStrength;
        CBUFFER_END

        struct DepthAttributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
        };

        struct DepthVaryings
        {
            float4 positionCS : SV_POSITION;
            float3 normalWS : TEXCOORD0;
        };

        DepthVaryings DepthVert(DepthAttributes input)
        {
            DepthVaryings output;
            output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
            output.normalWS = TransformObjectToWorldNormal(input.normalOS);
            return output;
        }
        ENDHLSL

        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half fogFactor : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            // Hue, saturation and value, each 0 to 1.
            half3 ToHsv(half3 c)
            {
                half4 k = half4(0.0h, -1.0h / 3.0h, 2.0h / 3.0h, -1.0h);
                half4 p = lerp(half4(c.bg, k.wz), half4(c.gb, k.xy), step(c.b, c.g));
                half4 q = lerp(half4(p.xyw, c.r), half4(c.r, p.yzx), step(p.x, c.r));
                half d = q.x - min(q.w, q.y);
                half e = 1.0e-4h;
                return half3(abs(q.z + (q.w - q.y) / (6.0h * d + e)), d / (q.x + e), q.x);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 texel = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb;
                half3 hsv = ToHsv(texel);

                half hueDistance = abs(hsv.x - _HueCenter);
                hueDistance = min(hueDistance, 1.0h - hueDistance);
                half mask = 1.0h - smoothstep(_HueWidth, _HueWidth + _Softness, hueDistance);
                mask *= smoothstep(_MinSaturation - _Softness, _MinSaturation + _Softness, hsv.y);
                mask *= smoothstep(_MinValue - _Softness, _MinValue + _Softness, hsv.z);
                mask *= _MarkStrength;

                half3 color = lerp(_SilhouetteColor.rgb, texel * _MarkTint.rgb, mask);
                color = MixFog(color, input.fogFactor);
                return half4(color, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma vertex DepthVert
            #pragma fragment Frag

            half Frag(DepthVaryings input) : SV_Target
            {
                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex DepthVert
            #pragma fragment Frag

            half4 Frag(DepthVaryings input) : SV_Target
            {
                return half4(NormalizeNormalPerPixel(input.normalWS), 0.0h);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
