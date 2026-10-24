#version 330 core
#extension GL_ARB_explicit_attrib_location: enable

// Mirrors SphereParticleImmersion.FadedParticleCapacity; ShaderSourceTest holds the two together.
const int MaxFadedParticles = 32;

in vec2 screenUv;

layout(location = 0) out vec4 outColor;
layout(location = 1) out vec4 outGlow;

uniform sampler2D depthTex;
uniform sampler3D smokeNoiseVolume;
uniform float noiseVolumePeriod;
uniform mat4 inverseProjection;
uniform mat4 inverseView;
uniform vec3 noiseOrigin;
uniform float noiseScale;
uniform float noiseTime;
uniform vec3 lightAtEye;
uniform int fadedParticleCount;
// xyz = center measured from the player, w = radius.
uniform vec4[MaxFadedParticles] fadedSpheres;
// rgb = color, a = how much of the particle this pass draws in place of its faded silhouette.
uniform vec4[MaxFadedParticles] fadedTints;

// As Extinction in particlessphere.fsh, over a chord measured in particle diameters, so a particle crossing
// from its silhouette to this pass keeps its opacity.
const float ExtinctionPerDiameter = 3.5;
// However thin the noise, a particle never opens clear holes.
const float ThinnestShare = 0.35;
const float RiseBlocksPerSecond = 0.4;
const float SparseNoise = 0.3;
const float DenseNoise = 0.7;
const float SmallestDistance = 0.0001;
// Shares of the sphere radius between which the particle's own silhouette ends in particlessphere.fsh,
// so a particle handed over to this pass keeps its outline instead of swelling into a perfect circle.
const float ParticleEdgeStartsAt = 0.45;
const float ParticleEdgeEndsAt = 0.95;
const float EdgeNoiseReach = 0.4;
const float LobesAcrossParticle = 1.3;

float opticalDepthThrough(vec4 sphere, float drawnShare, vec3 eye, vec3 ray, float sceneDistance);


void main()
{
	float depth = texture(depthTex, screenUv).r;
	vec4 viewPoint = inverseProjection * vec4(screenUv * 2.0 - 1.0, depth * 2.0 - 1.0, 1.0);
	vec3 scenePoint = (inverseView * vec4(viewPoint.xyz / viewPoint.w, 1.0)).xyz;
	vec3 eye = (inverseView * vec4(0.0, 0.0, 0.0, 1.0)).xyz;

	vec3 toScene = scenePoint - eye;
	float sceneDistance = length(toScene);
	vec3 ray = toScene / max(sceneDistance, SmallestDistance);

	float opticalDepth = 0.0;
	vec3 colorSum = vec3(0.0);

	for (int particle = 0; particle < min(fadedParticleCount, MaxFadedParticles); particle++)
	{
		float particleDepth = opticalDepthThrough(fadedSpheres[particle], fadedTints[particle].a, eye, ray, sceneDistance);
		opticalDepth += particleDepth;
		colorSum += fadedTints[particle].rgb * particleDepth;
	}

	if (opticalDepth <= SmallestDistance) discard;

	float opacity = 1.0 - exp(-opticalDepth);
	outColor = vec4(colorSum / opticalDepth * lightAtEye, opacity);
	outGlow = vec4(0.0, 0.0, 0.0, opacity);
}


float noise01(vec3 position)
{
	return 0.5 + 0.5 * textureLod(smokeNoiseVolume, position / noiseVolumePeriod, 0.0).r;
}


// Sampled at the particle's own scale, so its outline breaks into lobes. The anchor is the particle's world
// position at the world noise scale, so it stays seamless when noiseOrigin wraps by one period.
float particleNoise(vec4 sphere, vec3 point)
{
	vec3 local = (point - sphere.xyz) / sphere.w;
	vec3 anchor = (noiseOrigin + sphere.xyz - vec3(0.0, noiseTime * RiseBlocksPerSecond, 0.0)) * noiseScale;

	return noise01(local * LobesAcrossParticle + anchor);
}


// The chord is cut short by the eye when the eye is inside the particle, and by the first solid surface
// when the particle runs into terrain.
float opticalDepthThrough(vec4 sphere, float drawnShare, vec3 eye, vec3 ray, float sceneDistance)
{
	vec3 toCenter = sphere.xyz - eye;
	float alongRay = dot(toCenter, ray);
	float impactSquared = max(dot(toCenter, toCenter) - alongRay * alongRay, 0.0);
	float halfChordSquared = sphere.w * sphere.w - impactSquared;
	if (halfChordSquared <= 0.0) return 0.0;

	float impactShare = sqrt(impactSquared) / sphere.w;
	if (impactShare >= ParticleEdgeEndsAt + EdgeNoiseReach * 0.5) return 0.0;

	float halfChord = sqrt(halfChordSquared);
	float entry = max(alongRay - halfChord, 0.0);
	float exit = min(alongRay + halfChord, sceneDistance);
	if (exit <= entry) return 0.0;

	float chordInDiameters = (exit - entry) / (2.0 * sphere.w);
	float lobeNoise = particleNoise(sphere, eye + ray * (0.5 * (entry + exit)));
	float silhouette = 1.0 - smoothstep(ParticleEdgeStartsAt, ParticleEdgeEndsAt, impactShare + (lobeNoise - 0.5) * EdgeNoiseReach);
	float density = mix(ThinnestShare, 1.0, smoothstep(SparseNoise, DenseNoise, lobeNoise));

	return ExtinctionPerDiameter * density * chordInDiameters * drawnShare * silhouette;
}
