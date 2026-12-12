Shader "YARG/Elite/Cylinder"
{
    Properties
    {
        [MainColor] _Color ("Tint", Color) = (1,1,1,1)
        [HDR] _EmissionColor ("Emission", Color) = (0,0,0,1)
        [Enum(Glass,1,Head,2,Hoop,3,Hardware,4)] _Finish ("Surface", Float) = 1
        [HideInInspector] _DrumHeadTint ("Linear matte head tint", Vector) = (.30,.28,.26,1)
        [HideInInspector] _DrumHeadMatteBlend ("Matte blend", Range(0,1)) = .65
        [HideInInspector] _HeadMode ("Head finish", Float) = 2
        [HideInInspector] _SurfaceBrightness ("Surface brightness", Range(0,1)) = 1
        _MetalTintReference ("Metal palette reference", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "DisableBatching"="True" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Art/Shaders/highways.hlsl"
            #include "FiestaSurface.hlsl"
            float _YargEliteShellFinish;
            CBUFFER_START(UnityPerMaterial)
                half4 _Color, _EmissionColor, _DrumHeadTint;
                float _Finish, _MetalTintReference, _DrumHeadMatteBlend, _HeadMode, _SurfaceBrightness;
            CBUFFER_END
            struct Attributes { float3 position : POSITION; half3 normal : NORMAL; half4 tangent : TANGENT; float2 uv : TEXCOORD0; };
            struct Varyings { float4 position : SV_POSITION; half3 normal : TEXCOORD0; half3 bitangent : TEXCOORD1; float2 uv : TEXCOORD2; half3 view : TEXCOORD3; };
            Varyings vert(Attributes a)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(a.position);
                o.position = YargTransformWorldToHClip(world);
                o.normal = TransformObjectToWorldNormal(a.normal);
                o.bitangent = cross(o.normal,TransformObjectToWorldDir(a.tangent.xyz)) * a.tangent.w * GetOddNegativeScale();
                o.view = normalize(YargWorldSpaceCameraPos(world) - world);
                o.uv = a.uv;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half3 n = normalize(i.normal);
                half3 view = normalize(i.view);
                if (_Finish > 2.5h)
                {
                    if (_Finish < 3.5h)
                    {
                        // Reconstruct the study's 43-degree edge-normal roll across each hoop face.
                        half edge = saturate(1.0h - min(i.uv.y,1.0h-i.uv.y)/0.24h);
                        half angle = 0.7505h * edge * edge * sign(i.uv.y-0.5h);
                        n = normalize(n*cos(angle) + i.bitangent*sin(angle));
                    }
                    half shine = dot(reflect(-view,n),normalize(half3(-.35,.8,-.48)));
                    // Smoked gray metal with a broad, restrained reflection on the rolled edges.
                    half metal = .065h + .09h*saturate(n.y) + .13h*smoothstep(.22h,.83h,shine);
                    return half4(_Color.rgb * metal, 1);
                }
                bool head = _Finish > 1.5h;
                float finish = head ? _HeadMode : _YargEliteShellFinish;
                half3 dye = _Color.rgb + .12h*_EmissionColor.rgb/(1+max(_EmissionColor.r,max(_EmissionColor.g,_EmissionColor.b)));
                bool matte = head ? finish == 3 : finish == 3 || finish == 4;
                if (_Finish >= .5h && matte)
                {
                    half diffuse = saturate(dot(n, normalize(half3(-.35h, .85h, -.4h))));
                    half blend = head ? saturate(_DrumHeadMatteBlend) : 0;
                    half gain = 1;
                    if (!head && finish == 4)
                    {
                        half wave = sin(dot(i.uv - .5h, half2(3.5h,2.2h)) - _Time.y * 2.1h);
                        gain += wave * .10h;
                    }
                    half3 surface = head ? lerp(_Color.rgb, _DrumHeadTint.rgb, blend) : dye;
                    return half4(surface * (.74h + .26h * diffuse) * gain * _SurfaceBrightness, 1);
                }
                half mode = head ? finish
                                 : (finish == 0 ? 1 : finish == 1 ? 2 : 0);
                half3 body = dye*(.45h+.40h*saturate(n.y));
                return half4(FiestaSurfaceWithMode(mode,body,dye,i.uv,n,view,half2(1,1)) * _SurfaceBrightness,1);
            }
            ENDHLSL
        }
    }
}
