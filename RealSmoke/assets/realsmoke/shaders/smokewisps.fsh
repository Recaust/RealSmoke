#version 330 core
#extension GL_ARB_explicit_attrib_location: enable

in vec4 color;
in vec4 rgbaFog;
in float fogAmount;
in float glowLevel;
in vec2 wispCoordinates;
in vec3 wispPointInWisp;
flat in float wispSeed;
flat in float wispStrength;

uniform float noiseTime;
uniform sampler3D smokeNoiseVolume;
uniform float noiseVolumePeriod;

const float PeakOpacity = 0.42;
const float FadeInShare = 0.12;
const float EdgeSoftness = 1.6;
const float TipFadePower = 1.5;
const float NoiseFeaturesPerBlock = 2.5;
const float RiseSpeed = 0.8;
const float SeedFieldSpacing = 37.0;
const float BreakupFrom = 0.3;
const float BreakupTo = 0.75;
const float InvisibleAlpha = 0.002;

#include fogandlight.fsh
#include underwatereffects.fsh
#include oit.fsh

// Read at level 0 for the same reason as particlessphere.fsh: fragments discard before this.
float noise01(vec3 point)
{
	return 0.5 + 0.5 * textureLod(smokeNoiseVolume, point / noiseVolumePeriod, 0.0).r;
}

void main()
{
	float along = wispCoordinates.y;
	float edge = 1.0 - pow(abs(wispCoordinates.x), EdgeSoftness);
	float lengthFade = smoothstep(0.0, FadeInShare, along) * pow(1.0 - along, TipFadePower);

	vec3 streaming = wispPointInWisp * NoiseFeaturesPerBlock
		- vec3(0.0, noiseTime * RiseSpeed * NoiseFeaturesPerBlock, 0.0)
		+ vec3(wispSeed * SeedFieldSpacing);
	float breakup = smoothstep(BreakupFrom, BreakupTo, noise01(streaming));

	float alpha = PeakOpacity * wispStrength * edge * lengthFade * breakup;
	if (alpha <= InvisibleAlpha) discard;

	vec4 outColor;
	float murkiness = getUnderwaterMurkiness();
	if (murkiness > 0.0)
	{
		outColor = applyFogAndShadow(vec4(color.rgb, alpha), 0.0);
		outColor.rgb = applyUnderwaterEffects(outColor.rgb, murkiness);
	}
	else
	{
		outColor = applyFogAndShadow(vec4(color.rgb, alpha), fogAmount);
	}

	OIT(clamp(outColor, vec4(0.0), vec4(1.0)), glowLevel);
}
