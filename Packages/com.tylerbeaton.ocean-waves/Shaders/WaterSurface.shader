Shader "Ocean Waves/Water Surface"
{
    Properties
    {
        [Header(Water)]
        _DeepColor("Deep Color", Color) = (0.01, 0.1, 0.2, 1)
        _ShallowColor("Shallow / Crest Color", Color) = (0.05, 0.45, 0.5, 1)
        _ScatterDepth("Shallow Colour Depth (m)", Range(0.5, 40)) = 8
        _CrestScatter("Crest Scattering", Range(0, 1)) = 0.35
        _Smoothness("Smoothness", Range(0, 1)) = 0.92
        _ReflectionStrength("Reflection Strength", Range(0, 2)) = 1
        _SpecularStrength("Sun Specular", Range(0, 8)) = 2

        [Header(Foam)]
        _FoamColor("Foam Color", Color) = (0.93, 0.97, 1, 1)
        _FoamJacobian("Foam Jacobian Threshold", Range(0, 1)) = 0.6
        _FoamSoftness("Foam Softness", Range(0.01, 0.6)) = 0.25
        _BreakingFoam("Breaking Foam", Range(0, 1)) = 0.9
        _FoamNoiseScale("Foam Noise Scale", Range(0.05, 4)) = 0.8

        [Header(GPU FFT Detail)]
        [Toggle] _FftEnabled("Enable GPU FFT Detail", Float) = 0
        _FftTileSize("FFT Tile Size (m)", Float) = 18
        _FftDisplacementStrength("FFT Displacement Strength", Range(0, 2)) = 0.45
        _FftNormalStrength("FFT Normal Strength", Range(0, 2)) = 0.8
        _FftFoamStrength("FFT Folding Foam Strength", Range(0, 2)) = 0.35
        [HideInInspector] _FftDisplacementMap("FFT Displacement Map", 2D) = "black" {}
        [HideInInspector] _FftNormalFoldingMap("FFT Normal Folding Map", 2D) = "bump" {}

        [Header(Debug)]
        [Enum(Off,0,Jacobian,1,Breaking Progress,2,Foam Mask,3,Height,4,Normal,5,Slope,6,Water Depth,7)] _DebugView("Debug View", Float) = 0
        _DebugHeightRange("Height Range (m)", Range(0.1, 10)) = 2
        _DebugSlopeRange("Slope Range (rise/run)", Range(0.1, 4)) = 1
        _DebugDepthRange("Depth Range (m)", Range(1, 200)) = 20
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "Water Surface"
            Tags { "LightMode" = "UniversalForward" }

            // Overhanging breaking waves expose the underside of the surface, so render both faces.
            Cull Off
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                // uv1: x = Jacobian of the horizontal mapping, y = breaking progress (0..1).
                float2 waveData : TEXCOORD1;
                // uv2: x = still-water depth in metres.
                float2 depthData : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 waveData : TEXCOORD2; // Jacobian, breaking progress, depth
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_FftDisplacementMap);
            SAMPLER(sampler_FftDisplacementMap);
            TEXTURE2D(_FftNormalFoldingMap);
            SAMPLER(sampler_FftNormalFoldingMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _DeepColor;
                float4 _ShallowColor;
                float _ScatterDepth;
                float _CrestScatter;
                float _Smoothness;
                float _ReflectionStrength;
                float _SpecularStrength;
                float4 _FoamColor;
                float _FoamJacobian;
                float _FoamSoftness;
                float _BreakingFoam;
                float _FoamNoiseScale;
                float _FftEnabled;
                float _FftTileSize;
                float _FftDisplacementStrength;
                float _FftNormalStrength;
                float _FftFoamStrength;
                float _DebugView;
                float _DebugHeightRange;
                float _DebugSlopeRange;
                float _DebugDepthRange;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                if (_FftEnabled > 0.5 && _FftDisplacementStrength > 0.0001)
                {
                    float2 fftUV = positionWS.xz / max(_FftTileSize, 0.1);
                    float3 fftDisp = SAMPLE_TEXTURE2D_LOD(_FftDisplacementMap, sampler_FftDisplacementMap, fftUV, 0).xyz;
                    positionWS += fftDisp * _FftDisplacementStrength;
                }

                output.positionCS = TransformWorldToHClip(positionWS);
                output.positionWS = positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.waveData = float3(input.waveData.x, input.waveData.y, input.depthData.x);
                return output;
            }

            // ---- helpers -------------------------------------------------------------------------------

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1, 0));
                float c = Hash21(i + float2(0, 1));
                float d = Hash21(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            // Foam coverage 0..1: compressed horizontal mapping (Jacobian below threshold) plus breaking progress.
            float FoamMask(float jacobian, float breaking, float3 positionWS)
            {
                float compression = saturate((_FoamJacobian - jacobian) / max(_FoamSoftness, 0.001));
                float breakingFoam = breaking * _BreakingFoam * saturate(0.35 + compression);
                float coverage = saturate(compression + breakingFoam);
                float noise = ValueNoise(positionWS.xz * _FoamNoiseScale * 4.0) * 0.6
                            + ValueNoise(positionWS.xz * _FoamNoiseScale * 11.0) * 0.4;
                // Noise breaks up the thin edge of the foam without eroding fully covered areas.
                return saturate((coverage - (1.0 - coverage) * (noise - 0.5)) * 1.2 - 0.1 * (1.0 - coverage));
            }

            float3 HeatRamp(float t)
            {
                t = saturate(t);
                float3 c0 = float3(0.05, 0.05, 0.45);
                float3 c1 = float3(0.0, 0.7, 0.85);
                float3 c2 = float3(1.0, 0.9, 0.1);
                float3 c3 = float3(0.9, 0.1, 0.05);
                float3 low = lerp(c0, c1, saturate(t * 3.0));
                float3 mid = lerp(c1, c2, saturate(t * 3.0 - 1.0));
                float3 high = lerp(c2, c3, saturate(t * 3.0 - 2.0));
                return t < 0.3333 ? low : (t < 0.6667 ? mid : high);
            }

            float3 JacobianRamp(float j)
            {
                // Negative: folded surface (magenta). 0..1: red (singular) -> yellow -> green (undisturbed).
                // Above 1: horizontally stretched, green -> blue.
                if (j < 0.0)
                {
                    return float3(1.0, 0.0, 1.0);
                }
                if (j < 1.0)
                {
                    float3 red = float3(0.95, 0.1, 0.05);
                    float3 yellow = float3(1.0, 0.9, 0.1);
                    float3 green = float3(0.1, 0.8, 0.2);
                    return j < 0.5 ? lerp(red, yellow, j * 2.0) : lerp(yellow, green, (j - 0.5) * 2.0);
                }
                return lerp(float3(0.1, 0.8, 0.2), float3(0.1, 0.3, 0.95), saturate((j - 1.0) / 0.5));
            }

            float3 DebugColor(Varyings input, float3 normalWS)
            {
                float jacobian = input.waveData.x;
                float breaking = input.waveData.y;
                float depth = input.waveData.z;
                int mode = (int)round(_DebugView);

                if (mode == 1)
                {
                    float3 color = JacobianRamp(jacobian);
                    // White contour where the foam threshold is crossed; black contour on the J = 0 fold boundary.
                    float width = max(fwidth(jacobian) * 1.5, 0.0001);
                    float thresholdLine = 1.0 - smoothstep(0.0, width, abs(jacobian - _FoamJacobian));
                    float foldLine = 1.0 - smoothstep(0.0, width, abs(jacobian));
                    color = lerp(color, float3(1, 1, 1), thresholdLine);
                    return lerp(color, float3(0, 0, 0), foldLine);
                }
                if (mode == 2)
                {
                    float width = max(fwidth(breaking) * 1.5, 0.0001);
                    float3 color = HeatRamp(breaking);
                    float contour = 1.0 - smoothstep(0.0, width, abs(frac(breaking * 5.0 + 0.5) - 0.5) / 5.0);
                    color = lerp(color, color * 0.45, contour * step(0.001, breaking));
                    return breaking < 0.001 ? float3(0.03, 0.04, 0.08) : color;
                }
                if (mode == 3)
                {
                    return FoamMask(jacobian, breaking, input.positionWS).xxx;
                }
                if (mode == 4)
                {
                    float h = (input.positionWS.y - unity_ObjectToWorld._m13) / _DebugHeightRange;
                    return h < 0.0 ? lerp(float3(1, 1, 1), float3(0.1, 0.25, 0.9), saturate(-h))
                                   : lerp(float3(1, 1, 1), float3(0.95, 0.15, 0.1), saturate(h));
                }
                if (mode == 5)
                {
                    return normalWS * 0.5 + 0.5;
                }
                if (mode == 6)
                {
                    float slope = length(normalWS.xz) / max(abs(normalWS.y), 0.0001);
                    return HeatRamp(slope / _DebugSlopeRange);
                }
                if (mode == 7)
                {
                    return HeatRamp(1.0 - saturate(depth / _DebugDepthRange));
                }
                return float3(0, 0, 0);
            }

            half4 Frag(Varyings input, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                float3 normalWS = normalize(input.normalWS);
                float jacobian = input.waveData.x;
                float breaking = input.waveData.y;
                float depth = input.waveData.z;

                if (_FftEnabled > 0.5)
                {
                    float2 fftUV = input.positionWS.xz / max(_FftTileSize, 0.1);
                    float4 fftNF = SAMPLE_TEXTURE2D(_FftNormalFoldingMap, sampler_FftNormalFoldingMap, fftUV);
                    normalWS = normalize(normalWS + float3(fftNF.x, 0.0, fftNF.z) * _FftNormalStrength);
                    jacobian -= fftNF.a * _FftFoamStrength;
                }

                if (!isFrontFace)
                {
                    normalWS = -normalWS;
                }

                if (_DebugView > 0.5)
                {
                    Varyings debugInput = input;
                    debugInput.waveData.x = jacobian;
                    return half4(DebugColor(debugInput, normalWS), 1.0);
                }

                float3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                Light mainLight = GetMainLight();

                // Body colour: deep -> shallow by still-water depth, brightened by crest scattering.
                float depthBlend = 1.0 - saturate(depth / max(_ScatterDepth, 0.01));
                float crest = saturate(input.positionWS.y - unity_ObjectToWorld._m13);
                float3 body = lerp(_DeepColor.rgb, _ShallowColor.rgb, saturate(depthBlend + crest * _CrestScatter));
                float3 diffuse = body * (SampleSH(normalWS) + mainLight.color * saturate(dot(normalWS, mainLight.direction)) * 0.35);

                // Reflection of the environment, weighted by Fresnel (Schlick, F0 of water ~ 0.02).
                float perceptualRoughness = 1.0 - _Smoothness;
                float3 reflectVec = reflect(-viewDirWS, normalWS);
                float mip = PerceptualRoughnessToMipmapLevel(perceptualRoughness);
                float4 envSample = SAMPLE_TEXTURECUBE_LOD(unity_SpecCube0, samplerunity_SpecCube0, reflectVec, mip);
                float3 environment = DecodeHDREnvironment(envSample, unity_SpecCube0_HDR);
                float nDotV = saturate(dot(normalWS, viewDirWS));
                float fresnel = 0.02 + 0.98 * pow(1.0 - nDotV, 5.0);

                // Sun glint (Blinn-Phong lobe tied to smoothness).
                float3 halfDir = normalize(mainLight.direction + viewDirWS);
                float shininess = exp2(10.0 * _Smoothness + 1.0);
                float sunGlint = pow(saturate(dot(normalWS, halfDir)), shininess) * (shininess + 8.0) / 25.0;
                float3 sun = mainLight.color * sunGlint * _SpecularStrength * saturate(dot(normalWS, mainLight.direction));

                float3 color = lerp(diffuse, environment * _ReflectionStrength, fresnel) + sun;

                float foam = FoamMask(jacobian, breaking, input.positionWS);
                float3 foamLit = _FoamColor.rgb * (SampleSH(normalWS) * 0.6 + mainLight.color * saturate(dot(normalWS, mainLight.direction)) * 0.8 + 0.15);
                color = lerp(color, foamLit, foam * _FoamColor.a);

                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
