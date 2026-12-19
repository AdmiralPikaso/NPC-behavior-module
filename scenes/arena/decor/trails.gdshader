shader_type spatial;

uniform sampler2D soil : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D paving : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D paving_normal : hint_normal, repeat_enable, filter_linear_mipmap_anisotropic;

void fragment() {
 vec2 uv = UV * 11.0;
 vec3 earth = texture(soil, UV * 12.0).rgb * COLOR.rgb;
 vec3 stones = texture(paving, uv).rgb;
 float wear = texture(soil, UV * 6.0).r;
 float path = smoothstep(0.35, 0.9, COLOR.a + wear * 0.32);
 ALBEDO = mix(earth, stones * vec3(0.66, 0.56, 0.43), path);
 NORMAL_MAP = texture(paving_normal, uv).rgb;
 NORMAL_MAP_DEPTH = path * 0.85;
 ROUGHNESS = 0.94;
}
