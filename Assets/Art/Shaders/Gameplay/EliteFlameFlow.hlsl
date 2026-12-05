#ifndef YARG_ELITE_FLAME_FLOW
#define YARG_ELITE_FLAME_FLOW

SAMPLER(gem_linear_mirror_sampler);
half YargFlameHeat(TEXTURE2D_PARAM(flowTexture, flowSampler), float along, float height, float seconds)
{
    float2 uv = float2(along, height * .55 - seconds * .5);
    half flow = SAMPLE_TEXTURE2D(flowTexture, flowSampler, uv).r;
    half detail = SAMPLE_TEXTURE2D(flowTexture, flowSampler, uv * float2(3, 1.6) + float2(.37, seconds * .05)).r;
    return saturate(.68 * flow + .32 * detail);
}

half YargFlameOpacity(float height, half heat)
{
    return 1 - smoothstep(.32 + .16 * heat, .66 + .34 * heat, height);
}
#endif
