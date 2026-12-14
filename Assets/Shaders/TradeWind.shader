Shader "PirateSlop/TradeWind"
{
    Properties { _MainTex ("Cloud lighting", 2D) = "black" {} }
    SubShader
    {
        Tags { "Queue" = "Transparent-1" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha, Zero One
            Cull Off ZWrite Off ZTest LEqual
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _Weather, _Sunward;
            CBUFFER_END
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 dir : TEXCOORD1;
                float2 scale : TEXCOORD2;
            };
            Varyings Vert(float3 position : POSITION, float2 uv : TEXCOORD0, float2 scale : TEXCOORD1)
            {
                Varyings o;
                float phase = _Weather.x * .00068;
                float st, ct; sincos(phase, st, ct);
                float2 xz = float2(position.x * ct + position.z * st, position.z * ct - position.x * st);
                xz -= _WorldSpaceCameraPos.xz * .38;
                xz += float2(530,250) * sin(phase * 2 + scale.y) * scale.x;
                o.dir = float3(xz.x, position.y, xz.y);
                o.pos = mul(UNITY_MATRIX_P, float4(mul((float3x3)UNITY_MATRIX_V, o.dir), 1));
                o.pos.z = UNITY_RAW_FAR_CLIP_VALUE * o.pos.w;
                o.uv = uv;
                o.scale = scale;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float3 dir = normalize(i.dir);
                float2 local = frac(i.uv * 4);
                float2 edge = min(local, 1-local);
                float rim = smoothstep(.001,.036,min(edge.x,edge.y));
                float2 uv = i.uv + rim * .00095 * sin(i.uv.yx * 131 + i.scale.y + _Weather.x * float2(.11,.08));
                half4 shape = SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,uv);
                half nearBank = i.scale.x;
                half sun = saturate(dot(dir,_Sunward.xyz));
                half warm = smoothstep(.19,.62,_Weather.y);
                half night = smoothstep(.56,.92,_Weather.y);
                half cover = _Weather.z;
                half lum = smoothstep(.10,.94,shape.r * .88 + shape.g * .19);
                half3 shade = lerp(half3(.245,.35,.535),half3(.21,.125,.18),warm);
                half3 top = lerp(half3(1.31,1.235,1.065),half3(1.36,.52,.245),warm);
                half3 cloud = lerp(shade, top, lum);
                cloud += shape.b * (.13 + .78 * pow(sun, 5)) * half3(1,.84,.57);
                cloud = lerp(cloud,half3(.65,.798,.91), (1-nearBank)*.27*(1-warm));
                cloud = lerp(cloud,half3(.054,.078,.115) + lum * .28,cover);
                cloud = lerp(cloud, half3(.004,.008,.018) + lum * half3(.018,.026,.046),night);
                cloud += _Weather.w * half3(.21,.175,.42);
                half alpha = lerp(smoothstep(.15,.83,shape.a),shape.a,nearBank);
                alpha *= rim * smoothstep(.005,.062,dir.y) * lerp(.69,.94,nearBank);
                alpha *= (1 - smoothstep(.35,.99,cover)) * (1 - .52 * night);
                return half4(cloud, alpha);
            }
            ENDHLSL
        }
    }
}
