#version 330 core
#extension GL_ARB_explicit_attrib_location: enable

layout (location = 0) in vec3 ribbonVertex;		// Per vertex: x = edge (-1 or 1), y = share of the way up the wisp
layout (location = 1) in vec3 wispBase;			// Per instance: relative to the player
layout (location = 2) in vec4 wispShape;		// Per instance: x = height, y = width, z = seed, w = strength
layout (location = 3) in vec4 rgbaLightIn;		// Per instance

uniform vec4 rgbaFogIn;
uniform vec3 rgbaAmbientIn;
uniform float fogMinIn;
uniform float fogDensityIn;
uniform mat4 projectionMatrix;
uniform mat4 modelViewMatrix;
uniform float noiseTime;
// Set from SmokeWisps, whose tests hold the bends wider than the ribbon so its inner edge never folds.
uniform float swayAmplitude;
uniform float swayWavelengths;
uniform float secondarySwayShare;
uniform float secondarySwayRatio;
uniform float depthSwayRatio;
uniform float widenTowardTip;

out vec4 color;
out vec4 rgbaFog;
out float fogAmount;
out vec2 wispCoordinates;
out vec3 wispPointInWisp;
flat out float wispSeed;
flat out float wispStrength;

#include vertexflagbits.ash
#include shadowcoords.vsh
#include fogandlight.vsh

const vec3 WispTint = vec3(0.78, 0.78, 0.8);
const float SwaySpeed = 0.7;
const float SecondaryPhaseRatio = 3.0;
const float DepthPhaseRatio = 2.0;
const float TangentStep = 0.02;
const float Tau = 6.2831853;
const float SmallestDivisibleLength = 0.0001;
const float CameraRightBias = 0.1;

// Read back out of the view matrix, as in particlessphere.vsh: the render origin is the player,
// not the eye, so the ribbon must face the eye's own position.
vec3 cameraPosition()
{
	mat3 worldFromView = transpose(mat3(modelViewMatrix));
	return -worldFromView * modelViewMatrix[3].xyz;
}

// The sway grows with height, so every wisp stays rooted in its fire while its tip wanders.
vec3 centreLine(float along, float height, float seed)
{
	float phase = seed * Tau;
	float travelling = along * swayWavelengths * Tau - noiseTime * SwaySpeed;
	float reach = swayAmplitude * height * along * along;
	float x = sin(travelling + phase) + secondarySwayShare * sin(travelling * secondarySwayRatio + phase * SecondaryPhaseRatio);
	float z = cos(travelling * depthSwayRatio + phase * DepthPhaseRatio);
	return wispBase + vec3(x * reach, along * height, z * reach);
}

void main()
{
	float along = ribbonVertex.y;
	float height = wispShape.x;
	float seed = wispShape.z;

	vec3 centre = centreLine(along, height, seed);
	vec3 tangent = centreLine(min(along + TangentStep, 1.0), height, seed) - centreLine(max(along - TangentStep, 0.0), height, seed);
	vec3 toEye = normalize(cameraPosition() - centre);
	vec3 cameraRight = transpose(mat3(modelViewMatrix))[0];
	// Seen along its own length a ribbon has no side to widen towards, and the cross product
	// swings through zero; the bias carries it through on the camera's right instead of a twist.
	vec3 across = cross(normalize(tangent), toEye) + cameraRight * CameraRightBias;
	across /= max(length(across), SmallestDivisibleLength);

	float halfWidth = 0.5 * wispShape.y * (1.0 + widenTowardTip * along);
	vec4 worldPos = vec4(centre + across * ribbonVertex.x * halfWidth, 1.0);

	vec4 cameraPos = modelViewMatrix * worldPos;
	gl_Position = projectionMatrix * cameraPos;

	color = vec4(WispTint, 1.0) * applyLight(rgbaAmbientIn, rgbaLightIn, 0, cameraPos);
	calcShadowMapCoords(modelViewMatrix, worldPos);

	wispCoordinates = ribbonVertex.xy;
	// Positions here are relative to the player, so a noise field read at one would slide through
	// the wisp as the player walks. The wisp's own frame moves only with its sway, and its width
	// lies along a fixed axis there so turning the view does not stir it either.
	wispPointInWisp = centre - wispBase + vec3(ribbonVertex.x * halfWidth, 0.0, 0.0);
	wispSeed = seed;
	wispStrength = wispShape.w;

	fogAmount = getFogLevel(worldPos, fogMinIn, fogDensityIn);
	rgbaFog = rgbaFogIn;
}
