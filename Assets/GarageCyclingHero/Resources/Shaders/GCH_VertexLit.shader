// Light, tablet-friendly URP shader: vertex colour x texture x tint, wrapped Lambert from the main light,
// spherical-harmonics ambient and fog. GPU instancing for trees. No real-time shadows (kept cheap for the tablet).
// _DETAIL adds two photo detail tiles taken from the ride video (gravel, leaf litter, verge), blended by vertex alpha
// and faded out with distance so they never shimmer.
// The output goes through a cheap filmic curve, so the camera does not need HDR or post-processing.
Shader "GCH/VertexLit"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1,1,1,1)
        _Wrap ("Light wrap", Range(0,1)) = 0.35
        _Cutoff ("Alpha cutoff", Range(0,1)) = 0
        _Translucency ("Back-lit glow (leaves, needles)", Range(0,2)) = 0
        _DetailA ("Detail A (grey 0.5 = no change)", 2D) = "grey" {}
        _DetailB ("Detail B", 2D) = "grey" {}
        _DetailScale ("Detail tiles per metre (world XZ)", Float) = 0.5
        _DetailStrength ("Detail strength", Range(0,2)) = 1
        _DetailFade ("Detail fade distance (m)", Float) = 40
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile_local _ _DETAIL
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_DetailA); SAMPLER(sampler_DetailA);
            TEXTURE2D(_DetailB);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half _Wrap;
                half _Cutoff;
                half _Translucency;
                float _DetailScale;
                half _DetailStrength;
                float _DetailFade;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; half3 normalWS : TEXCOORD1;
                half2 fogDet : TEXCOORD2;     // x fog factor, y detail weight (1 near, 0 far)
                float2 duv : TEXCOORD3;
                half3 diffuse : TEXCOORD4;    // ambient + sun, per vertex
                half back : TEXCOORD5;        // sun shining through thin leaves toward the camera
            };

            Varyings vert (Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                half3 n = normalize(TransformObjectToWorldNormal(v.normalOS));
                o.normalWS = n;
                o.color = half4(SRGBToLinear(v.color.rgb), v.color.a);   // vertex colours are authored in sRGB
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.fogDet.x = ComputeFogFactor(p.positionCS.z);
                float dist = length(p.positionWS - GetCameraPositionWS());
                o.fogDet.y = saturate(1.6 - dist / _DetailFade);
                o.duv = p.positionWS.xz * _DetailScale;
                // ambient is per vertex (it hardly varies); the sun goes per pixel so two-sided cards light right
                o.diffuse = SampleSHVertex(n);
                half3 V = normalize(GetCameraPositionWS() - p.positionWS);
                half bl = saturate(dot(-V, GetMainLight().direction));
                o.back = bl * bl * bl * _Translucency;
                return o;
            }

            half3 Filmic(half3 x)
            {   // Narkowicz ACES fit with a little exposure: soft highlights, deeper shadows, no post pass needed
                x *= 1.7;
                return saturate((x * (2.51 * x + 0.03)) / (x * (2.43 * x + 0.59) + 0.14));
            }

            half4 frag (Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                half4 albedo = tex * half4(i.color.rgb, 1) * _BaseColor;
                clip(tex.a - _Cutoff);
            #ifdef _DETAIL
                half3 da = SAMPLE_TEXTURE2D(_DetailA, sampler_DetailA, i.duv).rgb;
                half3 db = SAMPLE_TEXTURE2D(_DetailB, sampler_DetailA, i.duv * 0.77).rgb;
                half3 d = lerp(db, da, i.color.a);   // vertex alpha picks the tile: 1 = A, 0 = B
                albedo.rgb *= lerp(1, d * 2, i.fogDet.y * _DetailStrength);
            #endif
                half3 n = normalize(i.normalWS) * (front || _Translucency > 0 ? 1 : -1);   // foliage cards carry rounded crown normals: never flip
                Light L = GetMainLight();
                half ndl = saturate((dot(n, L.direction) + _Wrap) / (1 + _Wrap));
                half3 col = albedo.rgb * (i.diffuse + L.color * (ndl + i.back));
                col = Filmic(col);
                col = MixFog(col, i.fogDet.x);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
