Shader "PirateSlop/TradeWind"
{
    Properties
    {
        _MainTex ("Erosion noise", 2D) = "gray" {}
        [HideInInspector] _CloudBuffer ("Cloud light", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "Queue" = "Transparent-1" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "StormHorizon.hlsl"
        TEXTURE2D(_MainTex);
        SAMPLER(sampler_MainTex);
        TEXTURE2D(_CloudBuffer);
        SAMPLER(sampler_CloudBuffer);
        TEXTURE2D(_CloudMask);
        SAMPLER(sampler_CloudMask);
        TEXTURE2D(_CloudShade);
        SAMPLER(sampler_CloudShade);
        CBUFFER_START(UnityPerMaterial)
            float4x4 _ToSun;
            float4 _ShadowAnchor, _Atmosphere;
            float4 _Weather, _Sunward, _CloudEye;
            float4x4 _CloudProjection, _CloudInverse;
            float4 _CloudPixel;
            float4 _FrontCircle;
        CBUFFER_END
        float3 WindPosition(float3 position, float3 normal, float4 shape, out float3 n)
        {
            float3 p = mul((float3x3)unity_ObjectToWorld,position);
            n = mul((float3x3)unity_ObjectToWorld,normal);
            float time = _Weather.x;
            float phase = shape.b*6.2831853;
            float s,c;
            sincos(time*(.00036+.00022*shape.b),s,c);
            float2x2 turn = float2x2(c,s,-s,c);
            p.xz = mul(turn,p.xz);
            n.xz = mul(turn,n.xz);
            float breath = sin(dot(p,float3(.0019,.0031,.0013)) + phase + time*.082);
            float billow = sin(dot(p,float3(.0051,.0024,-.0046)) + time*.126 + phase);
            p += n * (breath*62 + billow*29) * shape.a;
            p.y += breath * 64 * shape.r;
            p.xz += float2(680,290) * sin(phase + time*.0038);
            return p;
        }
        ENDHLSL
        Pass
        {
            Name "SkyComposite"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha, Zero One
            Cull Off ZWrite Off ZTest LEqual
            HLSLPROGRAM
            #pragma vertex SkyVertex
            #pragma target 3.5
            #pragma fragment SkyFragment
            struct SkyPixel
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 ray : TEXCOORD1;
            };
            SkyPixel SkyVertex(float3 vertex : POSITION)
            {
                SkyPixel o;
                o.position = float4(vertex.xy, UNITY_RAW_FAR_CLIP_VALUE, 1);
                o.position.y *= _ProjectionParams.x;
                o.uv = vertex.xy * .5 + .5;
                #if UNITY_UV_STARTS_AT_TOP
                    o.uv.y = 1 - o.uv.y;
                #endif
                o.ray = mul(_CloudInverse, float4(vertex.xy, .5, 1)).xyz;
                return o;
            }
            half4 LightSample(float2 uv)
            {
                return SAMPLE_TEXTURE2D(_CloudBuffer, sampler_CloudBuffer, uv);
            }
            half4 SkyFragment(SkyPixel i) : SV_Target
            {
                float3 ray = normalize(i.ray);
                clip(ray.y-.002);
                float horizontal = max(.0001,length(ray.xz));
                float2 eye = _CloudEye.xz - _FrontCircle.xy;
                float2 direction = ray.xz / horizontal;
                float cloudRange = StormHorizonRange(eye, direction, _FrontCircle.z);
                float2 field = ray.xz / (1 + ray.y);
                float2 drift = _Weather.x * float2(.0016, .00073);
                half3 noise = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, field * 3.2 - drift).rgb - .5;
                half2 detail = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, field.yx * 9.1 - drift.yx * 2.4).gr - .5;
                float2 stepUV = _CloudPixel.xy;
                float2 uv = i.uv + (noise.rg * 13 + detail * 4) * stepUV * smoothstep(.01,.21,ray.y);
                float2 d = stepUV * 1.24;
                half4 center = LightSample(uv);
                half4 bank = center * .36 + .16 * (LightSample(uv+d) + LightSample(uv-d) +
                    LightSample(uv+float2(d.x,-d.y)) + LightSample(uv+float2(-d.x,d.y)));

                half3 channels = bank.rgb / max(.004,bank.a);
                half sun = saturate(dot(ray,_Sunward.xyz));
                half warm = _Weather.y;
                half night = _Sunward.w;
                half cover = _Weather.z;
                half farBank = channels.b;
                half lum = saturate(channels.r + (noise.b*.073 + noise.r*.087 + detail.r*.046) * (1-.7*farBank));
                half3 base = lerp(half3(.215,.314,.475),half3(.20,.117,.19),warm);
                half3 pearl = lerp(half3(.675,.77,.88),half3(.76,.415,.314),warm);
                half3 lit = lerp(half3(1.15,1.115,1.04),half3(1.31,.735,.405),warm);
                half3 cloud = lerp(base, pearl, smoothstep(.02,.66,lum));
                cloud = lerp(cloud, lit, smoothstep(.49,1,lum));
                half fringe = saturate(channels.g + (1 - bank.a)*.54);
                half sunGlow = sun * sun;
                sunGlow *= sunGlow;
                cloud += fringe * (.075 + .66*sunGlow*sunGlow) * half3(1,.83,.57);
                half haze = saturate(.44*farBank + .22*(1-smoothstep(.03,.25,ray.y)));
                cloud = lerp(cloud,lerp(half3(.63,.77,.94),half3(.93,.54,.39),warm),haze);
                cloud = lerp(cloud,half3(.054,.078,.115) + lum * .28,cover);
                cloud = lerp(cloud, half3(.004,.008,.018) + lum * half3(.018,.026,.046),night);
                cloud += _Weather.w * half3(.21,.175,.42);
                float lead = min(185, _FrontCircle.z * .16);
                float altitude = max(1, 675 + _FrontCircle.w - _CloudEye.y);
                float2 canopy = eye * ray.y + ray.xz * altitude;
                float clearance = (_FrontCircle.z - lead) * ray.y - length(canopy);
                float weatherEdge = clearance + 245 * noise.r + 85 * detail.g;
                float softness = min(820, _FrontCircle.z * .69);
                half backdrop = _FrontCircle.z > 0 ? 1 - smoothstep(0, softness, weatherEdge) : 0;
                half close = lerp(1 - smoothstep(550, 4700, cloudRange), 1, smoothstep(.28, .74, ray.y));
                half shade = _FrontCircle.z > 0 ? (1 - smoothstep(-.72 * softness, 1.15 * softness, weatherEdge)) * (.19 + .78 * close) : 0;
                half alpha = (1 - backdrop) * smoothstep(.01,.99,bank.a) * (.98 - .29*farBank);
                alpha *= smoothstep(.002,.047,ray.y) * (1 - smoothstep(.35,.99,cover)) * (1 - .52 * night);
                half air = (1 - night) * (1 - cover);
                half seaMist = (1 - smoothstep(.006,.137,ray.y)) * _Atmosphere.y * .21 * air;
                half shaft = 0;
                if (sun > .54 && _Atmosphere.x > .005)
                {
                    float2 origin = .5 + mul((float3x3)_ToSun,_CloudEye.xyz).xy * _ShadowAnchor.w;
                    float2 stride = mul((float3x3)_ToSun,ray).xy * _ShadowAnchor.w;
                    half beam = 0;
                    for (int j=1; j<=4; j++)
                        beam += SAMPLE_TEXTURE2D_LOD(_CloudShade,sampler_CloudShade,origin+stride*(j*630),0).r;
                    half gap = smoothstep(.72,.99,beam*.25);
                    shaft = smoothstep(.54,.975,sun) * (.026 + .082*gap) * _Atmosphere.x;
                }
                half3 scatter = lerp(half3(.57,.737,.88),half3(.98,.624,.37),warm);
                half3 sunlight = lerp(half3(1.34,1.205,.913),half3(1.63,.69,.32),warm);
                half veil = seaMist + shaft;
                half coverage = alpha + veil*(1-alpha);
                half3 combined = cloud*alpha + (seaMist*scatter + shaft*sunlight)*(1-alpha);
                half3 twilight = lerp(half3(.112,.165,.261),half3(.009,.015,.045),close);
                twilight *= (1 - .93 * night) * (1 + .32 * noise.g);
                twilight += _Weather.w * half3(.15,.125,.31);
                combined = lerp(combined, twilight, shade);
                coverage = lerp(coverage, 1, shade);
                return half4(combined/max(coverage,.0001),coverage);
            }
            ENDHLSL
        }
        Pass
        {
            Name "CloudVolume"
            Tags { "LightMode" = "TradeWindVolume" }
            Cull Back ZWrite On ZTest LEqual
            HLSLPROGRAM
            #pragma vertex BankVertex
            #pragma fragment BankFragment
            struct BankPixel
            {
                float4 position : SV_POSITION;
                half3 light : TEXCOORD0;
            };
            BankPixel BankVertex(float3 position : POSITION, float3 normal : NORMAL, float4 shape : COLOR)
            {
                BankPixel o;
                float3 n;
                float3 p = WindPosition(position,normal,shape,n);
                p -= _CloudEye.xyz * float3(.46,1,.46);
                o.position = mul(_CloudProjection,float4(p,1));
                float depth = saturate(o.position.w / 38000);
                o.position.z = lerp(UNITY_NEAR_CLIP_VALUE, UNITY_RAW_FAR_CLIP_VALUE, depth) * o.position.w;
                half3 dir = normalize(p);
                half facing = saturate(dot(n,_Sunward.xyz)*.52+.48);
                half wrapped = saturate(.54*facing + .38*shape.r + .29*shape.g - .07);
                half silver = 1-saturate(dot(n,-dir));
                silver *= silver * (.24+.76*shape.g);
                o.light = half3(wrapped, silver, smoothstep(5500,21000,length(p)));
                return o;
            }
            half4 BankFragment(BankPixel i) : SV_Target
            {
                return half4(i.light,1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "CloudSilhouette"
            Tags { "LightMode" = "TradeWindShadow" }
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma vertex ProjectBank
            #pragma fragment Mask
            float4 ProjectBank(float3 position : POSITION, float3 normal : NORMAL, float4 shape : COLOR) : SV_POSITION
            {
                float3 n;
                float3 p = WindPosition(position,normal,shape,n);
                p.xz += _ShadowAnchor.xz;
                float2 clipXY = mul((float3x3)_ToSun,p).xy * (2 * _ShadowAnchor.w);
                #if UNITY_UV_STARTS_AT_TOP
                    clipXY.y *= -1;
                #endif
                return float4(clipXY, .5, 1);
            }
            half4 Mask() : SV_Target { return 1; }
            ENDHLSL
        }
        Pass
        {
            Name "SoftSunlight"
            Tags { "LightMode" = "TradeWindPenumbra" }
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma vertex Full
            #pragma fragment Soften
            float4 Full(float3 p : POSITION) : SV_POSITION { return float4(p.xy,.5,1); }
            half4 Soften(float4 pos : SV_POSITION) : SV_Target
            {
                float2 uv = pos.xy / 192;
                float2 drift = _Weather.x * float2(.0016,.00073);
                half3 noise = SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,uv * 2.45 - drift).rgb;
                float2 p = uv + (noise.rg - .5) * .028;
                half shade = 0;
                for(int y=-2; y<=2; y++)
                for(int x=-2; x<=2; x++)
                {
                    float2 offset = float2(x,y) * (1.7 / 192);
                    shade += SAMPLE_TEXTURE2D_LOD(_CloudMask,sampler_CloudMask,p+offset,0).r * ((3-abs(x))*(3-abs(y)));
                }
                shade /= 81;
                half wisps = smoothstep(.5,.71,noise.g*.72 + noise.r*.28);
                half strength = saturate((.305 * shade + .13 * wisps) * _Atmosphere.x);
                return half4(1-strength,1-strength,1-strength,1);
            }
            ENDHLSL
        }
    }
}
