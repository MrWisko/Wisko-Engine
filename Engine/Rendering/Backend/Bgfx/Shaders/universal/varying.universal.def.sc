vec3 v_worldPos : TEXCOORD0 = vec3(0.0, 0.0, 0.0);
vec3 v_normal   : NORMAL    = vec3(0.0, 0.0, 1.0);
vec4 v_tangent  : TANGENT   = vec4(1.0, 0.0, 0.0, 1.0);
vec2 v_uv       : TEXCOORD1 = vec2(0.0, 0.0);
vec4 v_color    : COLOR0    = vec4(1.0, 1.0, 1.0, 1.0);
vec2 v_corner   : TEXCOORD2 = vec2(0.0, 0.0);
vec2 v_texcoord : TEXCOORD3 = vec2(0.0, 0.0);
float v_alpha   : TEXCOORD4 = 1.0;

vec3 a_position  : POSITION;
vec3 a_normal    : NORMAL;
vec2 a_texcoord0 : TEXCOORD0;
vec4 a_tangent   : TANGENT;
vec4 a_color0    : COLOR0;
vec4 a_indices   : BLENDINDICES;
vec4 a_weight    : BLENDWEIGHT;
