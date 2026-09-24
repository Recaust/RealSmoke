#version 330 core
#extension GL_ARB_explicit_attrib_location: enable

layout (location = 0) in vec3 vertexPosition;

out vec2 screenUv;

void main()
{
	screenUv = vertexPosition.xy * 0.5 + 0.5;
	gl_Position = vec4(vertexPosition.xy, 0.0, 1.0);
}
