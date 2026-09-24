#version 330 core
#extension GL_ARB_explicit_attrib_location: enable

// Mirrors SphereParticleImmersion.FadedPuffCapacity; ShaderSourceTest holds the two together.
const int MaxFadedPuffs = 32;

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
uniform int fadedPuffCount;
// xyz = centre measured from the player, w = radius.
uniform vec4[MaxFadedPuffs] fadedSpheres;
// rgb = colour, a = how much of the puff this pass draws in place of its faded silhouette.
uniform vec4[MaxFadedPuffs] fadedTints;

// As Extinction in particlessphere.fsh, over a chord measured in puff diameters, so a puff crossing
// from its silhouette to this pass keeps its opacity.
const float ExtinctionPerDiameter = 3.5;
// However thin the noise, a puff never opens clear holes.
const float ThinnestShare = 0.35;
const float RiseBlocksPerSecond = 0.4;
const float SparseNoise = 0.3;
const float DenseNoise = 0.7;
const float SmallestDistance = 0.0001;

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
	vec3 colourSum = vec3(0.0);

	for (int puff = 0; puff < min(fadedPuffCount, MaxFadedPuffs); puff++)
	{
		float puffDepth = opticalDepthThrough(fadedSpheres[puff], fadedTints[puff].a, eye, ray, sceneDistance);
		opticalDepth += puffDepth;
		colourSum += fadedTints[puff].rgb * puffDepth;
	}

	if (opticalDepth <= SmallestDistance) discard;

	float opacity = 1.0 - exp(-opticalDepth);
	outColor = vec4(colourSum / opticalDepth * lightAtEye, opacity);
	outGlow = vec4(0.0, 0.0, 0.0, opacity);
}


float noise01(vec3 position)
{
	return 0.5 + 0.5 * textureLod(smokeNoiseVolume, position / noiseVolumePeriod, 0.0).r;
}


float densityAt(vec3 fromPlayer)
{
	vec3 risen = noiseOrigin + fromPlayer - vec3(0.0, noiseTime * RiseBlocksPerSecond, 0.0);

	return mix(ThinnestShare, 1.0, smoothstep(SparseNoise, DenseNoise, noise01(risen * noiseScale)));
}


// The chord is cut short by the eye when the eye is inside the puff, and by the first solid surface
// when the puff runs into terrain.
float opticalDepthThrough(vec4 sphere, float drawnShare, vec3 eye, vec3 ray, float sceneDistance)
{
	vec3 toCentre = sphere.xyz - eye;
	float alongRay = dot(toCentre, ray);
	float halfChordSquared = sphere.w * sphere.w - (dot(toCentre, toCentre) - alongRay * alongRay);
	if (halfChordSquared <= 0.0) return 0.0;

	float halfChord = sqrt(halfChordSquared);
	float entry = max(alongRay - halfChord, 0.0);
	float exit = min(alongRay + halfChord, sceneDistance);
	if (exit <= entry) return 0.0;

	float chordInDiameters = (exit - entry) / (2.0 * sphere.w);
	float density = densityAt(eye + ray * (0.5 * (entry + exit)));

	return ExtinctionPerDiameter * density * chordInDiameters * drawnShare;
}
