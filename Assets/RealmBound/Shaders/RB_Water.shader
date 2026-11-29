// RealmBound water: animated ripples, depth-free shore tint, fresnel sky reflection, sun glints. Transparent.
Shader "RealmBound/Water"
{
    Properties
    {
        _Shallow ("Shallow", Color) = (0.32, 0.72, 0.78, 0.78)
        _Deep ("Deep", Color) = (0.08, 0.30, 0.48, 0.92)
        _Sky ("Sky reflection", Color) = (0.75, 0.88, 1, 1)
        _WaveScale ("Wave scale", Float) = 0.18
        _WaveSpeed ("Wave speed", Float) = 0.6
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Water"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Shallow; float4 _Deep; float4 _Sky; float _WaveScale; float _WaveSpeed;
            CBUFFER_END
            struct A { float4 positionOS : POSITION; float4 color : COLOR; };
            struct V { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float4 color : COLOR; float fog : TEXCOORD1; };

            float wave(float2 p, float t)
            {
                return sin(p.x * 0.35 + t * 1.3) * 0.5 + sin(p.y * 0.27 - t * 1.1) * 0.5 + sin((p.x + p.y) * 0.6 + t * 2.1) * 0.25;
            }

            V vert (A i)
            {
                V o;
                float3 ws = TransformObjectToWorld(i.positionOS.xyz);
                float t = _Time.y * _WaveSpeed;
                ws.y += wave(ws.xz, t) * _WaveScale;
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                o.color = i.color;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag (V i) : SV_Target
            {
                float t = _Time.y * _WaveSpeed;
                float e = 0.5;
                float hx = wave(i.positionWS.xz + float2(e, 0), t) - wave(i.positionWS.xz - float2(e, 0), t);
                float hz = wave(i.positionWS.xz + float2(0, e), t) - wave(i.positionWS.xz - float2(0, e), t);
                float3 n = normalize(float3(-hx * 0.6, 1, -hz * 0.6));
                Light l = GetMainLight();
                float3 v = normalize(GetWorldSpaceViewDir(i.positionWS));
                float fres = pow(1 - saturate(dot(n, v)), 4);
                float depth = saturate(i.color.r);   // vertex red channel = depth factor baked by the world builder
                float4 baseCol = lerp(_Shallow, _Deep, depth);
                float3 h = normalize(l.direction + v);
                float spec = pow(saturate(dot(n, h)), 120) * 1.5;
                float3 col = baseCol.rgb * (SampleSH(n) * 0.6 + l.color * 0.55) + _Sky.rgb * fres * 0.45 + spec * l.color;
                float foam = saturate(1 - depth * 6) * (0.5 + 0.5 * sin(i.positionWS.x * 2 + i.positionWS.z * 1.7 + _Time.y * 2));
                col = lerp(col, float3(0.95, 0.97, 1), foam * 0.25);
                col = MixFog(col, i.fog);
                return half4(col, saturate(baseCol.a + fres * 0.2));
            }
            ENDHLSL
        }
    }
}
