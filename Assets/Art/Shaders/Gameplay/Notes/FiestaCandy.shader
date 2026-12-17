Shader "YARG/Fourteen Night Fiesta/Candy Pad"
{
    Properties
    {
        [MainColor] _Color ("Lane color", Color) = (1,1,1,1)
        [HDR] _EmissionColor ("Lane emission", Color) = (0,0,0,1)
        [HideInInspector] _KickBeamLiftScale ("Beam color lift", Float) = 0.12
        [HideInInspector] _OpenBeamFill ("Open beam fill", Float) = 0
        [HideInInspector] _NeutralKickGlow ("Directional kick glow", Float) = -1
        _KickBeam ("Broad kick beam", Float) = 0
        [HideInInspector] _FiestaPulseAxes ("Inner pulse axes", Vector) = (1,1,0,0)
        _FlamVertexTint ("Flam shading", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "DisableBatching"="True" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Art/Shaders/highways.hlsl"
            #include "Assets/Art/Shaders/Gameplay/Notes/EliteFlamGlowRipple.hlsl"
            #include "FiestaSurface.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color, _EmissionColor;
                float4 _FiestaPulseAxes;
                float _FlamVertexTint, _KickBeam, _KickBeamLiftScale, _NeutralKickGlow, _OpenBeamFill;
            CBUFFER_END

            struct Attributes
            {
                float3 position : POSITION;
                half3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float2 height : TEXCOORD1;
                half4 tint : COLOR;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                half3 normal : TEXCOORD0;
                half4 local : TEXCOORD1;
                half3 tint : TEXCOORD2;
                half3 view : TEXCOORD3;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(v.position);
                o.position = YargTransformWorldToHClip(world);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.view = normalize(YargWorldSpaceCameraPos(world) - world);
                // The fused pad halves are authored in the same divider-centered space.
                half direction = _FlamVertexTint > 0.5h && v.position.x > 0 ? -1.0h : _FiestaPulseAxes.x;
                o.local = half4(v.uv.x, v.height.x, v.uv.y, direction);
                float4 tint;
                YargFlamGlowRipple_float(v.position, v.tint, _FlamVertexTint, tint);
                o.tint = tint.rgb;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 n = normalize(i.normal);
                half3 view = normalize(i.view);
                half3 color = max(_Color.rgb, 0);
                half3 glow = max(_EmissionColor.rgb, 0);
                half3 dye = color + 0.12h * glow / (1.0h + max(glow.r, max(glow.g, glow.b)));

                // Approximate light passing through a shorter thickness around the
                // perimeter. The opaque depth pass keeps overlapping pads legible.
                half fresnel = 1.0h - saturate(dot(n, view));
                half edge = smoothstep(0.26h, 0.85h, fresnel);
                half bottomLip = (1.0h - smoothstep(0.02h, 0.22h, i.local.y)) * (1.0h - saturate(n.y));
                half shoulder = smoothstep(0.28h, 0.68h, n.y) * (1.0h - smoothstep(0.81h, 1.0h, n.y));
                half transmission = saturate(edge + 0.78h * bottomLip + 0.66h * shoulder);
                half core = lerp(0.13h, 0.41h, saturate(n.y));
                half3 body = dye * (core + 0.86h * transmission);

                // A wide softbox across the raised right shoulder gives the solid
                // a polished surface and a complementary dark front face.
                half panel = smoothstep(0.08h, 0.96h, i.local.x + i.local.z * 0.24h);
                half reflection = smoothstep(0.5h, 0.97h, dot(n, normalize(half3(0.52h, 0.78h, 0.34h))));
                half shine = 0.20h * transmission + 0.58h * panel * reflection;
                half3 light = lerp(dye, half3(1,1,1), 0.48h) * shine;
                if (_KickBeam > 0.5h)
                {
                    half depthEdge = abs(2.0h * i.local.z - 1.0h);
                    half bevel = smoothstep(0.70h, 0.97h, depthEdge);
                    half ends = smoothstep(0.70h, 1.0h, abs(2.0h * i.local.x - 1.0h));
                    half rim = saturate(bevel + 0.70h * ends + bottomLip);
                    // Broad, dyed face with a highlight tinted by the beam itself.
                    half3 beam = dye * (0.56h + 0.17h * ends + 0.48h * rim);
                    half3 finish = FiestaSurface(beam, dye, i.local.xz, n, view, half2(i.local.w, _FiestaPulseAxes.y));
                    if (_NeutralKickGlow >= 0)
                    {
                        // Beam UV depth runs from the strike-line edge to the rear.
                        half front = 1.0h - smoothstep(0.0h, 1.0h, i.local.z);
                        finish *= lerp(0.72h, 1.0h, front);
                        finish += color * _NeutralKickGlow * lerp(0.075h, 1.0h, front * front);
                    }
                    return half4(finish + color * _OpenBeamFill, 1);
                }
                return half4(i.tint * FiestaSurface(body + light, dye, i.local.xz, n, view, half2(i.local.w, _FiestaPulseAxes.y)), 1);
            }
            ENDHLSL
        }
    }
}
