#ifndef CRYSTAL_BALL_LIGHT_INCLUDED
#define CRYSTAL_BALL_LIGHT_INCLUDED

// The light of Zatan's crystal ball (CrystalBallGlow): a point light with real shadows and shading by the surface normal,
// computed here because most of the scene is unlit (like the beacons and Zatan's eyes). Its shadows come from a distance
// map baked once with raycasts from the ball (equirectangular: x = around, y = up/down): a point farther from the ball than
// the first thing the ray met there is in shadow. Soft edges from a few taps around the point (PCF).
// _BallLightColor.a = 0: the ball is off, nothing is added. Works in CG and URP HLSL passes.
float4 _BallLightPosition;   // xyz: position, w: range
float4 _BallLightColor;      // rgb: colour x intensity x level, a: 1 when on
float4 _BallShadowParams;    // x: depth bias (m), y: blur radius (texels), z: 1 / map width, w: 1 / map height
float _BallShadowReady;      // 1 once the map is baked
sampler2D _BallShadowMap;    // R: distance from the ball to the first obstacle (m)
// A second, smaller map for what moves (Zatan's animated body), redone a few times a second; same layout.
float4 _BallShadowDynParams; // y: blur radius (texels), z: 1 / width, w: 1 / height
float _BallShadowDynReady;
sampler2D _BallShadowDynMap;

float2 BallShadowUV(float3 dir)
{
    float u = atan2(dir.z, dir.x) / 6.2831853 + 0.5;
    float v = acos(clamp(dir.y, -1.0, 1.0)) / 3.14159265;
    return float2(u, v);
}

// The bias grows with the distance from the ball: small up close, so a thin thing next to it (Zatan's hand) still shadows its
// own far side; the full bias far away, where the map's texels are big (no acne on the walls).
float BallShadowBias(float dist)
{
    return lerp(0.008, _BallShadowParams.x, saturate(dist / 1.5));
}

// One comparison, smoothed between the 4 nearest texels (bilinear PCF): the edge slides between texels instead of
// stepping from one to the next, so the shadow reads smooth instead of in blocks. size: 1 / map width, 1 / map height.
float BallShadowCompare(sampler2D map, float2 uv, float2 size, float dist, float bias)
{
    float2 p = uv / size - 0.5;
    float2 f = frac(p);
    float2 base = (floor(p) + 0.5) * size;
    float a = dist <= tex2Dlod(map, float4(base, 0, 0)).r + bias ? 1.0 : 0.0;
    float b = dist <= tex2Dlod(map, float4(base + float2(size.x, 0), 0, 0)).r + bias ? 1.0 : 0.0;
    float c = dist <= tex2Dlod(map, float4(base + float2(0, size.y), 0, 0)).r + bias ? 1.0 : 0.0;
    float d = dist <= tex2Dlod(map, float4(base + size, 0, 0)).r + bias ? 1.0 : 0.0;
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

float BallShadowTap(float2 uv, float dist)
{
    return BallShadowCompare(_BallShadowMap, uv, _BallShadowParams.zw, dist, BallShadowBias(dist));
}

float BallShadowDynTap(float2 uv, float dist)
{
    return BallShadowCompare(_BallShadowDynMap, uv, _BallShadowDynParams.zw, dist, BallShadowBias(dist));
}

// 1 lit, 0 in shadow, soft in between: the still scenery's map times the moving one's.
float BallShadow(float3 positionWS)
{
    if (_BallShadowReady < 0.5) return 1.0;
    float3 fromBall = positionWS - _BallLightPosition.xyz;
    float dist = length(fromBall);
    float2 uv = BallShadowUV(fromBall / max(dist, 0.0001));
    float2 texel = _BallShadowParams.zw * _BallShadowParams.y;
    float lit = 0.0;
    [unroll] for (int y = -1; y <= 1; y++)
        [unroll] for (int x = -1; x <= 1; x++)
            lit += BallShadowTap(uv + float2(x, y) * texel, dist);
    lit /= 9.0;
    if (_BallShadowDynReady > 0.5)
    {
        float2 dynTexel = _BallShadowDynParams.zw * _BallShadowDynParams.y;
        float dyn = 0.0;
        [unroll] for (int j = -1; j <= 1; j++)
            [unroll] for (int i = -1; i <= 1; i++)
                dyn += BallShadowDynTap(uv + float2(i, j) * dynTexel, dist);
        lit *= dyn / 9.0;
    }
    return lit;
}

// The light this surface gets from the ball: the surface colour x light colour x Lambert (n.l) x a smooth falloff x shadow.
// normalWS: the vertex normal (smooth); its sign is turned to face the camera, like the other lights here.
float3 CrystalBallLight(float3 albedo, float3 positionWS, float3 normalWS)
{
    if (_BallLightColor.a < 0.5) return 0.0;
    float3 toLight = _BallLightPosition.xyz - positionWS;
    float dist = length(toLight);
    if (dist > _BallLightPosition.w) return 0.0;
    float3 lightDir = toLight / max(dist, 0.0001);

    float3 n = normalWS;
    if (dot(n, n) < 0.25) n = lightDir;   // a mesh with no normals: lit as if facing the ball
    n = normalize(n);
    if (dot(n, _WorldSpaceCameraPos.xyz - positionWS) < 0.0) n = -n;
    float lambert = saturate(dot(n, lightDir));

    // Inverse square, windowed to zero at the range (no hard edge).
    float x = saturate(dist / _BallLightPosition.w);
    float window = 1.0 - x * x * x * x;
    float falloff = window * window / (1.0 + dist * dist * 4.0);

    float shadow = BallShadow(positionWS);
    float3 surface = max(albedo, 0.0005);
    float brightness = dot(surface, float3(0.2126, 0.7152, 0.0722));
    surface *= max(brightness, 0.08) / brightness;   // dark surfaces still show the light, keeping their hue
    // Saturates softly (like the beacons): close to the ball the light used to blow out, and both sides of Zatan's hand,
    // facing it or not, came out the same flat bright. The curve keeps the difference between them.
    float3 lit = _BallLightColor.rgb * lambert * falloff * shadow;
    return surface * (1.0 - exp(-lit)) * 1.6;
}

#endif
