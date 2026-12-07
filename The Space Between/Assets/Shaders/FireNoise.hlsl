// Shared noise for the fire shaders (Fire, Fire Smoke, Heat Haze). Value noise on a lattice that repeats every 289 cells,
// so world positions far from the origin keep full precision, and fbm for the turbulent, rolling look of flame and smoke.
#ifndef THE_SPACE_BETWEEN_FIRE_NOISE
#define THE_SPACE_BETWEEN_FIRE_NOISE

float FireHash(float2 cell)
{
    cell = cell - floor(cell / 289.0) * 289.0;
    float3 p = frac(float3(cell.xyx) * float3(0.1031, 0.1030, 0.0973));
    p += dot(p, p.yzx + 33.33);
    return frac((p.x + p.y) * p.z);
}

float FireValueNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * (3.0 - 2.0 * f);
    float a = FireHash(i);
    float b = FireHash(i + float2(1.0, 0.0));
    float c = FireHash(i + float2(0.0, 1.0));
    float d = FireHash(i + float2(1.0, 1.0));
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

// Five octaves, each a little rotated so the layers don't line up. Returns roughly 0..1, mean 0.5.
float FireFbm(float2 p)
{
    const float2x2 turn = float2x2(1.6, 1.2, -1.2, 1.6);
    float value = 0.0;
    float amplitude = 0.5;
    [unroll]
    for (int octave = 0; octave < 5; octave++)
    {
        value += amplitude * FireValueNoise(p);
        p = mul(turn, p) + float2(3.1, 7.7);
        amplitude *= 0.5;
    }

    return value / 0.96875;
}

#endif
