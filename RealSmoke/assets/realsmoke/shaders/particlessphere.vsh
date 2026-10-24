#version 330 core
#extension GL_ARB_explicit_attrib_location: enable

layout (location = 0) in vec3 vertexPosition;		// Per vertex
layout (location = 1) in vec2 uvIn;					// Per vertex
layout (location = 2) in vec4 baseColor;			// Per vertex

layout (location = 3) in int renderFlags;			// Per instance
layout (location = 4) in vec3 particlePosition;		// Per instance
layout (location = 5) in vec4 scaleSeedAndContent;	// Per instance: x = diameter, y = noise seed, z = solid neighbor mask, w = content layer
layout (location = 6) in vec4 spinAxisAndAngle;		// Per instance: xyz = tumble axis, w = tumble angle
layout (location = 7) in vec4 rgbaLightIn;			// Per instance
layout (location = 8) in vec4 rgbaBlockIn;			// Per instance
layout (location = 9) in vec4 rgbaHighlightIn;		// Per instance: rgb = pale tar and steam color, a = its share of the particle

uniform vec4 rgbaFogIn;
uniform vec3 rgbaAmbientIn;
uniform float fogMinIn;
uniform float fogDensityIn;
uniform mat4 projectionMatrix;
uniform mat4 modelViewMatrix;
uniform vec3 renderOriginInBlock;
// Measured in particle radii from the particle's center; set from SphereParticleImmersion, which explains
// the span and measures the smoke the fade removes so SmokeImmersionRenderer can draw it instead.
uniform float invisibleWithinRadii;
uniform float fullyVisibleBeyondRadii;
// Blocks from the eye beyond which the smoke SmokeImmersionRenderer draws around it hides a particle.
uniform float particlesHiddenBeyondBlocks;

out vec4 color;
flat out vec4 highlightColor;
out vec4 rgbaFog;
out float fogAmount;
out float noiseSeed;
flat out float contentLayer;
out vec3 particleSurface;
out vec3 particleRay;
out vec3 particlePointInWorld;
out vec3 particlePointInView;
flat out vec4 particleCenterAndRadiusInView;
flat out vec3 particleCellOrigin;
flat out vec3 worldUpInParticle;
flat out int occlusionMask;
flat out float cameraProximityFade;

#include vertexflagbits.ash
#include shadowcoords.vsh
#include fogandlight.vsh
#include vertexwarp.vsh

// The instanced flag buffer is sized from the particle mesh's vertex count, not from the instance
// count, so a particle can read a flag word that was never written for it. Wind warping moves the
// geometry and glow feeds the OIT glow buffer; smoke wants neither, so those bits are cleared
// before anything reads them and a stale word can no longer tear a particle across the world.
const int FlagBitsSmokeMustNotRead = WindBitsMask | GlowLevelBitMask;

// A particle whose radius somehow reached zero would divide the camera distance into infinity, so the
// ratio is measured against a radius that can always be divided by.
const float SmallestDivisibleRadius = 0.0001;

// Particles thin out over the last stretch before the immersion smoke hides them, so none pops.
const float HiddenFadeStartsAtShare = 0.7;

// Far enough behind the near plane that every vertex of a particle drawing nothing is clipped away.
const float BehindNearPlane = -2.0;

// Instance positions are relative to the player, not to the camera: CameraMatrixOrigin puts the
// player at the origin and carries the camera's own displacement from it (the third person
// distance, the eye height, the view bob) inside the matrix. Every ray and distance below starts
// at the eye rather than at that origin, so the displacement is read back out here. The view matrix
// is a rotation and a translation with no scale, so the rotation's transpose inverts it.
vec3 cameraPosition()
{
	mat3 worldFromView = transpose(mat3(modelViewMatrix));
	return -worldFromView * modelViewMatrix[3].xyz;
}

// The mesh is a unit sphere, so the particle carries no orientation of its own. The basis exists only
// to give the noise field something to tumble with; a helper that is never parallel to the axis
// keeps the cross products well conditioned when the axis happens to point straight up.
mat3 tumbleBasis(vec3 axis, float angle)
{
	vec3 forward = normalize(axis);
	vec3 helper = abs(forward.y) > 0.99 ? vec3(1.0, 0.0, 0.0) : vec3(0.0, 1.0, 0.0);
	vec3 right = normalize(cross(helper, forward));
	mat3 frame = mat3(right, forward, cross(forward, right));

	float s = sin(angle);
	float c = cos(angle);
	mat3 spin = mat3(c, 0.0, s, 0.0, 1.0, 0.0, -s, 0.0, c);

	return frame * spin;
}

void drawParticleSurface(int particleFlags, vec3 camera)
{
	mat3 tumble = tumbleBasis(spinAxisAndAngle.xyz, spinAxisAndAngle.w);
	vec4 worldPos = vec4(tumble * (vertexPosition * scaleSeedAndContent.x) + particlePosition, 1.0);

	worldPos = applyVertexWarping(particleFlags, worldPos);
	worldPos = applyGlobalWarping(worldPos);

	// Both the ray and the surface point are carried in the particle's own frame, where the sphere is
	// the unit sphere and the noise field is fixed.
	particleSurface = normalize(vertexPosition);
	worldUpInParticle = transpose(tumble) * vec3(0.0, 1.0, 0.0);
	particleRay = transpose(tumble) * normalize(worldPos.xyz - camera);
	particlePointInWorld = worldPos.xyz;

	vec4 cameraPos = modelViewMatrix * worldPos;
	particlePointInView = cameraPos.xyz;
	gl_Position = projectionMatrix * cameraPos;

	vec4 light = baseColor * applyLight(rgbaAmbientIn, rgbaLightIn, particleFlags, cameraPos);
	color = light * rgbaBlockIn;
	highlightColor = vec4(light.rgb * rgbaHighlightIn.rgb, rgbaHighlightIn.a);
	calcShadowMapCoords(modelViewMatrix, worldPos);
}

// A particle the eye is inside is left to the world fog SphereParticleSystem applies. Clipping it away
// costs a vertex; leaving it to be discarded costs a screen full of fragments.
void drawNothing()
{
	particleSurface = vec3(0.0);
	worldUpInParticle = vec3(0.0, 1.0, 0.0);
	particleRay = vec3(0.0);
	particlePointInWorld = vec3(0.0);
	particlePointInView = vec3(0.0);
	color = vec4(0.0);
	highlightColor = vec4(0.0);

	gl_Position = vec4(0.0, 0.0, BehindNearPlane, 1.0);
}

void main()
{
	noiseSeed = scaleSeedAndContent.y;
	contentLayer = scaleSeedAndContent.w;

	int particleFlags = renderFlags & ~FlagBitsSmokeMustNotRead;

	// Every vertex of an instance shares the center and the radius, so how the particle is drawn is
	// settled once for the whole instance rather than interpolated across it.
	float particleRadius = max(scaleSeedAndContent.x * 0.5, SmallestDivisibleRadius);
	particleCenterAndRadiusInView = vec4((modelViewMatrix * vec4(particlePosition, 1.0)).xyz, particleRadius);

	occlusionMask = int(scaleSeedAndContent.z);
	particleCellOrigin = floor(particlePosition + renderOriginInBlock);

	vec3 camera = cameraPosition();
	float cameraDistance = length(particlePosition - camera);
	float nearestSurfaceDistance = max(cameraDistance - particleRadius, 0.0);
	float hiddenByImmersion = smoothstep(particlesHiddenBeyondBlocks * HiddenFadeStartsAtShare,
		particlesHiddenBeyondBlocks, nearestSurfaceDistance);

	cameraProximityFade = smoothstep(invisibleWithinRadii, fullyVisibleBeyondRadii, cameraDistance / particleRadius)
		* (1.0 - hiddenByImmersion);
	if (cameraProximityFade > 0.0)
	{
		drawParticleSurface(particleFlags, camera);
	}
	else
	{
		drawNothing();
	}

	color.a = rgbaBlockIn.a;

	fogAmount = getFogLevel(vec4(particlePosition, 0), fogMinIn, fogDensityIn);
	rgbaFog = rgbaFogIn;
}
