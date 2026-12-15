#ifndef PIRATESLOP_STORM_HORIZON
#define PIRATESLOP_STORM_HORIZON

float4 _PirateStormTestSkyWeather;

float StormHorizonRange(float2 eye, float2 direction, float radius)
{
    float b = dot(eye, direction);
    return max(0, sqrt(max(0, b*b + radius*radius - dot(eye, eye))) - b);
}

half3 HorizonRockColor(float3 world, float3 normal, float seaLevel, float distanceWS, half3 stone, half3 haze)
{
    float mist = 1 - exp(-distanceWS / 2880);
    half3 daylight = lerp(stone, haze, mist);
    float radius = _PirateStormTestSkyWeather.z;
    if (radius <= 0) return daylight;

    float2 eye = GetCameraPositionWS().xz;
    float2 offset = world.xz - eye;
    float range = StormHorizonRange(eye - _PirateStormTestSkyWeather.xy, offset / max(.01, length(offset)), radius);
    float shelter = 1 - smoothstep(1200, 6200, range - distanceWS);
    float waterline = 1 - smoothstep(0, 19, world.y - seaLevel);
    float relief = dot(normal, _MainLightPosition.xyz) * .32 + normal.y * .21;
    half3 slate = stone * half3(.28, .22, .25);
    half3 air = haze * half3(.21, .235, .29);
    half3 silhouette = lerp(slate, air, mist * (.78 + .22 * waterline));
    silhouette *= 1 + relief * (1 - mist);
    return lerp(daylight, silhouette, lerp(.68, 1, shelter));
}
#endif
