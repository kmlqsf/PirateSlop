Shader "PirateSlop/Sail"
{
    Properties
    {
        _BaseColor ("Sail Color", Color) = (1, 1, 1, 1)
        _FabricTint ("Fabric Tint", Color) = (1, 1, 1, 1)
        _UseFaceOrientation ("Use Face Orientation", Float) = 0
        _UseDecalUV2 ("Use Decal UV2", Float) = 0
        _DecalCanvasScale ("Decal Canvas Proportions", Vector) = (1, 1, 0, 0)
        _PreserveDecalColor ("Preserve Decal Color", Float) = 0
        _PreserveFabricColor ("Preserve Fabric Color", Float) = 0
        _OcclusionMap ("Ambient Occlusion (Folds)", 2D) = "white" {}
        _OcclusionStrength ("Occlusion Strength", Range(0, 1)) = 0.45
        _Weathering ("Weathering / Wear", Range(0, 1)) = 0.0
        _Grime ("Grime / Dirt", Range(0, 1)) = 0.0

        _DecalTex ("Decal Texture 1", 2D) = "black" {}
        _DecalColor ("Decal Color Tint 1", Color) = (1, 1, 1, 1)
        _DecalTransform ("Decal Scale 1 (XY) and Offset (ZW)", Vector) = (1, 1, 0, 0)
        _DecalRotation ("Decal Rotation 1 (Degrees)", Float) = 0
        _DecalImageScale ("Decal Image Proportions 1", Vector) = (1, 1, 0, 0)
        _BlendMode ("Blend Mode 1", Float) = 0.0

        _DecalTex2 ("Decal Texture 2", 2D) = "black" {}
        _DecalColor2 ("Decal Color Tint 2", Color) = (1, 1, 1, 1)
        _DecalTransform2 ("Decal Scale 2 (XY) and Offset (ZW)", Vector) = (1, 1, 0, 0)
        _DecalRotation2 ("Decal Rotation 2 (Degrees)", Float) = 0
        _DecalImageScale2 ("Decal Image Proportions 2", Vector) = (1, 1, 0, 0)
        _BlendMode2 ("Blend Mode 2", Float) = 0.0

        _SailUVBoundsFront ("Front Sail UV Bounds (Min XY, Size ZW)", Vector) = (0, 0, 1, 1)
        _SailUVBoundsBack ("Back Sail UV Bounds (Min XY, Size ZW)", Vector) = (0, 0, 1, 1)
        _MirrorBack ("Mirror Decal on Back", Float) = 1.0
        _HighlightColor ("Highlight / Emission", Color) = (0, 0, 0, 0)
        _SailDamageMap ("Sail Damage", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        TEXTURE2D(_SailDamageMap);
        SAMPLER(sampler_SailDamageMap);
        TEXTURE2D(_OcclusionMap);
        SAMPLER(sampler_OcclusionMap);
        TEXTURE2D(_DecalTex);
        SAMPLER(sampler_DecalTex);
        TEXTURE2D(_DecalTex2);
        SAMPLER(sampler_DecalTex2);

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _FabricTint;
            float _UseFaceOrientation;
            float _UseDecalUV2;
            float4 _DecalCanvasScale;
            float _PreserveDecalColor;
            float _PreserveFabricColor;
            half4 _DecalColor;
            float4 _DecalTransform;
            float _DecalRotation;
            float4 _DecalImageScale;
            float _BlendMode;

            half4 _DecalColor2;
            float4 _DecalTransform2;
            float _DecalRotation2;
            float4 _DecalImageScale2;
            float _BlendMode2;

            float4 _SailUVBoundsFront;
            float4 _SailUVBoundsBack;
            float _MirrorBack;
            half4 _HighlightColor;
            half _OcclusionStrength;
            half _Weathering;
            half _Grime;
        CBUFFER_END

        half SailDamage(float2 uv)
        {
            return SAMPLE_TEXTURE2D(_SailDamageMap, sampler_SailDamageMap, uv).r;
        }

        void ClipSailDamage(float2 uv)
        {
            clip(.5 - SailDamage(uv));
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _LIGHT_COOKIES

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float2 decalUV : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float fog : TEXCOORD3;
                float isBack : TEXCOORD4;
                float2 decalUV : TEXCOORD5;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.worldPos = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.worldPos);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                output.decalUV = input.decalUV;
                output.fog = ComputeFogFactor(output.positionCS.z);
                float dominantNormal = abs(input.normalOS.z) >= abs(input.normalOS.x) ? input.normalOS.z : input.normalOS.x;
                output.isBack = dominantNormal < 0.0 ? 1.0 : 0.0;
                return output;
            }

            void EvaluateDecal(
                inout half3 colorAccum,
                inout half preservedCoverage,
                float2 normUV,
                bool isBack,
                float mirrorBack,
                Texture2D dTex,
                SamplerState dSampler,
                float4 dTransform,
                float2 imageScale,
                float dRotation,
                half4 dColor,
                float dBlendMode,
                half weathering,
                half3 ao)
            {
                if (dColor.a <= 0.001) return;

                float2 centered = (normUV - 0.5) * _DecalCanvasScale.xy;
                if (isBack && mirrorBack > 0.5) centered.x = -centered.x;

                float rad = dRotation * (3.14159265359 / 180.0);
                if (isBack && mirrorBack > 0.5) rad = -rad;

                float c = cos(rad);
                float s = sin(rad);
                float2 rotated = float2(c * centered.x - s * centered.y, s * centered.x + c * centered.y);

                float2 scale = max(dTransform.xy * imageScale, float2(0.0001, 0.0001));
                float2 offset = dTransform.zw;
                if (isBack && mirrorBack > 0.5) offset.x = -offset.x;

                float2 decalUV = (rotated / scale) - offset + 0.5;

                if (decalUV.x >= 0.0 && decalUV.x <= 1.0 && decalUV.y >= 0.0 && decalUV.y <= 1.0)
                {
                    half4 decalSample = SAMPLE_TEXTURE2D(dTex, dSampler, decalUV);
                    if (decalSample.a > 0.001)
                    {
                        half effectiveAlpha = decalSample.a * dColor.a;

                        if (weathering > 0.005)
                        {
                            half foldErosion = lerp(1.0, ao.r, 0.65);
                            half hashNoise = frac(sin(dot(normUV * 311.7, float2(12.9898, 78.233))) * 43758.5453);
                            half wearMask = foldErosion * lerp(0.75, 1.25, hashNoise);
                            effectiveAlpha *= saturate(1.0 - weathering * (1.6 - wearMask * 1.3));
                        }

                        if (dBlendMode > 2.5 && dBlendMode < 3.5)
                        {
                            half brightness = max(decalSample.r, max(decalSample.g, decalSample.b));
                            effectiveAlpha *= saturate((0.92 - brightness) * 6.0);
                        }
                        else if (dBlendMode > 3.5)
                        {
                            half brightness = max(decalSample.r, max(decalSample.g, decalSample.b));
                            effectiveAlpha *= saturate((brightness - 0.08) * 6.0);
                        }

                        half3 tinted = decalSample.rgb * dColor.rgb;
                        if (weathering > 0.005)
                        {
                            tinted = lerp(tinted, tinted * half3(0.85, 0.82, 0.75), weathering * 0.5);
                        }

                        if (dBlendMode > 0.5 && dBlendMode < 1.5)
                        {
                            preservedCoverage *= 1.0 - effectiveAlpha;
                            half3 mult = colorAccum * tinted;
                            colorAccum = lerp(colorAccum, mult, effectiveAlpha);
                        }
                        else if (dBlendMode > 1.5 && dBlendMode < 2.5)
                        {
                            preservedCoverage *= 1.0 - effectiveAlpha;
                            half3 scr = 1.0 - (1.0 - colorAccum) * (1.0 - tinted);
                            colorAccum = lerp(colorAccum, scr, effectiveAlpha);
                        }
                        else
                        {
                            preservedCoverage = lerp(preservedCoverage, 1.0, effectiveAlpha);
                            colorAccum = lerp(colorAccum, tinted, effectiveAlpha);
                        }
                    }
                }
            }

            half4 Frag(Varyings input, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                half damage = SailDamage(input.uv);
                clip(.5 - damage);
                float3 normal = normalize(isFrontFace ? input.normalWS : -input.normalWS);

                half3 ao = SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, input.uv).rgb;
                ao = lerp(ao, dot(ao, half3(.2126, .7152, .0722)).xxx, _PreserveFabricColor);
                half3 clothColor = _BaseColor.rgb * _FabricTint.rgb * lerp(half3(1.0, 1.0, 1.0), ao, _OcclusionStrength);

                half3 fiberColor = clothColor * 1.12;

                float4 uvBounds = input.isBack > 0.5 ? _SailUVBoundsBack : _SailUVBoundsFront;
                float2 uvSize = uvBounds.zw;
                if (abs(uvSize.x) < 0.0001) uvSize.x = 1.0;
                if (abs(uvSize.y) < 0.0001) uvSize.y = 1.0;
                float2 normUV = (input.uv - uvBounds.xy) / uvSize;
                if (_UseDecalUV2 > 0.5) normUV = input.decalUV;
                bool isBack = _UseFaceOrientation > 0.5 ? !isFrontFace : input.isBack > 0.5;
                half preservedCoverage = 0.0;

                // Layer 1
                EvaluateDecal(clothColor, preservedCoverage, normUV, isBack, _MirrorBack, _DecalTex, sampler_DecalTex, _DecalTransform, _DecalImageScale.xy, _DecalRotation, _DecalColor, _BlendMode, _Weathering, ao);

                // Layer 2
                EvaluateDecal(clothColor, preservedCoverage, normUV, isBack, _MirrorBack, _DecalTex2, sampler_DecalTex2, _DecalTransform2, _DecalImageScale2.xy, _DecalRotation2, _DecalColor2, _BlendMode2, _Weathering, ao);

                // Grime & Dirt
                if (_Grime > 0.005)
                {
                    half grimeMask = (1.0 - ao.r) * 1.7;
                    half3 dirtTint = half3(0.24, 0.18, 0.12);
                    clothColor = lerp(clothColor, clothColor * dirtTint * 1.6, saturate(_Grime * grimeMask));
                }

                clothColor = lerp(clothColor, fiberColor, smoothstep(.015, .48, damage) * .8);

                Light mainLight = GetMainLight(TransformWorldToShadowCoord(input.worldPos), input.worldPos, half4(1,1,1,1));
                half NdotL = saturate(dot(normal, mainLight.direction));
                half3 diffuse = mainLight.color * (NdotL * mainLight.shadowAttenuation);
                half3 ambient = SampleSH(normal) * 1.2;

                half3 lighting = diffuse + ambient;
                half brightness = dot(lighting, half3(0.2126, 0.7152, 0.0722));
                half decalBrightness = clamp(brightness, 0.82, 1.0);
                half fabricBrightness = clamp(brightness, .08, 1.0);
                half preserveColor = max(_PreserveFabricColor, preservedCoverage * _PreserveDecalColor);
                half preservedBrightness = lerp(fabricBrightness, decalBrightness, preservedCoverage * _PreserveDecalColor);
                half3 shaded = lerp(clothColor * lighting, clothColor * preservedBrightness, preserveColor) + _HighlightColor.rgb * 1.5;
                if (_PreserveFabricColor > .5)
                {
                    float2 uv = saturate(normUV);
                    float2 pixel = max(fwidth(uv), .00001);
                    float2 edge = min(uv, 1 - uv);
                    float border = min(edge.x, edge.y);
                    float pixelSize = max(pixel.x, pixel.y);
                    half hem = (1 - smoothstep(.007,.013 + pixelSize,border)) * saturate(1 - pixelSize*27);
                    float across = uv.x * 9;
                    float panel = frac(across + .5) - .5;
                    half resolved = 1 - smoothstep(.006,.033,pixel.x);
                    half seam = (1 - smoothstep(.008,.025 + pixel.x*6,abs(panel))) * resolved;
                    half lip = (1 - smoothstep(.009,.031 + pixel.x*4,abs(panel-.034))) * resolved;
                    half belly = smoothstep(.015,.42,abs(panel)) * resolved;
                    half fullness = 16 * uv.x * (1 - uv.x) * uv.y * (1 - uv.y);
                    float2 threads = float2(396, 306);
                    float2 visible = 1 - smoothstep(.15,.48,pixel*threads);
                    float2 fiber = abs(frac(uv*threads)-.5) - .25;
                    half weave = dot(fiber,visible) * .096;
                    half stitch = (1-smoothstep(.1,.26,abs(frac(uv.y*96)-.5))) * (1-smoothstep(.002,.005,pixel.y));
                    half3 baseTint = _BaseColor.rgb * _FabricTint.rgb;
                    half dye = smoothstep(.035,.23,Max3(baseTint.r,baseTint.g,baseTint.b)-Min3(baseTint.r,baseTint.g,baseTint.b));
                    half3 canvas = clothColor * lerp(half3(.984,.942,.843),half3(1,1,1),dye);
                    canvas *= (.874 + .105*fullness + .04*belly + weave) * (1 - .22*hem - .18*seam + lip*(.052 + .086*stitch));
                    half incidence = dot(normal,mainLight.direction);
                    half front = .174 + .37*saturate(incidence);
                    half through = (.105 + .175*saturate(-incidence)) * (1 - .41*hem - .32*seam);
                    half3 transmitted = mainLight.color * (front + through * half3(1,.942,.837)) * lerp(.55,1,mainLight.shadowAttenuation);
                    half3 illumination = ambient*.82 + transmitted;
                    illumination = illumination / (1 + illumination*.48);
                    half neutralLight = dot(illumination,half3(.2126,.7152,.0722));
                    half3 cloth = canvas * lerp(illumination,neutralLight.xxx,dye*.82) + _HighlightColor.rgb*1.5;
                    shaded = lerp(cloth, shaded, preservedCoverage * _PreserveDecalColor);
                }
                return half4(MixFog(shaded, input.fog), 1.0);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection;
            float3 _LightPosition;
            struct ShadowInput { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct ShadowOutput { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            ShadowOutput ShadowVert(ShadowInput input)
            {
                ShadowOutput output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirection = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirection = _LightDirection;
                #endif
                output.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirection)));
                output.uv = input.uv;
                return output;
            }
            half4 ShadowFrag(ShadowOutput input) : SV_Target
            {
                ClipSailDamage(input.uv);
                return 0;
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R
            HLSLPROGRAM
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            struct DepthInput { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct DepthOutput { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            DepthOutput DepthVert(DepthInput input)
            {
                DepthOutput output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }
            half DepthFrag(DepthOutput input) : SV_Target
            {
                ClipSailDamage(input.uv);
                return input.positionCS.z;
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma vertex NormalsVert
            #pragma fragment NormalsFrag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            struct NormalsInput { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct NormalsOutput { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float2 uv : TEXCOORD1; };
            NormalsOutput NormalsVert(NormalsInput input)
            {
                NormalsOutput output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                return output;
            }
            void NormalsFrag(NormalsOutput input, bool isFrontFace : SV_IsFrontFace, out half4 normalOutput : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                    , out uint renderingLayers : SV_Target1
                #endif
                )
            {
                ClipSailDamage(input.uv);
                float3 normal = normalize(isFrontFace ? input.normalWS : -input.normalWS);
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 octNormal = PackNormalOctQuadEncode(normal);
                    normalOutput = half4(PackFloat2To888(saturate(octNormal * .5 + .5)), 0);
                #else
                    normalOutput = half4(normal, 0);
                #endif
                #ifdef _WRITE_RENDERING_LAYERS
                    renderingLayers = EncodeMeshRenderingLayer();
                #endif
            }
            ENDHLSL
        }
    }
}
