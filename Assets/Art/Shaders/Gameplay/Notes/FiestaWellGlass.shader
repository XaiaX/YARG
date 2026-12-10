Shader "YARG/Fourteen Night Fiesta/Well Glass"
{
    Properties
    {
        [MainColor] _Color ("Glass tint", Color) = (1, 1, 1, 1)
        [HDR] _EmissionColor ("Lane emission", Color) = (0, 0, 0, 1)
        _Well ("Local XZ center and inverse end radii", Vector) = (0, 0, 1, 1)
        _HalfBridge ("Pill half-bridge in end radii", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "DisableBatching"="True" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Art/Shaders/highways.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color, _EmissionColor, _Well;
                float _HalfBridge;
            CBUFFER_END

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 disc : TEXCOORD0;
            };

            Varyings vert(float3 positionOS : POSITION)
            {
                Varyings o;
                o.position = YargTransformWorldToHClip(TransformObjectToWorld(positionOS));
                o.disc = (positionOS.xz - _Well.xy) * _Well.zw;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 end = float2(max(0, abs(i.disc.x) - _HalfBridge), i.disc.y);
                half rim = smoothstep(0.52, 1.0, dot(end, end));
                half front = smoothstep(-0.65, 0.94, i.disc.y);
                half3 dye = max(0, _Color.rgb);
                half3 emission = max(0, _EmissionColor.rgb);
                half3 edge = lerp(dye, half3(1,1,1), 0.22h);
                // A single polished surface with a soft reflection at the player-facing edge.
                // The original well mask applies pulse, direction and lid-shadow settings afterward.
                return half4(dye * (0.48h + 0.48h * front) + emission * 0.12h +
                    edge * rim * (0.16h + 0.49h * front), 1);
            }
            ENDHLSL
        }
    }
}
