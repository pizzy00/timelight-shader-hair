using System;
using System.IO;
using System.Reflection;

namespace KlsShaderHair;

internal sealed class NedoWeights
{
    public const uint Magic = 0x4F44454Eu;
    public const uint FormatVersion = 1u;
    public const int Width = 96;
    public const int MlpWidth = 384;
    public const int Depth = 1;
    public const int ExpectedFloatCount = 113574;

    public const int OffEncW1 = 0;
    public const int OffEncB1 = 864;
    public const int OffEncW2 = 960;
    public const int OffEncB2 = 10176;
    public const int OffNorm1W = 10272;
    public const int OffNorm1B = 10368;
    public const int OffProjW = 10464;
    public const int OffProjB = 19680;
    public const int OffNorm2W = 19776;
    public const int OffNorm2B = 19872;
    public const int OffMlpW1 = 19968;
    public const int OffMlpB1 = 56832;
    public const int OffMlpW2 = 57216;
    public const int OffMlpB2 = 94080;
    public const int OffOutNormW = 94176;
    public const int OffOutNormB = 94272;
    public const int OffDirW1 = 94368;
    public const int OffDirB1 = 103584;
    public const int OffDirW2 = 103680;
    public const int OffDirB2 = 103968;
    public const int OffScaleW1 = 103971;
    public const int OffScaleB1 = 113187;
    public const int OffScaleW2 = 113283;
    public const int OffScaleB2 = 113571;

    // Coalesced FP16 pair-packed GPU weight offsets (uint32 words = two IEEE-754 halfs via packHalf2x16).
    public const int HalfOffEncW1 = 0;         // [5, 96] pairs -> 480 uints (k=9 padded with 0)
    public const int HalfOffEncW2 = 480;       // [48, 96] -> 4608 uints
    public const int HalfOffProjW = 5088;      // [48, 96] -> 4608 uints
    public const int HalfOffMlpW1 = 9696;      // [4, 48, 96] -> 18432 uints
    public const int HalfOffMlpW2 = 28128;     // [192, 96] -> 18432 uints
    public const int HalfOffDirW1 = 46560;     // [48, 96] -> 4608 uints
    public const int HalfOffScaleW1 = 51168;   // [48, 96] -> 4608 uints
    public const int HalfOffDirW2 = 55776;     // [3, 48] -> 144 uints
    public const int HalfOffScaleW2 = 55920;   // [3, 48] -> 144 uints
    public const int HalfOffNorm1 = 56064;     // [96] (Norm1W, Norm1B)
    public const int HalfOffNorm2 = 56160;     // [96] (Norm2W, Norm2B)
    public const int HalfOffOutNorm = 56256;   // [96] (OutNormW, OutNormB)
    public const int HalfOffBiasA = 56352;     // [96] (EncB1, EncB2)
    public const int HalfOffBiasB = 56448;     // [96] (ProjB, MlpB2)
    public const int HalfOffBiasC = 56544;     // [96] (DirB1, ScaleB1)
    public const int HalfOffMlpB1 = 56640;     // [192] ([0..95]=(B0,B1), [96..191]=(B2,B3))
    public const int HalfOffSmallBias = 56832; // [3] (DirB2[0..1], (DirB2[2],ScaleB2[0]), ScaleB2[1..2])
    public const int PackedHalfUintCount = 56836;

    public float InitialScale { get; }
    public float LayerNormEps { get; }
    public uint Crc32 { get; }
    public float[] FlatWeights { get; }
    public float[] GpuWeights { get; }
    public uint[] GpuWeightsHalf { get; }

    private NedoWeights(float initialScale, float layerNormEps, uint crc32, float[] flatWeights)
    {
        InitialScale = initialScale;
        LayerNormEps = layerNormEps;
        Crc32 = crc32;
        FlatWeights = flatWeights;
        GpuWeights = BuildCoalescedGpuWeights(flatWeights);
        GpuWeightsHalf = BuildPackedHalfWeights(flatWeights);
    }

    private static uint PackHalf2(float lo, float hi)
    {
        uint a = BitConverter.HalfToUInt16Bits((Half)lo);
        uint b = BitConverter.HalfToUInt16Bits((Half)hi);
        return a | (b << 16);
    }

    private static void UnpackHalf2(uint word, out float lo, out float hi)
    {
        lo = (float)BitConverter.UInt16BitsToHalf((ushort)(word & 0xFFFFu));
        hi = (float)BitConverter.UInt16BitsToHalf((ushort)(word >> 16));
    }

    private static uint[] BuildPackedHalfWeights(float[] src)
    {
        var dst = new uint[PackedHalfUintCount];
        for (int o = 0; o < 96; o++)
        {
            for (int p = 0; p < 5; p++)
            {
                int k0 = p * 2;
                float v0 = src[OffEncW1 + o * 9 + k0];
                float v1 = k0 + 1 < 9 ? src[OffEncW1 + o * 9 + k0 + 1] : 0f;
                dst[HalfOffEncW1 + p * 96 + o] = PackHalf2(v0, v1);
            }
            for (int p = 0; p < 48; p++)
            {
                int k0 = p * 2;
                dst[HalfOffEncW2 + p * 96 + o] = PackHalf2(src[OffEncW2 + o * 96 + k0], src[OffEncW2 + o * 96 + k0 + 1]);
                dst[HalfOffProjW + p * 96 + o] = PackHalf2(src[OffProjW + o * 96 + k0], src[OffProjW + o * 96 + k0 + 1]);
                dst[HalfOffDirW1 + p * 96 + o] = PackHalf2(src[OffDirW1 + o * 96 + k0], src[OffDirW1 + o * 96 + k0 + 1]);
                dst[HalfOffScaleW1 + p * 96 + o] = PackHalf2(src[OffScaleW1 + o * 96 + k0], src[OffScaleW1 + o * 96 + k0 + 1]);
            }
            for (int t = 0; t < 4; t++)
            {
                for (int p = 0; p < 48; p++)
                {
                    int k0 = p * 2;
                    int baseIdx = OffMlpW1 + (t * 96 + o) * 96 + k0;
                    dst[HalfOffMlpW1 + t * 4608 + p * 96 + o] = PackHalf2(src[baseIdx], src[baseIdx + 1]);
                }
            }
            for (int p = 0; p < 192; p++)
            {
                int m0 = p * 2;
                int baseIdx = OffMlpW2 + o * 384 + m0;
                dst[HalfOffMlpW2 + p * 96 + o] = PackHalf2(src[baseIdx], src[baseIdx + 1]);
            }
            dst[HalfOffNorm1 + o] = PackHalf2(src[OffNorm1W + o], src[OffNorm1B + o]);
            dst[HalfOffNorm2 + o] = PackHalf2(src[OffNorm2W + o], src[OffNorm2B + o]);
            dst[HalfOffOutNorm + o] = PackHalf2(src[OffOutNormW + o], src[OffOutNormB + o]);
            dst[HalfOffBiasA + o] = PackHalf2(src[OffEncB1 + o], src[OffEncB2 + o]);
            dst[HalfOffBiasB + o] = PackHalf2(src[OffProjB + o], src[OffMlpB2 + o]);
            dst[HalfOffBiasC + o] = PackHalf2(src[OffDirB1 + o], src[OffScaleB1 + o]);
            dst[HalfOffMlpB1 + o] = PackHalf2(src[OffMlpB1 + o], src[OffMlpB1 + 96 + o]);
            dst[HalfOffMlpB1 + 96 + o] = PackHalf2(src[OffMlpB1 + 192 + o], src[OffMlpB1 + 288 + o]);
        }
        for (int c = 0; c < 3; c++)
        {
            for (int p = 0; p < 48; p++)
            {
                int k0 = p * 2;
                dst[HalfOffDirW2 + c * 48 + p] = PackHalf2(src[OffDirW2 + c * 96 + k0], src[OffDirW2 + c * 96 + k0 + 1]);
                dst[HalfOffScaleW2 + c * 48 + p] = PackHalf2(src[OffScaleW2 + c * 96 + k0], src[OffScaleW2 + c * 96 + k0 + 1]);
            }
        }
        dst[HalfOffSmallBias + 0] = PackHalf2(src[OffDirB2 + 0], src[OffDirB2 + 1]);
        dst[HalfOffSmallBias + 1] = PackHalf2(src[OffDirB2 + 2], src[OffScaleB2 + 0]);
        dst[HalfOffSmallBias + 2] = PackHalf2(src[OffScaleB2 + 1], src[OffScaleB2 + 2]);
        return dst;
    }

    public float[] UnpackHalfWeightsToFlat()
    {
        var dst = new float[ExpectedFloatCount];
        uint[] w = GpuWeightsHalf;
        for (int o = 0; o < 96; o++)
        {
            for (int p = 0; p < 5; p++)
            {
                UnpackHalf2(w[HalfOffEncW1 + p * 96 + o], out float lo, out float hi);
                dst[OffEncW1 + o * 9 + p * 2] = lo;
                if (p * 2 + 1 < 9) dst[OffEncW1 + o * 9 + p * 2 + 1] = hi;
            }
            for (int p = 0; p < 48; p++)
            {
                int k0 = p * 2;
                UnpackHalf2(w[HalfOffEncW2 + p * 96 + o], out dst[OffEncW2 + o * 96 + k0], out dst[OffEncW2 + o * 96 + k0 + 1]);
                UnpackHalf2(w[HalfOffProjW + p * 96 + o], out dst[OffProjW + o * 96 + k0], out dst[OffProjW + o * 96 + k0 + 1]);
                UnpackHalf2(w[HalfOffDirW1 + p * 96 + o], out dst[OffDirW1 + o * 96 + k0], out dst[OffDirW1 + o * 96 + k0 + 1]);
                UnpackHalf2(w[HalfOffScaleW1 + p * 96 + o], out dst[OffScaleW1 + o * 96 + k0], out dst[OffScaleW1 + o * 96 + k0 + 1]);
            }
            for (int t = 0; t < 4; t++)
            {
                for (int p = 0; p < 48; p++)
                {
                    int k0 = p * 2;
                    int baseIdx = OffMlpW1 + (t * 96 + o) * 96 + k0;
                    UnpackHalf2(w[HalfOffMlpW1 + t * 4608 + p * 96 + o], out dst[baseIdx], out dst[baseIdx + 1]);
                }
            }
            for (int p = 0; p < 192; p++)
            {
                int m0 = p * 2;
                int baseIdx = OffMlpW2 + o * 384 + m0;
                UnpackHalf2(w[HalfOffMlpW2 + p * 96 + o], out dst[baseIdx], out dst[baseIdx + 1]);
            }
            UnpackHalf2(w[HalfOffNorm1 + o], out dst[OffNorm1W + o], out dst[OffNorm1B + o]);
            UnpackHalf2(w[HalfOffNorm2 + o], out dst[OffNorm2W + o], out dst[OffNorm2B + o]);
            UnpackHalf2(w[HalfOffOutNorm + o], out dst[OffOutNormW + o], out dst[OffOutNormB + o]);
            UnpackHalf2(w[HalfOffBiasA + o], out dst[OffEncB1 + o], out dst[OffEncB2 + o]);
            UnpackHalf2(w[HalfOffBiasB + o], out dst[OffProjB + o], out dst[OffMlpB2 + o]);
            UnpackHalf2(w[HalfOffBiasC + o], out dst[OffDirB1 + o], out dst[OffScaleB1 + o]);
            UnpackHalf2(w[HalfOffMlpB1 + o], out dst[OffMlpB1 + o], out dst[OffMlpB1 + 96 + o]);
            UnpackHalf2(w[HalfOffMlpB1 + 96 + o], out dst[OffMlpB1 + 192 + o], out dst[OffMlpB1 + 288 + o]);
        }
        for (int c = 0; c < 3; c++)
        {
            for (int p = 0; p < 48; p++)
            {
                int k0 = p * 2;
                UnpackHalf2(w[HalfOffDirW2 + c * 48 + p], out dst[OffDirW2 + c * 96 + k0], out dst[OffDirW2 + c * 96 + k0 + 1]);
                UnpackHalf2(w[HalfOffScaleW2 + c * 48 + p], out dst[OffScaleW2 + c * 96 + k0], out dst[OffScaleW2 + c * 96 + k0 + 1]);
            }
        }
        UnpackHalf2(w[HalfOffSmallBias + 0], out dst[OffDirB2 + 0], out dst[OffDirB2 + 1]);
        UnpackHalf2(w[HalfOffSmallBias + 1], out dst[OffDirB2 + 2], out dst[OffScaleB2 + 0]);
        UnpackHalf2(w[HalfOffSmallBias + 2], out dst[OffScaleB2 + 1], out dst[OffScaleB2 + 2]);
        return dst;
    }

    private static float[] BuildCoalescedGpuWeights(float[] src)
    {
        float[] dst = new float[src.Length];
        Array.Copy(src, dst, src.Length);

        // EncW1: [96, 9] -> [9, 96]
        for (int o = 0; o < 96; o++)
            for (int k = 0; k < 9; k++)
                dst[OffEncW1 + k * 96 + o] = src[OffEncW1 + o * 9 + k];

        // EncW2, ProjW, DirW1, ScaleW1: [96, 96] -> [96, 96] transposed
        int[] sqOffsets = { OffEncW2, OffProjW, OffDirW1, OffScaleW1 };
        foreach (int off in sqOffsets)
        {
            for (int o = 0; o < 96; o++)
                for (int k = 0; k < 96; k++)
                    dst[off + k * 96 + o] = src[off + o * 96 + k];
        }

        // MlpW1: [384, 96] -> 4 tiles of [96, 96] transposed
        for (int t = 0; t < 4; t++)
            for (int o = 0; o < 96; o++)
                for (int k = 0; k < 96; k++)
                    dst[OffMlpW1 + t * 9216 + k * 96 + o] = src[OffMlpW1 + (t * 96 + o) * 96 + k];

        // MlpW2: [96, 384] -> [384, 96]
        for (int o = 0; o < 96; o++)
            for (int m = 0; m < 384; m++)
                dst[OffMlpW2 + m * 96 + o] = src[OffMlpW2 + o * 384 + m];

        return dst;
    }

    public static NedoWeights LoadEmbedded(string resourceName = "KlsShaderHair.nedo_weights_v1.bin")
    {
        var asm = Assembly.GetExecutingAssembly();
        using Stream stream = asm.GetManifestResourceStream(resourceName)
            ?? throw new FileNotFoundException($"Embedded NeDO weights resource '{resourceName}' not found.");
        using var br = new BinaryReader(stream);

        uint magic = br.ReadUInt32();
        if (magic != Magic) throw new InvalidDataException($"Invalid NeDO weights magic: 0x{magic:X8}");
        uint version = br.ReadUInt32();
        if (version != FormatVersion) throw new InvalidDataException($"Unsupported NeDO version: {version}");
        uint width = br.ReadUInt32();
        uint depth = br.ReadUInt32();
        if (width != Width || depth != Depth) throw new InvalidDataException($"Unexpected NeDO shape ({width}, {depth})");

        float initialScale = br.ReadSingle();
        float layerNormEps = br.ReadSingle();
        uint floatCount = br.ReadUInt32();
        uint expectedCrc = br.ReadUInt32();
        if (floatCount != ExpectedFloatCount) throw new InvalidDataException($"Unexpected NeDO float count: {floatCount}");

        int byteCount = (int)floatCount * sizeof(float);
        byte[] payload = br.ReadBytes(byteCount);
        if (payload.Length != byteCount) throw new EndOfStreamException("Truncated NeDO weights payload.");

        uint actualCrc = ComputeCrc32(payload);
        if (actualCrc != expectedCrc) throw new InvalidDataException($"NeDO CRC mismatch: 0x{actualCrc:X8} != 0x{expectedCrc:X8}");

        float[] floats = new float[floatCount];
        Buffer.BlockCopy(payload, 0, floats, 0, byteCount);
        return new NedoWeights(initialScale, layerNormEps, actualCrc, floats);
    }

    private static uint ComputeCrc32(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFFu;
        for (int i = 0; i < data.Length; i++)
        {
            crc ^= data[i];
            for (int b = 0; b < 8; b++)
            {
                uint mask = (uint)-(int)(crc & 1u);
                crc = (crc >> 1) ^ (0xEDB88320u & mask);
            }
        }
        return ~crc;
    }
}
