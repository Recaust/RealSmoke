#version 330 core
#extension GL_ARB_explicit_attrib_location: enable

in vec4 color;
flat in vec4 highlightColor;
in vec4 rgbaFog;
in float fogAmount;
in float glowLevel;
in float noiseSeed;
in vec3 puffSurface;
in vec3 puffRay;
in vec3 puffPointInWorld;
in vec3 puffPointInView;
flat in vec4 puffCenterAndRadiusInView;
flat in vec3 puffCellOrigin;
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

// Mirrors SphereParticleOcclusion.BitFor. A puff's collision proxy stands in for its center alone,
// so its surface overlaps the blocks around it and the depth buffer can only hide the part lying
// behind a wall, never the part emerging from the far side. The solid cells around the puff arrive
// as a bitmask and the surface is cut against them here, which reads the same from either side.
const int NoCell = -1;
const int FaceCellCount = 6;
const int SignsPerEdgePair = 4;
const int FurthestTrackedCell = 1;

const float SeedFieldSpacing = 37.0;
const float ShapeDriftRate = 4.0;
const float MinimumInteriorOpacityMultiplier = 0.7;
const float MaximumInteriorOpacityMultiplier = 1.2;

// Steam condenses and tar thins where a plume mixes with the air around it, so the pale matter is
// laid into the puff's wispy, low-density edges and the soot keeps to its dense core. The core is a
// fixed size and the soot share sets only how dark it is: a core that shrank with the soot share
// left a small dark spot in a pale puff, which reads as an eye rather than smoke.
const float PaleFromWispiness = 0.55;
const float PaleFromRim = 0.35;
const float PaleFromEdgeDetail = 0.3;
const float SootCoreWispinessLimit = 0.6;
const float SootCoreEdgeSoftness = 0.2;
const float NoPaleShare = 0.004;
const float AllPaleShare = 0.996;

// Tar and steam scatter, so they catch the light on top.
const float PaleTopHighlight = 0.22;

// Soot has crisp lobes and dark creases; pale matter has softer internal structure.
const float SootEdgeSharpening = 0.45;
const float SootStructureFrom = 0.40;
const float SootStructureTo = 0.60;
const float SootCreaseShade = 0.55;
const float PaleCreaseShade = 0.72;

const float FadeStartsAtDegrees = 50.0;
const float FullyTransparentAtDegrees = 60.0;

#include fogandlight.fsh
#include underwatereffects.fsh
#include oit.fsh


// SmokeNoiseVolume bakes the field once into a tiling texture, so a read here costs one filtered
// fetch instead of hashing eight lattice corners. Level 0 is named explicitly because the callers
// run after a discard, where the derivatives an implicit level needs are undefined.
float smokeGradientNoise(vec3 position)
{
	return textureLod(smokeNoiseVolume, position / noiseVolumePeriod, 0.0).r;
}


float noise01(vec3 position)
{
	return 0.5 + 0.5 * smokeGradientNoise(position);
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
	puffCellOrigin
	));

	int bit = occlusionBitFor(cell);

	return bit != NoCell &&
	(occlusionMask & (1 << bit)) != 0;
}


float smokeNoise(vec3 position)
{
	float result =
	0.57 * noise01(position);

	result +=
	0.29 *
	noise01(
	position * 2.03 +
	vec3(17.1, 31.7, 11.3)
	);

	result +=
	0.14 *
	noise01(
	position * 4.11 +
	vec3(43.7, 13.9, 29.1)
	);

	return result;
}


vec3 seedOffsetForPuff()
{
	return vec3(
	noiseSeed * SeedFieldSpacing,
	noiseSeed * 71.0 + 19.0,
	noiseSeed * 113.0 + 43.0
	);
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
	max(softDepthRange, 0.0001),
	0.0,
	1.0
	);
}


// The independent movement on each axis changes the shape instead of merely
// scrolling the noise field.
vec3 warpedSmokePosition(
vec3 position,
vec3 seedOffset
) {
	float time =
	noiseTime * ShapeDriftRate;

	vec3 firstDrift = vec3(
	time * 0.17,
	-time * 0.31,
	time * 0.11
	);

	vec3 secondDrift = vec3(
	-time * 0.13,
	time * 0.19,
	-time * 0.23
	);

	float warpA = smokeGradientNoise(
	position * 1.13 +
	seedOffset * 0.17 +
	firstDrift
	);

	float warpB = smokeGradientNoise(
	position * 0.91 +
	seedOffset * 0.31 +
	vec3(19.7, 41.3, 7.1) +
	secondDrift
	);

	return position +
	vec3(
	warpA,
	warpB,
	warpA - warpB
	) *
	0.27;
}


float paleMask(float internalStructure, float normalizedRadius, float edgeDetail)
{
	float paleShare = highlightColor.a;

	if (paleShare <= NoPaleShare)
	{
		return 0.0;
	}

	if (paleShare >= AllPaleShare)
	{
		return 1.0;
	}

	float wispiness =
	(1.0 - internalStructure) * PaleFromWispiness +
	normalizedRadius * PaleFromRim +
	(edgeDetail - 0.5) * PaleFromEdgeDetail;

	float sootCore = 1.0 - smoothstep(
	SootCoreWispinessLimit - SootCoreEdgeSoftness,
	SootCoreWispinessLimit + SootCoreEdgeSoftness,
	wispiness
	);

	// Squaring the soot share outside the core keeps the rim paler than the core at every mix while
	// still letting pure soot read dark throughout.
	float sootShare = 1.0 - paleShare;

	return 1.0 - sootShare * mix(sootShare, 1.0, sootCore);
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


void drawPuffSurface()
{
	if (cameraProximityFade <= 0.0001)
	{
		discard;
	}

	if (squareSmokeParticles != 0)
	{
		if (puffCenterAndRadiusInView.z >= -SmallestSquareDivisor
			|| puffPointInView.z >= -SmallestSquareDivisor
			|| puffCenterAndRadiusInView.w <= SmallestSquareDivisor)
		{
			discard;
		}

		vec3 squarePointInView = puffPointInView
			* (puffCenterAndRadiusInView.z / puffPointInView.z);
		vec2 squarePosition = (squarePointInView.xy - puffCenterAndRadiusInView.xy)
			/ puffCenterAndRadiusInView.w;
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
			color.a * cameraProximityFade);
		emit(squareColor, squareClipPosition.z);
		return;
	}

	if (insideSolidNeighbor(puffPointInWorld))
	{
		discard;
	}

	vec3 surface =
	normalize(puffSurface);

	vec3 ray =
	normalize(puffRay);

	// Smooth radial facing rather than the flat normal of an icosahedron face.
	// gl_FrontFacing has already distinguished the near and far surfaces, so
	// abs() is safe here and avoids depending on puffRay's sign convention.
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

	if (grazingFade <= 0.0001)
	{
		discard;
	}

	// Project the radial coordinate onto the plane perpendicular to the
	// viewing ray, giving a view-facing coordinate system without UVs.
	vec3 projectedPosition =
	surface -
	ray * dot(surface, ray);

	float radialDistance =
	length(projectedPosition);

	vec3 seedOffset =
	seedOffsetForPuff();

	vec3 shapePosition =
	warpedSmokePosition(
	projectedPosition * 1.55,
	seedOffset
	);

	float largeShape = smokeNoise(
	shapePosition * 0.82 +
	seedOffset
	);

	float edgeDetail = noise01(
	shapePosition * 3.10 +
	seedOffset * 0.47 +
	vec3(
	noiseTime * 0.07,
	-noiseTime * 0.12,
	noiseTime * 0.09
	)
	);

	float boundaryRadius =
	0.40 +
	largeShape * 0.48 +
	edgeDetail * 0.20;

	boundaryRadius =
	clamp(boundaryRadius, 0.48, 0.95);

	float edgeWidth = mix(
	0.07,
	0.17,
	noise01(
	shapePosition * 2.40 +
	vec3(7.3, 29.1, 53.7)
	)
	) * mix(SootEdgeSharpening, 1.0, highlightColor.a);

	float shapeMask =
	1.0 -
	smoothstep(
	boundaryRadius - edgeWidth,
	boundaryRadius,
	radialDistance
	);

	if (shapeMask <= 0.0001)
	{
		discard;
	}

	float internalNoise = smokeNoise(
	shapePosition * 1.85 +
	seedOffset * 0.23 +
	vec3(31.9, 5.7, 17.3)
	);

	float normalizedRadius =
	radialDistance /
	max(boundaryRadius, 0.001);

	float centralCohesion =
	(
	1.0 -
	clamp(normalizedRadius, 0.0, 1.0)
	) *
	0.18;

	float internalStructure = smoothstep(
	0.26,
	0.76,
	internalNoise + centralCohesion
	);

	float pale = paleMask(internalStructure, normalizedRadius, edgeDetail);

	float sootStructure = smoothstep(
	SootStructureFrom,
	SootStructureTo,
	internalNoise + centralCohesion
	);

	float structure = mix(sootStructure, internalStructure, pale);

	float opacity = shapeMask * grazingFade * mix(
	MinimumInteriorOpacityMultiplier,
	MaximumInteriorOpacityMultiplier,
	structure
	);

	opacity *=
	cameraProximityFade;

	opacity *=
	softEdgeAgainstTerrain();

	if (opacity <= 0.001)
	{
		discard;
	}

	// Procedural lighting avoids exposing the carrier's flat face normals.
	float verticalLight = mix(
	0.66,
	1.04,
	smoothstep(
	-0.75,
	0.75,
	projectedPosition.y +
	(largeShape - 0.5) * 0.30
	)
	);

	float densityShade = mix(
	1.07,
	mix(SootCreaseShade, PaleCreaseShade, pale),
	structure
	);

	float lighting = clamp(
	verticalLight * densityShade,
	0.45,
	1.08
	);

	float glowFraction = clamp(
	glowLevel / 255.0,
	0.0,
	1.0
	);

	vec4 shadedColor = vec4(
	mix(color.rgb, highlightColor.rgb, pale),
	color.a
	);

	float paleLighting = lighting *
	(1.0 + PaleTopHighlight * smoothstep(0.0, 0.8, projectedPosition.y));

	shadedColor.rgb *= mix(
	mix(lighting, paleLighting, pale),
	1.0,
	glowFraction
	);

	shadedColor.a *=
	opacity;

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

	drawPuffSurface();
}
