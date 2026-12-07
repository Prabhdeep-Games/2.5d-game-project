// Flame, drawn procedurally: turbulent noise rising through world space, cut off with height, coloured along a
// blackbody ramp (white-yellow core, orange body, deep red tips) and bright enough to bloom. No texture.
//
// Sheet mode (Round 0): a quad standing in the fire. The bottom of the quad is the burner line and the flames
// thin out towards the top. Several sheets at different depths share one world-space noise field, so the fire
// reads as a single body with depth. Particle mode (Round 1): a loose tongue of flame on a particle; its colour
// alpha is how much of it is left.
Shader "TheSpaceBetween/Fire"
{
    Properties
    {
        [HDR] _Hot ("Core Colour", Color) = (2.6, 1.8, 0.8, 1)
        [HDR] _Mid ("Flame Colour", Color) = (2.8, 0.85, 0.13, 1)
        [HDR] _Cool ("Tip Colour", Color) = (0.75, 0.1, 0.012, 1)
        _Intensity ("Brightness", Range(0, 4)) = 0.7
        _Opacity ("Body (how much it hides what is behind)", Range(0, 1)) = 0.3
        _Scale ("Noise Scale (across, up)", Vector) = (1.3, 0.85, 0, 0)
        _Speed ("Rise Speed", Float) = 2.2
        _Warp ("Turbulence", Range(0, 2)) = 0.9
        _Height ("Flame Height (share of the quad)", Range(0.1, 1.5)) = 0.85
        _Seed ("Seed", Float) = 0
        _EdgeFade ("Side Fade (share of the width)", Range(0.01, 0.5)) = 0.1
        _Round ("Round Shape (particles)", Range(0, 1)) = 0
        _SoftDistance ("Soft Edge Against Surfaces (m)", Float) = 0.35
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "PreviewType" = "Plane" }

        Pass
        {
            Name "Fire"
            Tags { "LightMode" = "UniversalForward" }

            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "FireNoise.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Hot;
                half4 _Mid;
                half4 _Cool;
                half _Intensity;
                half _Opacity;
                float4 _Scale;
                float _Speed;
                float _Warp;
                float _Height;
                float _Seed;
                float _EdgeFade;
                float _Round;
                float _SoftDistance;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float4 uv : TEXCOORD0; // xy: quad UV, z: particle stable random (0 on a mesh)
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 uv : TEXCOORD0;
                half4 color : COLOR;
                float3 positionWS : TEXCOORD1;
                float4 screenPos : TEXCOORD2;
                half fogFactor : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.uv = input.uv;
                output.color = input.color;
                output.screenPos = ComputeScreenPos(output.positionCS);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv.xy;
                // Sheets at different depths (and each particle) get their own flames from the same field.
                float seed = _Seed * 17.31 + input.uv.z * 61.7 + input.positionWS.z * 3.71;
                float t = _Time.y * _Speed;

                // World-space noise, scrolled upwards, warped by a slower noise of its own: rolling, licking turbulence.
                float2 p = float2(input.positionWS.x * _Scale.x + seed, input.positionWS.y * _Scale.y);
                float2 slow = p * 0.6 + float2(0.0, -t * 0.42);
                float2 warp = float2(FireFbm(slow), FireFbm(slow + float2(5.2, 1.3))) - 0.5;
                float n = FireFbm(p + warp * 2.0 * _Warp + float2(0.0, -t));

                float temperature;
                if (_Round < 0.5)
                {
                    // Sheet. How tall the fire stands here swells slowly along the burner line, so the top is never flat.
                    float swell = FireFbm(float2(input.positionWS.x * 0.45 + seed * 0.3, t * 0.18));
                    float reach = max(_Height, 0.01) * (0.45 + 0.85 * swell);
                    float rise = uv.y / reach;

                    // Sharpened noise: distinct tongues with dark gaps between them, thinning out with height.
                    float body = saturate((n - 0.28) * 2.0);
                    temperature = body * pow(saturate(1.0 - rise), 0.8) * 1.6 - rise * 0.15;

                    // The burner line itself: steady and hot.
                    temperature += (1.0 - smoothstep(0.0, 0.08, uv.y)) * 0.2;
                    float sides = smoothstep(0.0, _EdgeFade, uv.x) * smoothstep(0.0, _EdgeFade, 1.0 - uv.x);
                    float burner = smoothstep(0.0, 0.02, uv.y);
                    temperature *= sides * burner;
                }
                else
                {
                    // Particle: a ragged lick of flame broken off the top of the fire, torn apart by the turbulence.
                    float2 c = (uv - float2(0.5, 0.42)) * float2(2.2, 1.7) + warp * 0.7;
                    float lick = saturate(1.0 - length(c));

                    // Always gone before the edge of the particle's quad, so no square corner ever shows.
                    float2 border = smoothstep(0.0, 0.22, uv) * smoothstep(0.0, 0.22, 1.0 - uv);
                    lick *= border.x * border.y;
                    // Finer turbulence on top, so a lick breaks into wisps instead of reading as a soft blob.
                    float fine = FireFbm(p * 2.6 + warp * 3.0 + float2(seed, -t * 1.6));
                    temperature = (lerp(n, fine, 0.55) * 2.4 - 0.95) * lick * 2.2 * input.color.a;
                }

                temperature = saturate(temperature);

                half3 colour = lerp(_Cool.rgb, _Mid.rgb, smoothstep(0.05, 0.5, temperature));
                colour = lerp(colour, _Hot.rgb, smoothstep(0.6, 1.0, temperature));
                half coverage = smoothstep(0.03, 0.22, temperature);

                // Fade where the fire meets a surface (the pit floor and walls) so no hard line shows.
                float2 screenUV = input.screenPos.xy / input.screenPos.w;
                float scene = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                float self = input.screenPos.w;
                coverage *= saturate((scene - self) / max(_SoftDistance, 0.001));

                half3 light = colour * coverage * _Intensity * input.color.rgb;
                light = MixFogColor(light, half3(0.0, 0.0, 0.0), input.fogFactor);
                return half4(light, coverage * _Opacity);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
