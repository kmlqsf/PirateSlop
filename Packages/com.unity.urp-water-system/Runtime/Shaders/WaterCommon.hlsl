#ifndef WATER_COMMON_INCLUDED
#define WATER_COMMON_INCLUDED

#define SHADOWS_SCREEN 0

float4 _PirateSeaLook;
float4 _MainOceanSurf;

#include "WaterInput.hlsl"
#include "CommonUtilities.hlsl"
#include "GerstnerWaves.hlsl"
#include "WaterLighting.hlsl"
#include "Assets/Shaders/WaterShipFoam.hlsl"
#include "Assets/Shaders/CoastalShoreFoam.hlsl"
#include "Packages/com.jiaozi158.unity-physically-based-sky-urp/Shaders/AtmosphericScattering.hlsl"

#if defined(_STATIC_SHADER)
    #define WATER_TIME 0.0
#else
    #define WATER_TIME lerp(_Time.y, _BoatAttack_WaveTime, _BoatAttack_UseWaveTime)
#endif

#define DEPTH_MULTIPLIER 1 / _MaxDepth

#if UNITY_UV_STARTS_AT_TOP
#define WaterBufferA(uv) SAMPLE_TEXTURE2D(_WaterBufferA, sampler_ScreenTextures_linear_clamp, half2(uv.x, uv.y))
#define WaterBufferAVert(uv) SAMPLE_TEXTURE2D_LOD(_WaterBufferA, sampler_ScreenTextures_linear_clamp, half2(uv.x, uv.y), 0)
#define WaterBufferB(uv) SAMPLE_TEXTURE2D(_WaterBufferB, sampler_ScreenTextures_linear_clamp, half2(uv.x, uv.y))
#define WaterBufferBVert(uv) SAMPLE_TEXTURE2D_LOD(_WaterBufferB, sampler_ScreenTextures_linear_clamp, half2(uv.x, uv.y), 0)
#else
#define WaterBufferA(uv) SAMPLE_TEXTURE2D(_WaterBufferA, sampler_ScreenTextures_linear_clamp, uv)
#define WaterBufferAVert(uv) SAMPLE_TEXTURE2D_LOD(_WaterBufferA, sampler_ScreenTextures_linear_clamp, uv, 0)
#define WaterBufferB(uv) SAMPLE_TEXTURE2D(_WaterBufferB, sampler_ScreenTextures_linear_clamp, uv)
#define WaterBufferBVert(uv) SAMPLE_TEXTURE2D_LOD(_WaterBufferB, sampler_ScreenTextures_linear_clamp, uv, 0)
#endif


float LodBlend(float3 positionWS)
{
    float dist = max(distance(positionWS, GetCameraPositionWS()), .01);
    float cameraFov = max(_CameraFov, 1.0);
    float tileSize = RadToDeg(atan(GetObjectScale / dist)) / cameraFov;
    float2 density = float2(0.5, 1) * max(GetMeshDensity, .001);
    return saturate(Remap(tileSize, float4(density, 1, 0)));
}

///////////////////////////////////////////////////////////////////////////////
//          	   	       Water debug functions                             //
///////////////////////////////////////////////////////////////////////////////

half3 DebugWaterFX(half3 input, half4 waterFX, half screenUV)
{
    input = lerp(input, half3(waterFX.y, 1, waterFX.z), saturate(floor(screenUV + 0.7)));
    input = lerp(input, waterFX.xxx, saturate(floor(screenUV + 0.5)));
    half3 disp = lerp(0, half3(1, 0, 0), saturate((waterFX.www - 0.5) * 4));
    disp += lerp(0, half3(0, 0, 1), saturate(((1-waterFX.www) - 0.5) * 4));
    input = lerp(input, disp, saturate(floor(screenUV + 0.3)));
    return input;
}

half3 MeshDebugView(float3 positionWS)
{
	half hue = GetMeshDivision * 0.125;
	half3 tileColor = HsvToRgb(half3(hue, 0.9, 0.9));

	half blend = LodBlend(positionWS);
	
	return tileColor * blend;
}

///////////////////////////////////////////////////////////////////////////////
//          	   	      Water shading functions                            //
///////////////////////////////////////////////////////////////////////////////

half3 Scattering(half depth)
{
	const half grad = saturate(exp2(-depth * DEPTH_MULTIPLIER));
	return _ScatteringColor * (1-grad);
}

half3 Absorption(half depth)
{
	return saturate(exp(-depth * DEPTH_MULTIPLIER * 10 * (1-_AbsorptionColor)));	
}

float2 AdjustedDepth(float2 uvs, float3 positionWS)
{
    float rawDepth = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, sampler_ScreenTextures_point_clamp, uvs);
#if UNITY_REVERSED_Z
    bool isSky = rawDepth <= .000001;
#else
    bool isSky = rawDepth >= .999999;
#endif
    float surfaceEyeDepth = max(-TransformWorldToView(positionWS).z, .001);
    float rayScale = distance(GetCameraPositionWS(), positionWS) / surfaceEyeDepth;
    float sceneEyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
    float depth = isSky ? 1024.0 : (sceneEyeDepth - surfaceEyeDepth) * rayScale;
    return float2(depth, rawDepth * -_ProjectionParams.x);
}

float AdjustWaterTextureDepth(float input)
{
	return  max(0, (1-input) * 20 - 4);
}

float WaterTextureDepthVert(float2 uv)
{
	return AdjustWaterTextureDepth(WaterBufferBVert(uv).b);// * (_MaxDepth + _VeraslWater_DepthCamParams.x) - _VeraslWater_DepthCamParams.x;
}

float WaterTextureDepth(float2 uv)
{
    return AdjustWaterTextureDepth(WaterBufferB(uv).b);//(1 - SAMPLE_TEXTURE2D_LOD(_WaterDepthMap, sampler_WaterDepthMap_linear_clamp, positionWS.xz * 0.002 + 0.5, 1).r) * (_MaxDepth + _VeraslWater_DepthCamParams.x) - _VeraslWater_DepthCamParams.x;
}

float3 WaterDepth(float3 positionWS, float4 additionalData, float2 screenUVs)// x = seafloor depth, y = water depth
{
	float3 out_depth;
	out_depth.xz = AdjustedDepth(screenUVs, positionWS);
	const float wd = WaterTextureDepth(screenUVs);
	out_depth.y = wd + positionWS.y;
	return out_depth;
}

half3 Refraction(half4 distortion, half depth, half edgeFade)
{
	half3 output;
	half lod = depth * 0.25;
#ifdef _DISPERSION
	output.r = SAMPLE_TEXTURE2D_LOD(_CameraOpaqueTexture, sampler_ScreenTextures_linear_clamp, distortion.xy, lod).r;
	output.g = SAMPLE_TEXTURE2D_LOD(_CameraOpaqueTexture, sampler_ScreenTextures_linear_clamp, lerp(distortion.xy, distortion.zw, 0.5), lod).g;
	output.b = SAMPLE_TEXTURE2D_LOD(_CameraOpaqueTexture, sampler_ScreenTextures_linear_clamp, distortion.zw, lod).b;
#else
	output = SAMPLE_TEXTURE2D_LOD(_CameraOpaqueTexture, sampler_ScreenTextures_linear_clamp, distortion.xy, lod).rgb;
#endif
	output *= max(Absorption(depth), 1-edgeFade);
	return output;
}

half4 DistortionUVs(inout float2 screenUV, half depth, float3 normalWS, float3 viewDirectionWS, float3 positionWS)
{
    half2 viewNormal = mul((float3x3)GetWorldToViewMatrix(), -normalWS).xy;// * (depth * 0.01);

	//float4x4 viewMat = GetWorldToViewMatrix();
	//half3 f = viewMat[1].xyz;

	//half d = dot(f, half3(0, 1, 0));

	//half y = normalize(viewNormal.y) + f.y;
	
	//half2 distortion = half2(viewNormal.x, y);
	//half2 distortion = half2(viewNormal.x, viewNormal.y - d);

	half a = 500; // when dist = this t = 0
	half b = 0; // when dist = this t = 1
	half dist = distance(positionWS, GetCameraPositionWS());

	normalWS.xz *= 0.25;
	normalWS.xz *= saturate((dist - a)/(b - a));

	half distortionIntensity = 0.16;
	half dispersionIntensity = 0.1;

	#ifdef _DISPERSION
	half2 distortionA = screenUV + normalWS.xz * saturate(depth * distortionIntensity - dispersionIntensity);
	#else
	half2 distortionA = screenUV + normalWS.xz * saturate(depth * distortionIntensity);
	#endif
	half2 distortionB = screenUV + normalWS.xz * saturate(depth * distortionIntensity + dispersionIntensity);
	half4 output = half4(distortionA, distortionB);
    return output;
}

float4 AdditionalData(float3 postionWS, WaveStruct wave)
{
    float4 data = float4(0.0, 0.0, 0.0, 0.0);
    float3 viewPos = TransformWorldToView(postionWS);
	data.x = length(viewPos / viewPos.z);// distance to surface
    data.y = length(GetCameraPositionWS().xyz - postionWS); // local position in camera space(view direction WS)
	data.z = wave.position.y / max(_MaxWaveHeight, 0.5f) * 0.5 + 0.5; // encode the normalized wave height into additional data
	data.w = wave.foam;// wave.position.x + wave.position.z;
	return data;
}

/**
 * \brief 
 * \param distance raw distance from the center of cascades
 * \return returns the cascade a/b level(x, y) and the blend(z)
 */
half3 GetDetailCascades(float3 dist)
{
	float raw = distance(dist, _WorldSpaceCameraPos) * 10;
	raw = pow(raw * raw, 0.1);

	half2 uvScales = half2(ceil(raw + 0.5), ceil(raw)) * 0.3;
	
	half blend = 1 - abs(1 - 2 * frac(raw));
	
	blend = blend * blend *( 3.0 - 2.0 * blend);
	
	return half3(uvScales.xy * uvScales.xy * uvScales.xy * uvScales.xy, blend);
}

float4 DetailUVs(float3 positionWS, half noise)
{
    float2 scale = float2(.16,.08);
    noise *= .05;
    float4 output = positionWS.xzxz * scale.xxyy;
    float2 drift = lerp(float2(.2, .2), float2(-.155, -.09), _MainOceanSurf.x);
    output.xy += WATER_TIME * drift + noise;
    output.zw += WATER_TIME * drift * .5 + noise;
    return output;
}


float WhirlpoolRatio(float3 positionWS)
{
    return length(positionWS.xz - _BoatAttack_WhirlpoolCenter.xz) / max(_BoatAttack_Whirlpool.x, .01);
}

float WhirlpoolHeight(float3 positionWS)
{
    if (_BoatAttack_Whirlpool.x <= 0) return 0;
    float falloff = 1 - saturate(WhirlpoolRatio(positionWS));
    return -_BoatAttack_Whirlpool.y * falloff * falloff;
}

float2 WhirlpoolGradient(float3 positionWS)
{
    float2 delta = positionWS.xz - _BoatAttack_WhirlpoolCenter.xz;
    float radius = length(delta);
    float ratio = radius / max(_BoatAttack_Whirlpool.x, .01);
    return _BoatAttack_Whirlpool.x > 0 && ratio < 1
        ? delta / max(radius, .01) * (2 * _BoatAttack_Whirlpool.y * (1 - ratio) / _BoatAttack_Whirlpool.x)
        : 0;
}

void DetailNormals(inout float3 normalWS, float4 uvs, half4 waterFX, float depth, float fade)
{
    float2 detailBump1 = SAMPLE_TEXTURE2D(_SurfaceNormals, sampler_SurfaceNormals, uvs.zw).xy * 2 - 1;
	float2 detailBump2 = SAMPLE_TEXTURE2D(_SurfaceNormals, sampler_SurfaceNormals, uvs.xy).zw * 2 - 1;
	float2 detailBump = (detailBump1 * fade + detailBump2 * (1 - fade)) * saturate(depth * 0.2 + 0.25);

	float3 normal1 = float3(detailBump.x, 0, detailBump.y) * _BoatAttack_Water_MicroWaveIntensity;
	float3 normal2 = float3(1-waterFX.y, 0.5h, 1-waterFX.z) - 0.5;
	normalWS = normalize(normalWS + normal1);// normalize(normalWS + normal1 + normal2);
}

void BlendLods(inout float3 positionWS, float3 positionOS, float2 uv)
{
    if (GetObjectScale <= 0 || GetMeshDensity <= 0)
    {
        positionWS = TransformObjectToWorld(positionOS);
        return;
    }
	float blend = Remap(LodBlend(positionWS), float4(0.2, 0.8, 0, 1));
	float2 minMax = float2(1, saturate(blend) + 1);
	// Mesh LOD
	positionOS *= Remap(float3(uv.x, 0, uv.y), float4(0, 1, minMax));
	positionWS = TransformObjectToWorld(positionOS);
}

Varyings WaveVertexOperations(Varyings input)
{
    input.normalWS = float3(0, 1, 0);
	input.fogFactorNoise.y = ((noise((input.positionWS.xz * 0.5) + WATER_TIME) + noise((input.positionWS.xz * 1) + WATER_TIME)) * 0.25 - 0.5) + 1;

	// Detail UVs
    input.uv = DetailUVs(input.positionWS, input.fogFactorNoise.y);

	float4 screenUV = ComputeScreenPos(TransformWorldToHClip(input.positionWS));
	screenUV.xyz /= screenUV.w;

    // shallows mask
    half waterDepth = 1-WaterBufferBVert(screenUV).b;

	//Gerstner here
	half depthWaveRamp = SAMPLE_TEXTURE2D_LOD(_BoatAttack_RampTexture, sampler_BoatAttack_Linear_Clamp_RampTexture,  waterDepth, 0).b;
	half opacity = lerp(depthWaveRamp, 1, _BoatAttack_UniformWaves);
	
	WaveStruct wave;
	SampleWaves(input.positionWS, opacity, wave);
    float3 jacobian = float3(1, 0, 1) - wave.compression;
    float area = jacobian.x * jacobian.z - jacobian.y * jacobian.y;
    float2 slope = jacobian.zx * wave.normal.xz - jacobian.y * wave.normal.zx;
    float3 geometricNormal = float3(slope.x, max(area, .15), slope.y);
    input.normalWS = lerp(wave.normal, geometricNormal, _MainOceanSurf.x);
    input.positionWS += wave.position;
    input.positionWS.y += WhirlpoolHeight(input.positionWS) + WaterBowHeight(input.positionWS);
    input.normalWS.xz -= WaterBowGradient(input.positionWS) * input.normalWS.y;
    input.normalWS = normalize(input.normalWS);

#ifdef SHADER_API_PS4
	input.positionWS.y -= 0.5;
#endif

    // Dynamic displacement
	half4 waterFX = WaterBufferAVert(screenUV.xy);
	//input.positionWS.y += waterFX.w * 2 - 1;

	// After waves
	input.positionCS = TransformWorldToHClip(input.positionWS);
	input.screenPosition = ComputeScreenPos(input.positionCS);
    input.viewDirectionWS.xyz = SafeNormalize(_WorldSpaceCameraPos - input.positionWS);

    // Fog
	input.fogFactorNoise.x = ComputeFogFactor(input.positionCS.z);
	input.preWaveSP = screenUV.xyz; // pre-displaced screenUVs

	// Additional data
	input.additionalData = AdditionalData(input.positionWS, wave);
    float relief = (input.additionalData.z - .5) * 1.32 + (1 - area) * .32;
    input.additionalData.z = lerp(input.additionalData.z, saturate(.5 + relief), _MainOceanSurf.x);

	// distance blend
	half distanceBlend = saturate(abs(length((_WorldSpaceCameraPos.xz - input.positionWS.xz) * 0.005)) - 0.25);
    float swellFade = smoothstep(90, 490, input.additionalData.y);
    distanceBlend = lerp(distanceBlend, swellFade, _MainOceanSurf.x);
	input.normalWS = lerp(input.normalWS, float3(0, 1, 0), distanceBlend);

	return input;
}

void InitializeInputData(Varyings input, out WaterInputData inputData, float2 screenUV)
{
	// bluenoise
	float2 uv = screenUV * _DitherPattern_TexelSize.xy * _ScreenParams.xy;
	inputData.screenNoise = SAMPLE_TEXTURE2D(_DitherPattern, sampler_DitherPattern, uv).xyz;
	
    float3 depth = WaterDepth(input.positionWS, input.additionalData, screenUV);// TODO - hardcoded shore depth UVs
    // Sample water FX texture
    inputData.waterBufferA = WaterBufferA(input.preWaveSP.xy);
    inputData.waterBufferB = WaterBufferB(input.preWaveSP.xy);
	inputData.waterBufferB.b = AdjustWaterTextureDepth(inputData.waterBufferB.b);

    inputData.positionWS = input.positionWS;
    
    inputData.normalWS = input.normalWS;
    // Detail waves
    float3 cascade = GetDetailCascades(inputData.positionWS);
    inputData.detailBlend = cascade.z;
    inputData.detailUV = input.uv / max(cascade.xxyy, .0001);
    DetailNormals(inputData.normalWS, inputData.detailUV, inputData.waterBufferA, depth.x, cascade.z);
    float soften = smoothstep(45, 245, distance(input.positionWS, GetCameraPositionWS())) * _PirateSeaLook.x;
    soften = lerp(soften, smoothstep(32, 180, input.additionalData.y), _MainOceanSurf.x);
    inputData.normalWS = normalize(lerp(inputData.normalWS, input.normalWS, .68 * soften));
    

    if (_BoatAttack_Whirlpool.x > 0)
    {
        float ratio = WhirlpoolRatio(input.positionWS);
        float vortexMask = smoothstep(.02, .10, ratio) * (1 - smoothstep(.96, 1.0, ratio));
        float angle = atan2(input.positionWS.z - _BoatAttack_WhirlpoolCenter.z, input.positionWS.x - _BoatAttack_WhirlpoolCenter.x);
        float spiral = angle - ratio * _BoatAttack_Whirlpool.z * 6.28318 + WATER_TIME * .16;
        float2 rippleUV = float2(spiral / 6.28318, ratio * 18);
        float2 ripple = SAMPLE_TEXTURE2D(_SurfaceNormals, sampler_SurfaceNormals, rippleUV).xy * 2 - 1;
        float2 radial = input.positionWS.xz - _BoatAttack_WhirlpoolCenter.xz;
        radial /= max(length(radial), .01);
        float2 tangent = float2(-radial.y, radial.x);
        float2 rippleWS = tangent * ripple.x + radial * ripple.y;
        inputData.normalWS.xz += rippleWS * vortexMask * .10;
        inputData.normalWS.xz -= WhirlpoolGradient(input.positionWS) * inputData.normalWS.y;
        inputData.normalWS = normalize(inputData.normalWS);
    }

    inputData.viewDirectionWS = SafeNormalize(input.viewDirectionWS.xyz);
    
	inputData.depth.y = depth.x;
	half4 distortion = DistortionUVs(screenUV.xy, depth.x, inputData.normalWS, input.viewDirectionWS.xyz, input.positionWS);;// * clamp(depth.x, 0, 5);
	float d = depth.x;
	depth.xz = AdjustedDepth(distortion.xy, input.positionWS); // only x y
	distortion = depth.x < 0 ? screenUV.xyxy : distortion;
    inputData.refractionUV = distortion;
    depth.x = depth.x < 0 ? d : depth.x;



    inputData.shadowCoord = TransformWorldToShadowCoord(inputData.normalWS);

    inputData.fogCoord = input.fogFactorNoise.x;
    inputData.depth.x = depth.x;
    inputData.reflectionUV = 0;
    inputData.GI = 0;
}

void InitializeSurfaceData(inout WaterInputData input, out WaterSurfaceData surfaceData, float4 additionalData)
{
	surfaceData.absorption = 0;
	surfaceData.scattering = 0;

	// Foam
	float3 shipFoam = WaterShipFoamMask(input.positionWS);
	float2 coastalFoam = CoastalShoreMask(input.positionWS);
	half depthEdge = saturate(input.depth.y * 0.5);
	half foamShoreRamp = SAMPLE_TEXTURE2D(_BoatAttack_RampTexture, sampler_BoatAttack_Linear_Clamp_RampTexture,  1-depthEdge).r;
	if (_BoatAttack_Whirlpool.x > 0) foamShoreRamp *= smoothstep(.95, 1.15, WhirlpoolRatio(input.positionWS));
    foamShoreRamp *= 1 - shipFoam.y;
    foamShoreRamp *= 1 - coastalFoam.r;
	half foamWaveRamp = SAMPLE_TEXTURE2D(_BoatAttack_RampTexture, sampler_BoatAttack_Linear_Clamp_RampTexture,  additionalData.w).g;
	
    half swell = _MainOceanSurf.x * (1 - smoothstep(120, 400, additionalData.y));
    half breaking = smoothstep(.615, .91, additionalData.z + .052 * _MainOceanSurf.y);
    half leading = smoothstep(.42, .84, additionalData.w);
    half whitecap = breaking * (.36 + .64 * leading);
    foamWaveRamp = lerp(foamWaveRamp, max(foamWaveRamp * (.49 + .50 * breaking), whitecap * .98), swell);
    half foamBlendMask = max(foamWaveRamp, foamShoreRamp) + input.waterBufferA.r;
	foamBlendMask += (-1 + _BoatAttack_water_FoamIntensity) * 0.5 + .11 * _MainOceanSurf.y * foamWaveRamp;
    foamBlendMask = max(foamBlendMask, saturate(shipFoam.x * 1.8));
	
	half4 mask = half4(0, 0, 0, 0);
	mask.r = saturate(foamBlendMask * 3 - 2);
	mask.g = saturate(foamBlendMask * 3 - 1) - mask.r;
	mask.b = saturate(foamBlendMask * 3) - mask.g - mask.r;
	mask.a = 1 - mask.r - mask.g - mask.b;
	
	mask = saturate(mask);

	half4 foamA = half4(SAMPLE_TEXTURE2D(_FoamMap, sampler_FoamMap,  input.detailUV.xy * 0.5).rgb, 0); //r=thick, g=medium, b=light
	half4 foamB = half4(SAMPLE_TEXTURE2D(_FoamMap, sampler_FoamMap,  input.detailUV.zw * 0.5).rgb, 0); //r=thick, g=medium, b=light
	half4 foam = lerp(foamA, foamB, input.detailBlend);
	surfaceData.foamMask = length(foam * mask);
    half lace = smoothstep(.19, .76, foam.g + .55 * foam.b);
    surfaceData.scattering.g = shipFoam.z * _MainOceanSurf.x;
    surfaceData.foamMask = max(surfaceData.foamMask, surfaceData.scattering.g * (.08 + .69 * lace));
    half spray = whitecap * swell * lace * (1 - saturate(shipFoam.y + coastalFoam.r));
    surfaceData.foamMask = max(surfaceData.foamMask, spray);
    float coastalMask = coastalFoam.g * coastalFoam.r * (1 - shipFoam.y);
    if (_BoatAttack_Whirlpool.x > 0) coastalMask *= smoothstep(.95, 1.15, WhirlpoolRatio(input.positionWS));
    surfaceData.scattering.r = coastalFoam.r * _MainOceanSurf.x * (1 - shipFoam.y);
    surfaceData.foamMask = max(surfaceData.foamMask, coastalMask * smoothstep(.12, .7 - .19 * _MainOceanSurf.x, foam.g + foam.b * .3));

    if (_BoatAttack_Whirlpool.x > 0)
    {
        float ratio = WhirlpoolRatio(input.positionWS);
        float vortexMask = smoothstep(.02, .10, ratio) * (1 - smoothstep(.96, 1.0, ratio));
        float angle = atan2(input.positionWS.z - _BoatAttack_WhirlpoolCenter.z, input.positionWS.x - _BoatAttack_WhirlpoolCenter.x);
        float spiral = smoothstep(.80, .98, sin(angle * 3 - ratio * _BoatAttack_Whirlpool.z * 6.28318 + WATER_TIME * .48));
        float noiseMask = SAMPLE_TEXTURE2D(_FoamMap, sampler_FoamMap, input.positionWS.xz * .025 + WATER_TIME * .008).g;
        noiseMask = smoothstep(.12, .65, noiseMask);
        surfaceData.foamMask = max(surfaceData.foamMask, spiral * noiseMask * vortexMask * (.32 + .25 * _PirateSeaLook.x));
    }


	surfaceData.foam = 1;//saturate(length(foamMap * foamBlend) * 1.5 - 0.1);
}

half3 WaterUnderwaterShading(WaterInputData input, WaterSurfaceData surfaceData, float2 screenUV)
{
    float3 view = SafeNormalize(GetCameraPositionWS() - input.positionWS);
    float3 normal = normalize(input.normalWS);
    normal = dot(normal, view) < 0 ? -normal : normal;
    float cosine = saturate(dot(normal, view));
    float eta = 1.333333;
    float sineSquared = eta * eta * (1 - cosine * cosine);
    float transmittedCosine = sqrt(max(0, 1 - sineSquared));
    float rs = (eta * cosine - transmittedCosine) / max(eta * cosine + transmittedCosine, .0001);
    float rp = (cosine - eta * transmittedCosine) / max(cosine + eta * transmittedCosine, .0001);
    float tirWidth = max(fwidth(sineSquared), .0001);
    float tir = smoothstep(1 - tirWidth, 1 + tirWidth, sineSquared);
    float fresnel = lerp(saturate((rs * rs + rp * rp) * .5), 1, tir);
    float path = distance(GetCameraPositionWS(), input.positionWS);
    half3 transmission = Absorption(path);
    Light mainLight = GetMainLight(TransformWorldToShadowCoord(input.positionWS), input.positionWS, 1);
    half3 gi = max(SampleSH(float3(0, 1, 0)), 0);
    half3 sun = mainLight.color * saturate(dot(normalize(input.normalWS), mainLight.direction)) * mainLight.shadowAttenuation;
    half3 scattered = _ScatteringColor * _BoatAttack_Lighting.z * (.08 + gi * .30 + sun * .25);
    float2 uv = saturate(screenUV + TransformWorldToViewDir(normal).xy * .015 * saturate(path * .25));
    half3 above = SAMPLE_TEXTURE2D(_CameraOpaqueTexture, sampler_ScreenTextures_linear_clamp, uv).rgb;
    #if defined(_REFLECTION_CUBEMAP)
    float rawDepth = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, sampler_ScreenTextures_point_clamp, uv);
    #if UNITY_REVERSED_Z
    bool sky = rawDepth <= .000001;
    #else
    bool sky = rawDepth >= .999999;
    #endif
    if (sky && sineSquared < 1)
    {
        float3 refracted = refract(-view, normal, eta);
        above = SAMPLE_TEXTURECUBE_LOD(_CubemapTexture, sampler_CubemapTexture, refracted, 0).rgb * _BoatAttack_Lighting.x;
    }
    #endif
    half3 surface = lerp(above, scattered, fresnel);
    half3 foam = half3(.08, .18, .20) * (.15 + gi * .5 + sun * .18) * _BoatAttack_Lighting.y;
    surface = lerp(surface, foam, saturate(surfaceData.foamMask) * .35);
    return _BoatAttack_UnderwaterPass > .5 ? surface : surface * transmission + scattered * (1 - transmission);
}

half3 WaterShading(WaterInputData input, WaterSurfaceData surfaceData, float4 additionalData, float2 screenUV, bool underwater)
{
    if (underwater) return WaterUnderwaterShading(input, surfaceData, screenUV);
	// extra inputs
	half edgeFade = saturate(input.depth.y * 5);

	// Fresnel
	half fresnelTerm = CalculateFresnelTerm(input.normalWS, input.viewDirectionWS, distance(input.positionWS, GetCameraPositionWS()));
    half deep = _BoatAttack_Whirlpool.x > 0 ? 1 - smoothstep(.04, .82, WhirlpoolRatio(input.positionWS)) : 0;
    half openWater = _MainOceanSurf.x * (1 - deep) * saturate(input.depth.x * .38);
    half clearWater = openWater * _MainOceanSurf.z;
    half face = saturate(dot(input.normalWS, input.viewDirectionWS));
    half skyElevation = 2 * face * input.normalWS.y - input.viewDirectionWS.y;
    half skyVisibility = smoothstep(-.06, .23, skyElevation);
    fresnelTerm *= 1 - clearWater * (.08 + .58 * (1 - skyVisibility));
    half nearSwell = 1 - smoothstep(140, 470, additionalData.y);
    half waveLevel = lerp(.5, additionalData.z, nearSwell);
    half shoulder = smoothstep(.32, .77, waveLevel);
    half ridge = smoothstep(.56, .89, waveLevel);
	
    // Lighting
	Light mainLight = GetMainLight(TransformWorldToShadowCoord(input.positionWS), input.positionWS, 1);
    half volumeShadow = SoftShadows(screenUV, input.positionWS, input.viewDirectionWS, input.depth.x);
    half3 GI = SampleSH(input.normalWS);

    // SSS
    half3 directLighting = F_Schlick(0.2, dot(mainLight.direction, input.normalWS)) * mainLight.color;
    half throughWave = dot(input.viewDirectionWS, -mainLight.direction);
    half forwardLight = saturate(throughWave * additionalData.z);
    directLighting += forwardLight * forwardLight * forwardLight * Absorption(1) * mainLight.color * 2;
	half3 sss = directLighting * volumeShadow + GI;
	sss *= Scattering(input.depth.x) * _BoatAttack_Lighting.z;

	// Specular
	half NdotL = saturate(dot(input.normalWS, mainLight.direction));
	half3 radiance = mainLight.color * (mainLight.distanceAttenuation * NdotL) * mainLight.shadowAttenuation;
	
    BRDFData brdfData;
    half alpha = 1;
	half smoothness = .9 - _PirateSeaLook.x * lerp(.018, .095, fresnelTerm);
    float3 dxNormal = ddx(input.normalWS);
    float3 dyNormal = ddy(input.normalWS);
    half sparkleFilter = saturate(7 * (dot(dxNormal,dxNormal) + dot(dyNormal,dyNormal))) * openWater;
    smoothness -= .115 * sparkleFilter;
    InitializeBRDFData(half3(0.0, 0.0, 0.0), 0, half3(1, 1, 1), smoothness, alpha, brdfData);
	half3 spec = DirectBRDFSpecular(brdfData, input.normalWS, mainLight.direction, input.viewDirectionWS) * brdfData.specular;
    half3 halfVector = SafeNormalize(mainLight.direction + input.viewDirectionWS);
    half3 mismatch = input.normalWS - halfVector;
    half glint = saturate(1 - dot(mismatch, mismatch) * 58);
    half sunPath = glint * glint * (.21 + ridge * .65) * nearSwell * (1 - .63 * sparkleFilter);
    spec += half3(1, .94, .79) * sunPath * clearWater;
	spec *= radiance;
	spec *= 1 - saturate(surfaceData.foamMask * 2);

	// Foam
	surfaceData.foam *= (GI + directLighting * mainLight.shadowAttenuation) * 3 * saturate(surfaceData.foamMask) * _BoatAttack_Lighting.y;
    surfaceData.foam *= 1 - half3(.28, .18, .11) * _PirateSeaLook.x;
    surfaceData.foam *= 1 + clearWater * ridge * half3(.18, .12, .065);
	
	// Reflections
	half3 reflection = SampleReflections(input.normalWS, input.positionWS, input.viewDirectionWS, screenUV);
    half horizonWeight = clearWater * (1 - smoothstep(.02, .38, skyElevation));
    half skyLuma = dot(reflection, half3(.2126, .7152, .0722));
    half3 seaBounce = half3(.34, .82, 1.12) * min(skyLuma, .64);
    reflection = lerp(reflection, seaBounce, horizonWeight * .87);
	reflection *= edgeFade;

	// Refraction
	half3 refraction = Refraction(input.refractionUV, input.depth.x, edgeFade);

	// Do compositing
    half3 body = lerp(refraction, reflection, fresnelTerm) + sss;
    half depthMask = saturate(input.depth.x * .27) * _PirateSeaLook.x;
    half3 grade = 1 + (half3(-.23, -.035, .17) - deep * half3(.43, .56, .55)) * depthMask;
    half3 waterTint = lerp(half3(.66, .53, .93), half3(.87, 1.04, 1.02), shoulder);
    half tilted = saturate((1 - input.normalWS.y) * 4);
    half backlight = smoothstep(-.62, .52, throughWave);
    half transmission = (.28 + .72 * backlight) * (.74 + .26 * (1 - face));
    half daylight = _MainOceanSurf.x * (1 - deep) * saturate(mainLight.direction.y) * mainLight.shadowAttenuation;
    half3 sunColor = daylight * saturate(mainLight.color);
    half crest = ridge * transmission;
    half veil = shoulder * (.14 + tilted * .28) + crest;
    body *= lerp(half3(1, 1, 1), waterTint, clearWater);
    half3 compA = body * grade + spec * lerp(grade, half3(1, 1, 1), clearWater);
    compA += half3(.012, .112, .085) * (crest + .72 * surfaceData.scattering.r) * sunColor;
    compA += half3(.016, .215, .144) * veil * clearWater * sunColor;
    compA += half3(.028,.205,.168) * surfaceData.scattering.g * (sunColor + .28 * GI);
    half3 compB = compA * saturate(1-surfaceData.foamMask) + surfaceData.foam;
    compB *= 1 - half3(.28, .23, .25) * _PirateSeaLook.y;
    compB += half3(.16, .08, .235) * _PirateSeaLook.z * (.12 + fresnelTerm + .24 * saturate(surfaceData.foamMask));
	// final
	half3 output = MixFog(compB, input.fogCoord);
    if (_BoatAttack_Lighting.w > .5)
    {
        PositionInputs atmosphere = (PositionInputs)0;
        atmosphere.positionWS = input.positionWS;
        atmosphere.positionNDC = screenUV;
        atmosphere.deviceDepth = TransformWorldToHClip(input.positionWS).z / TransformWorldToHClip(input.positionWS).w;
        atmosphere.linearDepth = -TransformWorldToView(input.positionWS).z;
        half3 fogColor, fogOpacity;
        EvaluateAtmosphericScattering(atmosphere, normalize(GetCameraPositionWS() - input.positionWS), fogColor, fogOpacity);
        output = compB * (1 - fogOpacity) + fogColor;
    }
			
	// Debug block
	#if defined(BOAT_ATTACK_WATER_DEBUG_DISPLAY)
	[branch] switch(_BoatAttack_Water_DebugPass)
	{
		case 0: // none
			return output;
		case 1: // normalWS
			return saturate(half4(input.normalWS.x, 0, input.normalWS.z, 1) * 10);
		case 2: // Reflection
			return reflection;
		case 3: // Refraction
			return refraction;
		case 4: // Specular
			return spec;
		case 5: // SSS
			return sss;
		case 6: // Shadow
			return volumeShadow.xxx;
		case 7: // Foam
			return surfaceData.foam.xxx * surfaceData.foamMask;
		case 8: // Foam Mask
			return surfaceData.foamMask.xxx;
		case 9: // buffer A
			return WaterBufferA(screenUV);
			//return input.waterBufferA.zzz;
		case 10: // buffer B
			return WaterBufferB(screenUV);
			//return input.waterBufferB.zzz;
		case 11: // eye depth
			float d = input.depth;
			return half3(frac(d), frac(d * 0.1), 0);
		case 12: // water depth texture
			float wd = WaterTextureDepth(screenUV);
			return half3(frac(wd), frac(wd * 0.1), 0);
		case 13: // fresnel
			return fresnelTerm.xxx;
		case 14: // mesh debug
			return MeshDebugView(input.positionWS);
	}
	#endif
	
    //return final
    return output;
}

half WaterNearFade(Varyings input, WaterInputData inputData)
{
    float3 camPos = GetCameraPositionWS();
    camPos.y = 0;
	half fade = saturate(inputData.depth.y * 20);
	half distanceFade = 1 - saturate((distance(input.positionWS.xz, camPos.xz) - (_BoatAttack_Water_DistanceBlend * 0.45f)) * 0.05);
    return min(fade, distanceFade);
}

///////////////////////////////////////////////////////////////////////////////
//               	   Vertex and Fragment functions                         //
///////////////////////////////////////////////////////////////////////////////

// Vertex: Used for Standard non-tessellated water
Varyings WaterVertex(Attributes v)
{
    Varyings o = (Varyings)0;
	UNITY_SETUP_INSTANCE_ID(v);
    UNITY_TRANSFER_INSTANCE_ID(v, o);
	UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

    o.uv.xy = v.texcoord; // geo uvs
    o.positionWS = TransformObjectToWorld(v.positionOS.xyz);

	BlendLods(o.positionWS, v.positionOS.xyz, v.texcoord);
	
	o = WaveVertexOperations(o);
    return o;
}

// Fragment for water


half4 WaterFragment(Varyings IN, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
{
	UNITY_SETUP_INSTANCE_ID(IN);
	ClipShipWaterInterior(IN.positionWS);
	float2 screenUV = IN.screenPosition.xy / IN.screenPosition.w; // screen UVs
	
    WaterInputData inputData;
    InitializeInputData(IN, inputData, screenUV);
	
    WaterSurfaceData surfaceData;
    InitializeSurfaceData(inputData, surfaceData, IN.additionalData);

    half4 output;
    bool underwater = _BoatAttack_CameraWater.w > .5 ? _BoatAttack_CameraWater.x > .5 : IS_FRONT_VFACE(face, false, true);
    half distanceFade = 1 - saturate((distance(IN.positionWS.xz, GetCameraPositionWS().xz) - (_BoatAttack_Water_DistanceBlend * .45)) * .05);
    output.a = underwater ? distanceFade : WaterNearFade(IN, inputData);
    output.rgb = WaterShading(inputData, surfaceData, IN.additionalData, screenUV, underwater);

	
    return output;
}

#endif // WATER_COMMON_INCLUDED
