namespace KlsShaderHair;

internal static class NedoHairGlsl
{
    private const string CommonHeaderBase = """
        #version 450
        #extension GL_KHR_shader_subgroup_basic : require
        #extension GL_KHR_shader_subgroup_arithmetic : require

        const uint HAIR_NODES = 4480u;
        const uint GUIDE_NODES = 14u;
        const uint WG_COUNT = 70u; // ceil(4480 / 64)
        const ivec3 SDF_DIM = ivec3(28, 32, 28);
        const vec3 SDF_MIN = vec3(-1.21, 16.65, -1.14);
        const vec3 SDF_MAX = vec3( 1.13, 19.52,  1.62);
        const vec3 SDF_INV_SPAN = vec3(27.0, 31.0, 27.0) / (SDF_MAX - SDF_MIN);
        const vec3 SKULL_CEN = vec3(-0.035, 18.20, 0.04);

        // Compute the distance to the tip in integers. A fused 1 - k*(1/13)
        // can be negative at k=13 on NVIDIA, invalidating noninteger powers.
        float tipRemainder(uint k) {
            return float((GUIDE_NODES - 1u) - min(k, GUIDE_NODES - 1u)) / float(GUIDE_NODES - 1u);
        }

        float safeTanh(float x) {
            float ax = abs(x);
            if (ax > 18.0) return x > 0.0 ? 1.0 : -1.0;
            return tanh(x);
        }

        float softClip(float v) {
            return 10.0 * safeTanh(v * 0.1);
        }

        float silu(float x) {
            return x / (1.0 + exp(-clamp(x, -40.0, 40.0)));
        }

        float erfApprox(float x) {
            float s = x < 0.0 ? -1.0 : 1.0;
            float ax = abs(x);
            float t = 1.0 / (1.0 + 0.3275911 * ax);
            float poly = ((((1.061405429 * t - 1.453152027) * t + 1.421413741) * t - 0.284496736) * t + 0.254829592) * t;
            return s * (1.0 - poly * exp(-min(ax * ax, 80.0)));
        }

        float gelu(float x) {
            return 0.5 * x * (1.0 + erfApprox(x * 0.70710678));
        }

        vec3 closestPointOnSegment(vec3 p, vec3 a, vec3 b) {
            vec3 ab = b - a;
            float lenSq = dot(ab, ab);
            if (lenSq < 1e-8) return a;
            float t = clamp(dot(p - a, ab) / lenSq, 0.0, 1.0);
            return a + ab * t;
        }
        """;

    private const string CommonHeader = CommonHeaderBase + "\nlayout(local_size_x = 64, local_size_y = 1, local_size_z = 1) in;\n";
    private const string CommonHeader96 = CommonHeaderBase + """

        layout(local_size_x = 96, local_size_y = 1, local_size_z = 1) in;
        // One slot per possible subgroup, including narrow software implementations.
        shared vec4 sWarpRed[gl_WorkGroupSize.x];
        // The next reduction may start before all subgroups have read this result.
        shared vec4 sGroupSum;
        vec4 wgSum4(vec4 v) {
            vec4 sv = subgroupAdd(v);
            if (subgroupElect()) sWarpRed[gl_SubgroupID] = sv;
            barrier();
            vec4 tot = vec4(0.0);
            if (gl_LocalInvocationID.x == 0u) {
                for (uint s = 0u; s < gl_NumSubgroups; s++) tot += sWarpRed[s];
                sGroupSum = tot;
            }
            barrier();
            return sGroupSum;
        }
        """;

    private const string SdfHelper = """
        float fetchSdfVoxel(int x, int y, int z) {
            int idx = z * (SDF_DIM.x * SDF_DIM.y) + y * SDF_DIM.x + x;
            vec2 h = unpackHalf2x16(sdfHalf[idx >> 1]);
            return (idx & 1) == 0 ? h.x : h.y;
        }

        float sampleHeadSdfNormal(vec3 lp, out vec3 gradL) {
            if (any(lessThan(lp, SDF_MIN)) || any(greaterThan(lp, SDF_MAX))) {
                vec3 cp = clamp(lp, SDF_MIN, SDF_MAX);
                vec3 extVec = lp - cp;
                float ext = length(extVec);
                gradL = ext > 1e-5 ? (extVec / ext) : vec3(0.0, 1.0, 0.0);
                vec3 g0 = clamp((cp - SDF_MIN) * SDF_INV_SPAN, vec3(0.0), vec3(26.9999, 30.9999, 26.9999));
                ivec3 i0e = ivec3(floor(g0));
                vec3 fe = g0 - vec3(i0e);
                float c00 = mix(fetchSdfVoxel(i0e.x, i0e.y, i0e.z), fetchSdfVoxel(i0e.x + 1, i0e.y, i0e.z), fe.x);
                float c10 = mix(fetchSdfVoxel(i0e.x, i0e.y + 1, i0e.z), fetchSdfVoxel(i0e.x + 1, i0e.y + 1, i0e.z), fe.x);
                float c01 = mix(fetchSdfVoxel(i0e.x, i0e.y, i0e.z + 1), fetchSdfVoxel(i0e.x + 1, i0e.y, i0e.z + 1), fe.x);
                float c11 = mix(fetchSdfVoxel(i0e.x, i0e.y + 1, i0e.z + 1), fetchSdfVoxel(i0e.x + 1, i0e.y + 1, i0e.z + 1), fe.x);
                float c0 = mix(c00, c10, fe.y);
                float c1 = mix(c01, c11, fe.y);
                return mix(c0, c1, fe.z) + ext;
            }
            vec3 g = clamp((lp - SDF_MIN) * SDF_INV_SPAN, vec3(0.0), vec3(26.9999, 30.9999, 26.9999));
            ivec3 i0 = ivec3(floor(g));
            vec3 f = g - vec3(i0);
            float v000 = fetchSdfVoxel(i0.x,     i0.y,     i0.z);
            float v100 = fetchSdfVoxel(i0.x + 1, i0.y,     i0.z);
            float v010 = fetchSdfVoxel(i0.x,     i0.y + 1, i0.z);
            float v110 = fetchSdfVoxel(i0.x + 1, i0.y + 1, i0.z);
            float v001 = fetchSdfVoxel(i0.x,     i0.y,     i0.z + 1);
            float v101 = fetchSdfVoxel(i0.x + 1, i0.y,     i0.z + 1);
            float v011 = fetchSdfVoxel(i0.x,     i0.y + 1, i0.z + 1);
            float v111 = fetchSdfVoxel(i0.x + 1, i0.y + 1, i0.z + 1);

            vec3 om = 1.0 - f;
            float c00 = v000 * om.x + v100 * f.x;
            float c10 = v010 * om.x + v110 * f.x;
            float c01 = v001 * om.x + v101 * f.x;
            float c11 = v011 * om.x + v111 * f.x;
            float c0 = c00 * om.y + c10 * f.y;
            float c1 = c01 * om.y + c11 * f.y;
            float d = c0 * om.z + c1 * f.z;

            float gx = (((v100 - v000) * om.y + (v110 - v010) * f.y) * om.z + ((v101 - v001) * om.y + (v111 - v011) * f.y) * f.z) * SDF_INV_SPAN.x;
            float gy = ((c10 - c00) * om.z + (c11 - c01) * f.z) * SDF_INV_SPAN.y;
            float gz = (c1 - c0) * SDF_INV_SPAN.z;
            vec3 raw = vec3(gx, gy, gz);
            float l2 = dot(raw, raw);
            gradL = l2 > 1e-8 ? (raw * inversesqrt(l2)) : normalize(lp - SKULL_CEN + vec3(0.0, 1e-4, 0.0));
            return d;
        }
        """;

    public static string BuildHairPredictShader() => CommonHeader + """
        layout(std430, set = 0, binding = 0) readonly buffer RestMetaBuf { vec4 restLocalMeta[]; }; // xyz=restLocal(Kenshi), w=outputMetaW
        layout(std430, set = 0, binding = 1) readonly buffer PinInfoBuf { uvec4 pinInfo[]; };      // x=n1, y=n2, z=pinned, w=floatBitsToUint(segLenMeters)
        layout(std430, set = 0, binding = 2) buffer PosBuf { vec4 pos[]; };
        layout(std430, set = 0, binding = 3) buffer VelBuf { vec4 vel[]; };
        layout(std430, set = 0, binding = 4) buffer PrevVelBuf { vec4 prevVel[]; };
        layout(std430, set = 0, binding = 5) writeonly buffer InertBuf { vec4 inert[]; };
        layout(std430, set = 0, binding = 6) writeonly buffer CandBuf { vec4 cand[]; };
        layout(std430, set = 0, binding = 7) writeonly buffer TargetBuf { vec4 target[]; };
        layout(std430, set = 0, binding = 8) buffer LogScaleBuf { vec4 logScale[]; };

        layout(std430, set = 0, binding = 9) readonly buffer HairFrameParams {
            mat4 headWorldEye;
            mat4 jawToHead;
            vec4 gravAndReset;     // xyz = gravity (head-local m/s^2, downward), w = resetFlag (>0.5)
            vec4 dtDampScale;      // x = dt, y = dampingRate, z = worldScale, w = isBeard
            vec4 windAndInitLs;    // xyz = wind (head-local m/s^2), w = initLogScale
            vec4 capA[16];         // xyz = A (head-local meters), w = radius (meters)
            vec4 capB[16];         // xyz = B (head-local meters), w = unused
        };

        void main() {
            uint v = gl_GlobalInvocationID.x;
            if (v >= HAIR_NODES) return;

            vec3 restL = restLocalMeta[v].xyz;
            uvec4 pi = pinInfo[v];
            float jawW = float((pi.z >> 1u) & 255u) / 255.0;
            vec3 headTgt = restL * 0.1;
            vec3 tgt = jawW > 0.001 ? mix(headTgt, (jawToHead * vec4(restL, 1.0)).xyz * 0.1, jawW) : headTgt;
            target[v] = vec4(tgt, 1.0);

            if (gravAndReset.w > 0.5) {
                pos[v] = vec4(tgt, 1.0);
                vel[v] = vec4(0.0);
                prevVel[v] = vec4(0.0);
                inert[v] = vec4(tgt, 1.0);
                cand[v] = vec4(tgt, 1.0);
                if (v == 0u) {
                    vec4 initV = vec4(windAndInitLs.w, windAndInitLs.w, windAndInitLs.w, 0.0);
                    logScale[0] = initV;
                    logScale[1] = initV;
                }
                return;
            }

            vec3 x = pos[v].xyz;

            if ((pi.z & 1u) != 0u) {
                inert[v] = vec4(tgt, 1.0);
                cand[v] = vec4(tgt, 1.0);
                return;
            }

            float uprightP = clamp(capB[0].w, 0.0, 1.0);
            float dt = dtDampScale.x;
            float damp = exp(-dtDampScale.y * dt);
            vec3 vl = vel[v].xyz;
            float vSpd = length(vl);
            float maxV = mix(2.8, 1.4, uprightP);
            if (vSpd > maxV) vl *= (maxV / vSpd);
            vec3 pvl = prevVel[v].xyz;
            vec3 xInert = x + (dt * damp) * vl;
            float gMag = length(gravAndReset.xyz);
            vec3 gDir = gMag > 1e-4 ? (gravAndReset.xyz / gMag) : vec3(0.0, -1.0, 0.0);
            float minGStep = (1.0 - uprightP) * 0.65 * gMag * dt * dt;
            float gStep = clamp(max(dot(vl - pvl, gDir) * dt, minGStep), 0.0, gMag * dt * dt);
            vec3 xCand = xInert + gDir * gStep;

            for (uint c = 2u; c < 16u; c++) {
                float r = capA[c].w;
                if (r <= 1e-4) continue;
                vec3 q = closestPointOnSegment(xCand, capA[c].xyz, capB[c].xyz);
                vec3 sep = xCand - q;
                float d = length(sep);
                float minR = r + 0.002;
                if (d < minR) {
                    vec3 nrm = d > 1e-6 ? (sep / d) : vec3(0.0, 1.0, 0.0);
                    xCand = q + nrm * minR;
                }
            }

            inert[v] = vec4(xInert, 1.0);
            cand[v] = vec4(xCand, 1.0);
        }
        """;

    public static string BuildHairGradShader() => CommonHeader + """
        layout(std430, set = 0, binding = 0) readonly buffer PinInfoBuf { uvec4 pinInfo[]; };
        layout(std430, set = 0, binding = 1) readonly buffer PosBuf { vec4 pos[]; };
        layout(std430, set = 0, binding = 2) readonly buffer InertBuf { vec4 inert[]; };
        layout(std430, set = 0, binding = 3) readonly buffer CandBuf { vec4 cand[]; };
        layout(std430, set = 0, binding = 4) readonly buffer TargetBuf { vec4 target[]; };
        layout(std430, set = 0, binding = 5) readonly buffer HeadSdf { uint sdfHalf[]; };
        layout(std430, set = 0, binding = 6) writeonly buffer GradBuf { vec4 gradOut[]; };
        layout(std430, set = 0, binding = 7) buffer HistoryBuf { vec4 hist[]; };

        layout(std430, set = 0, binding = 8) readonly buffer HairFrameParams {
            mat4 headWorldEye;
            mat4 jawToHead;
            vec4 gravAndReset;
            vec4 dtDampScale;
            vec4 windAndInitLs;
            vec4 capA[16];
            vec4 capB[16];
        };

        layout(push_constant) uniform Push {
            uint clearHistory;
            float simTime;
            float stretchStiff;
            float shapeStiff;
            float clumpStiff;
        } pc;
        """ + SdfHelper + """
        void main() {
            uint v = gl_GlobalInvocationID.x;
            if (v >= HAIR_NODES) return;

            if (pc.clearHistory != 0u) {
                hist[v * 2u] = vec4(0.0);
                hist[v * 2u + 1u] = vec4(0.0);
            }

            uvec4 pi = pinInfo[v];
            if ((pi.z & 1u) != 0u) {
                gradOut[v] = vec4(0.0);
                return;
            }

            uint g = v / GUIDE_NODES;
            uint k = v - g * GUIDE_NODES;
            float frac = float(k) / float(GUIDE_NODES - 1u);
            float segLen = uintBitsToFloat(pi.w);
            const float mass = 0.01;
            float dt = dtDampScale.x;
            float invDt2 = 1.0 / (dt * dt);

            vec3 xCand = cand[v].xyz;
            vec3 xInert = inert[v].xyz;
            vec3 xCur = pos[v].xyz;
            vec3 xTgt = target[v].xyz;

            vec3 grad = mass * (xCand - xInert) * invDt2;
            grad -= gravAndReset.xyz * mass;

            // Spatial-temporal desert wind + aerodynamic flutter (head-local)
            float wPhase = pc.simTime * 2.4 + xCand.y * 4.5 + xCand.x * 5.5;
            float gust = 0.72 + 0.38 * sin(wPhase);
            grad -= mass * windAndInitLs.xyz * gust * (0.18 + 0.82 * frac);

            // Along-strand rod stretch springs (k-1, k) and (k, k+1)
            if (k > 0u) {
                vec3 dPrev = xCand - cand[v - 1u].xyz;
                float lenP = length(dPrev);
                if (lenP > 1e-6) {
                    grad += pc.stretchStiff * (lenP - segLen) * (dPrev / lenP);
                }
            }
            if (k + 1u < GUIDE_NODES) {
                vec3 dNext = xCand - cand[v + 1u].xyz;
                float lenN = length(dNext);
                if (lenN > 1e-6) {
                    grad += pc.stretchStiff * (lenN - segLen) * (dNext / lenN);
                }
            }

            // Root & mid-shaft style silhouette preservation toward head-local rest target
            float uprightG = clamp(capB[0].w, 0.0, 1.0);
            float hairRootHold = mix(1.6 * pow(tipRemainder(k), 2.2) + 0.02, 3.0 * pow(tipRemainder(k), 1.35) + 0.42, uprightG);
            float rootHold = dtDampScale.w > 0.5 ? (pow(tipRemainder(k), 0.90) + mix(0.20, 0.55, uprightG)) : hairRootHold;
            grad += (pc.shapeStiff * mass * rootHold) * (xCand - xTgt);

            // Soft cross-strand cohesion to neighboring guides at same depth k
            if (k >= 2u) {
                uint n1 = pi.x * GUIDE_NODES + k;
                uint n2 = pi.y * GUIDE_NODES + k;
                float coh = pc.clumpStiff * mass * (0.25 + 0.75 * frac);
                float restCohScale = mix(0.25, 1.0, uprightG);
                if (pi.x != g && n1 < HAIR_NODES) {
                    vec3 d1 = (xCand - cand[n1].xyz) - (xTgt - target[n1].xyz) * restCohScale;
                    grad += coh * d1;
                }
                if (pi.y != g && pi.y != pi.x && n2 < HAIR_NODES) {
                    vec3 d2 = (xCand - cand[n2].xyz) - (xTgt - target[n2].xyz) * restCohScale;
                    grad += coh * d2;
                }
            }

            // Head SDF contact barrier directly in head-local space
            vec3 lp = xCand * 10.0;
            float clearK = (k <= 2u) ? 0.014 : 0.020;
            if (!any(lessThan(lp, SDF_MIN - 0.12)) && !any(greaterThan(lp, SDF_MAX + 0.12))) {
                vec3 gradL;
                float sdf = sampleHeadSdfNormal(lp, gradL);
                float gapM = (sdf - clearK) * 0.1;
                const float headR = 0.004;
                if (gapM < headR) {
                    float pen = max(headR - gapM, 0.0);
                    float load = 140.0 * (pen / headR) * pen;
                    grad -= load * gradL;
                }
            }

            // 16 body capsules contact barrier + friction in head-local meters
            const float bodyR = 0.010;
            const float bodyK = 400.0;
            const float fricSmooth = 0.05 * 0.016;
            for (uint c = 2u; c < 16u; c++) {
                float r = capA[c].w;
                if (r <= 1e-4) continue;
                vec3 q = closestPointOnSegment(xCand, capA[c].xyz, capB[c].xyz);
                vec3 sep = xCand - q;
                float dist = length(sep);
                float gap = dist - r;
                if (gap < bodyR) {
                    vec3 nrm = dist > 1e-6 ? (sep / dist) : vec3(0.0, 1.0, 0.0);
                    float pen = max(bodyR - gap, 0.0);
                    float load = bodyK * (pen / bodyR) * pen;
                    grad -= load * nrm;

                    vec3 slip = xCand - xCur;
                    vec3 tang = slip - dot(slip, nrm) * nrm;
                    float td = length(tang);
                    if (td > 1e-8) {
                        float ratio = min(td / max(fricSmooth, 1e-6), 1.0);
                        float fload = 0.45 * load;
                        float deriv = td < fricSmooth ? (fload * ratio * (2.0 - ratio)) : fload;
                        vec3 fg = deriv * (tang / td);
                        fg -= dot(fg, nrm) * nrm;
                        grad += fg;
                    }
                }
            }

            // Keep a positive scalar stiffness in the unused gradient lane.
            // The rod term bounds the local spring diagonal with neighbors frozen.
            float rodH = pc.stretchStiff * (k + 1u < GUIDE_NODES ? 2.0 : 1.0);
            float modelH = mass * (invDt2 + pc.shapeStiff * rootHold + 2.0 * pc.clumpStiff) + rodH;
            gradOut[v] = vec4(grad, modelH);
        }
        """;

    public static string BuildHairNedoReduceShader() => CommonHeader + """
        layout(std430, set = 0, binding = 0) readonly buffer GradBuf { vec4 gradIn[]; };
        layout(std430, set = 0, binding = 1) readonly buffer PinInfoBuf { uvec4 pinInfo[]; };
        layout(std430, set = 0, binding = 2) writeonly buffer RawGradBuf { vec4 rawGrad[]; };
        layout(std430, set = 0, binding = 3) writeonly buffer WgStatBuf { vec4 wgStats[]; };
        layout(std430, set = 0, binding = 4) writeonly buffer PoolBuf { int poolInt[]; };

        shared float sWarpMax[gl_WorkGroupSize.x];
        shared float sWarpSq[gl_WorkGroupSize.x];
        shared float sWarpFree[gl_WorkGroupSize.x];
        shared float sWgPeak;

        void main() {
            uint lid = gl_LocalInvocationID.x;
            uint v = gl_GlobalInvocationID.x;
            uint wg = gl_WorkGroupID.x;

            if (v < 96u) {
                poolInt[v] = 0;
            }

            vec3 g = vec3(0.0);
            float freeF = 0.0;
            if (v < HAIR_NODES) {
                if ((pinInfo[v].z & 1u) == 0u) {
                    g = gradIn[v].xyz;
                    freeF = 1.0;
                }
                rawGrad[v] = vec4(g, gradIn[v].w);
            }

            float p = max(abs(g.x), max(abs(g.y), abs(g.z)));
            float wp = subgroupMax(p);
            float wf = subgroupAdd(freeF);
            if (subgroupElect()) {
                sWarpMax[gl_SubgroupID] = wp;
                sWarpFree[gl_SubgroupID] = wf;
            }
            barrier();

            if (lid == 0u) {
                float mp = 0.0;
                float tf = 0.0;
                for (uint s = 0u; s < gl_NumSubgroups; s++) {
                    mp = max(mp, sWarpMax[s]);
                    tf += sWarpFree[s];
                }
                sWgPeak = mp;
                sWarpFree[0] = tf;
            }
            barrier();

            float wgPeak = sWgPeak;
            vec3 scaled = wgPeak > 0.0 ? (g / wgPeak) : vec3(0.0);
            float wsq = subgroupAdd(dot(scaled, scaled));
            if (subgroupElect()) {
                sWarpSq[gl_SubgroupID] = wsq;
            }
            barrier();

            if (lid == 0u) {
                float tsq = 0.0;
                for (uint s = 0u; s < gl_NumSubgroups; s++) {
                    tsq += sWarpSq[s];
                }
                wgStats[wg] = vec4(wgPeak, tsq, sWarpFree[0], 0.0);
            }
        }
        """;

    public static string BuildHairNedoEncodeShader() => CommonHeader96 + $$"""
        layout(std430, set = 0, binding = 0) readonly buffer RawGradBuf { vec4 rawGrad[]; };
        layout(std430, set = 0, binding = 1) readonly buffer HistoryBuf { vec4 hist[]; };
        layout(std430, set = 0, binding = 2) readonly buffer PinInfoBuf { uvec4 pinInfo[]; };
        layout(std430, set = 0, binding = 3) readonly buffer LogScaleBuf { vec4 logScale[]; };
        layout(std430, set = 0, binding = 4) readonly buffer WgStatBuf { vec4 wgStats[]; };
        layout(std430, set = 0, binding = 5) readonly buffer WeightsBuf { uint wHalf[]; };
        layout(std430, set = 0, binding = 6) writeonly buffer H0Buf { uint h0Half[]; };
        layout(std430, set = 0, binding = 7) writeonly buffer VNormBuf { uint vNormHalf[]; };

        layout(push_constant) uniform Push {
            float layerNormEps;
            uint lsSlot;
        } pc;

        shared float sGradRms;
        shared float sFeat[4][9];
        shared float sAct[4][96];
        shared float sPeakWG[gl_WorkGroupSize.x];
        shared float sSqWG[gl_WorkGroupSize.x];
        shared float sFreeWG[gl_WorkGroupSize.x];

        void main() {
            uint tid = gl_LocalInvocationID.x;
            uint vBase = gl_WorkGroupID.x * 4u;

            vec4 st = (tid < WG_COUNT) ? wgStats[tid] : vec4(0.0);
            float wPeak = subgroupMax(st.x);
            float wFree = subgroupAdd(st.z);
            if (subgroupElect()) {
                sPeakWG[gl_SubgroupID] = wPeak;
                sFreeWG[gl_SubgroupID] = wFree;
            }
            barrier();

            if (tid == 0u) {
                float gp = 0.0;
                float fs = 0.0;
                for (uint s = 0u; s < gl_NumSubgroups; s++) {
                    gp = max(gp, sPeakWG[s]);
                    fs += sFreeWG[s];
                }
                sPeakWG[0] = gp;
                sFreeWG[0] = fs;
            }
            barrier();

            float globalPeak = sPeakWG[0];
            float denom = globalPeak > 0.0 ? globalPeak : 1.0;
            float ratio = st.x / denom;
            float sqTerm = (tid < WG_COUNT) ? (st.y * ratio * ratio) : 0.0;
            float wSq = subgroupAdd(sqTerm);
            if (subgroupElect()) {
                sSqWG[gl_SubgroupID] = wSq;
            }
            barrier();

            if (tid == 0u) {
                float sumSq = 0.0;
                for (uint s = 0u; s < gl_NumSubgroups; s++) {
                    sumSq += sSqWG[s];
                }
                const float TINY = 1.17549435e-38;
                sGradRms = max(globalPeak * sqrt(max(sumSq / max(sFreeWG[0] * 3.0, 1.0), TINY)), TINY);
            }
            barrier();

            if (tid < 4u) {
                const float TINY = 1.17549435e-38;
                uint v = vBase + tid;
                bool pinned = (pinInfo[v].z & 1u) != 0u;
                vec3 rg = rawGrad[v].xyz;
                vec3 lg = pinned ? vec3(0.0) : hist[v * 2u].xyz;
                vec3 lu = pinned ? vec3(0.0) : hist[v * 2u + 1u].xyz;
                vec3 updScale = max(exp(logScale[pc.lsSlot].xyz), vec3(TINY));
                float gr = sGradRms;
                sFeat[tid][0] = softClip(rg.x / gr);
                sFeat[tid][1] = softClip(rg.y / gr);
                sFeat[tid][2] = softClip(rg.z / gr);
                sFeat[tid][3] = softClip(lg.x / gr);
                sFeat[tid][4] = softClip(lg.y / gr);
                sFeat[tid][5] = softClip(lg.z / gr);
                sFeat[tid][6] = softClip(lu.x / updScale.x);
                sFeat[tid][7] = softClip(lu.y / updScale.y);
                sFeat[tid][8] = softClip(lu.z / updScale.z);
            }
            barrier();

            vec2 bA = unpackHalf2x16(wHalf[{{NedoWeights.HalfOffBiasA}}u + tid]);
            float a0 = bA.x;
            float a1 = a0, a2 = a0, a3 = a0;
            for (uint p = 0u; p < 5u; p++) {
                vec2 w2 = unpackHalf2x16(wHalf[{{NedoWeights.HalfOffEncW1}}u + p * 96u + tid]);
                uint k0 = p * 2u;
                float f0_0 = sFeat[0][k0], f1_0 = sFeat[1][k0], f2_0 = sFeat[2][k0], f3_0 = sFeat[3][k0];
                float f0_1 = (k0 + 1u < 9u) ? sFeat[0][k0 + 1u] : 0.0;
                float f1_1 = (k0 + 1u < 9u) ? sFeat[1][k0 + 1u] : 0.0;
                float f2_1 = (k0 + 1u < 9u) ? sFeat[2][k0 + 1u] : 0.0;
                float f3_1 = (k0 + 1u < 9u) ? sFeat[3][k0 + 1u] : 0.0;
                a0 = fma(w2.x, f0_0, fma(w2.y, f0_1, a0));
                a1 = fma(w2.x, f1_0, fma(w2.y, f1_1, a1));
                a2 = fma(w2.x, f2_0, fma(w2.y, f2_1, a2));
                a3 = fma(w2.x, f3_0, fma(w2.y, f3_1, a3));
            }
            sAct[0][tid] = silu(a0);
            sAct[1][tid] = silu(a1);
            sAct[2][tid] = silu(a2);
            sAct[3][tid] = silu(a3);
            barrier();

            float e0 = bA.y;
            float e1 = e0, e2 = e0, e3 = e0;
            for (uint p = 0u; p < 48u; p++) {
                vec2 w2 = unpackHalf2x16(wHalf[{{NedoWeights.HalfOffEncW2}}u + p * 96u + tid]);
                uint k0 = p * 2u;
                uint k1 = k0 + 1u;
                e0 = fma(w2.x, sAct[0][k0], fma(w2.y, sAct[0][k1], e0));
                e1 = fma(w2.x, sAct[1][k0], fma(w2.y, sAct[1][k1], e1));
                e2 = fma(w2.x, sAct[2][k0], fma(w2.y, sAct[2][k1], e2));
                e3 = fma(w2.x, sAct[3][k0], fma(w2.y, sAct[3][k1], e3));
            }

            vec4 eVec = vec4(e0, e1, e2, e3);
            vec4 mean4 = wgSum4(eVec) / 96.0;
            vec4 diff4 = eVec - mean4;
            vec4 invStd4 = inversesqrt(wgSum4(diff4 * diff4) / 96.0 + vec4(pc.layerNormEps));
            vec2 n1 = unpackHalf2x16(wHalf[{{NedoWeights.HalfOffNorm1}}u + tid]);
            vec4 vnVec = (diff4 * invStd4) * n1.x + n1.y;

            sAct[0][tid] = eVec.x; sAct[1][tid] = eVec.y; sAct[2][tid] = eVec.z; sAct[3][tid] = eVec.w;
            barrier();
            uint bSlot = tid >= 48u ? 1u : 0u;
            uint pPair = tid >= 48u ? tid - 48u : tid;
            h0Half[(vBase + bSlot) * 48u + pPair] = packHalf2x16(vec2(sAct[bSlot][pPair * 2u], sAct[bSlot][pPair * 2u + 1u]));
            h0Half[(vBase + bSlot + 2u) * 48u + pPair] = packHalf2x16(vec2(sAct[bSlot + 2u][pPair * 2u], sAct[bSlot + 2u][pPair * 2u + 1u]));
            barrier();

            sAct[0][tid] = vnVec.x; sAct[1][tid] = vnVec.y; sAct[2][tid] = vnVec.z; sAct[3][tid] = vnVec.w;
            barrier();
            vNormHalf[(vBase + bSlot) * 48u + pPair] = packHalf2x16(vec2(sAct[bSlot][pPair * 2u], sAct[bSlot][pPair * 2u + 1u]));
            vNormHalf[(vBase + bSlot + 2u) * 48u + pPair] = packHalf2x16(vec2(sAct[bSlot + 2u][pPair * 2u], sAct[bSlot + 2u][pPair * 2u + 1u]));
        }
        """;

    public static string BuildHairNedoUpdateShader() => CommonHeader96 + $$"""
        layout(std430, set = 0, binding = 0) readonly buffer VNormBuf { uint vNormHalf[]; };
        layout(std430, set = 0, binding = 1) readonly buffer H0Buf { uint h0Half[]; };
        layout(std430, set = 0, binding = 2) readonly buffer PinInfoBuf { uvec4 pinInfo[]; };
        layout(std430, set = 0, binding = 3) readonly buffer WeightsBuf { uint wHalf[]; };
        layout(std430, set = 0, binding = 4) writeonly buffer DirBuf { vec4 dirOut[]; };
        layout(std430, set = 0, binding = 5) buffer PoolBuf { int poolInt[]; };

        layout(push_constant) uniform Push {
            float layerNormEps;
            uint lsSlot;
        } pc;

        shared uint sNbr[4][5];
        shared uint sDeg[4];
        shared float sIn[4][96];
        shared float sMlpTmp[4][96];
        shared uint sMlpH[4][192];
        shared vec4 sDirRed[96];
        shared float sDir[4][3];

        void main() {
            uint tid = gl_LocalInvocationID.x;
            uint vBase = gl_WorkGroupID.x * 4u;

            if (tid < 4u) {
                uint vb = vBase + tid;
                uint g = vb / GUIDE_NODES;
                uint k = vb - g * GUIDE_NODES;
                uvec4 pi = pinInfo[vb];
                sNbr[tid][0] = vb;
                uint d = 1u;
                if (k > 0u) sNbr[tid][d++] = vb - 1u;
                if (k + 1u < GUIDE_NODES) sNbr[tid][d++] = vb + 1u;
                if (pi.x != g) {
                    uint n1 = pi.x * GUIDE_NODES + k;
                    if (n1 < HAIR_NODES) sNbr[tid][d++] = n1;
                }
                if (pi.y != g && pi.y != pi.x) {
                    uint n2 = pi.y * GUIDE_NODES + k;
                    if (n2 < HAIR_NODES) sNbr[tid][d++] = n2;
                }
                sDeg[tid] = d;
            }
            barrier();

            uint pCh = tid >> 1u;
            bool hiCh = (tid & 1u) != 0u;
            for (uint b = 0u; b < 4u; b++) {
                uint d = sDeg[b];
                float sum = 0.0;
                for (uint n = 0u; n < d; n++) {
                    vec2 vh = unpackHalf2x16(vNormHalf[sNbr[b][n] * 48u + pCh]);
                    sum += hiCh ? vh.y : vh.x;
                }
                sIn[b][tid] = sum / float(d);
            }
            barrier();

            vec2 bB = unpackHalf2x16(wHalf[{{NedoWeights.HalfOffBiasB}}u + tid]);
            float p0 = bB.x;
            float p1 = p0, p2 = p0, p3 = p0;
            for (uint p = 0u; p < 48u; p++) {
                vec2 w2 = unpackHalf2x16(wHalf[{{NedoWeights.HalfOffProjW}}u + p * 96u + tid]);
                uint c0 = p * 2u;
                uint c1 = c0 + 1u;
                p0 = fma(w2.x, sIn[0][c0], fma(w2.y, sIn[0][c1], p0));
                p1 = fma(w2.x, sIn[1][c0], fma(w2.y, sIn[1][c1], p1));
                p2 = fma(w2.x, sIn[2][c0], fma(w2.y, sIn[2][c1], p2));
                p3 = fma(w2.x, sIn[3][c0], fma(w2.y, sIn[3][c1], p3));
            }
            vec2 hh0 = unpackHalf2x16(h0Half[(vBase + 0u) * 48u + pCh]);
            vec2 hh1 = unpackHalf2x16(h0Half[(vBase + 1u) * 48u + pCh]);
            vec2 hh2 = unpackHalf2x16(h0Half[(vBase + 2u) * 48u + pCh]);
            vec2 hh3 = unpackHalf2x16(h0Half[(vBase + 3u) * 48u + pCh]);
            float x0 = (hiCh ? hh0.y : hh0.x) + p0;
            float x1 = (hiCh ? hh1.y : hh1.x) + p1;
            float x2 = (hiCh ? hh2.y : hh2.x) + p2;
            float x3 = (hiCh ? hh3.y : hh3.x) + p3;

            vec4 xVec = vec4(x0, x1, x2, x3);
            vec4 mean4_1 = wgSum4(xVec) / 96.0;
            vec4 diff4_1 = xVec - mean4_1;
            vec4 invStd4_1 = inversesqrt(wgSum4(diff4_1 * diff4_1) / 96.0 + vec4(pc.layerNormEps));
            vec2 n2 = unpackHalf2x16(wHalf[{{NedoWeights.HalfOffNorm2}}u + tid]);
            vec4 ln2 = (diff4_1 * invStd4_1) * n2.x + n2.y;
            sIn[0][tid] = ln2.x; sIn[1][tid] = ln2.y; sIn[2][tid] = ln2.z; sIn[3][tid] = ln2.w;
            barrier();

            vec2 mb0 = unpackHalf2x16(wHalf[{{NedoWeights.HalfOffMlpB1}}u + tid]);
            vec2 mb1 = unpackHalf2x16(wHalf[{{NedoWeights.HalfOffMlpB1}}u + 96u + tid]);
            uint bSlot = tid >= 48u ? 1u : 0u;
            uint pPair = tid >= 48u ? tid - 48u : tid;
            for (uint t = 0u; t < 4u; t++) {
                float m0 = t == 0u ? mb0.x : (t == 1u ? mb0.y : (t == 2u ? mb1.x : mb1.y));
                float m1 = m0, m2 = m0, m3 = m0;
                uint tOff = {{NedoWeights.HalfOffMlpW1}}u + t * 4608u;
                for (uint p = 0u; p < 48u; p++) {
                    vec2 w2 = unpackHalf2x16(wHalf[tOff + p * 96u + tid]);
                    uint c0 = p * 2u;
                    uint c1 = c0 + 1u;
                    m0 = fma(w2.x, sIn[0][c0], fma(w2.y, sIn[0][c1], m0));
                    m1 = fma(w2.x, sIn[1][c0], fma(w2.y, sIn[1][c1], m1));
                    m2 = fma(w2.x, sIn[2][c0], fma(w2.y, sIn[2][c1], m2));
                    m3 = fma(w2.x, sIn[3][c0], fma(w2.y, sIn[3][c1], m3));
                }
                sMlpTmp[0][tid] = gelu(m0);
                sMlpTmp[1][tid] = gelu(m1);
                sMlpTmp[2][tid] = gelu(m2);
                sMlpTmp[3][tid] = gelu(m3);
                barrier();
                sMlpH[bSlot][t * 48u + pPair] = packHalf2x16(vec2(sMlpTmp[bSlot][pPair * 2u], sMlpTmp[bSlot][pPair * 2u + 1u]));
                sMlpH[bSlot + 2u][t * 48u + pPair] = packHalf2x16(vec2(sMlpTmp[bSlot + 2u][pPair * 2u], sMlpTmp[bSlot + 2u][pPair * 2u + 1u]));
                barrier();
            }

            float o0 = x0 + bB.y;
            float o1 = x1 + bB.y;
            float o2 = x2 + bB.y;
            float o3 = x3 + bB.y;
            for (uint p = 0u; p < 192u; p++) {
                vec2 w2 = unpackHalf2x16(wHalf[{{NedoWeights.HalfOffMlpW2}}u + p * 96u + tid]);
                vec2 h0v = unpackHalf2x16(sMlpH[0][p]);
                vec2 h1v = unpackHalf2x16(sMlpH[1][p]);
                vec2 h2v = unpackHalf2x16(sMlpH[2][p]);
                vec2 h3v = unpackHalf2x16(sMlpH[3][p]);
                o0 = fma(w2.x, h0v.x, fma(w2.y, h0v.y, o0));
                o1 = fma(w2.x, h1v.x, fma(w2.y, h1v.y, o1));
                o2 = fma(w2.x, h2v.x, fma(w2.y, h2v.y, o2));
                o3 = fma(w2.x, h3v.x, fma(w2.y, h3v.y, o3));
            }

            const float poolScale = 4194304.0 / float(HAIR_NODES);
            vec4 oVec = vec4(o0, o1, o2, o3);
            vec4 mean4_2 = wgSum4(oVec) / 96.0;
            vec4 diff4_2 = oVec - mean4_2;
            vec4 invStd4_2 = inversesqrt(wgSum4(diff4_2 * diff4_2) / 96.0 + vec4(pc.layerNormEps));
            vec2 onw = unpackHalf2x16(wHalf[{{NedoWeights.HalfOffOutNorm}}u + tid]);
            vec4 nvVec = (diff4_2 * invStd4_2) * onw.x + onw.y;
            sIn[0][tid] = nvVec.x; sIn[1][tid] = nvVec.y; sIn[2][tid] = nvVec.z; sIn[3][tid] = nvVec.w;
            int qSum = int(round(clamp(nvVec.x, -64.0, 64.0) * poolScale))
                     + int(round(clamp(nvVec.y, -64.0, 64.0) * poolScale))
                     + int(round(clamp(nvVec.z, -64.0, 64.0) * poolScale))
                     + int(round(clamp(nvVec.w, -64.0, 64.0) * poolScale));
            atomicAdd(poolInt[tid], qSum);
            barrier();

            vec2 bC = unpackHalf2x16(wHalf[{{NedoWeights.HalfOffBiasC}}u + tid]);
            float d0 = bC.x;
            float d1 = d0, d2 = d0, d3 = d0;
            for (uint p = 0u; p < 48u; p++) {
                vec2 w2 = unpackHalf2x16(wHalf[{{NedoWeights.HalfOffDirW1}}u + p * 96u + tid]);
                uint c0 = p * 2u;
                uint c1 = c0 + 1u;
                d0 = fma(w2.x, sIn[0][c0], fma(w2.y, sIn[0][c1], d0));
                d1 = fma(w2.x, sIn[1][c0], fma(w2.y, sIn[1][c1], d1));
                d2 = fma(w2.x, sIn[2][c0], fma(w2.y, sIn[2][c1], d2));
                d3 = fma(w2.x, sIn[3][c0], fma(w2.y, sIn[3][c1], d3));
            }
            // All lanes still read sIn. Reuse the now idle MLP scratch for the output.
            sMlpTmp[0][tid] = silu(d0);
            sMlpTmp[1][tid] = silu(d1);
            sMlpTmp[2][tid] = silu(d2);
            sMlpTmp[3][tid] = silu(d3);
            barrier();

            uint vbDir = tid / 24u;
            uint qDir = tid - vbDir * 24u;
            uint pD0 = qDir * 2u;
            uint pD1 = pD0 + 1u;
            vec2 si0 = vec2(sMlpTmp[vbDir][pD0 * 2u], sMlpTmp[vbDir][pD0 * 2u + 1u]);
            vec2 si1 = vec2(sMlpTmp[vbDir][pD1 * 2u], sMlpTmp[vbDir][pD1 * 2u + 1u]);
            float da0 = dot(unpackHalf2x16(wHalf[{{NedoWeights.HalfOffDirW2}}u + 0u + pD0]), si0)
                      + dot(unpackHalf2x16(wHalf[{{NedoWeights.HalfOffDirW2}}u + 0u + pD1]), si1);
            float da1 = dot(unpackHalf2x16(wHalf[{{NedoWeights.HalfOffDirW2}}u + 48u + pD0]), si0)
                      + dot(unpackHalf2x16(wHalf[{{NedoWeights.HalfOffDirW2}}u + 48u + pD1]), si1);
            float da2 = dot(unpackHalf2x16(wHalf[{{NedoWeights.HalfOffDirW2}}u + 96u + pD0]), si0)
                      + dot(unpackHalf2x16(wHalf[{{NedoWeights.HalfOffDirW2}}u + 96u + pD1]), si1);
            sDirRed[tid] = vec4(da0, da1, da2, 0.0);
            barrier();

            if (tid < 12u) {
                uint b = tid / 3u;
                uint c = tid - b * 3u;
                vec2 sb0 = unpackHalf2x16(wHalf[{{NedoWeights.HalfOffSmallBias}}u + 0u]);
                vec2 sb1 = unpackHalf2x16(wHalf[{{NedoWeights.HalfOffSmallBias}}u + 1u]);
                float acc = c == 0u ? sb0.x : (c == 1u ? sb0.y : sb1.x);
                for (uint k = 0u; k < 24u; k++) acc += sDirRed[b * 24u + k][c];
                sDir[b][c] = safeTanh(acc);
            }
            barrier();

            if (tid < 4u) {
                dirOut[vBase + tid] = vec4(sDir[tid][0], sDir[tid][1], sDir[tid][2], 0.0);
            }
        }
        """;

    public static string BuildHairNedoFinishShader() => CommonHeader96 + $$"""
        layout(std430, set = 0, binding = 0) readonly buffer PoolBuf { int poolInt[]; };
        layout(std430, set = 0, binding = 1) readonly buffer DirBuf { vec4 dirOut[]; };
        layout(std430, set = 0, binding = 2) readonly buffer RawGradBuf { vec4 rawGrad[]; };
        layout(std430, set = 0, binding = 3) readonly buffer PinInfoBuf { uvec4 pinInfo[]; };
        layout(std430, set = 0, binding = 4) readonly buffer TargetBuf { vec4 target[]; };
        layout(std430, set = 0, binding = 5) readonly buffer HeadSdf { uint sdfHalf[]; };
        layout(std430, set = 0, binding = 6) readonly buffer WeightsBuf { uint wHalf[]; };
        layout(std430, set = 0, binding = 7) buffer LogScaleBuf { vec4 logScale[]; };
        layout(std430, set = 0, binding = 8) buffer CandBuf { vec4 cand[]; };
        layout(std430, set = 0, binding = 9) writeonly buffer HistoryBuf { vec4 hist[]; };

        layout(std430, set = 0, binding = 10) readonly buffer HairFrameParams {
            mat4 headWorldEye;
            mat4 jawToHead;
            vec4 gravAndReset;
            vec4 dtDampScale;
            vec4 windAndInitLs;
            vec4 capA[16];
            vec4 capB[16];
        };

        layout(push_constant) uniform Push {
            float maxLogScale;
            uint lsSlot;
        } pc;

        shared float sPool[96];
        shared float sSH[96];
        shared vec3 sStepScale;
        """ + "\n" + SdfHelper + "\n" + $$"""
        void main() {
            uint lid = gl_LocalInvocationID.x;
            uint v = gl_GlobalInvocationID.x;

            sPool[lid] = float(poolInt[lid]) / 4194304.0;
            barrier();

            vec2 bC = unpackHalf2x16(wHalf[{{NedoWeights.HalfOffBiasC}}u + lid]);
            float acc = bC.y;
            for (uint p = 0u; p < 48u; p++) {
                vec2 w2 = unpackHalf2x16(wHalf[{{NedoWeights.HalfOffScaleW1}}u + p * 96u + lid]);
                acc = fma(w2.x, sPool[p * 2u], fma(w2.y, sPool[p * 2u + 1u], acc));
            }
            sSH[lid] = silu(acc);
            barrier();

            vec2 h2 = lid < 48u ? vec2(sSH[lid * 2u], sSH[lid * 2u + 1u]) : vec2(0.0);
            float p0 = lid < 48u ? dot(unpackHalf2x16(wHalf[{{NedoWeights.HalfOffScaleW2}}u + 0u + lid]), h2) : 0.0;
            float p1 = lid < 48u ? dot(unpackHalf2x16(wHalf[{{NedoWeights.HalfOffScaleW2}}u + 48u + lid]), h2) : 0.0;
            float p2 = lid < 48u ? dot(unpackHalf2x16(wHalf[{{NedoWeights.HalfOffScaleW2}}u + 96u + lid]), h2) : 0.0;
            vec4 sum3 = wgSum4(vec4(p0, p1, p2, 0.0));

            if (lid == 0u) {
                vec2 sb1 = unpackHalf2x16(wHalf[{{NedoWeights.HalfOffSmallBias}}u + 1u]);
                vec2 sb2 = unpackHalf2x16(wHalf[{{NedoWeights.HalfOffSmallBias}}u + 2u]);
                vec3 acc2 = sum3.xyz + vec3(sb1.y, sb2.x, sb2.y);
                vec3 ctrl = vec3(
                    2.0 * safeTanh(0.5 * acc2.x) - 1.0,
                    2.0 * safeTanh(0.5 * acc2.y) - 1.0,
                    2.0 * safeTanh(0.5 * acc2.z) - 1.0);
                vec3 prevLs = logScale[pc.lsSlot].xyz;
                if (any(isnan(prevLs)) || any(isinf(prevLs))) {
                    prevLs = vec3(-4.605);
                }
                vec3 minLs = mix(vec3(-5.2), vec3(-6.8), clamp(capB[0].w, 0.0, 1.0));
                vec3 newLs = clamp(prevLs + ctrl, minLs, vec3(pc.maxLogScale));
                if (gl_WorkGroupID.x == 0u) {
                    logScale[1u - pc.lsSlot] = vec4(newLs, 0.0);
                }
                sStepScale = exp(newLs);
            }
            barrier();

            if (v >= HAIR_NODES) return;

            vec3 cur = cand[v].xyz;
            vec3 tgtV = target[v].xyz;
            if (any(isnan(cur)) || any(isinf(cur))) {
                cur = tgtV;
            }
            vec3 dv = dirOut[v].xyz * sStepScale;
            if (any(isnan(dv)) || any(isinf(dv))) {
                dv = vec3(0.0);
            }
            // One-dimensional minimizer of a positive local quadratic along the
            // learned step. Geometry/contact projections still run afterwards.
            vec4 model = rawGrad[v];
            if (model.w > 0.0) {
                float descent = -dot(model.xyz, dv);
                float curvature = model.w * dot(dv, dv);
                dv *= clamp(descent / max(curvature, 1e-24), 0.0, 1.0);
            }
            vec3 proposed = cur + dv;

            uvec4 pi = pinInfo[v];
            if ((pi.z & 1u) != 0u) {
                proposed = tgtV;
            } else {
                uint g = v / GUIDE_NODES;
                uint k = v - g * GUIDE_NODES;
                float fracF = float(k) / float(GUIDE_NODES - 1u);
                float clearF = (k <= 2u) ? 0.014 : 0.020;
                vec3 lp = proposed * 10.0;
                if (!any(lessThan(lp, SDF_MIN - 0.12)) && !any(greaterThan(lp, SDF_MAX + 0.12))) {
                    vec3 gradL;
                    float sdf = sampleHeadSdfNormal(lp, gradL);
                    if (sdf < clearF) {
                        lp += gradL * (clearF - sdf);
                        proposed = lp * 0.1;
                    }
                }
                float uprightF = clamp(capB[0].w, 0.0, 1.0);
                if (dtDampScale.w < 0.5 && k >= 2u && uprightF > 0.35) {
                    vec3 flp = proposed * 10.0;
                    if (flp.y >= 17.0 && flp.y <= 18.28 && flp.z > 0.16) {
                        float dxF = flp.x + 0.035;
                        float axF = abs(dxF);
                        if (axF < 0.86) {
                            float sgnF = dxF >= 0.0 ? 1.0 : -1.0;
                            flp.x = -0.035 + sgnF * 0.86;
                            flp.z = min(flp.z, 0.14);
                            if (!any(lessThan(flp, SDF_MIN - 0.12)) && !any(greaterThan(flp, SDF_MAX + 0.12))) {
                                vec3 gradF;
                                float sdfF = sampleHeadSdfNormal(flp, gradF);
                                if (sdfF < clearF) flp += gradF * (clearF - sdfF);
                            }
                            proposed = flp * 0.1;
                        }
                    }
                }
                for (uint c = 2u; c < 16u; c++) {
                    float r = capA[c].w;
                    if (r <= 1e-4) continue;
                    vec3 q = closestPointOnSegment(proposed, capA[c].xyz, capB[c].xyz);
                    vec3 sep = proposed - q;
                    float d = length(sep);
                    float minR = r + 0.002;
                    if (d < minR) {
                        vec3 nrm = d > 1e-6 ? (sep / d) : vec3(0.0, 1.0, 0.0);
                        proposed = q + nrm * minR;
                    }
                }
                float segLen = uintBitsToFloat(pi.w);
                vec3 rootPos = target[g * GUIDE_NODES].xyz;
                float maxRootDist = max(0.06, float(k) * segLen * 1.35 + 0.04);
                vec3 fromRoot = proposed - rootPos;
                float rd = length(fromRoot);
                if (rd > maxRootDist && rd > 1e-6) {
                    proposed = rootPos + fromRoot * (maxRootDist / rd);
                }
                float uprightDisp = dtDampScale.w > 0.5 ? (0.008 + 0.045 * fracF * fracF) : (0.012 + 0.115 * fracF * fracF);
                float freeDisp = dtDampScale.w > 0.5 ? max(uprightDisp, maxRootDist * 0.65) : max(uprightDisp, maxRootDist * 2.2);
                float maxDisp = mix(freeDisp, uprightDisp, uprightF * uprightF);
                vec3 fromTgt = proposed - tgtV;
                float td = length(fromTgt);
                if (td > maxDisp && td > 1e-6) {
                    proposed = tgtV + fromTgt * (maxDisp / td);
                }
                if (any(isnan(proposed)) || any(isinf(proposed))) {
                    proposed = tgtV;
                }
            }

            cand[v] = vec4(proposed, 1.0);
            hist[v * 2u] = vec4(rawGrad[v].xyz, 0.0);
            hist[v * 2u + 1u] = vec4(proposed - cur, 0.0);
        }
        """;

    public static string BuildHairExportShader() => CommonHeader + """
        layout(std430, set = 0, binding = 0) readonly buffer RestMetaBuf { vec4 restLocalMeta[]; };
        layout(std430, set = 0, binding = 1) readonly buffer CandBuf { vec4 cand[]; };
        layout(std430, set = 0, binding = 2) buffer PosBuf { vec4 pos[]; };
        layout(std430, set = 0, binding = 3) buffer VelBuf { vec4 vel[]; };
        layout(std430, set = 0, binding = 4) writeonly buffer PrevVelBuf { vec4 prevVel[]; };
        layout(std430, set = 0, binding = 5) writeonly buffer OutNodesBuf { vec4 outNodes[]; };
        layout(std430, set = 0, binding = 6) readonly buffer TargetBuf { vec4 target[]; };
        layout(std430, set = 0, binding = 7) readonly buffer PinInfoBuf { uvec4 pinInfo[]; };
        layout(std430, set = 0, binding = 8) readonly buffer HairFrameParams {
            mat4 headWorldEye;
            mat4 jawToHead;
            vec4 gravAndReset;
            vec4 dtDampScale;
            vec4 windAndInitLs;
            vec4 capA[16];
            vec4 capB[16];
        };
        layout(std430, set = 0, binding = 9) readonly buffer HeadSdf { uint sdfHalf[]; };

        layout(push_constant) uniform Push {
            float dt;
        } pc;
        """ + SdfHelper + """
        void main() {
            uint g = gl_GlobalInvocationID.x;
            if (g >= 320u) return;

            float uprightE = clamp(capB[0].w, 0.0, 1.0);
            float invW = 1.0 - smoothstep(0.0, 0.85, uprightE);
            bool isBeardE = dtDampScale.w > 0.5;
            float dt = max(pc.dt, 1e-4);
            float gMag = length(gravAndReset.xyz);
            vec3 gDir = gMag > 1e-4 ? (gravAndReset.xyz / gMag) : vec3(0.0, -1.0, 0.0);

            uint baseV = g * GUIDE_NODES;
            vec3 rootPos = target[baseV].xyz;
            vec3 pts[14];
            bool pins[14];
            float segs[14];

            if (invW > 0.02) {
                pts[0] = rootPos;
                pins[0] = true;
                segs[0] = 0.0;
                for (uint k = 1u; k < GUIDE_NODES; k++) {
                    uint vk = baseV + k;
                    uvec4 pik = pinInfo[vk];
                    pins[k] = (pik.z & 1u) != 0u;
                    segs[k] = uintBitsToFloat(pik.w);
                    if (pins[k]) {
                        pts[k] = target[vk].xyz;
                    } else if (gravAndReset.w > 0.5) {
                        vec3 restStep = target[vk].xyz - target[vk - 1u].xyz;
                        float rLen = length(restStep);
                        vec3 restDir = rLen > 1e-5 ? (restStep / rLen) : gDir;
                        vec3 blended = mix(restDir, gDir, invW * 0.92);
                        vec3 dir = dot(blended, blended) > 1e-10 ? normalize(blended) : gDir;
                        pts[k] = pts[k - 1u] + dir * segs[k];
                    } else {
                        vec3 dampV = vel[vk].xyz * exp(-4.2 * dt);
                        vec3 gAcc = gravAndReset.xyz * (isBeardE ? 0.65 : 1.0);
                        vec3 sPull = (target[vk].xyz - pos[vk].xyz) * (isBeardE ? 14.0 : (3.0 * pow(tipRemainder(k), 2.2)));
                        pts[k] = pos[vk].xyz + dampV * dt + (gAcc + sPull) * (dt * dt);
                    }
                }
                for (int pass = 0; pass < 3; pass++) {
                    for (uint k = 1u; k < GUIDE_NODES; k++) {
                        if (pins[k]) continue;
                        vec3 pk = pts[k];
                        vec3 dVec = pk - pts[k - 1u];
                        float dLen = length(dVec);
                        if (dLen > 1e-6 && segs[k] > 1e-5) {
                            pk = pts[k - 1u] + dVec * (segs[k] / dLen);
                        }
                        vec3 lp = pk * 10.0;
                        float clearE = (k <= 2u) ? 0.016 : 0.024;
                        if (!any(lessThan(lp, SDF_MIN - 0.12)) && !any(greaterThan(lp, SDF_MAX + 0.12))) {
                            vec3 gradL;
                            float sdf = sampleHeadSdfNormal(lp, gradL);
                            if (sdf < clearE) {
                                lp += gradL * (clearE - sdf);
                                pk = lp * 0.1;
                            }
                        }
                        for (uint c = 2u; c < 16u; c++) {
                            float r = capA[c].w;
                            if (r <= 1e-4) continue;
                            vec3 q = closestPointOnSegment(pk, capA[c].xyz, capB[c].xyz);
                            vec3 sep = pk - q;
                            float d = length(sep);
                            float minR = r + 0.002;
                            if (d < minR) {
                                vec3 nrm = d > 1e-6 ? (sep / d) : vec3(0.0, 1.0, 0.0);
                                pk = q + nrm * minR;
                            }
                        }
                        vec3 dAfter = pk - pts[k - 1u];
                        float dAfterLen = length(dAfter);
                        if (dAfterLen > segs[k] * 1.03 && segs[k] > 1e-5) {
                            pk = pts[k - 1u] + dAfter * (segs[k] * 1.03 / dAfterLen);
                        }
                        pts[k] = pk;
                    }
                }
            }

            vec3 prevP = rootPos;
            for (uint k = 0u; k < GUIDE_NODES; k++) {
                uint v = baseV + k;
                vec3 pOld = pos[v].xyz;
                vec3 vOld = vel[v].xyz;
                vec3 pNew = cand[v].xyz;
                vec3 tgtV = target[v].xyz;
                uvec4 pi = pinInfo[v];
                bool pinned = (pi.z & 1u) != 0u;
                float segLen = uintBitsToFloat(pi.w);
                float maxRootDist = max(0.06, float(k) * segLen * 1.25 + 0.06);

                vec3 vNew;
                if (pinned) {
                    pNew = tgtV;
                    vNew = vec3(0.0);
                } else {
                    if (k >= 1u) {
                        if (any(isnan(pNew)) || any(isinf(pNew)) || any(isnan(tgtV)) || any(isinf(tgtV)) || length(pNew - rootPos) > maxRootDist + 0.35) {
                            pNew = (invW > 0.02) ? pts[k] : tgtV;
                        } else {
                            vec3 dVec = pNew - prevP;
                            float dLen = length(dVec);
                            if (dLen > 1e-6 && segLen > 1e-5) {
                                vec3 clamped = prevP + dVec * (segLen / dLen);
                                float blendLen = mix(1.0, 0.55, uprightE);
                                if (dLen > segLen * 1.08) blendLen = 1.0;
                                pNew = mix(pNew, clamped, blendLen);
                            }
                        }
                        if (invW > 0.02) {
                            pNew = mix(pNew, pts[k], invW);
                            vec3 dMix = pNew - prevP;
                            float dMixLen = length(dMix);
                            if (dMixLen > segLen * 1.05 && segLen > 1e-5) {
                                pNew = prevP + dMix * (segLen * 1.05 / dMixLen);
                            }
                        }
                    } else if (any(isnan(pNew)) || any(isinf(pNew)) || any(isnan(tgtV)) || any(isinf(tgtV))) {
                        pNew = tgtV;
                    }
                    // An inverted groom can snap to its hanging pose on reset. That is not motion.
                    if (any(isnan(pNew)) || any(isinf(pNew))) pNew = tgtV;
                    vNew = gravAndReset.w > 0.5 ? vec3(0.0) : (pNew - pOld) / dt;
                    if (any(isnan(vNew)) || any(isinf(vNew))) vNew = vec3(0.0);
                    float vLen = length(vNew);
                    float maxV = mix(3.2, 1.8, uprightE);
                    // The length projection may move a point further than its solver
                    // candidate. Do not turn that extra distance into kinetic energy.
                    // Keep the independent hanging solve free to take its gravity step.
                    if (invW <= 0.02) {
                        vec3 candidateV = (cand[v].xyz - pOld) / dt;
                        float speedBudget = length(candidateV);
                        if (!isnan(speedBudget) && !isinf(speedBudget)) maxV = min(maxV, speedBudget);
                    }
                    if (vLen > maxV) vNew *= (maxV / vLen);
                }

                prevP = pNew;
                if (any(isnan(vOld)) || any(isinf(vOld)) || gravAndReset.w > 0.5) vOld = vec3(0.0);
                prevVel[v] = vec4(vOld, 0.0);
                vel[v] = vec4(vNew, 0.0);
                pos[v] = vec4(pNew, 1.0);
                vec3 renderEye = (headWorldEye * vec4(pNew * 10.0, 1.0)).xyz;
                outNodes[v] = vec4(renderEye, restLocalMeta[v].w);
            }
        }
        """;

    public static string BuildHairReprojectEyeShader() => """
        #version 450
        layout(local_size_x = 64, local_size_y = 1, local_size_z = 1) in;
        layout(std430, set = 0, binding = 0) readonly buffer RestMetaBuf { vec4 restLocalMeta[]; };
        layout(std430, set = 0, binding = 1) readonly buffer PosBuf { vec4 pos[]; };
        layout(std430, set = 0, binding = 2) writeonly buffer OutNodesBuf { vec4 outNodes[]; };
        layout(push_constant) uniform Push {
            mat4 headWorldEye;
        } pc;
        void main() {
            uint v = gl_GlobalInvocationID.x;
            if (v >= 4480u) return;
            vec3 renderEye = (pc.headWorldEye * vec4(pos[v].xyz * 10.0, 1.0)).xyz;
            outNodes[v] = vec4(renderEye, restLocalMeta[v].w);
        }
        """;
}
