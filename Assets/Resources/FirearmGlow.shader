Shader "PirateSlop/FirearmGlow"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        [Toggle(_EMBER_CORE)] _EmberCore ("Ember core", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local _EMBER_CORE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS=TransformObjectToHClip(input.positionOS.xyz);
                output.uv=input.uv; output.color=input.color;
                #if defined(_EMBER_CORE)
                    float3 view = GetWorldSpaceNormalizeViewDir(TransformObjectToWorld(input.positionOS.xyz));
                    output.color.a = dot(view, TransformObjectToWorldNormal(input.normalOS));
                #endif
                return output;
            }
            half4 frag(Varyings input) : SV_Target
            {
                #if defined(_EMBER_CORE)
                    half rim = saturate(input.color.a);
                    half core = rim * rim * rim;
                    return half4(lerp(half3(1,.08,.008), half3(4,1.9,.45), core * core), core);
                #else
                half4 tex=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,input.uv);
                half edge=saturate(1-abs(input.uv.y*2-1));
                return half4(input.color.rgb*tex.rgb,input.color.a*tex.a*edge*edge);
                #endif
            }
            ENDHLSL
        }
    }
}
