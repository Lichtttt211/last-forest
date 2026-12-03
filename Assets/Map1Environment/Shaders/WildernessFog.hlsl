#ifndef MAP1_WILDERNESS_FOG_INCLUDED
#define MAP1_WILDERNESS_FOG_INCLUDED

// Optional runtime POV suppression globals (default 0 = no suppression in Edit Mode).
float _Map1IndoorFogSuppress;
float _Map1RavineFogSuppress;

// Rumah_Aru interior volume exclusion so outdoor fog never leaks through walls/floor into the house.
static const float3 kHouseInnerMin = float3(-71.85, 7.90, -3.15);
static const float3 kHouseInnerMax = float3(-64.12, 12.60, 3.15);

float HouseSignedDistance(float3 posWS)
{
    float3 d = max(kHouseInnerMin - posWS, posWS - kHouseInnerMax);
    return max(d.x, max(d.y, d.z));
}

float HouseExteriorMask(float3 posWS)
{
    // 0.0 strictly inside house interior, smoothly reaches 1.0 over 0.85m outside walls/doorway.
    return smoothstep(0.0, 0.85, HouseSignedDistance(posWS));
}

float4 HashFog(float4 seed)
{
    float4 value = frac(seed * 0.1031 + 0.173);
    value *= value + 33.33;
    return frac(value * (value + value));
}

float FogNoise(float2 p)
{
    float2 cell = floor(p);
    float2 t = frac(p);
    t = t * t * (3 - 2 * t);
    float seed = dot(cell, float2(1, 57));
    float4 values = HashFog(seed + float4(0, 1, 57, 58));
    float2 rows = lerp(values.xz, values.yw, t.x);
    return lerp(rows.x, rows.y, t.y);
}

float3 SampleFogGround(float2 positionXZ)
{
    float2 uv = (positionXZ - _GroundBounds.xy) / _GroundBounds.zw;
    return SAMPLE_TEXTURE2D_LOD(_GroundHeight, sampler_GroundHeight, uv, 0).rgb;
}

float DecodeFogHeight(float3 ground)
{
    return _GroundHeightDecode.x + _GroundHeightDecode.y * (ground.r / max(ground.g, 1e-4));
}

float UpwindHeight(float2 positionXZ, float fallback)
{
    float3 ground = SampleFogGround(positionXZ);
    return lerp(fallback, DecodeFogHeight(ground), smoothstep(0.30, 0.90, ground.g));
}

float FogAt(float3 positionWS, float2 wind, float2 crosswind)
{
    float houseMask = HouseExteriorMask(positionWS);
    if (houseMask < 0.001)
        return 0;

    float3 ground = SampleFogGround(positionWS.xz);
    float footprint = smoothstep(0.30, 0.90, ground.g);
    if (footprint < 0.001)
        return 0;

    float terrainHeight = DecodeFogHeight(ground);
    float height = positionWS.y - terrainHeight;
    float slopeFade = smoothstep(0.48, 0.90, ground.b / max(ground.g, 1e-4));
    if (height <= 0.02 || height >= _VolumetricFogHeight || slopeFade < 0.001)
        return 0;

    float2 drifting = positionWS.xz - wind * (_Time.y * _WindSpeed);
    float2 pattern = float2(dot(drifting, wind) * 0.43, dot(drifting, crosswind) * 0.98);
    pattern += positionWS.y * float2(0.21, 0.34);
    float large = FogNoise(pattern);
    float detail = FogNoise(pattern * 2.1 + float2(4.7, 3.2));
    float wisp = lerp(0.055, 1.0, smoothstep(0.37, 0.82, large * 0.76 + detail * 0.24));

    float nearGround = UpwindHeight(positionWS.xz - wind * 1.45, terrainHeight);
    float farGround = UpwindHeight(positionWS.xz - wind * 5.20, terrainHeight);
    float middleGround = lerp(nearGround, farGround, 0.45);

    // The low fog keeps its upstream altitude as terrain rises into it.
    float upstreamFloor = min(nearGround + 0.10, min(middleGround + 0.28, farGround + 0.58));
    float airBase = min(terrainHeight, upstreamFloor);
    float uphill = 1 - smoothstep(0.13, 0.74, terrainHeight - airBase);
    float vertical = smoothstep(0.02, 0.24, height)
        * (1 - smoothstep(_VolumetricFogHeight * 0.27, _VolumetricFogHeight, positionWS.y - airBase));

    // Suppress reappearance immediately in the lee of an obstacle.
    float obstruction = max(nearGround - 0.10, max(middleGround - 0.31, farGround - 0.66));
    float wake = smoothstep(-0.12, 0.39, positionWS.y - obstruction);
    float corridor = smoothstep(0.19, 0.76, TrailWeight(positionWS));
    return wisp * footprint * slopeFade * vertical * uphill * wake * (1.0 - _TrailFogReduction * corridor) * houseMask;
}

float2 FogRayInterval(float3 origin, float3 direction, float3 boundsMin, float3 boundsMax, float rayLength)
{
    float3 reciprocal = (2 * step(0, direction) - 1) / max(abs(direction), 1e-6);
    float3 a = (boundsMin - origin) * reciprocal;
    float3 b = (boundsMax - origin) * reciprocal;
    float3 entry = min(a, b);
    float3 exit = max(a, b);
    return float2(max(0.0, max(entry.x, max(entry.y, entry.z))),
        min(rayLength, min(exit.x, min(exit.y, exit.z))));
}

float VolumetricFogOpacity(float3 origin, float3 direction, float rayLength, float2 pixel)
{
    if (_Map1IndoorFogSuppress >= 0.999)
        return 0;

    const float maxDistance = 44.0;
    float3 boundsMin = float3(_GroundBounds.x, _GroundHeightDecode.x, _GroundBounds.y);
    float3 boundsMax = boundsMin + float3(_GroundBounds.z,
        _GroundHeightDecode.y + _VolumetricFogHeight, _GroundBounds.w);
    float2 interval = FogRayInterval(origin, direction, boundsMin, boundsMax, min(rayLength, maxDistance));
    float start = interval.x;
    float end = interval.y;
    if (end <= start)
        return 0;

    float2 wind = _WindDirection.xz;
    wind *= rsqrt(max(dot(wind, wind), 1e-6));
    float2 crosswind = float2(-wind.y, wind.x);
    int samples = clamp((int)ceil((end - start) / 1.15), 1, 12);
    float stepLength = (end - start) / samples;
    // Small, static jitter breaks up marching bands without temporal flicker.
    float jitter = frac(52.9829189 * frac(dot(floor(pixel), float2(0.06711056, 0.00583715))));
    float distanceAlongRay = start + stepLength * lerp(0.28, 0.72, jitter);
    float opticalDepth = 0;
    [loop]
    for (int i = 0; i < samples; i++)
    {
        float3 positionWS = origin + direction * distanceAlongRay;
        float weight = 1.0 - smoothstep(28.0, maxDistance, distanceAlongRay);
        opticalDepth += FogAt(positionWS, wind, crosswind) * weight;
        distanceAlongRay += stepLength;
    }

    return 1.0 - exp(-opticalDepth * stepLength * _VolumetricFogDensity);
}

float2 IntegrateBackgroundFog(float3 origin, float3 direction, float rayLength, float2 pixel)
{
    if (_BackgroundFogDensity <= 0.0 || _Map1IndoorFogSuppress >= 0.999)
        return 0.0;

    // Keep the volume behind the ridge and stop at opaque scenery.
    const float bankStart = 14.0;
    const float bankEnd = 55.0;
    float3 boundsMin = float3(_GroundBounds.x - 8.0, 6.0, bankStart);
    float3 boundsMax = float3(_GroundBounds.x + _GroundBounds.z + 8.0, 19.5, bankEnd);
    float2 interval = FogRayInterval(origin, direction, boundsMin, boundsMax, min(rayLength, 115.0));
    float lengthInBank = interval.y - interval.x;
    if (lengthInBank <= 0.0)
        return 0.0;

    float2 wind = _WindDirection.xz;
    wind *= rsqrt(max(dot(wind, wind), 1e-6));
    float2 crosswind = float2(-wind.y, wind.x);
    float time = _Time.y * _BackgroundFogSpeed;
    float3 advection = float3(1.0, 0.14, 0.055) * time;
    float3 curlDrift = float3(0.54, -0.19, 0.20) * time;
    int count = clamp((int)ceil(lengthInBank / 2.6), 1, 13);
    float stepLength = lengthInBank / count;
    float jitter = frac(52.9829189 * frac(dot(floor(pixel), float2(0.06711056, 0.00583715))));
    float3 p = origin + direction * (interval.x + stepLength * lerp(0.25, 0.75, jitter));
    float3 stride = direction * stepLength;
    float transmittance = 1.0;
    float scatter = 0.0;

    [loop]
    for (int i = 0; i < count; i++)
    {
        float3 local = float3(dot(p.xz, wind), p.y, dot(p.xz, crosswind));
        float3 flowUV = (local - curlDrift) * float3(0.023, 0.039, 0.027) + float3(0.31, 0.18, 0.79);
        float3 eddy = SAMPLE_TEXTURE3D_LOD(_BackgroundFogNoise, sampler_BackgroundFogNoise, flowUV, 0).rgb * 2.0 - 1.0;

        // The slower eddies stretch and lift the faster-moving density field.
        float3 warped = (local - advection + eddy.yzx * float3(5.4, 4.0, 5.6)) * float3(0.039, 0.055, 0.043);
        float3 smoke = SAMPLE_TEXTURE3D_LOD(_BackgroundFogNoise, sampler_BackgroundFogNoise, warped, 0).rgb;
        float billow = smoothstep(0.41, 0.69, smoke.r);
        float filaments = smoothstep(0.43, 0.73, smoke.g + eddy.x * 0.10);
        float density = billow * (0.75 + 0.33 * filaments) + filaments * 0.11;

        float centerHeight = 12.4 + 3.1 * eddy.y + 1.2 * (smoke.r - 0.5);
        float thickness = lerp(1.4, 4.4, billow);
        float vertical = 1.0 - smoothstep(0.30, thickness, abs(p.y - centerHeight));
        float nearStream = 1.0 - smoothstep(3.0, 13.0, abs(p.z - (27.5 + 4.1 * eddy.x)));
        float farStream = 1.0 - smoothstep(2.0, 10.5, abs(p.z - (43.5 + 3.4 * eddy.z)));
        float volume = (nearStream + 0.50 * farStream) * vertical;
        float edge = smoothstep(bankStart, bankStart + 6.0, p.z)
            * (1.0 - smoothstep(bankEnd - 9.0, bankEnd, p.z))
            * smoothstep(boundsMin.x, boundsMin.x + 13.0, p.x)
            * (1.0 - smoothstep(boundsMax.x - 13.0, boundsMax.x, p.x));
        float opacity = 1.0 - exp(-density * volume * edge * stepLength * _BackgroundFogDensity);
        float light = lerp(0.60, 1.32, smoothstep(0.24, 0.76, smoke.b))
            * lerp(0.82, 1.08, smoothstep(-1.9, 2.1, p.y - centerHeight));
        scatter += transmittance * opacity * light;
        transmittance *= 1.0 - opacity;
        if (transmittance < 0.025)
            break;
        p += stride;
    }

    return float2(1.0 - transmittance, scatter);
}

float4 IntegrateRavineFog(float3 origin, float3 direction, float rayLength, float2 pixel)
{
    if (_RavineFogDensity <= 0.0 || _Map1IndoorFogSuppress >= 0.999 || _Map1RavineFogSuppress >= 0.999)
        return 0.0;
    // The atmospheric volume follows the canyon behind the broken crossing.
    float3 low = float3(3.0, -65.0, -1.0);
    float3 high = float3(40.0, 48.0, 42.0);
    float2 interval = FogRayInterval(origin, direction, low, high, min(rayLength, 145.0));
    float lengthInFog = interval.y - interval.x;
    if (lengthInFog <= 0.0)
        return 0.0;
    int count = clamp((int)ceil(lengthInFog / 3.2), 1, 16);
    float stepLength = lengthInFog / count;
    float jitter = frac(52.9829189 * frac(dot(floor(pixel), float2(0.06711056, 0.00583715))));
    float3 p = origin + direction * (interval.x + stepLength * lerp(0.25, 0.75, jitter));
    float3 stride = direction * stepLength;
    float transmittance = 1.0;
    float3 scattering = 0.0;
    float time = _Time.y * 0.90;
    [loop]
    for (int i = 0; i < count; i++)
    {
        float lateral = smoothstep(3.0, 12.0, p.x) * (1.0 - smoothstep(31.0, 40.0, p.x));
        float longitudinal = smoothstep(-1.0, 8.0, p.z) * (1.0 - smoothstep(24.0, 42.0, p.z));
        float altitude = smoothstep(-65.0, -48.0, p.y) * (1.0 - smoothstep(29.0, 48.0, p.y));
        float3 flowUV = p * float3(0.038, 0.029, 0.032) - time * float3(0.025, -0.014, 0.008);
        float3 eddy = SAMPLE_TEXTURE3D_LOD(_BackgroundFogNoise, sampler_BackgroundFogNoise, flowUV, 0).rgb;
        float3 smokeUV = p * float3(0.066, 0.054, 0.061)
            + (eddy.yzx - 0.5) * 0.75 - time * float3(0.060, -0.027, 0.012);
        float3 smoke = SAMPLE_TEXTURE3D_LOD(_BackgroundFogNoise, sampler_BackgroundFogNoise, smokeUV, 0).rgb;
        float variation = lerp(0.72, 1.80, smoothstep(0.28, 0.74, smoke.r));
        float opacity = 1.0 - exp(-lateral * longitudinal * altitude * variation * _RavineFogDensity * stepLength);
        float heightLight = lerp(0.24, 1.10, smoothstep(-42.0, 13.0, p.y));
        float centerLight = 1.0 - smoothstep(2.0, 14.0, abs(p.x - 21.0));
        float cloudLight = lerp(0.70, 1.16, smoothstep(0.22, 0.77, smoke.b));
        float3 shade = _RavineFogColor.rgb * heightLight * cloudLight * lerp(0.76, 1.12, centerLight);
        scattering += transmittance * opacity * shade;
        transmittance *= 1.0 - opacity;
        if (transmittance < 0.02)
            break;
        p += stride;
    }
    return float4(scattering, 1.0 - transmittance);
}

float3 ApplyWildernessFog(float3 color, float2 screenUV, float2 pixel, float3 worldPosition,
    float eyeDepth, bool hasSurface, float backgroundScenery)
{
    float3 origin = GetCameraPositionWS();
    if (!IsPerspectiveProjection())
    {
        #if UNITY_REVERSED_Z
            const float nearClip = 1.0;
        #else
            const float nearClip = UNITY_NEAR_CLIP_VALUE;
        #endif
        origin = ComputeWorldSpacePosition(screenUV, nearClip, UNITY_MATRIX_I_VP);
    }

    float3 ray = worldPosition - origin;
    float rayLength = length(ray);
    float3 direction = ray / max(rayLength, 1e-4);

    if (_VolumetricFogDensity > 0.0 && _Map1IndoorFogSuppress < 0.999)
    {
        // Early-out if both camera and hit surface are strictly inside the house interior.
        bool segmentEntirelyIndoors = hasSurface
            && HouseSignedDistance(origin) <= 0.0
            && HouseSignedDistance(worldPosition) <= 0.0;
        if (!segmentEntirelyIndoors)
        {
            float opacity = VolumetricFogOpacity(origin, direction, rayLength, pixel);
            color = lerp(color, _VolumetricFogColor.rgb, opacity);
        }
    }

    // Distant geometry converges on the same blue air as the sky behind it.
    float upperSky = smoothstep(-0.035, 0.52, direction.y);
    float3 airColor = _DepthFogHorizonColor.rgb * lerp(1.12, 0.43, upperSky);
    if (!hasSurface)
    {
        float skyFog = 1.0 - exp(-_DepthFogDensity * 19.0);
        color = lerp(color, airColor, skyFog);
    }
    else
    {
        // Keep interior surfaces of Rumah_Aru free from blue depth/aerial fog ONLY while the camera
        // is inside (or right at the doorway of) the house. Once outdoors, the house exterior blends
        // smoothly into outdoor distance fog without any sharp cutoff seam across the roof or porch.
        float cameraInHouse = 1.0 - smoothstep(0.0, 2.2, HouseSignedDistance(origin));
        float interiorDepthMask = lerp(1.0, HouseExteriorMask(worldPosition), cameraInHouse);

        float fogDistance = max(eyeDepth - _DepthFogStart, 0.0);
        float depthOpacity = 0.988 * (1.0 - exp(-fogDistance * _DepthFogDensity)) * interiorDepthMask;
        color = lerp(color, _DepthFogColor.rgb, depthOpacity * (1.0 - backgroundScenery));

        // Start aerial perspective beyond the near fog.
        float airDistance = max(rayLength - 8.0, 0.0);
        float opticalDepth = airDistance * _DepthFogDensity * _DepthFogDistantStrength;
        float aerialOpacity = (1.0 - exp(-pow(max(opticalDepth, 0.0), 1.22))) * interiorDepthMask;
        color = lerp(color, airColor, aerialOpacity);
    }

    if (!hasSurface || worldPosition.z > 13.5)
    {
        float2 bank = IntegrateBackgroundFog(origin, direction, rayLength, pixel);
        color = color * (1.0 - bank.x) + _BackgroundFogColor.rgb * bank.y;
    }
    float4 ravine = IntegrateRavineFog(origin, direction, rayLength, pixel);
    return color * (1.0 - ravine.a) + ravine.rgb;
}

#endif
