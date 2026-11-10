#version 330 core
#extension GL_ARB_explicit_attrib_location: enable

in vec4 color;
flat in vec4 highlightColor;
in vec4 rgbaFog;
in float fogAmount;
in float glowLevel;
in float noiseSeed;
flat in float contentLayer;
in vec3 particleSurface;
in vec3 particleRay;
in vec3 particlePointInWorld;
in vec3 particlePointInView;
flat in vec4 particleCenterAndRadiusInView;
flat in vec3 particleCellOrigin;
flat in vec3 worldUpInParticle;
flat in int occlusionMask;
flat in float cameraProximityFade;

uniform sampler2D depthTex;
uniform float softDepthRange;
uniform float noiseTime;
uniform vec3 renderOriginInBlock;
uniform sampler3D smokeNoiseVolume;
uniform float noiseVolumePeriod;
uniform int squareSmokeParticles;
uniform mat4 modelViewMatrix;
uniform mat4 projectionMatrix;

const float SquareHalfWidthInRadii = 0.5;
const float SmallestSquareDivisor = 0.0001;
// Matches particlesquad.fsh: alpha ramps to zero across the outer tenth of the quad's UV span.
const float VanillaQuadEdgeInset = 0.1;

// Mirrors SphereParticleOcclusion.BitFor. A particle's collision proxy stands in for its center alone,
// so its surface overlaps the blocks around it and the depth buffer can only hide the part lying
// behind a wall, never the part emerging from the far side. The solid cells around the particle arrive
// as a bitmask and the surface is cut against them here, which reads the same from either side.
const int NoCell = -1;
const int FaceCellCount = 6;
const int SignsPerEdgePair = 4;
const int FurthestTrackedCell = 1;

const vec3 SeedFieldSpacing = vec3(37.0, 71.0, 113.0);
const vec3 SeedFieldOffset = vec3(0.0, 19.0, 43.0);
// The particle surface spans two units, so a shape frequency of 2.2 puts several noise cells across
// it.
const float ShapeFrequency = 2.2;
// Baked per-content tuning: x = soot, y = tar, z = steam.
const vec3 ContentStructureScale = vec3(0.2, 0.5, 0.75);
const vec3 ContentContrast = vec3(0.05, 0.2, 0.15);
const vec3 ContentNoiseSpeed = vec3(10.0, 1.0, 1.0);
const vec2 WarpFrequencies = vec2(1.13, 0.91);
const vec2 WarpSeedShares = vec2(0.17, 0.31);
const vec3 SecondWarpOffset = vec3(19.7, 41.3, 7.1);
const float MediumFrequency = 1.8;
const vec3 MediumOffset = vec3(17.1, 31.7, 11.3);
const vec3 MediumDrift = vec3(0.12, -0.20, 0.07);
const float InteriorRippleLightStrength = 0.54;
const float DensityFrom = 0.30;
const float DensityTo = 0.70;
const float BaseBoundaryRadius = 0.72;
const float BoundaryLobeReach = 0.25;
const float SootEdgeWidth = 0.25;
const float PaleEdgeWidth = 0.20;
const float FullyFeatheredRadiusBlocks = 0.20;
const float RimFeatheredRadiusBlocks = 0.55;
const float MinimumInteriorOpacityMultiplier = 0.35;
const float CenterOpacityMultiplierFloor = 1.0;
const float CenterProtectionRadiusShare = 1.0;
const float MaximumInteriorOpacityMultiplier = 1.2;
const float LightSampleDistance = 0.01;
const float DensityLightStrength = 4.0;
const float AmbientBillowLight = 0.9;
const float SootDensityShade = 1.0;
const float PaleDensityShade = 0.21;
const float MinimumBillowLight = 0.0;
const float MaximumBillowLight = 1.0;
const float InvisibleCoverage = 0.0001;
const float InvisibleOpacity = 0.001;
const float MinimumSoftDepthRange = 0.0001;
const float MaximumGlowLevel = 255.0;

// Square mode retains its flat tint independently of the billow lighting.
const float SootCreaseShade = 0.55;
const float PaleCreaseShade = 0.72;

const float FadeStartsAtDegrees = 50.0;
const float FullyTransparentAtDegrees = 60.0;

#include fogandlight.fsh
#include underwatereffects.fsh
#include oit.fsh


// SmokeNoiseVolume bakes one field per smoke content into the texture's channels, so a read here
// costs one filtered fetch instead of hashing eight lattice corners. Level 0 is named explicitly
// because the callers run after a discard, where the derivatives an implicit level needs are
// undefined.
float smokeGradientNoise(vec3 position, vec3 layerWeights)
{
	return dot(textureLod(smokeNoiseVolume, position / noiseVolumePeriod, 0.0).rgb, layerWeights);
}


float noise01(vec3 position, vec3 layerWeights)
{
	return 0.5 + 0.5 * smokeGradientNoise(position, layerWeights);
}


// Mirrors SmokeNoiseLayer: red is soot, green tar and blue steam.
vec3 contentLayerWeights()
{
	if (contentLayer < 0.5) return vec3(1.0, 0.0, 0.0);
	if (contentLayer < 1.5) return vec3(0.0, 1.0, 0.0);
	return vec3(0.0, 0.0, 1.0);
}


int occlusionBitFor(ivec3 cell)
{
	ivec3 reach = abs(cell);

	if (max(max(reach.x, reach.y), reach.z) > FurthestTrackedCell)
	{
		return NoCell;
	}

	int axesCrossed = reach.x + reach.y + reach.z;

	if (axesCrossed == 1)
	{
		int axis = cell.x != 0 ? 0 : (cell.y != 0 ? 1 : 2);
		int towardsPositive = (cell.x + cell.y + cell.z) > 0 ? 1 : 0;

		return axis * 2 + towardsPositive;
	}

	if (axesCrossed == 2)
	{
		int pair = cell.z == 0 ? 0 : (cell.y == 0 ? 1 : 2);
		int first = pair == 2 ? cell.y : cell.x;
		int second = pair == 0 ? cell.y : cell.z;

		return FaceCellCount + pair * SignsPerEdgePair + (first > 0 ? 2 : 0) + (second > 0 ? 1 : 0);
	}

	return NoCell;
}


bool insideSolidNeighbor(vec3 pointInWorld)
{
	ivec3 cell = ivec3(round(
	floor(pointInWorld + renderOriginInBlock) -
	particleCellOrigin
	));

	int bit = occlusionBitFor(cell);

	return bit != NoCell &&
	(occlusionMask & (1 << bit)) != 0;
}


float sceneDepthInBlocks()
{
	vec2 depthUv =
	gl_FragCoord.xy / frameSize;

	return
	linearDepth(texture(depthTex, depthUv).x) *
	zFar;
}


float softEdgeAgainstTerrain()
{
	float ownDistance =
	linearDepth(gl_FragCoord.z) *
	zFar;

	return clamp(
	(sceneDepthInBlocks() - ownDistance) /
	max(softDepthRange, MinimumSoftDepthRange),
	0.0,
	1.0
	);
}


vec3 warpedSmokePosition(vec3 position, vec3 seedOffset, vec3 layerWeights)
{
	float warpA = smokeGradientNoise(position * WarpFrequencies.x
		+ seedOffset * WarpSeedShares.x, layerWeights);
	float warpB = smokeGradientNoise(position * WarpFrequencies.y
		+ seedOffset * WarpSeedShares.y + SecondWarpOffset, layerWeights);
	return position + vec3(warpA, warpB, warpA - warpB);
}


void emit(vec4 shadedColor, float oitDepth)
{
	vec4 outColor;

	float murkiness =
	getUnderwaterMurkiness();

	if (murkiness > 0.0)
	{
		outColor =
		applyFogAndShadow(
		shadedColor,
		0.0
		);

		outColor.rgb =
		applyUnderwaterEffects(
		outColor.rgb,
		murkiness
		);
	}
	else
	{
		outColor =
		applyFogAndShadow(
		shadedColor,
		fogAmount
		);
	}

	OIT(
	clamp(
	outColor,
	vec4(0.0),
	vec4(1.0)
	),
	glowLevel,
	oitDepth
	);
}


// Measuring the overshoot as a length rounds the corners off the same way vanilla's does.
float vanillaQuadEdgeFade(vec2 squarePosition)
{
	vec2 squareUv = squarePosition / (2.0 * SquareHalfWidthInRadii) + 0.5;
	vec2 beyondInset = max(max(vec2(0.0), VanillaQuadEdgeInset - squareUv),
		squareUv - (1.0 - VanillaQuadEdgeInset));
	return clamp(1.0 - length(beyondInset) / VanillaQuadEdgeInset, 0.0, 1.0);
}


void drawParticleSurface()
{
	if (cameraProximityFade <= InvisibleCoverage)
	{
		discard;
	}

	if (squareSmokeParticles != 0)
	{
		if (particleCenterAndRadiusInView.z >= -SmallestSquareDivisor
			|| particlePointInView.z >= -SmallestSquareDivisor
			|| particleCenterAndRadiusInView.w <= SmallestSquareDivisor)
		{
			discard;
		}

		vec3 squarePointInView = particlePointInView
			* (particleCenterAndRadiusInView.z / particlePointInView.z);
		vec2 squarePosition = (squarePointInView.xy - particleCenterAndRadiusInView.xy)
			/ particleCenterAndRadiusInView.w;
		if (max(abs(squarePosition.x), abs(squarePosition.y)) > SquareHalfWidthInRadii)
		{
			discard;
		}

		vec3 squarePointInWorld = transpose(mat3(modelViewMatrix))
			* (squarePointInView - modelViewMatrix[3].xyz);
		if (insideSolidNeighbor(squarePointInWorld))
		{
			discard;
		}

		vec4 squareClipPosition = projectionMatrix * vec4(squarePointInView, 1.0);
		float squareDepth = squareClipPosition.z / squareClipPosition.w * 0.5 + 0.5;
		if (squareDepth < 0.0 || squareDepth > 1.0)
		{
			discard;
		}
		gl_FragDepth = squareDepth;

		vec4 squareColor = vec4(mix(color.rgb, highlightColor.rgb, highlightColor.a)
			* mix(SootCreaseShade, PaleCreaseShade, highlightColor.a),
			color.a * cameraProximityFade * vanillaQuadEdgeFade(squarePosition));
		emit(squareColor, squareClipPosition.z);
		return;
	}

	if (insideSolidNeighbor(particlePointInWorld))
	{
		discard;
	}

	vec3 surface =
	normalize(particleSurface);

	vec3 ray =
	normalize(particleRay);

	// Smooth radial facing rather than the flat normal of an icosahedron face.
	// gl_FrontFacing has already distinguished the near and far surfaces, so
	// abs() is safe here and avoids depending on particleRay's sign convention.
	float viewFacing = clamp(
	abs(dot(surface, ray)),
	0.0,
	1.0
	);

	// Fade away before the rasterized icosahedron reaches its polygonal edge.
	float grazingFade = smoothstep(
	cos(radians(FullyTransparentAtDegrees)),
	cos(radians(FadeStartsAtDegrees)),
	viewFacing
	);

	if (grazingFade <= InvisibleCoverage)
	{
		discard;
	}

	float terrainFade = softEdgeAgainstTerrain();
	float coverage = grazingFade * cameraProximityFade * terrainFade;
	if (coverage <= InvisibleCoverage)
	{
		discard;
	}

	vec3 projectedPosition = surface - ray * dot(surface, ray);
	float radialDistance = length(projectedPosition);
	vec3 layerWeights = contentLayerWeights();
	float structureScale = dot(ContentStructureScale, layerWeights);
	float contrast = dot(ContentContrast, layerWeights);
	float noiseSpeed = dot(ContentNoiseSpeed, layerWeights);
	vec3 seedOffset = (noiseSeed * SeedFieldSpacing + SeedFieldOffset) * structureScale;
	vec3 densityPosition = warpedSmokePosition(surface * (ShapeFrequency * structureScale), seedOffset,
		layerWeights) + seedOffset;
	float broadDensity = 0.5 + (noise01(densityPosition, layerWeights) - 0.5) * contrast;
	float mediumDensity = 0.5 + (noise01(densityPosition * MediumFrequency
		+ (MediumOffset + noiseTime * MediumDrift * noiseSpeed) * structureScale, layerWeights) - 0.5) * contrast;
	float density = smoothstep(DensityFrom, DensityTo, mediumDensity);

	// Only broad noise displaces the boundary to avoid pointed notches.
	float boundaryRadius = BaseBoundaryRadius + BoundaryLobeReach * (broadDensity - 0.5);
	float edgeWidth = mix(SootEdgeWidth, PaleEdgeWidth, highlightColor.a);
	float rimFeatherShare = smoothstep(FullyFeatheredRadiusBlocks, RimFeatheredRadiusBlocks,
		particleCenterAndRadiusInView.w);
	float fadeStart = mix(0.0, boundaryRadius - edgeWidth, rimFeatherShare);
	float featherPosition = clamp((radialDistance - fadeStart) / (boundaryRadius - fadeStart), 0.0, 1.0);
	float smallParticleFade = featherPosition * featherPosition * featherPosition
		* (featherPosition * (6.0 * featherPosition - 15.0) + 10.0);
	float shapeMask = 1.0 - mix(smallParticleFade, smoothstep(0.0, 1.0, featherPosition), rimFeatherShare);
	float interiorOpacity = mix(MinimumInteriorOpacityMultiplier, MaximumInteriorOpacityMultiplier, density);
	float centerProtection = 1.0 - smoothstep(0.0, CenterProtectionRadiusShare, radialDistance / boundaryRadius);
	interiorOpacity = mix(interiorOpacity, max(CenterOpacityMultiplierFloor, interiorOpacity), centerProtection);
	float opacity = coverage * shapeMask * interiorOpacity;
	if (opacity <= InvisibleOpacity)
	{
		discard;
	}

	float pale = highlightColor.a;

	float densityAbove = 0.5 + (noise01(densityPosition
		+ worldUpInParticle * (LightSampleDistance * structureScale), layerWeights) - 0.5) * contrast;
	float lighting = clamp(AmbientBillowLight + (broadDensity - densityAbove) * DensityLightStrength
		+ (mediumDensity - broadDensity) * InteriorRippleLightStrength
		- density * mix(SootDensityShade, PaleDensityShade, pale), MinimumBillowLight, MaximumBillowLight);
	float glowFraction = clamp(glowLevel / MaximumGlowLevel, 0.0, 1.0);
	vec4 shadedColor = vec4(mix(color.rgb, highlightColor.rgb, pale)
		* mix(lighting, 1.0, glowFraction), color.a * opacity);

	emit(shadedColor, (gl_FragCoord.z * 2.0 - 1.0) / gl_FragCoord.w);
}


void main()
{
	// A shader that writes depth must also assign it on the sphere path.
	gl_FragDepth = gl_FragCoord.z;

	// The transparent pass does not write depth, so without this rejection the
	// far side of the icosahedron can be blended through its near side.
	if (!gl_FrontFacing)
	{
		discard;
	}

	drawParticleSurface();
}
