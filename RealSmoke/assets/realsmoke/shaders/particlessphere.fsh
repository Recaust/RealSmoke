#version 330 core
#extension GL_ARB_explicit_attrib_location: enable

in vec4 color;
in vec4 rgbaFog;
in float fogAmount;
in float glowLevel;
in float noiseSeed;
in vec3 puffSurface;
in vec3 puffRay;
in vec3 cameraRay;
in vec3 puffPointInWorld;
flat in vec3 puffCellOrigin;
flat in int occlusionMask;
flat in vec3 puffCentreFromCamera;
flat in float puffRadius;
flat in float cameraProximityFade;
flat in float immersionAmount;

uniform sampler2D depthTex;
uniform float softDepthRange;
uniform float noiseTime;
uniform vec3 renderOriginInBlock;
uniform float immersionCrowding;

// Mirrors SphereParticleOcclusion.BitFor. A puff's collision proxy stands in for its centre alone,
// so its surface overlaps the blocks around it and the depth buffer can only hide the part lying
// behind a wall, never the part emerging from the far side. The solid cells around the puff arrive
// as a bitmask and the surface is cut against them here, which reads the same from either side.
const int NoCell = -1;
const int FaceCellCount = 6;
const int SignsPerEdgePair = 4;
const int FurthestTrackedCell = 1;

const float SeedFieldSpacing = 37.0;
const float ShapeDriftRate = 4.0;
const float Extinction = 3.5;

const float FadeStartsAtDegrees = 50.0;
const float FullyTransparentAtDegrees = 60.0;

// How much of the light crossing one block of smoke is lost while the camera is inside a puff.
// The silhouette's extinction is measured across a chord of the unit sphere rather than in blocks,
// so the two cannot share a figure.
const float ImmersionExtinctionPerBlock = 1.9;

// A puff seen from within is never wholly clear, however thin its noise happens to be at the eye.
const float ImmersionThinnestDensity = 0.4;

// The fog covers the whole screen for every puff the camera is inside, so where the silhouette can
// afford octaves of noise this can afford one. Nothing is lost: a puff's interior varies over the
// puff's own width, not over the fine detail that gives its edge a shape.

const float ImmersionNoiseScale = 1.6;
const float ImmersionDriftRate = 0.25;

// As in getBrightnessFromShadowMap in fogandlight.fsh, whose result this reaches with one tap.
const float FarShadowDepthBias = 0.0009;
const float NearShadowDepthBias = 0.0005;
const float ShadowCascadeShare = 0.5;

#include fogandlight.fsh
#include underwatereffects.fsh
#include noise3d.ash
#include oit.fsh


float noise01(vec3 position)
{
	return 0.5 + 0.5 * gnoise(position);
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


bool insideSolidNeighbour()
{
	ivec3 cell = ivec3(round(
	floor(puffPointInWorld + renderOriginInBlock) -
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


// Produces smoothly changing coordinates. The independent movement on each
// axis changes the shape instead of merely scrolling the noise field.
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

	float warpA = gnoise(
	position * 1.13 +
	seedOffset * 0.17 +
	firstDrift
	);

	float warpB = gnoise(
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


void emit(vec4 shadedColor)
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
	glowLevel
	);
}


// The immersion cover carries one shadow coordinate for the whole screen, taken at the puff's
// centre, so the engine's filter would blur a single point with itself nine times per cascade for
// every pixel of every immersed puff. One tap reaches the same constant.
float shadowBrightnessAtPuffCentre()
{
	float brightness = 1.0;

#if SHADOWQUALITY > 0
	float litFar = shadowCoordsFar.w > 0.0
	? texture(shadowMapFar, vec3(shadowCoordsFar.xy, shadowCoordsFar.z - FarShadowDepthBias))
	: 0.0;

	brightness -= shadowIntensity * (1.0 - litFar) * shadowCoordsFar.w * ShadowCascadeShare;
#endif

#if SHADOWQUALITY > 1
	float litNear = shadowCoordsNear.w > 0.0
	? texture(shadowMapNear, vec3(shadowCoordsNear.xy, shadowCoordsNear.z - NearShadowDepthBias))
	: 0.0;

	brightness -= shadowIntensity * (1.0 - litNear) * shadowCoordsNear.w * ShadowCascadeShare;
#endif

#if SHADOWQUALITY > 0
	brightness = clamp(brightness + blockBrightness, 0.0, 1.0);
#endif

	return brightness;
}


// The cover sits on the near plane, where the murkiness test measures the water in front of a depth
// of zero and can only ever find none, so the underwater branch is left to the silhouette.
void emitImmersionFog(vec4 shadedColor)
{
	shadedColor.rgb *= shadowBrightnessAtPuffCentre();

	OIT(
	clamp(
	applyFog(shadedColor, fogAmount),
	vec4(0.0),
	vec4(1.0)
	),
	glowLevel
	);
}


// The two distances along the ray at which it crosses the puff's sphere. Both can be negative,
// which is what places the camera inside or past the puff rather than short of it.
vec2 crossingsOfPuff(vec3 originFromCentre, vec3 direction)
{
	float alongRay =
	dot(originFromCentre, direction);

	float discriminant =
	alongRay * alongRay -
	(
	dot(originFromCentre, originFromCentre) -
	puffRadius * puffRadius
	);

	if (discriminant <= 0.0)
	{
		return vec2(0.0);
	}

	float halfChord =
	sqrt(discriminant);

	return vec2(
	-alongRay - halfChord,
	-alongRay + halfChord
	);
}


// Seen from within, a puff has no silhouette to draw; what the eye is looking through is the
// smoke between it and whatever the pixel would otherwise have shown. That length is the part of
// the view ray lying inside the puff and in front of the scene, and Beer's law turns it into
// opacity, so the fog thins over a nearby wall and deepens down an open corridor.
void drawImmersionFog()
{
	// The ray leaves the camera with a view depth of exactly one block, so its length converts the
	// depth buffer's reading into a distance along the ray.
	float depthToRayLength =
	length(cameraRay);

	vec3 direction =
	cameraRay / depthToRayLength;

	// The ray leaves the eye, which the vertex stage has already measured the centre against, so
	// the origin in this frame is simply the centre negated.
	vec3 originFromCentre =
	-puffCentreFromCamera;

	vec2 crossings =
	crossingsOfPuff(originFromCentre, direction);

	float entry =
	max(crossings.x, 0.0);

	float exitPoint =
	min(
	crossings.y,
	sceneDepthInBlocks() * depthToRayLength
	);

	float pathLength =
	max(exitPoint - entry, 0.0);

	if (pathLength <= 0.0)
	{
		discard;
	}

	vec3 midpoint =
	(
	originFromCentre +
	direction * (entry + exitPoint) * 0.5
	) /
	puffRadius;

	vec3 drift = vec3(
	noiseTime * ImmersionDriftRate,
	-noiseTime * ImmersionDriftRate * 0.7,
	noiseTime * ImmersionDriftRate * 0.4
	);

	float density = mix(
	ImmersionThinnestDensity,
	1.0,
	noise01(
	midpoint * ImmersionNoiseScale +
	seedOffsetForPuff() +
	drift
	)
	);

	// The puffs the frame's fog budget cut still stood between the eye and the world, so the ones
	// that remain carry their extinction. Under Beer's law that is exact for identical layers.
	float opticalDepth =
	ImmersionExtinctionPerBlock *
	immersionCrowding *
	density *
	pathLength;

	vec4 shadedColor =
	color;

	shadedColor.a *=
	(
	1.0 -
	exp(-opticalDepth)
	) *
	immersionAmount;

	if (shadedColor.a <= 0.001)
	{
		discard;
	}

	emitImmersionFog(shadedColor);
}


void drawPuffSurface()
{
	if (cameraProximityFade <= 0.0001)
	{
		discard;
	}

	// The cut runs along the block's own face, and the block drawn there is opaque, so the flat
	// section this leaves behind is covered by the wall from every side it can be seen from.
	if (insideSolidNeighbour())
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

	// Broad billows control the overall silhouette.
	float largeShape = smokeNoise(
	shapePosition * 0.82 +
	seedOffset
	);

	// Independently moving detail breaks up the outer edge.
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
	);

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

	// Internal density evolves independently from the silhouette.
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

	float density =
	shapeMask *
	mix(
	0.24,
	1.0,
	internalStructure
	);

	// Analytical approximation of the viewing chord through a sphere. It
	// approaches zero toward the silhouette without performing ray marching.
	float chordThickness =
	viewFacing;

	float opticalDepth =
	Extinction *
	density *
	chordThickness;

	float opacity =
	(
	1.0 -
	exp(-opticalDepth)
	) *
	grazingFade;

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
	0.72,
	internalStructure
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

	vec4 shadedColor =
	color;

	shadedColor.rgb *= mix(
	lighting,
	1.0,
	glowFraction
	);

	shadedColor.a *=
	opacity;

	emit(shadedColor);
}


void main()
{
	// The transparent pass does not write depth, so without this rejection the
	// far side of the icosahedron can be blended through its near side.
	if (!gl_FrontFacing)
	{
		discard;
	}

	if (immersionAmount > 0.0)
	{
		drawImmersionFog();
	}
	else
	{
		drawPuffSurface();
	}
}
