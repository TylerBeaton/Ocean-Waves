Shader "Ocean Waves/Water Surface"
{
    Properties
    {
        [Header(Water)]
        _DeepColor("Deep Color", Color) = (0.008, 0.055, 0.11, 1)
        _ShallowColor("Shallow Color", Color) = (0.015, 0.24, 0.30, 1)
        _ScatterColor("Subsurface Scatter Color", Color) = (0.04, 0.42, 0.38, 1)
        _ScatterDepth("Shallow Colour Depth (m)", Range(0.5, 40)) = 10
        _CrestScatter("Subsurface Scattering", Range(0, 2)) = 0.85
        _Smoothness("Smoothness", Range(0, 1)) = 0.94
        _ReflectionStrength("Reflection Strength", Range(0, 2)) = 1.0
        _SpecularStrength("Sun Specular", Range(0, 8)) = 2.6

        [Header(Micro Ripples)]
        _DetailNormalStrength("Ripple Normal Strength", Range(0, 1)) = 0.22
        _DetailNormalScale("Ripple Normal Scale", Range(0.1, 4)) = 0.85
        _DetailNormalSpeed("Ripple Speed", Range(0, 3)) = 0.75

        [Header(Foam)]
        _FoamColor("Foam Color", Color) = (0.92, 0.96, 0.99, 1)
        _FoamJacobian("Foam Jacobian Threshold", Range(0, 1)) = 0.48
        _FoamSoftness("Foam Softness", Range(0.01, 0.6)) = 0.24
        _BreakingFoam("Breaking Foam", Range(0, 1)) = 0.6
        _FoamTrailStrength("Foam Trail Strength", Range(0, 1.5)) = 0.85
        _FoamTrailCutoff("Foam Trail Cutoff", Range(0, 0.95)) = 0.05
        _FoamTrailFalloff("Foam Trail Falloff (Power)", Range(0.2, 5)) = 1.0
        _FoamNoiseScale("Foam Lace Scale", Range(0.1, 5)) = 1.1
        _FoamCellVariation("Foam Size Variation", Float) = 1.0
        _FoamLineWidth("Foam Line Width", Range(0.005, 0.15)) = 0.035
        _FoamLaceSharpness("Foam Edge Softness", Range(0.02, 0.4)) = 0.12
        _FoamWarpScale("Foam Distortion Scale", Range(0.1, 4)) = 0.85
        _FoamWarpStrength("Foam Distortion Strength", Range(0, 2)) = 0.75
        _FoamBubbleAmount("Foam Bubbles", Range(0, 1)) = 0.65
        [NoScaleOffset] _FoamTrailTex("Foam Trail (Auto)", 2D) = "black" {}

        [Header(Debug)]
        [Enum(Off,0,Jacobian,1,Breaking Progress,2,Foam Mask,3,Height,4,Normal,5,Slope,6,Water Depth,7,Foam Trail,8)] _DebugView("Debug View", Float) = 0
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
                // uv0: patch UV (0..1) used to sample the persistent foam trail texture.
                float2 uv : TEXCOORD0;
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
                float2 uv : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_FoamTrailTex);
            SAMPLER(sampler_FoamTrailTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _DeepColor;
                float4 _ShallowColor;
                float4 _ScatterColor;
                float _ScatterDepth;
                float _CrestScatter;
                float _Smoothness;
                float _ReflectionStrength;
                float _SpecularStrength;
                float _DetailNormalStrength;
                float _DetailNormalScale;
                float _DetailNormalSpeed;
                float4 _FoamColor;
                float _FoamJacobian;
                float _FoamSoftness;
                float _BreakingFoam;
                float _FoamTrailStrength;
                float _FoamTrailCutoff;
                float _FoamTrailFalloff;
                float _FoamNoiseScale;
                float _FoamCellVariation;
                float _FoamLineWidth;
                float _FoamLaceSharpness;
                float _FoamWarpScale;
                float _FoamWarpStrength;
                float _FoamBubbleAmount;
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

                VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positions.positionCS;
                output.positionWS = positions.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.waveData = float3(input.waveData.x, input.waveData.y, input.depthData.x);
                output.uv = input.uv;
                return output;
            }

            // ---- noise & Voronoi helpers ---------------------------------------------------------------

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

            // Value noise with analytic (d/dx, d/dz) gradient for smooth micro-wave capillary normals.
            float3 ValueNoiseGrad(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float2 du = 6.0 * f * (1.0 - f);

                float a = Hash21(i);
                float b = Hash21(i + float2(1, 0));
                float c = Hash21(i + float2(0, 1));
                float d = Hash21(i + float2(1, 1));

                float k0 = a;
                float k1 = b - a;
                float k2 = c - a;
                float k3 = a - b - c + d;

                float val = k0 + k1 * u.x + k2 * u.y + k3 * u.x * u.y;
                float2 grad = du * float2(k1 + k3 * u.y, k2 + k3 * u.x);
                return float3(val, grad);
            }

            // Layered scrolling capillary wave gradient in world XZ.
            float2 SampleCapillaryGradient(float2 worldXZ, float time)
            {
                float2 p = worldXZ * _DetailNormalScale;
                float t = time * _DetailNormalSpeed;

                float2 g = 0.0;
                g += ValueNoiseGrad(p * 1.0 + float2( 0.70,  0.35) * t).yz * 0.50;
                g += ValueNoiseGrad(p * 2.1 + float2(-0.55,  0.80) * t * 1.25).yz * 0.35;
                g += ValueNoiseGrad(p * 4.3 + float2( 0.30, -0.90) * t * 1.60).yz * 0.24;
                g += ValueNoiseGrad(p * 8.5 + float2(-0.85, -0.45) * t * 2.00).yz * 0.14;
                return g;
            }

            // Smooth 2D Perlin (gradient) noise in roughly [-0.7, 0.7] using quintic interpolation.
            float2 PerlinGrad(float2 cell)
            {
                float angle = Hash21(cell) * 6.2831853;
                return float2(cos(angle), sin(angle));
            }

            float PerlinNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);

                float a = dot(PerlinGrad(i + float2(0, 0)), f - float2(0, 0));
                float b = dot(PerlinGrad(i + float2(1, 0)), f - float2(1, 0));
                float c = dot(PerlinGrad(i + float2(0, 1)), f - float2(0, 1));
                float d = dot(PerlinGrad(i + float2(1, 1)), f - float2(1, 1));

                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float PerlinFbm(float2 p)
            {
                return PerlinNoise(p) * 0.68 + PerlinNoise(p * 2.07 + 13.4) * 0.32;
            }

            // Helper: returns how many Voronoi points (0..8) live in grid cell `id`.
            // Higher `variation` (uncapped) drives sparser empty cells (huge openings) and denser clusters (tiny cells).
            int GetCellPointCount(float2 id, float variation)
            {
                float v = max(variation, 0.0);
                float densityField = PerlinNoise(id * 0.35) * 0.5 + 0.5;
                float cellRnd = Hash21(id + 91.7);
                float raw = densityField * 0.6 + cellRnd * 0.4;
                // Push scores further toward the extremes as variation increases beyond 1.
                float score = 0.5 + (raw - 0.5) * v;

                // 1 in 9 cells (3x3 lattice) stays anchored (>= 1 point) while up to 89% of cells can go empty for giant cells.
                float2 m3 = id - 3.0 * round(id / 3.0);
                bool isAnchor = (abs(m3.x) < 0.25) && (abs(m3.y) < 0.25);

                if (score < 0.36 && !isAnchor) return 0;
                if (score > 0.92) return 8;
                if (score > 0.84) return 6;
                if (score > 0.76) return 4;
                if (score > 0.66) return 3;
                if (score > 0.57) return 2;
                return 1;
            }

            // Helper: computes the k-th animated seed point inside grid cell `id` (in local cell coordinates).
            float2 GetCellPoint(float2 id, float2 offset, int k, int count, float time, float variation)
            {
                float2 seed = id + float2(k * 19.31, k * 37.17);
                float2 rnd = float2(Hash21(seed), Hash21(seed + 17.31));
                float2 anim = 0.22 * sin(time * (0.35 + rnd * 0.45) + 6.2831 * rnd);

                if (count == 1)
                {
                    return offset + 0.5 + anim;
                }

                // Distribute clustered points on a tight ring/grid around a hub so tiny cells stay hollow & well-separated.
                float2 hub = offset + 0.25 + 0.5 * float2(Hash21(id + 3.1), Hash21(id + 7.7));
                float angle = (6.2831853 * (float)k) / (float)count + Hash21(id + 53.1) * 6.2831853;
                float ringRadius = lerp(0.24, 0.14, saturate((float)(count - 2) / 6.0)) / (1.0 + max(variation - 1.0, 0.0) * 0.25);
                float2 ring = float2(cos(angle), sin(angle)) * ringRadius * lerp(0.65, 1.15, rnd.x);
                return hub + ring + anim * 0.2;
            }

            // 2-pass exact Euclidean Signed Distance to the nearest Voronoi cell border (Inigo Quilez method)
            // with non-uniform clustered points (0..8 per cell).
            float VoronoiClusteredBorderSDF(float2 p, float time, float variation)
            {
                float2 cell = floor(p);
                float2 local = frac(p);

                // Pass 1: find the single closest seed point.
                float minDistSq = 1e9;
                float2 bestR = 0.0;
                int bestX = 0;
                int bestY = 0;
                int bestK = 0;

                for (int y = -1; y <= 1; y++)
                {
                    for (int x = -1; x <= 1; x++)
                    {
                        float2 offset = float2(x, y);
                        float2 id = cell + offset;
                        int count = GetCellPointCount(id, variation);
                        for (int k = 0; k < 8; k++)
                        {
                            if (k >= count) break;
                            float2 r = GetCellPoint(id, offset, k, count, time, variation) - local;
                            float dSq = dot(r, r);
                            if (dSq < minDistSq)
                            {
                                minDistSq = dSq;
                                bestR = r;
                                bestX = x;
                                bestY = y;
                                bestK = k;
                            }
                        }
                    }
                }

                // Pass 2: exact perpendicular distance to the bisector plane against every other seed point.
                float minBorderDist = 8.0;
                for (int y2 = -1; y2 <= 1; y2++)
                {
                    for (int x2 = -1; x2 <= 1; x2++)
                    {
                        float2 offset = float2(x2, y2);
                        float2 id = cell + offset;
                        int count = GetCellPointCount(id, variation);
                        for (int k = 0; k < 8; k++)
                        {
                            if (k >= count) break;
                            if (x2 == bestX && y2 == bestY && k == bestK) continue;

                            float2 r = GetCellPoint(id, offset, k, count, time, variation) - local;
                            float2 diff = r - bestR;
                            float lenSq = dot(diff, diff);
                            if (lenSq > 1e-6)
                            {
                                float borderDist = dot(0.5 * (bestR + r), diff * rsqrt(lenSq));
                                minBorderDist = min(minBorderDist, borderDist);
                            }
                        }
                    }
                }

                return minBorderDist;
            }

            // White circular bubbles of varying sizes that coalesce where `density` is high.
            float BubbleCluster(float2 p, float time, float density, float aa)
            {
                if (density <= 0.02)
                {
                    return 0.0;
                }

                float2 cell = floor(p);
                float2 local = frac(p);
                float bubble = 0.0;

                for (int y = -1; y <= 1; y++)
                {
                    for (int x = -1; x <= 1; x++)
                    {
                        float2 offset = float2(x, y);
                        float2 id = cell + offset;
                        float spawn = Hash21(id + 109.3);
                        if (spawn > density)
                        {
                            continue;
                        }

                        float2 rnd = float2(Hash21(id + 5.1), Hash21(id + 29.7));
                        float2 center = offset + 0.5 + 0.36 * sin(time * (0.4 + rnd * 0.6) + 6.2831 * rnd);
                        float sizeRnd = Hash21(id + 73.1);
                        float radius = lerp(0.08, 0.32, sizeRnd * sizeRnd) * lerp(0.75, 1.15, density);
                        float d = distance(center, local);
                        float disk = 1.0 - smoothstep(radius - aa, radius + aa, d);
                        bubble = max(bubble, disk);
                    }
                }
                return bubble;
            }

            float ShapeFoamTrail(float trail)
            {
                float remapped = saturate((trail - _FoamTrailCutoff) / max(1.0 - _FoamTrailCutoff, 0.001));
                return pow(remapped, _FoamTrailFalloff) * _FoamTrailStrength;
            }

            // Foam coverage 0..1: combines instantaneous crest compression & breaking with the persistent foam trail.
            // Uses Perlin-distorted Voronoi cell walls (F2 - F1) plus coalescing bubbles, dissipating via crisp
            // alpha-threshold erosion rather than fading opacity.
            float FoamMask(float jacobian, float breaking, float trail, float3 positionWS)
            {
                float compression = saturate((_FoamJacobian - jacobian) / max(_FoamSoftness, 0.001));
                float breakingFoam = breaking * _BreakingFoam * saturate(0.25 + compression);
                float instant = saturate(compression + breakingFoam);
                float coverage = saturate(max(instant, ShapeFoamTrail(trail)));

                // Evaluate screen-space derivative in uniform control flow before early-out.
                float2 p = positionWS.xz * _FoamNoiseScale;
                float baseAA = length(fwidth(p));

                if (coverage <= 0.008)
                {
                    return 0.0;
                }

                // Smooth 2-octave Perlin domain warp bends angular Voronoi walls into flowing organic lace.
                float2 warpUv = p * _FoamWarpScale;
                float2 warp = float2(
                    PerlinFbm(warpUv + float2(_Time.y * 0.14, -_Time.y * 0.10)),
                    PerlinFbm(warpUv + float2(-_Time.y * 0.11, _Time.y * 0.13) + 19.7)
                );
                float2 wp = p + warp * _FoamWarpStrength;

                // Exact Euclidean SDF to the Perlin-warped clustered Voronoi cell borders.
                // Coverage (driven by _FoamTrailTex * _FoamTrailStrength) acts as a pure geometric cutoff:
                // lines stay 100% opaque while thinning continuously from _FoamLineWidth down to 0 and vanishing.
                float borderDist = VoronoiClusteredBorderSDF(wp * 1.45, _Time.y * 0.35, _FoamCellVariation);
                float lineWidth = _FoamLineWidth * coverage;
                float edge = min(max(baseAA * 0.65, _FoamLineWidth * _FoamLaceSharpness * 0.35), lineWidth * 0.999);
                float webMask = (1.0 - smoothstep(lineWidth - edge, lineWidth, borderDist)) * step(0.0001, lineWidth);

                // Multi-scale circular bubbles coalescing along the shrinking SDF web lines.
                float strandHalo = 1.0 - smoothstep(0.0, lineWidth * 3.5 + 0.02, borderDist);
                float bubbleDensity = saturate(strandHalo * coverage * 1.35);
                float medBubbles = BubbleCluster(wp * 3.8 + 11.3, _Time.y * 0.5, bubbleDensity * 0.75, max(baseAA * 2.0, 0.015));
                float fineBubbles = BubbleCluster(wp * 8.2 + 47.9, _Time.y * 0.7, bubbleDensity * 0.85, max(baseAA * 4.0, 0.015));
                float bubbles = max(medBubbles, fineBubbles * 0.9) * _FoamBubbleAmount;

                // Only the very peak of an active breaking crest fills in as solid whitewater froth.
                float crestFroth = smoothstep(0.86, 1.0, coverage);
                return saturate(max(max(webMask, bubbles), crestFroth));
            }

            // ---- debug visualisers ---------------------------------------------------------------------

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

            float3 DebugColor(Varyings input, float3 normalWS, float trail)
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
                    return FoamMask(jacobian, breaking, trail, input.positionWS).xxx;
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
                if (mode == 8)
                {
                    float shaped = saturate(ShapeFoamTrail(trail));
                    return shaped < 0.004 ? float3(0.03, 0.04, 0.08) : HeatRamp(shaped);
                }
                return float3(0, 0, 0);
            }

            // ---- main fragment -------------------------------------------------------------------------

            half4 Frag(Varyings input, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                float3 geomNormalWS = normalize(input.normalWS);
                if (!isFrontFace)
                {
                    geomNormalWS = -geomNormalWS;
                }

                float trail = SAMPLE_TEXTURE2D(_FoamTrailTex, sampler_FoamTrailTex, input.uv).r;

                if (_DebugView > 0.5)
                {
                    return half4(DebugColor(input, geomNormalWS, trail), 1.0);
                }

                float jacobian = input.waveData.x;
                float breaking = input.waveData.y;
                float depth = input.waveData.z;

                float foam = FoamMask(jacobian, breaking, trail, input.positionWS);

                float3 toCam = _WorldSpaceCameraPos - input.positionWS;
                float camDist = length(toCam);
                float3 viewDirWS = toCam / max(camDist, 0.0001);

                // Micro-wave capillary normal perturbation (faded with distance and suppressed under thick foam).
                float distFade = 1.0 / (1.0 + camDist * 0.015);
                float2 capGrad = SampleCapillaryGradient(input.positionWS.xz, _Time.y);
                float detailWeight = _DetailNormalStrength * distFade * (1.0 - foam * 0.85);
                float3 normalWS = normalize(geomNormalWS + float3(-capGrad.x, 0.0, -capGrad.y) * detailWeight);

                Light mainLight = GetMainLight();
                float nDotL = saturate(dot(normalWS, mainLight.direction));
                float nDotV = saturate(dot(normalWS, viewDirWS));

                // Volumetric water body: Beer-Lambert depth absorption between deep navy and shallow teal.
                float shallowFactor = exp(-depth / max(_ScatterDepth, 0.01));
                float3 waterBody = lerp(_DeepColor.rgb, _ShallowColor.rgb, shallowFactor);
                float3 ambient = SampleSH(normalWS);
                float3 diffuse = waterBody * (ambient * 0.85 + mainLight.color * nDotL * 0.22);

                // Backlit subsurface scattering through thin elevated wave crests.
                float3 sssDir = normalize(mainLight.direction + geomNormalWS * 0.45);
                float sssDot = pow(saturate(dot(viewDirWS, -sssDir)), 3.0);
                float crestHeight = saturate((input.positionWS.y - unity_ObjectToWorld._m13) * 0.55 + 0.12);
                float3 sss = _ScatterColor.rgb * mainLight.color * sssDot * crestHeight * _CrestScatter * (1.0 - foam * 0.7);

                // Sky / environment reflection with Schlick Fresnel (F0 = 0.02 for water).
                float perceptualRoughness = 1.0 - _Smoothness;
                float3 reflectVec = reflect(-viewDirWS, normalWS);
                reflectVec.y = max(reflectVec.y, 0.02);
                float mip = PerceptualRoughnessToMipmapLevel(perceptualRoughness);
                float4 envSample = SAMPLE_TEXTURECUBE_LOD(unity_SpecCube0, samplerunity_SpecCube0, reflectVec, mip);
                float3 environment = DecodeHDREnvironment(envSample, unity_SpecCube0_HDR);
                float fresnel = 0.02 + 0.98 * pow(1.0 - nDotV, 5.0);

                // Sparkling sun glint driven by the capillary-perturbed normal.
                float3 halfDir = normalize(mainLight.direction + viewDirWS);
                float shininess = exp2(10.0 * _Smoothness + 1.0);
                float sunGlint = pow(saturate(dot(normalWS, halfDir)), shininess) * (shininess + 8.0) / 25.0;
                float3 sun = mainLight.color * sunGlint * _SpecularStrength * nDotL * (1.0 - foam * 0.92);

                float3 waterColor = lerp(diffuse + sss, environment * _ReflectionStrength, fresnel) + sun;

                // Matte, softly shaded seafoam blended over the water.
                float3 foamLit = _FoamColor.rgb * (ambient * 0.55 + mainLight.color * (0.2 + 0.75 * saturate(dot(geomNormalWS, mainLight.direction))));
                float3 color = lerp(waterColor, foamLit, foam * _FoamColor.a);

                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
