Shader "YARG/Fourteen Night Fiesta/Note"
{
    Properties
    {
        [MainColor] _Color ("Lane color", Color) = (1,1,1,1)
        [HDR] _EmissionColor ("Lane emission", Color) = (0,0,0,1)
        [HideInInspector] _FiestaAccentGlow ("Accent emission", Float) = 1
        [HideInInspector] _FiestaHopoGlow ("HOPO strip emission", Float) = -1
        [HideInInspector] _KickBeamLiftScale ("Beam color lift", Float) = 0.12
        [HideInInspector] _MetalTintReference ("Metal palette reference", Float) = 1
        _Gain ("Face brightness", Float) = 1
        _Edge ("Bevel highlight", Float) = 0.24
        _Annulus ("Cymbal annulus", Float) = 0
        _BellContrast ("Cymbal reflection contrast", Range(0,1)) = 1
        [HideInInspector] _FiestaPulseAxes ("Inner pulse axes", Vector) = (1,1,0,0)
        _FlamVertexTint ("Pad flam shading", Float) = 0
        _CymbalFlamPulse ("Bell pulse", Vector) = (0,0,0,0)
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Source blend", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Destination blend", Float) = 0
        [Toggle] _ZWrite ("Write depth", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "DisableBatching"="True" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Art/Shaders/highways.hlsl"
            #include "Assets/Art/Shaders/Gameplay/Notes/EliteFlamGlowRipple.hlsl"
            #include "FiestaSurface.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color, _EmissionColor, _CymbalFlamPulse;
                float4 _FiestaPulseAxes;
                float _Gain, _Edge, _Annulus, _BellContrast, _FlamVertexTint, _KickBeamLiftScale, _FiestaHopoGlow, _FiestaAccentGlow;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                half3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 tint : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half3 tint : TEXCOORD2;
                float xOS : TEXCOORD3;
                half3 view : TEXCOORD4;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = YargTransformWorldToHClip(TransformObjectToWorld(input.positionOS));
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                output.xOS = input.positionOS.x;
                float3 world = TransformObjectToWorld(input.positionOS);
                output.view = normalize(YargWorldSpaceCameraPos(world) - world);
                float4 tint;
                YargFlamGlowRipple_float(input.positionOS, input.tint, _FlamVertexTint, tint);
                output.tint = tint.rgb;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half3 normal = normalize(input.normalWS);
                half up = saturate(normal.y);
                // A broad luminous face, a bright shoulder, and a deep side face read even on a tiny key.
                half shoulder = smoothstep(0.19h, 0.48h, up) * (1.0h - smoothstep(0.76h, 0.96h, up));
                half shade = lerp(0.34h, 0.95h, smoothstep(0.03h, 0.83h, up));
                shade *= 0.96h + 0.04h * normal.x;
                half highlight = _Edge * shoulder;
                half3 lane = max(0, _Color.rgb);
                half3 surface = _Gain * input.tint * (lane * shade +
                    (lane * 0.55h + 0.32h) * highlight);
                if (_FiestaHopoGlow >= 0)
                    return half4(surface * 0.55h + 3.0h * _FiestaHopoGlow * _FiestaHopoGlow * _FiestaHopoGlow, 1);
                half bellGain = 1.0h;
                if (_Annulus > 0.5h)
                {
                    // Each lobe of a joined cymbal carries its own disc UVs, so the reflection
                    // converges at its own crown. The rolled lip follows the authored outer radius.
                    float2 disc = (input.uv - 0.5) * 2.0;
                    float radial = length(disc);
                    float cosine = dot(disc, float2(-0.60, -0.80)) / max(radial, 0.004);
                    float reflection = smoothstep(0.22, 0.94, cosine);
                    float glint = smoothstep(0.83, 1.0, cosine);
                    float aa = clamp(fwidth(radial) * 0.42, 0.004, 0.024);
                    half lip = smoothstep(0.88 - aa, 0.88 + aa, radial);
                    half rimGain = lerp(0.32h, 0.49h, smoothstep(0.96, 1.0, radial));
                    bellGain = lerp(0.60h, 0.072h + 0.95h * reflection, _BellContrast);
                    half3 lacquer = lane * bellGain + (lane * 0.38h + 0.20h) * glint * _BellContrast;
                    half3 edge = lane * rimGain;
                    half direction = _CymbalFlamPulse.x > 0 && input.xOS > 0 ? -1.0h : _FiestaPulseAxes.x;
                    surface = _Gain * input.tint * FiestaSurface(lerp(lacquer, edge, lip), lane,
                        input.uv, normal, normalize(input.view), half2(direction, _FiestaPulseAxes.y));
                    bellGain = lerp(bellGain, rimGain, lip);
                }
                // Compress HDR emission so neighboring ghost markings survive the highway bloom pass.
                half3 glow = max(0, _EmissionColor.rgb);
                glow *= (0.52h * _FiestaAccentGlow) / (1.0h + max(glow.r, max(glow.g, glow.b)));
                half3 pulsed, pulsedGlow;
                YargCymbalFlamPulse_half(half3(input.xOS,0,0), _CymbalFlamPulse, surface,
                    glow * input.tint * (_Gain * bellGain), pulsed, pulsedGlow);
                return half4(pulsed + pulsedGlow + input.tint * lane * (0.065h * _Annulus), saturate(_Color.a));
            }
            ENDHLSL
        }
    }
}
