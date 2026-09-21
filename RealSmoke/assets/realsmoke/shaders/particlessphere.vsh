#version 330 core
#extension GL_ARB_explicit_attrib_location: enable

layout (location = 0) in vec3 vertexPosition;		// Per vertex
layout (location = 1) in vec2 uvIn;					// Per vertex
layout (location = 2) in vec4 baseColor;			// Per vertex

layout (location = 3) in int renderFlags;			// Per instance
layout (location = 4) in vec3 particlePosition;		// Per instance
layout (location = 5) in vec3 scaleAndSeed;			// Per instance: x = diameter, y = noise seed, z = solid neighbour mask
layout (location = 6) in vec4 spinAxisAndAngle;		// Per instance: xyz = tumble axis, w = tumble angle
layout (location = 7) in vec4 rgbaLightIn;			// Per instance
layout (location = 8) in vec4 rgbaBlockIn;			// Per instance

uniform vec4 rgbaFogIn;
uniform vec3 rgbaAmbientIn;
uniform float fogMinIn;
uniform float fogDensityIn;
uniform mat4 projectionMatrix;
uniform mat4 modelViewMatrix;
uniform vec3 renderOriginInBlock;
uniform float immersionCutoffRatio;

out vec4 color;
out vec4 rgbaFog;
out float fogAmount;
out float noiseSeed;
out vec3 puffSurface;
out vec3 puffRay;
out vec3 cameraRay;
out vec3 puffPointInWorld;
flat out vec3 puffCellOrigin;
flat out int occlusionMask;
flat out vec3 puffCentreFromCamera;
flat out float puffRadius;
flat out float cameraProximityFade;
flat out float immersionAmount;

#include vertexflagbits.ash
#include shadowcoords.vsh
#include fogandlight.vsh
#include vertexwarp.vsh

// The instanced flag buffer is sized from the puff mesh's vertex count, not from the instance
// count, so a puff can read a flag word that was never written for it. Wind warping moves the
// geometry and glow feeds the OIT glow buffer; smoke wants neither, so those bits are cleared
// before anything reads them and a stale word can no longer tear a puff across the world.
const int FlagBitsSmokeMustNotRead = WindBitsMask | GlowLevelBitMask;

// A puff whose radius somehow reached zero would divide the camera distance into infinity, so the
// ratio is measured against a radius that can always be divided by.
const float SmallestDivisibleRadius = 0.0001;

// Measured in puff radii from the puff's centre. Nothing the fragment shader draws as a silhouette
// describes the puff once the camera is inside it: the front and back surfaces swap, the near plane
// slices triangles, and the chord is no longer the one being looked through. The puff is faded out
// before that happens rather than corrected for afterwards. A span this broad is far less
// noticeable while the camera moves than a tight one, at the cost of thinning puffs that are merely
// close.
const float InvisibleWithinRadii = 0.85;
const float FullyVisibleBeyondRadii = 1.25;

// Where the silhouette ends the immersion fog begins, so the two never draw the same puff at once
// and no radius leaves it undrawn.
const float FullyImmersedWithinRadii = 0.45;

// Far enough behind the near plane that every vertex of a puff drawing nothing is clipped away.
const float BehindNearPlane = -2.0;

// An immersed puff is a screen effect rather than a surface, so its geometry is flattened onto the
// near plane. The mesh's vertices, projected along the view axis, span a polygon inscribed in a
// disk of this radius; for the icosahedron that polygon is a hexagon whose own inradius is 0.79 of
// the disk, and subdividing only rounds it outwards. The screen's corners sit at a radius of
// sqrt(2), so 2.0 * 0.79 covers every pixel with room to spare.
const float ImmersionCoverRadius = 2.0;

// OpenGL's near plane in normalized device coordinates. Drawing the fog there keeps it in front of
// whatever the depth test is holding, so a wall an arm's length away cannot cut it away.
const float NearestDepth = -1.0;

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

// The mesh is a unit sphere, so the puff carries no orientation of its own. The basis exists only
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

// A direction only, leaving the camera towards the given pixel; the caller supplies the origin.
// The returned ray has a view depth of exactly one block, which lets the fragment shader turn a
// depth sample into a distance along the ray.
vec3 rayThroughPixel(vec2 devicePosition)
{
	vec3 viewRay = vec3(
		devicePosition.x / projectionMatrix[0][0],
		devicePosition.y / projectionMatrix[1][1],
		-1.0);

	return transpose(mat3(modelViewMatrix)) * viewRay;
}

void drawPuffSurface(int puffFlags, vec3 camera)
{
	mat3 tumble = tumbleBasis(spinAxisAndAngle.xyz, spinAxisAndAngle.w);
	vec4 worldPos = vec4(tumble * (vertexPosition * scaleAndSeed.x) + particlePosition, 1.0);

	worldPos = applyVertexWarping(puffFlags, worldPos);
	worldPos = applyGlobalWarping(worldPos);

	// Both the ray and the surface point are carried in the puff's own frame, where the sphere is
	// the unit sphere and the noise field is fixed.
	puffSurface = normalize(vertexPosition);
	puffRay = transpose(tumble) * normalize(worldPos.xyz - camera);
	cameraRay = worldPos.xyz - camera;
	puffPointInWorld = worldPos.xyz;

	vec4 cameraPos = modelViewMatrix * worldPos;
	gl_Position = projectionMatrix * cameraPos;

	color = baseColor * applyLight(rgbaAmbientIn, rgbaLightIn, puffFlags, cameraPos) * rgbaBlockIn;
	calcShadowMapCoords(modelViewMatrix, worldPos);
}

void drawImmersionCover(int puffFlags)
{
	vec2 devicePosition = normalize(vertexPosition).xy * ImmersionCoverRadius;

	puffSurface = vec3(0.0);
	puffRay = vec3(0.0);
	cameraRay = rayThroughPixel(devicePosition);

	// The camera is inside the puff, so the screen cover has no surface sitting in any one cell.
	// Reporting the puff's own cell leaves the clip with nothing to act on.
	puffPointInWorld = particlePosition;

	gl_Position = vec4(devicePosition, NearestDepth, 1.0);

	// The fog has no surface of its own to be lit or shadowed at, so it takes the lighting of the
	// puff it fills.
	vec4 centre = vec4(particlePosition, 1.0);
	color = baseColor * applyLight(rgbaAmbientIn, rgbaLightIn, puffFlags, modelViewMatrix * centre) * rgbaBlockIn;
	calcShadowMapCoords(modelViewMatrix, centre);
}

// Each immersed puff fills the whole screen with fog, so the frame can only afford a few of them.
// SphereParticleImmersion measures where that budget runs out and sends the ratio it runs out at;
// puffs past it draw nothing and leave their share of the extinction to the ones that remain.
float immersionWithinBudget(float cameraDistanceRatio)
{
	if (cameraDistanceRatio >= immersionCutoffRatio)
	{
		return 0.0;
	}

	return 1.0 - smoothstep(FullyImmersedWithinRadii, InvisibleWithinRadii, cameraDistanceRatio);
}

// A puff past the fog budget is also too close to draw a silhouette, so it has nothing to show at
// all. Clipping it away costs a vertex; leaving it to be discarded costs a screen full of fragments.
void drawNothing()
{
	puffSurface = vec3(0.0);
	puffRay = vec3(0.0);
	cameraRay = vec3(0.0);
	puffPointInWorld = vec3(0.0);
	color = vec4(0.0);

	gl_Position = vec4(0.0, 0.0, BehindNearPlane, 1.0);
}

void main()
{
	noiseSeed = scaleAndSeed.y;

	int puffFlags = renderFlags & ~FlagBitsSmokeMustNotRead;

	// Every vertex of an instance shares the centre and the radius, so how the puff is drawn is
	// settled once for the whole instance rather than interpolated across it.
	puffRadius = max(scaleAndSeed.x * 0.5, SmallestDivisibleRadius);

	occlusionMask = int(scaleAndSeed.z);
	puffCellOrigin = floor(particlePosition + renderOriginInBlock);

	vec3 camera = cameraPosition();
	puffCentreFromCamera = particlePosition - camera;

	float cameraDistanceRatio = length(puffCentreFromCamera) / puffRadius;
	cameraProximityFade = smoothstep(InvisibleWithinRadii, FullyVisibleBeyondRadii, cameraDistanceRatio);
	immersionAmount = immersionWithinBudget(cameraDistanceRatio);

	if (immersionAmount > 0.0)
	{
		drawImmersionCover(puffFlags);
	}
	else if (cameraProximityFade > 0.0)
	{
		drawPuffSurface(puffFlags, camera);
	}
	else
	{
		drawNothing();
	}

	color.a = rgbaBlockIn.a;

	fogAmount = getFogLevel(vec4(particlePosition, 0), fogMinIn, fogDensityIn);
	rgbaFog = rgbaFogIn;
}
