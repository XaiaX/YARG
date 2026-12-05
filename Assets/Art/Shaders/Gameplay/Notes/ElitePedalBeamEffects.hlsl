// pattern: Functional Core
#ifndef YARG_ELITE_PEDAL_BEAM_EFFECTS
#define YARG_ELITE_PEDAL_BEAM_EFFECTS

#pragma target 3.5
#include "Assets/Art/Shaders/Gameplay/HiHatShimmer.hlsl"

#include "Assets/Art/Shaders/Gameplay/EliteFlameFlow.hlsl"
float _YargElitePedalBeamEffect;
float4 _YargSplashHeight;
TEXTURE2D(_YargSplashFlow);

// Gem Flow uses the motion rate of the Rectangular gem material.
void YargPedalNoiseSpeed_float(float original, out float speed)
{
    speed = _YargElitePedalBeamEffect == 1 ? original * 2 : original;
}

void YargPedalNoiseSpeed_half(half original, out half speed)
{
    float result;
    YargPedalNoiseSpeed_float(original, result);
    speed = result;
}

void YargPedalBeamFinish_float(float3 color, float3 emission, float4 noise,
    float3 positionOS, float time, float alpha, out float3 beamColor, out float3 beamEmission, out float beamAlpha)
{
    beamColor = color;
    beamEmission = emission;
    beamAlpha = alpha;
    if (_YargSplashHeight.y > 0)
    {
        float h = saturate((positionOS.y - _YargSplashHeight.x) * _YargSplashHeight.y);
        half heat = YargFlameHeat(TEXTURE2D_ARGS(_YargSplashFlow, gem_linear_mirror_sampler), positionOS.x * 3.5, h, time);
        beamAlpha = YargFlameOpacity(h, heat) * .88;
        beamColor = color * lerp(.48, 1, heat);
        beamEmission = emission * lerp(.35, 1, heat);
        return;
    }
    if (_YargElitePedalBeamEffect == 1)
    {
        float x = positionOS.x * 13;
        float height = positionOS.y * 26;
        float swell = sin(x - time * 4 + sin(height + time * 1.7));
        float eddy = sin(x * .61 + time * 2.8 - height + noise.r);
        float flow = smoothstep(-.75, .8, swell * .55 + eddy * .45);
        beamColor *= lerp(.46, 1, flow);
        beamEmission *= lerp(.52, 1, flow);
    }
    else if (_YargElitePedalBeamEffect == 2)
    {
        // Position is continuous across the modular wall, even where its UVs repeat.
        float2 uv = float2(positionOS.x * .48 + .5, positionOS.y * 2.5);
        float sparkle = YargHiHatTransientShimmer(uv, time);
        float gain = .62 + noise.r * .18;
        beamColor *= gain + sparkle * .45;
        beamEmission *= gain + sparkle * .6;
    }
}

void YargPedalBeamFinish_half(half3 color, half3 emission, half4 noise,
    half3 positionOS, half time, half alpha, out half3 beamColor, out half3 beamEmission, out half beamAlpha)
{
    float3 result, resultEmission;
    float resultAlpha;
    YargPedalBeamFinish_float(color, emission, noise, positionOS, time, alpha, result, resultEmission, resultAlpha);
    beamAlpha = resultAlpha;
    beamColor = result;
    beamEmission = resultEmission;
}

#endif
