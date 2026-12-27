using System;

namespace KlsShaderHair;

internal static class HairDrawGeometry
{
    public const int FirstSplat = ShaderHairGlsl.RenderSegs * 6;

    // A ribbon reuses each endpoint row. Each projected Gaussian has its own quad.
    public static uint[] BuildIndices()
    {
        var indices = new uint[FirstSplat + ShaderHairSplatGlsl.SplatSegs * 6];
        for (int i = 0; i < indices.Length; i += 6)
        {
            uint v = (uint)(i < FirstSplat ? i / 6 * 2 : (i - FirstSplat) / 6 * 4);
            indices[i] = v;
            indices[i + 1] = v + 1;
            indices[i + 2] = v + 2;
            indices[i + 3] = v + 1;
            indices[i + 4] = v + 3;
            indices[i + 5] = v + 2;
        }
        return indices;
    }

    // Two coherent core strips plus a bounded number of finer silhouette fibres.
    public static int MixChildren(int n) => Math.Clamp((2 * n + 2) / 3, 4, 10);

    public static void ApplyLod(bool splat, int requested, ref int children, ref int segments)
    {
        children = Math.Min(children, requested);
        if (requested <= 10)
            segments = Math.Max(4, (segments * 3 + 3) / 4);
        if (splat)
        {
            // A filtered Gaussian covers more pixels than one ribbon.
            children = Math.Max(4, (children + 1) / 2);
            segments = Math.Min(segments, ShaderHairSplatGlsl.SplatSegs);
        }
    }
}
