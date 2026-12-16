// Shows the compute output (1080 x 1920 linear HDR, three rows) on a full-screen quad.
// Exposure + simple filmic curve, 3 px divider lines between the rows. No other post effects.
Shader "GameTech/P206 Show"
{
    Properties { _MainTex ("Tex", 2D) = "black" {} _RefTex ("Ref", 2D) = "black" {} _Exposure ("Exposure", Float) = 1 }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            ZWrite On Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); TEXTURE2D(_RefTex); SAMPLER(sampler_point_clamp); SAMPLER(sampler_linear_clamp);
            float _Exposure;
            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            V vert(A i) { V o; o.pos = TransformObjectToHClip(i.pos.xyz); o.uv = i.uv; return o; }
            float3 Filmic(float3 x)   // ACES fit (Narkowicz)
            {
                return saturate((x * (2.51 * x + 0.03)) / (x * (2.43 * x + 0.59) + 0.14));
            }
            half4 frag(V i) : SV_Target
            {
                float3 c = SAMPLE_TEXTURE2D(_MainTex, sampler_point_clamp, i.uv).rgb;
                float px = i.uv.x * 1080.0, py = i.uv.y * 1920.0;
                // reference inset (all 1,000 bulbs), bottom-right of the ReSTIR row: 324 x 192 px with a 2 px frame
                float2 q = float2(px - (1080.0 - 14.0 - 324.0), py - 14.0);
                if (q.x >= -2 && q.x < 326 && q.y >= -2 && q.y < 194)
                    c = (q.x < 0 || q.x >= 324 || q.y < 0 || q.y >= 192) ? float3(1, 1, 1) / _Exposure * 0.9 : SAMPLE_TEXTURE2D(_RefTex, sampler_linear_clamp, q / float2(324, 192)).rgb;
                c = Filmic(max(c, 0) * _Exposure);
                if (abs(py - 640.0) < 1.5 || abs(py - 1280.0) < 1.5) c = float3(0.9, 0.9, 0.92);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
