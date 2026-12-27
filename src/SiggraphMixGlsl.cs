namespace KlsShaderHair;

// Independent pipeline using the same simulated guide buffer and native lighting ABI.
internal static class SiggraphMixGlsl
{
    public static string BuildVertex() =>
        ShaderHairGlsl.Vertex.Replace("#version 450\n", "#version 450\n#define SIGGRAPH_MIX 1\n");

    public static string BuildFragment() => ShaderHairGlsl.BuildHairFragment(
        "layout(location = 1) in float vSide;\nlayout(location = 8) flat in vec2 vLock;", Coverage, mix: true);

    private const string Coverage = ShaderHairGlsl.RibbonMoments + """
        float phase = (vSide * 2.4 + vLock.y + 0.13 * sin(6.0 * vT + vLock.y * 6.28));
        float resolve = 1.0 - smoothstep(0.15, 0.62, fwidth(phase));
        float fiberPattern = cos(6.2831853 * phase) * resolve * vLock.x;
        // Equal-weight sub-fibres have opposite slope offsets about the mean.
        float spread = mix(0.026, 0.115, vLock.x) * (1.0 - resolve);
        // MixMath.symmetricMoment cancels the common mean exactly. Avoid
        // subtracting two nearly equal rounded moments in the fragment shader.
        slopeVariance = min(0.075, slopeVariance + spread * spread);
        float crossDist = abs(vSide);
        float tip = smoothstep(0.77, 1.0, vT);
        float rim = mix(0.94, 0.19, tip) * mix(0.82, 1.0, vCoverage);
        if (crossDist > rim || vT > 0.995) discard;
        float cylShade = sqrt(max(0.20, 1.0 - 0.75 * crossDist * crossDist));
        """;
}
