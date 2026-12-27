using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Meitou.Game.Rendering.Frame;
using Meitou.Game.Rendering.Gpu;

namespace KlsShaderHair;

internal sealed class NedoHairCharGpu : IDisposable
{
    public readonly DeviceBuffer RestMeta;
    public readonly DeviceBuffer PinInfo;
    public readonly DeviceBuffer Pos, Vel, PrevVel, Inert, Cand, Target;
    public readonly DeviceBuffer Grad, RawGrad, History, H0, VNorm, Dir;
    public readonly DeviceBuffer WgStats, PoolInt, LogScale;
    public readonly DeviceBuffer OutputNodes;

    public bool UploadedStatic;
    public bool NeedsReset = true;
    public uint ScaleSlot;
    public Vector3 PrevEye;
    public ShaderHairStyle LastStyle;
    public ShaderBangStyle LastBangStyle;
    public bool LastIsBeard;
    public bool LastIsFemale = true;
    public ShaderBeardStyle LastBeardStyle;

    public NedoHairCharGpu(IGpuContext gpu)
    {
        const int n = 4480;
        const ulong vec4Sz = n * 16UL;
        const ulong wgCount = 70UL; // ceil(4480 / 64)

        RestMeta = DeviceBuffer.Create(gpu, vec4Sz, BufferUse.Storage | BufferUse.TransferDst | BufferUse.TransferSrc, "shair_nedo_rest");
        PinInfo = DeviceBuffer.Create(gpu, vec4Sz, BufferUse.Storage | BufferUse.TransferDst, "shair_nedo_pin");
        Pos = DeviceBuffer.Create(gpu, vec4Sz, BufferUse.Storage, "shair_nedo_pos");
        Vel = DeviceBuffer.Create(gpu, vec4Sz, BufferUse.Storage, "shair_nedo_vel");
        PrevVel = DeviceBuffer.Create(gpu, vec4Sz, BufferUse.Storage, "shair_nedo_pvel");
        Inert = DeviceBuffer.Create(gpu, vec4Sz, BufferUse.Storage, "shair_nedo_inert");
        Cand = DeviceBuffer.Create(gpu, vec4Sz, BufferUse.Storage, "shair_nedo_cand");
        Target = DeviceBuffer.Create(gpu, vec4Sz, BufferUse.Storage | BufferUse.TransferSrc, "shair_nedo_tgt");
        Grad = DeviceBuffer.Create(gpu, vec4Sz, BufferUse.Storage, "shair_nedo_grad");
        RawGrad = DeviceBuffer.Create(gpu, vec4Sz, BufferUse.Storage, "shair_nedo_rgrad");
        History = DeviceBuffer.Create(gpu, vec4Sz * 2UL, BufferUse.Storage, "shair_nedo_hist");
        H0 = DeviceBuffer.Create(gpu, n * 48UL * 4UL, BufferUse.Storage, "shair_nedo_h0");
        VNorm = DeviceBuffer.Create(gpu, n * 48UL * 4UL, BufferUse.Storage, "shair_nedo_vnorm");
        Dir = DeviceBuffer.Create(gpu, vec4Sz, BufferUse.Storage, "shair_nedo_dir");
        WgStats = DeviceBuffer.Create(gpu, wgCount * 16UL, BufferUse.Storage, "shair_nedo_wgs");
        PoolInt = DeviceBuffer.Create(gpu, 96UL * 4UL, BufferUse.Storage, "shair_nedo_pool");
        LogScale = DeviceBuffer.Create(gpu, 32UL, BufferUse.Storage | BufferUse.TransferSrc, "shair_nedo_ls");
        OutputNodes = DeviceBuffer.Create(gpu, vec4Sz, BufferUse.Storage | BufferUse.TransferSrc, "shair_nedo_out");
    }

    public void Dispose()
    {
        RestMeta.Dispose();
        PinInfo.Dispose();
        Pos.Dispose();
        Vel.Dispose();
        PrevVel.Dispose();
        Inert.Dispose();
        Cand.Dispose();
        Target.Dispose();
        Grad.Dispose();
        RawGrad.Dispose();
        History.Dispose();
        H0.Dispose();
        VNorm.Dispose();
        Dir.Dispose();
        WgStats.Dispose();
        PoolInt.Dispose();
        LogScale.Dispose();
        OutputNodes.Dispose();
    }
}

internal static unsafe class NedoHairSolver
{
    public static bool Ready;
    public static string LastError = "";
    public static double UsAvg, UsMax;
    public static volatile bool RequestDiag;
    public static string LastDiag = "";

    private static bool _attempted;
    private static NedoWeights _weights;
    private static DeviceBuffer _weightsBuf;
    private static DeviceBuffer _sdfBuf;
    private static DeviceBuffer _maleSdfBuf;
    private static ReadbackBuffer _diagReadback;

    // Zero-alloc static scratch buffers reused each frame in StepBatch
    private static readonly Vector4[] _staticMetaScratch = new Vector4[4480];
    private static readonly uint[] _staticPinScratch = new uint[4480 * 4];
    private static GpuBufferBinding[] _bindingsScratch = new GpuBufferBinding[16];
    private static Transient[] _frameParamsScratch = new Transient[16];
    private static NedoHairCharGpu[] _charStatesScratch = new NedoHairCharGpu[16];
    private static bool[] _resetsScratch = new bool[16];
    private static float[] _dtsScratch = new float[16];
    private static int[] _charItersScratch = new int[16];
    private static float[] _uprightsScratch = new float[16];
    private static GpuBufferBinding[] _sdfBindsScratch = new GpuBufferBinding[16];
    private static long _diagFrame = -1;
    private static bool _diagPending;
    private static string _diagHeader = "";

    private static GpuProgram _progPredict, _progGrad, _progReduce, _progEncode, _progUpdate, _progFinish, _progExport, _progReproject;
    private static GpuComputePipeline _pipePredict, _pipeGrad, _pipeReduce, _pipeEncode, _pipeUpdate, _pipeFinish, _pipeExport, _pipeReproject;

    private static readonly ConditionalWeakTable<CharacterStrandState, NedoHairCharGpu> CharStates = new();

    [StructLayout(LayoutKind.Sequential)]
    private struct HairFrameParams
    {
        public Matrix4x4 HeadWorldEye;
        public Matrix4x4 JawToHead;
        public Vector4 GravAndReset;
        public Vector4 DtDampScale;
        public Vector4 WindAndInitLs;
        public fixed float CapA[64];
        public fixed float CapB[64];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PcHairGrad
    {
        public uint ClearHistory;
        public float SimTime;
        public float StretchStiff;
        public float ShapeStiff;
        public float ClumpStiff;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PcEps
    {
        public float LayerNormEps;
        public uint LsSlot;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PcFinish
    {
        public float MaxLogScale;
        public uint LsSlot;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PcExport
    {
        public float Dt;
    }

    public static bool EnsureAvailable(GpuContext gpu)
    {
        if (Ready) return true;
        if (_attempted || gpu == null) return false;
        _attempted = true;
        try
        {
            _weights = NedoWeights.LoadEmbedded();
            var sh = gpu.Shaders;
            _progPredict = sh.Compute(NedoHairGlsl.BuildHairPredictShader(), "shair_nedo_predict");
            _progGrad = sh.Compute(NedoHairGlsl.BuildHairGradShader(), "shair_nedo_grad");
            _progReduce = sh.Compute(NedoHairGlsl.BuildHairNedoReduceShader(), "shair_nedo_reduce");
            _progEncode = sh.Compute(NedoHairGlsl.BuildHairNedoEncodeShader(), "shair_nedo_encode");
            _progUpdate = sh.Compute(NedoHairGlsl.BuildHairNedoUpdateShader(), "shair_nedo_update");
            _progFinish = sh.Compute(NedoHairGlsl.BuildHairNedoFinishShader(), "shair_nedo_finish");
            _progExport = sh.Compute(NedoHairGlsl.BuildHairExportShader(), "shair_nedo_export");
            _progReproject = sh.Compute(NedoHairGlsl.BuildHairReprojectEyeShader(), "shair_nedo_reproject");

            _pipePredict = gpu.Pipelines.Get(new ComputePipelineDesc(_progPredict, "shair_nedo_predict"));
            _pipeGrad = gpu.Pipelines.Get(new ComputePipelineDesc(_progGrad, "shair_nedo_grad"));
            _pipeReduce = gpu.Pipelines.Get(new ComputePipelineDesc(_progReduce, "shair_nedo_reduce"));
            _pipeEncode = gpu.Pipelines.Get(new ComputePipelineDesc(_progEncode, "shair_nedo_encode"));
            _pipeUpdate = gpu.Pipelines.Get(new ComputePipelineDesc(_progUpdate, "shair_nedo_update"));
            _pipeFinish = gpu.Pipelines.Get(new ComputePipelineDesc(_progFinish, "shair_nedo_finish"));
            _pipeExport = gpu.Pipelines.Get(new ComputePipelineDesc(_progExport, "shair_nedo_export"));
            _pipeReproject = gpu.Pipelines.Get(new ComputePipelineDesc(_progReproject, "shair_nedo_reproject"));

            _weightsBuf = DeviceBuffer.Create(gpu, (ulong)NedoWeights.PackedHalfUintCount * 4UL, BufferUse.Storage | BufferUse.TransferDst, "shair_nedo_weights");
            _sdfBuf = DeviceBuffer.Create(gpu, (ulong)HeadSdfTable.PackedHalf.Length * 4UL, BufferUse.Storage | BufferUse.TransferDst, "shair_nedo_sdf");
            _maleSdfBuf = DeviceBuffer.Create(gpu, (ulong)MaleHeadSdfTable.PackedHalf.Length * 4UL, BufferUse.Storage | BufferUse.TransferDst, "shair_nedo_msdf");
            using (var uploads = gpu.Uploads.Begin())
            {
                uploads.Write(_weightsBuf, 0, MemoryMarshal.AsBytes(_weights.GpuWeightsHalf.AsSpan()));
                uploads.Write(_sdfBuf, 0, MemoryMarshal.AsBytes(HeadSdfTable.PackedHalf.AsSpan()));
                uploads.Write(_maleSdfBuf, 0, MemoryMarshal.AsBytes(MaleHeadSdfTable.PackedHalf.AsSpan()));
            }

            Ready = true;
            LastError = "";
            Log.Info($"NeDO Hair Vulkan GLSL 450 compute solver ready (weights CRC 0x{_weights.Crc32:X8}).");
            return true;
        }
        catch (Exception e)
        {
            LastError = e.GetType().Name + ": " + e.Message;
            Log.Error("NedoHairSolver init failed (falling back to XPBD): " + LastError);
            Ready = false;
            return false;
        }
    }

    public static void MarkPendingReset(CharacterStrandState st)
    {
        if (st != null && CharStates.TryGetValue(st, out var gpuSt))
        {
            // Length and morph edits rebuild the groom even if the style ID is unchanged.
            gpuSt.UploadedStatic = false;
            gpuSt.NeedsReset = true;
        }
    }

    public static bool CanReusePose(CharacterStrandState state)
    {
        return state.LastDt == 0f && state.LastTpReason == "none"
            && CharStates.TryGetValue(state, out var stored) && stored.UploadedStatic && !stored.NeedsReset;
    }

    private static void ReadDiagnostic(GpuContext gpu)
    {
        if (_diagPending && _diagReadback != null && ReadbackBuffer.Completed(gpu, _diagFrame))
        {
            _diagPending = false;
            try
            {
                var bytes = _diagReadback.Read(0, 704UL);
                var vecs = MemoryMarshal.Cast<byte, Vector4>(bytes);
                LastDiag = $"{_diagHeader} | out0=({vecs[0].X:0.00},{vecs[0].Y:0.00},{vecs[0].Z:0.00}) out1=({vecs[1].X:0.00},{vecs[1].Y:0.00},{vecs[1].Z:0.00}) out7=({vecs[7].X:0.00},{vecs[7].Y:0.00},{vecs[7].Z:0.00}) out13=({vecs[13].X:0.00},{vecs[13].Y:0.00},{vecs[13].Z:0.00}) | tgt0=({vecs[14].X:0.000},{vecs[14].Y:0.000},{vecs[14].Z:0.000}) tgt13=({vecs[27].X:0.000},{vecs[27].Y:0.000},{vecs[27].Z:0.000}) | rest0=({vecs[28].X:0.00},{vecs[28].Y:0.00},{vecs[28].Z:0.00}) rest13=({vecs[41].X:0.00},{vecs[41].Y:0.00},{vecs[41].Z:0.00}) | ls0=({vecs[42].X:0.00},{vecs[42].Y:0.00},{vecs[42].Z:0.00}) ls1=({vecs[43].X:0.00},{vecs[43].Y:0.00},{vecs[43].Z:0.00})";
                Log.Info("NedoDiag: " + LastDiag);
            }
            catch (Exception exDiag)
            {
                LastDiag = "ReadErr: " + exDiag.Message;
            }
        }
    }

    private static void QueueDiagnostic(GpuContext gpu, IGpuCommandList cmd, NedoHairCharGpu dSt,
        CharacterStrandState dState, Vector3 eye, bool reset)
    {
        if (RequestDiag && !_diagPending && dSt != null)
        {
            RequestDiag = false;
            _diagReadback ??= ReadbackBuffer.Create(gpu, 704UL, "shair_nedo_diag");
            Vector3 hEyeTr = dState.HeadWorld.Translation - eye;
            _diagHeader = $"{dState.CharName}(beard={dState.IsBeard}) headLocal tgt(m)->eyeOut(K) headEye=({hEyeTr.X:0.00},{hEyeTr.Y:0.00},{hEyeTr.Z:0.00}) rst={reset}";
            ReadOnlySpan<GpuDependency> xferDep = stackalloc GpuDependency[1] { new GpuDependency(Access.StorageWrite, Access.TransferSrc) };
            cmd.Barrier(xferDep);
            cmd.CopyBuffer(dSt.OutputNodes.Handle, _diagReadback.Handle, new GpuBufferCopy(0UL, 0UL, 224UL));
            cmd.CopyBuffer(dSt.Target.Handle, _diagReadback.Handle, new GpuBufferCopy(0UL, 224UL, 224UL));
            cmd.CopyBuffer(dSt.RestMeta.Handle, _diagReadback.Handle, new GpuBufferCopy(0UL, 448UL, 224UL));
            cmd.CopyBuffer(dSt.LogScale.Handle, _diagReadback.Handle, new GpuBufferCopy(0UL, 672UL, 32UL));
            _diagFrame = gpu.Frame.Number;
            _diagPending = true;
        }
    }

    public static GpuBufferBinding[] ReprojectEye(
        GpuContext gpu,
        List<(CharacterStrandState State, AssetHairMeta Meta, bool Interior, float HeadSoak)> list,
        Vector3 eye)
    {
        if (!Ready || gpu == null || list == null || list.Count == 0)
            return null;

        try
        {
            int count = list.Count;
            if (count > _bindingsScratch.Length)
            {
                int cap = Math.Max(count, _bindingsScratch.Length * 2);
                _bindingsScratch = new GpuBufferBinding[cap];
                _charStatesScratch = new NedoHairCharGpu[cap];
            }
            var bindings = _bindingsScratch;
            var charStates = _charStatesScratch;
            Array.Clear(bindings, 0, count);
            bool anyValid = false;
            for (int i = 0; i < count; i++)
            {
                if (CharStates.TryGetValue(list[i].State, out var gpuSt) && gpuSt.UploadedStatic && !gpuSt.NeedsReset)
                {
                    charStates[i] = gpuSt;
                    anyValid = true;
                }
                else
                {
                    charStates[i] = null;
                }
            }
            if (!anyValid)
                return null;

            ReadDiagnostic(gpu);
            var cmd = gpu.BeginNative("KlsShaderHairReprojectEye");
            try
            {
                cmd.BeginLabel("KlsShaderHair ReprojectEye");
                Span<GpuBinding> binds = stackalloc GpuBinding[3];
                ReadOnlySpan<GpuDependency> warDep = stackalloc GpuDependency[1] { new GpuDependency(Access.StorageRead | Access.VertexRead, Access.StorageWrite) };
                ReadOnlySpan<GpuDependency> vertDep = stackalloc GpuDependency[1] { new GpuDependency(Access.StorageWrite, Access.StorageRead | Access.VertexRead) };
                cmd.Barrier(warDep);
                cmd.BindPipeline(_pipeReproject);
                for (int i = 0; i < count; i++)
                {
                    var st = charStates[i];
                    if (st == null) continue;
                    Matrix4x4 headEye = list[i].State.HeadWorld;
                    headEye.Translation -= eye;
                    var bOut = st.OutputNodes.Binding(gpu.Frame);
                    binds[0] = GpuBinding.Storage(0, st.RestMeta.Binding(gpu.Frame));
                    binds[1] = GpuBinding.Storage(1, st.Pos.Binding(gpu.Frame));
                    binds[2] = GpuBinding.Storage(2, bOut);
                    cmd.BindProgramResources(_progReproject, 0, binds);
                    cmd.PushConstants(_progReproject, GpuStage.Compute, in headEye);
                    cmd.Dispatch(70u);
                    bindings[i] = bOut;
                }
                cmd.Barrier(vertDep);
                QueueDiagnostic(gpu, cmd, charStates[0], list[0].State, eye, false);
                cmd.EndLabel();
            }
            finally
            {
                gpu.EndNative(cmd);
            }
            return bindings;
        }
        catch (Exception e)
        {
            LastError = "ReprojectEye: " + e.GetType().Name + ": " + e.Message;
            Log.Error(LastError);
            return null;
        }
    }

    public static GpuBufferBinding[] StepBatch(
        GpuContext gpu,
        List<(CharacterStrandState State, AssetHairMeta Meta, bool Interior, float HeadSoak)> list,
        Vector3 eye,
        double motionSec,
        float gravityMul,
        int iterations,
        bool isPortrait = false)
    {
        if (!EnsureAvailable(gpu) || list == null || list.Count == 0)
            return null;

        long t0 = Stopwatch.GetTimestamp();
        try
        {
            int count = list.Count;
            if (count > _frameParamsScratch.Length)
            {
                int cap = Math.Max(count, _bindingsScratch.Length);
                _bindingsScratch = new GpuBufferBinding[cap];
                _frameParamsScratch = new Transient[cap];
                _charStatesScratch = new NedoHairCharGpu[cap];
                _resetsScratch = new bool[cap];
                _dtsScratch = new float[cap];
                _charItersScratch = new int[cap];
                _uprightsScratch = new float[cap];
                _sdfBindsScratch = new GpuBufferBinding[cap];
            }
            var bindings = _bindingsScratch;
            var staticMeta = _staticMetaScratch;
            var staticPin = _staticPinScratch;
            var frameParams = _frameParamsScratch;
            var charStates = _charStatesScratch;
            var resets = _resetsScratch;
            var dts = _dtsScratch;
            var uprights = _uprightsScratch;
            var femSdfBind = _sdfBuf.Binding(gpu.Frame);
            var maleSdfBind = _maleSdfBuf.Binding(gpu.Frame);
            var sdfBinds = _sdfBindsScratch;

            float simT = (float)(motionSec % 3600.0);
            float initLs = MathF.Log(_weights.InitialScale);

            for (int i = 0; i < count; i++)
            {
                var st = list[i].State;
                var gpuSt = CharStates.GetValue(st, _ => new NedoHairCharGpu(gpu));
                charStates[i] = gpuSt;
                sdfBinds[i] = st.IsFemale ? femSdfBind : maleSdfBind;

                bool styleChanged = !gpuSt.UploadedStatic
                    || gpuSt.LastStyle != st.Style
                    || gpuSt.LastBangStyle != st.BangStyle
                    || gpuSt.LastIsBeard != st.IsBeard
                    || gpuSt.LastIsFemale != st.IsFemale
                    || gpuSt.LastBeardStyle != st.BeardStyle;
                if (styleChanged)
                {
                    int tieMode = 0;
                    if (!st.IsBeard)
                        StrandGroom.StyleDefaults(st.Style, out _, out _, out _, out _, out _, out tieMode);
                    bool tied = !st.IsBeard && (tieMode == 1 || tieMode == 2 || tieMode == 4 || tieMode == 6);
                    var activeRoots = st.IsBeard ? BeardGroom.RootsFor(st.IsFemale) : StrandGroom.RootsFor(st.IsFemale);
                    float beardCx = st.IsFemale ? -0.035f : -0.045f;
                    bool isShortBeard = st.IsBeard && (st.BeardStyle == ShaderBeardStyle.ShortFull || st.BeardStyle == ShaderBeardStyle.Goatee);

                    for (int g = 0; g < 320; g++)
                    {
                        float zone = activeRoots[g].Zone;
                        float arcLen = st.SegLen[g] * 13f * st.WorldScale;
                        float segMeters = st.SegLen[g] * 0.1f;
                        bool tiePin = tied && zone != 2 && !(tieMode != 6 && zone == 1 && activeRoots[g].Pos.Z >= 0.12f && activeRoots[g].Pos.Z <= 0.34f && activeRoots[g].Pos.Y <= 18.45f && activeRoots[g].Rand < 0.55f);
                        bool lipCenterPin = st.IsBeard && zone < 0.5f && MathF.Abs(activeRoots[g].Pos.X - beardCx) < 0.28f;
                        bool lipCornerPin = st.IsBeard && zone < 0.5f && !lipCenterPin;
                        bool beardFirmPin = (isShortBeard && zone > 0.5f) || (st.IsBeard && zone > 1.5f && zone < 2.5f && activeRoots[g].Pos.Y > 17.42f);
                        uint jawByte = st.IsBeard ? (uint)Math.Clamp((int)MathF.Round(st.JawWeight[g] * 255f), 0, 255) : 0u;

                        for (int k = 0; k < 14; k++)
                        {
                            int idx = g * 14 + k;
                            float wOut = k switch
                            {
                                0 => zone,
                                1 => st.Neighbor1[g],
                                2 => st.Neighbor2[g],
                                3 => arcLen,
                                _ => 0f,
                            };
                            staticMeta[idx] = new Vector4(st.RestLocal[idx], wOut);
                            bool pin = k == 0 || (tiePin && k <= 3) || (lipCenterPin && k <= 5) || (lipCornerPin && k <= 2) || (beardFirmPin && k <= (activeRoots[g].Pos.Y > 17.42f ? 2 : 3));
                            staticPin[idx * 4 + 0] = (uint)st.Neighbor1[g];
                            staticPin[idx * 4 + 1] = (uint)st.Neighbor2[g];
                            staticPin[idx * 4 + 2] = (pin ? 1u : 0u) | (jawByte << 1);
                            staticPin[idx * 4 + 3] = BitConverter.SingleToUInt32Bits(segMeters);
                        }
                    }

                    using var uploads = gpu.Uploads.Begin();
                    uploads.Write(gpuSt.RestMeta, 0, MemoryMarshal.AsBytes(staticMeta.AsSpan()));
                    uploads.Write(gpuSt.PinInfo, 0, MemoryMarshal.AsBytes(staticPin.AsSpan()));
                    gpuSt.UploadedStatic = true;
                    gpuSt.LastStyle = st.Style;
                    gpuSt.LastBangStyle = st.BangStyle;
                    gpuSt.LastIsBeard = st.IsBeard;
                    gpuSt.LastIsFemale = st.IsFemale;
                    gpuSt.LastBeardStyle = st.BeardStyle;
                    gpuSt.NeedsReset = true;
                }

                bool doReset = gpuSt.NeedsReset || st.LastTpReason == "init" || st.LastTpReason == "dt" || st.LastTpReason == "jump";
                resets[i] = doReset;
                gpuSt.PrevEye = eye;
                // Only clear the reset once all commands, including the export, are recorded.
                gpuSt.NeedsReset = true;

                float dt = Math.Clamp(st.LastDt > 1e-5f ? st.LastDt : (1f / 60f), 1f / 240f, 1f / 30f);
                dts[i] = dt;

                Matrix4x4 headEye = st.HeadWorld;
                headEye.Translation -= eye;

                bool isShortBStep = st.IsBeard && (st.BeardStyle == ShaderBeardStyle.ShortFull || st.BeardStyle == ShaderBeardStyle.Goatee);
                float stiffMul = st.IsBeard ? Math.Clamp(ShaderHairRuntime.BeardStiffnessMul, 0.3f, 2.5f) : 1.0f;
                float gravWindAdjust = 1.0f / MathF.Sqrt(stiffMul);
                float beardGravMul = st.IsBeard ? ((isShortBStep ? 0.25f : (st.BeardStyle == ShaderBeardStyle.FullLong ? 0.55f : 0.72f)) * gravWindAdjust) : 1.0f;
                float beardWindMul = st.IsBeard ? ((isShortBStep ? 0.12f : (st.BeardStyle == ShaderBeardStyle.FullLong ? 0.25f : 0.35f)) * gravWindAdjust) : 1.0f;

                float headUp = isPortrait ? 1.0f : st.LastHeadUp;
                float upT = Math.Clamp((headUp + 0.10f) / 0.85f, 0f, 1f);
                float upright = upT * upT * (3f - 2f * upT);
                uprights[i] = upright;

                float ws = MathF.Max(st.WorldScale, 0.01f);
                Vector3 gravLocalRaw = Vector3.TransformNormal(-Vector3.UnitY, st.InvHeadWorld);
                Vector3 gravLocalDir = gravLocalRaw.LengthSquared() > 1e-6f ? Vector3.Normalize(gravLocalRaw) : (-Vector3.UnitY);
                float baseGrav = st.IsBeard
                    ? ((5.5f + (2.8f - 5.5f) * upright) * gravityMul * beardGravMul)
                    : ((9.81f + (4.2f - 9.81f) * upright) * gravityMul);
                Vector3 gravLocal = gravLocalDir * baseGrav;

                Vector3 fwd = new Vector3(st.HeadWorld.M31, 0f, st.HeadWorld.M33);
                float fwdLen = fwd.Length();
                Vector3 windDir = fwdLen > 1e-4f ? (-fwd / fwdLen) : new Vector3(0f, 0f, -1f);
                float wMul = st.EffectiveWind;
                Vector3 windLocal = Vector3.Zero;
                if (wMul > 0.001f)
                {
                    Vector3 windWorld = windDir * (0.16f * wMul)
                        + new Vector3(MathF.Sin(simT * 1.45f) * 0.08f, 0f, MathF.Cos(simT * 1.15f) * 0.08f) * wMul;
                    Vector3 windLocalRaw = Vector3.TransformNormal(windWorld, st.InvHeadWorld);
                    float wMag = windLocalRaw.Length();
                    float wCap = wMul <= 0.3f ? 0.20f : 0.85f;
                    windLocal = (wMag > wCap ? (windLocalRaw * (wCap / wMag)) : windLocalRaw) * beardWindMul;
                }

                Matrix4x4 jawToHead = st.IsBeard ? (st.JawWorld * st.InvHeadWorld) : Matrix4x4.Identity;
                float damp = isPortrait ? (st.IsBeard ? 11.0f : 8.5f) : (st.IsBeard ? (isShortBStep ? 10.5f : 9.0f) : (4.2f + 2.6f * upright));

                var fp = new HairFrameParams
                {
                    HeadWorldEye = headEye,
                    JawToHead = jawToHead,
                    GravAndReset = new Vector4(gravLocal, doReset ? 1f : 0f),
                    DtDampScale = new Vector4(dt, damp, ws, st.IsBeard ? 1f : 0f),
                    WindAndInitLs = new Vector4(windLocal, initLs),
                };

                for (int c = 0; c < 16; c++)
                {
                    ref readonly var cap = ref st.Capsules[c];
                    Vector3 ca = Vector3.Transform(cap.AWorld, st.InvHeadWorld) * 0.1f;
                    Vector3 cb = Vector3.Transform(cap.BWorld, st.InvHeadWorld) * 0.1f;
                    float effR = cap.LiveRadius > 0.001f ? cap.LiveRadius : cap.Radius;
                    float radM = effR > 0.001f ? ((effR + 0.028f) * 0.1f) : 0f;
                    int b = c * 4;
                    fp.CapA[b + 0] = ca.X;
                    fp.CapA[b + 1] = ca.Y;
                    fp.CapA[b + 2] = ca.Z;
                    fp.CapA[b + 3] = radM;
                    fp.CapB[b + 0] = cb.X;
                    fp.CapB[b + 1] = cb.Y;
                    fp.CapB[b + 2] = cb.Z;
                    fp.CapB[b + 3] = 0f;
                }
                fp.CapB[3] = upright;

                var fpSpan = MemoryMarshal.CreateReadOnlySpan(in fp, 1);
                frameParams[i] = gpu.Frame.WriteConstants(MemoryMarshal.AsBytes(fpSpan), 16UL);
            }

            ReadDiagnostic(gpu);

            var weightsBind = _weightsBuf.Binding(gpu.Frame);
            int iters = Math.Clamp(iterations, 1, 16);
            int maxBatchIters = 0;
            var charIters = _charItersScratch;
            for (int i = 0; i < count; i++)
            {
                float dist = isPortrait ? 0f : Vector3.Distance(list[i].State.HeadWorld.Translation, eye);
                bool isBuzzI = !list[i].State.IsBeard && list[i].State.Style == ShaderHairStyle.MaleBuzz;
                int ci = isBuzzI ? 1 : Math.Min(iters, !isPortrait && dist <= 22f ? 3 : 2);
                charIters[i] = ci;
                if (ci > maxBatchIters) maxBatchIters = ci;
            }
            float maxLs = MathF.Log(0.012f);
            float normEps = _weights.LayerNormEps;
            const uint wg64 = 70u;     // ceil(4480 / 64)
            const uint wgBatch4 = 1120u; // 4480 / 4 vertices per 96-thread WG
            const uint wgFin96 = 47u;  // ceil(4480 / 96)

            var cmd = gpu.BeginNative("KlsShaderHairNeDO");
            try
            {
                cmd.BeginLabel("KlsShaderHair NeDO");
                Span<GpuBinding> binds = stackalloc GpuBinding[11];
                ReadOnlySpan<GpuDependency> compDep = stackalloc GpuDependency[1] { new GpuDependency(Access.StorageWrite, Access.StorageRead | Access.StorageWrite) };
                ReadOnlySpan<GpuDependency> vertDep = stackalloc GpuDependency[1] { new GpuDependency(Access.StorageWrite, Access.StorageRead | Access.VertexRead) };

                // 1. Predict (stage-batched across all active characters/beards)
                cmd.BindPipeline(_pipePredict);
                for (int i = 0; i < count; i++)
                {
                    var st = charStates[i];
                    binds[0] = GpuBinding.Storage(0, st.RestMeta.Binding(gpu.Frame));
                    binds[1] = GpuBinding.Storage(1, st.PinInfo.Binding(gpu.Frame));
                    binds[2] = GpuBinding.Storage(2, st.Pos.Binding(gpu.Frame));
                    binds[3] = GpuBinding.Storage(3, st.Vel.Binding(gpu.Frame));
                    binds[4] = GpuBinding.Storage(4, st.PrevVel.Binding(gpu.Frame));
                    binds[5] = GpuBinding.Storage(5, st.Inert.Binding(gpu.Frame));
                    binds[6] = GpuBinding.Storage(6, st.Cand.Binding(gpu.Frame));
                    binds[7] = GpuBinding.Storage(7, st.Target.Binding(gpu.Frame));
                    binds[8] = GpuBinding.Storage(8, st.LogScale.Binding(gpu.Frame));
                    binds[9] = GpuBinding.Storage(9, frameParams[i].Binding);
                    cmd.BindProgramResources(_progPredict, 0, binds.Slice(0, 10));
                    cmd.Dispatch(wg64);
                }
                cmd.Barrier(compDep);

                // 2. NeDO iterations (stage-batched -> 1 compute barrier per stage)
                for (int it = 0; it < maxBatchIters; it++)
                {
                    var pcEps = new PcEps { LayerNormEps = normEps };

                    cmd.BindPipeline(_pipeGrad);
                    for (int i = 0; i < count; i++)
                    {
                        if (it >= charIters[i]) continue;
                        var st = charStates[i];
                        bool isBeard = list[i].State.IsBeard;
                        binds[0] = GpuBinding.Storage(0, st.PinInfo.Binding(gpu.Frame));
                        binds[1] = GpuBinding.Storage(1, st.Pos.Binding(gpu.Frame));
                        binds[2] = GpuBinding.Storage(2, st.Inert.Binding(gpu.Frame));
                        binds[3] = GpuBinding.Storage(3, st.Cand.Binding(gpu.Frame));
                        binds[4] = GpuBinding.Storage(4, st.Target.Binding(gpu.Frame));
                        binds[5] = GpuBinding.Storage(5, sdfBinds[i]);
                        binds[6] = GpuBinding.Storage(6, st.Grad.Binding(gpu.Frame));
                        binds[7] = GpuBinding.Storage(7, st.History.Binding(gpu.Frame));
                        binds[8] = GpuBinding.Storage(8, frameParams[i].Binding);
                        cmd.BindProgramResources(_progGrad, 0, binds.Slice(0, 9));
                        bool isShortBGrad = isBeard && (list[i].State.BeardStyle == ShaderBeardStyle.ShortFull || list[i].State.BeardStyle == ShaderBeardStyle.Goatee);
                        float gradStiffMul = isBeard ? Math.Clamp(ShaderHairRuntime.BeardStiffnessMul, 0.3f, 2.5f) : 1.0f;
                        var hs = list[i].State.Style;
                        float up = uprights[i];
                        bool isBuzzCut = hs == ShaderHairStyle.MaleBuzz;
                        bool isStructuredCut = hs == ShaderHairStyle.MaleShort || isBuzzCut || hs == ShaderHairStyle.MaleMedium || hs == ShaderHairStyle.MaleReceding || hs == ShaderHairStyle.MaleBalding || hs == ShaderHairStyle.WolfCut || hs == ShaderHairStyle.AssassinBob || hs == ShaderHairStyle.SenseiTopknot;
                        bool isShortCut = hs == ShaderHairStyle.MaleShort || isBuzzCut || hs == ShaderHairStyle.SenseiTopknot;
                        float invShapeMul = isBuzzCut ? (0.45f + 0.55f * up * up) : (isShortCut ? (0.22f + 0.78f * up * up) : (0.04f + 0.96f * up * up));
                        float hairShapeStiff = (isStructuredCut ? 1250.0f : 820.0f) * Math.Clamp(ShaderHairRuntime.HairStiffnessMul, 0.3f, 3.0f) * invShapeMul;
                        float beardInvMul = isShortBGrad ? (0.70f + 0.30f * up) : (0.30f + 0.70f * up * up);
                        var pcGrad = new PcHairGrad
                        {
                            ClearHistory = (resets[i] && it == 0) ? 1u : 0u,
                            SimTime = simT,
                            StretchStiff = isBeard ? 180.0f : (220.0f - 100.0f * up),
                            ShapeStiff = isBeard ? ((isShortBGrad ? 1800.0f : (list[i].State.BeardStyle == ShaderBeardStyle.FullLong ? 1350.0f : 1150.0f)) * gradStiffMul * beardInvMul) : hairShapeStiff,
                            ClumpStiff = isBeard ? 110.0f : 95.0f,
                        };
                        cmd.PushConstants(_progGrad, GpuStage.Compute, in pcGrad);
                        cmd.Dispatch(wg64);
                    }
                    cmd.Barrier(compDep);

                    cmd.BindPipeline(_pipeReduce);
                    for (int i = 0; i < count; i++)
                    {
                        if (it >= charIters[i]) continue;
                        var st = charStates[i];
                        binds[0] = GpuBinding.Storage(0, st.Grad.Binding(gpu.Frame));
                        binds[1] = GpuBinding.Storage(1, st.PinInfo.Binding(gpu.Frame));
                        binds[2] = GpuBinding.Storage(2, st.RawGrad.Binding(gpu.Frame));
                        binds[3] = GpuBinding.Storage(3, st.WgStats.Binding(gpu.Frame));
                        binds[4] = GpuBinding.Storage(4, st.PoolInt.Binding(gpu.Frame));
                        cmd.BindProgramResources(_progReduce, 0, binds.Slice(0, 5));
                        cmd.Dispatch(wg64);
                    }
                    cmd.Barrier(compDep);

                    cmd.BindPipeline(_pipeEncode);
                    for (int i = 0; i < count; i++)
                    {
                        if (it >= charIters[i]) continue;
                        var st = charStates[i];
                        binds[0] = GpuBinding.Storage(0, st.RawGrad.Binding(gpu.Frame));
                        binds[1] = GpuBinding.Storage(1, st.History.Binding(gpu.Frame));
                        binds[2] = GpuBinding.Storage(2, st.PinInfo.Binding(gpu.Frame));
                        binds[3] = GpuBinding.Storage(3, st.LogScale.Binding(gpu.Frame));
                        binds[4] = GpuBinding.Storage(4, st.WgStats.Binding(gpu.Frame));
                        binds[5] = GpuBinding.Storage(5, weightsBind);
                        binds[6] = GpuBinding.Storage(6, st.H0.Binding(gpu.Frame));
                        binds[7] = GpuBinding.Storage(7, st.VNorm.Binding(gpu.Frame));
                        cmd.BindProgramResources(_progEncode, 0, binds.Slice(0, 8));
                        pcEps.LsSlot = st.ScaleSlot ^ (uint)(it & 1);
                        cmd.PushConstants(_progEncode, GpuStage.Compute, in pcEps);
                        cmd.Dispatch(wgBatch4);
                    }
                    cmd.Barrier(compDep);

                    cmd.BindPipeline(_pipeUpdate);
                    for (int i = 0; i < count; i++)
                    {
                        if (it >= charIters[i]) continue;
                        var st = charStates[i];
                        binds[0] = GpuBinding.Storage(0, st.VNorm.Binding(gpu.Frame));
                        binds[1] = GpuBinding.Storage(1, st.H0.Binding(gpu.Frame));
                        binds[2] = GpuBinding.Storage(2, st.PinInfo.Binding(gpu.Frame));
                        binds[3] = GpuBinding.Storage(3, weightsBind);
                        binds[4] = GpuBinding.Storage(4, st.Dir.Binding(gpu.Frame));
                        binds[5] = GpuBinding.Storage(5, st.PoolInt.Binding(gpu.Frame));
                        cmd.BindProgramResources(_progUpdate, 0, binds.Slice(0, 6));
                        cmd.PushConstants(_progUpdate, GpuStage.Compute, in pcEps);
                        cmd.Dispatch(wgBatch4);
                    }
                    cmd.Barrier(compDep);

                    cmd.BindPipeline(_pipeFinish);
                    for (int i = 0; i < count; i++)
                    {
                        if (it >= charIters[i]) continue;
                        var st = charStates[i];
                        binds[0] = GpuBinding.Storage(0, st.PoolInt.Binding(gpu.Frame));
                        binds[1] = GpuBinding.Storage(1, st.Dir.Binding(gpu.Frame));
                        binds[2] = GpuBinding.Storage(2, st.RawGrad.Binding(gpu.Frame));
                        binds[3] = GpuBinding.Storage(3, st.PinInfo.Binding(gpu.Frame));
                        binds[4] = GpuBinding.Storage(4, st.Target.Binding(gpu.Frame));
                        binds[5] = GpuBinding.Storage(5, sdfBinds[i]);
                        binds[6] = GpuBinding.Storage(6, weightsBind);
                        binds[7] = GpuBinding.Storage(7, st.LogScale.Binding(gpu.Frame));
                        binds[8] = GpuBinding.Storage(8, st.Cand.Binding(gpu.Frame));
                        binds[9] = GpuBinding.Storage(9, st.History.Binding(gpu.Frame));
                        binds[10] = GpuBinding.Storage(10, frameParams[i].Binding);
                        cmd.BindProgramResources(_progFinish, 0, binds.Slice(0, 11));
                        var pcFinChar = new PcFinish
                        {
                            MaxLogScale = uprights[i] < 0.75f ? MathF.Log(0.024f) : maxLs,
                            LsSlot = st.ScaleSlot ^ (uint)(it & 1),
                        };
                        cmd.PushConstants(_progFinish, GpuStage.Compute, in pcFinChar);
                        cmd.Dispatch(wgFin96);
                    }
                    cmd.Barrier(compDep);
                }

                // 3. Export eye-relative render nodes directly into OutputNodes SSBO (vertex-read barrier once at end)
                const uint wgGuides = 5u; // 320 guides / 64 threads
                cmd.BindPipeline(_pipeExport);
                for (int i = 0; i < count; i++)
                {
                    var st = charStates[i];
                    var bOut = st.OutputNodes.Binding(gpu.Frame);
                    binds[0] = GpuBinding.Storage(0, st.RestMeta.Binding(gpu.Frame));
                    binds[1] = GpuBinding.Storage(1, st.Cand.Binding(gpu.Frame));
                    binds[2] = GpuBinding.Storage(2, st.Pos.Binding(gpu.Frame));
                    binds[3] = GpuBinding.Storage(3, st.Vel.Binding(gpu.Frame));
                    binds[4] = GpuBinding.Storage(4, st.PrevVel.Binding(gpu.Frame));
                    binds[5] = GpuBinding.Storage(5, bOut);
                    binds[6] = GpuBinding.Storage(6, st.Target.Binding(gpu.Frame));
                    binds[7] = GpuBinding.Storage(7, st.PinInfo.Binding(gpu.Frame));
                    binds[8] = GpuBinding.Storage(8, frameParams[i].Binding);
                    binds[9] = GpuBinding.Storage(9, sdfBinds[i]);
                    cmd.BindProgramResources(_progExport, 0, binds.Slice(0, 10));
                    var pcExp = new PcExport { Dt = dts[i] };
                    cmd.PushConstants(_progExport, GpuStage.Compute, in pcExp);
                    cmd.Dispatch(wgGuides);
                    bindings[i] = bOut;
                }
                cmd.Barrier(vertDep);

                QueueDiagnostic(gpu, cmd, charStates[0], list[0].State, eye, resets[0]);

                cmd.EndLabel();
            }
            finally
            {
                gpu.EndNative(cmd);
            }

            // Buzz cuts use one iteration and close-ups can use three. Carry each
            // character's last written slot across frames, including LOD changes.
            for (int i = 0; i < count; i++)
            {
                charStates[i].ScaleSlot ^= (uint)(charIters[i] & 1);
                charStates[i].NeedsReset = false;
            }
            return bindings;
        }
        catch (Exception e)
        {
            LastError = "StepBatch: " + e.GetType().Name + ": " + e.Message;
            Log.Error(LastError);
            return null;
        }
        finally
        {
            double us = Stopwatch.GetElapsedTime(t0).TotalMicroseconds;
            UsAvg = UsAvg <= 0.0 ? us : (UsAvg * 0.96 + us * 0.04);
            if (us > UsMax) UsMax = us;
        }
    }
}
