#ifndef ROTOK_WATER_GLINT_INCLUDED
#define ROTOK_WATER_GLINT_INCLUDED

// Light glinting on open water (#57; user, 18 Nov: "an RPG world should feel alive"). Shared by WaterSurface.shader (the
// water tilemaps) and SluiceDrain.shader (the pond while it drains), so the glints carry on as the water recedes.
// The surface is cut into cells, and now and then each cell shows one glint: a short dash of the next lighter water tone,
// one art pixel tall on the art's own row, that grows from nothing and shrinks away while it drifts east on the breeze
// that moves the grass and trees. Its ends move continuously at screen resolution, as the trees' rows do, so it glides
// rather than stepping (29 Nov: whole-pixel steps read as jitter). Every cell keeps its own rhythm, so nothing pulses in
// step. Plain HLSL without pipeline macros, so the built-in-style drain shader can include it too.

#define GLINT_CELL float2(2.5, 1.5)     // world units; at most one glint in each: about one per ten tiles of open water
#define GLINT_CHANCE 0.65               // that a cell lights in a given cycle
#define GLINT_DRIFT 0.12                // world units a second, east: about two art pixels

// The Reduce motion setting shared with TreeWind. Keep the cycle clock running when the setting changes.
float _TreeWindCalm;

float3 GlintHash(float3 p)
{
    p = frac(p * float3(0.1031, 0.1030, 0.0973));
    p += dot(p, p.yxz + 33.33);
    return frac((p.xxy + p.yxx) * p.zyx);
}

// Open water: the Meadow water ramp is the only blue in the water sheets; banks, silt and stone are all warmer. The ramp's
// light tone is already a highlight and is left as it is.
bool GlintWater(float3 rgb)
{
    return rgb.b - rgb.r > 0.12 && rgb.g - rgb.r > 0.10 && rgb.g < 0.6;
}

// One step lighter than the water beneath, as the sheets' own highlights are: water and watershade take waterlight, and
// deep water takes water.
float3 GlintTone(float3 rgb)
{
    return rgb.g < 0.43 ? float3(87.0, 133.0, 150.0) / 255.0 : float3(121.0, 162.0, 168.0) / 255.0;
}

// 1 where a glint lights this world point at time t (URP's _Time.y, the grass's and trees' clock), otherwise 0.
float WaterGlint(float2 world, float t)
{
    float2 cell = floor(world / GLINT_CELL);
    float3 rhythm = GlintHash(float3(cell, 0.37));               // the cell's own: how long it shines, and how often
    float life = lerp(1.8, 3.2, rhythm.x);
    float period = life + lerp(0.8, 3.6, rhythm.y);
    float clock = t + rhythm.z * period;
    float cycle = floor(clock / period);
    float age = clock - cycle * period;
    float3 pick = GlintHash(float3(cell, cycle + 0.5));          // a fresh place and size every cycle
    float3 place = GlintHash(float3(cell.yx, cycle + 17.25));
    float motion = lerp(1.0, 1.0 / 3.0, saturate(_TreeWindCalm));
    if (age > life || pick.x > GLINT_CHANCE * motion) return 0.0;
    float size = lerp(3.0, 5.0, pick.y) / 16.0;
    float room = GLINT_CELL.x - GLINT_DRIFT * life - size - 2.0 / 16.0;   // never drifts out of its cell
    // Calm glints follow the middle third of the same path, at a third of the usual speed.
    float travel = lerp(life * 0.5, age, motion);
    float centre = cell.x * GLINT_CELL.x + 1.0 / 16.0 + 0.5 * size + place.x * room + GLINT_DRIFT * travel;
    float rows = GLINT_CELL.y * 16.0;
    float row = cell.y * rows + 1.0 + floor(place.y * (rows - 2.0));
    if (floor(world.y * 16.0) != row) return 0.0;
    float reach = 0.5 * size * sin(3.14159265 * age / life);
    return abs(world.x - centre) <= reach ? 1.0 : 0.0;
}

#endif
