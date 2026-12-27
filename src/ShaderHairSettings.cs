using System;
using Meitou.Modding;

namespace KlsShaderHair;

[SettingsTab(GraphicsTab.Characters)]
public sealed class ShaderHairModSettings
{
    private const string GroupName = "TimeLight Shader Hair";

    [Setting("TimeLight Shader Hair", Hint = "Vulkan GLSL strand hair and beards with XPBD or NVIDIA NeDO physics and Marschner shading", SubGroup = GroupName, Header = true)]
    public bool On { get; set; } = true;

    [Setting("Physics solver", Hint = "XPBD is the default. NVIDIA NeDO is experimental.", Options = new[] { "xpbd", "nedo" }, SubGroup = GroupName, VisibleWhen = nameof(On))]
    public string Solver { get; set; } = "xpbd";

    [Setting("NeDO iterations", Hint = "Use 1 for economy, 2 for standard, or 3 for nearby heads", Min = 1, Max = 16, Step = 1, SubGroup = GroupName, VisibleWhen = nameof(On))]
    public int NedoIterations { get; set; } = 2;

    [Setting("Portrait & Narrator cam hair", Hint = "Render GPU strand hair and beards on 3D talking portraits and the Narrator face cam", SubGroup = GroupName, VisibleWhen = nameof(On))]
    public bool PortraitHairOn { get; set; } = true;

    [Setting("Physics beards", Hint = "Replace legacy rigid beard meshes with jaw-tracked GPU strand beards", SubGroup = GroupName, VisibleWhen = nameof(On))]
    public bool BeardsOn { get; set; } = true;

    [Setting("Male scalp hair", Hint = "Upgrade male hairstyles including topknots with GPU strand hair", SubGroup = GroupName, VisibleWhen = nameof(On))]
    public bool MaleHairOn { get; set; } = true;

    [Setting("Beard groom style", Hint = "Override automatic beard shape or keep per-character auto detection", Options = new[] { "auto", "sensei", "full", "short", "goatee" }, SubGroup = GroupName, VisibleWhen = nameof(On))]
    public string BeardStyle { get; set; } = "auto";

    [Setting("Scalp groom style", Hint = "Override automatic hairstyle or keep per-character auto detection", Options = new[] { "auto", "waves", "queen", "pony", "halfup", "hime", "twin", "wolf", "bob", "anime", "lowpony", "topknot", "malebuzz", "maleshort", "malemedium", "balding", "receding" }, SubGroup = GroupName, VisibleWhen = nameof(On))]
    public string Style { get; set; } = "auto";

    [Setting("Male bald chance", Hint = "Fraction of non-Narrator males rendered clean bald with zero hair GPU cost (0.0 to 0.60)", Min = 0.0, Max = 0.60, Step = 0.05, SubGroup = GroupName, VisibleWhen = nameof(On))]
    public float BaldChance { get; set; } = 0.22f;

    [Setting("Facial hair chance", Hint = "Fraction of bearded males keeping 3D facial hair; the rest are clean-shaven with zero beard GPU cost (0.0 to 1.0)", Min = 0.0, Max = 1.0, Step = 0.05, SubGroup = GroupName, VisibleWhen = nameof(On))]
    public float BeardChance { get; set; } = 0.30f;

    [Setting("Bangs style", Hint = "Override front bangs style or keep automatic detection", Options = new[] { "auto", "parted", "sideswept", "sweptback", "wispy", "off" }, SubGroup = GroupName, VisibleWhen = nameof(On))]
    public string Bangs { get; set; } = "auto";

    [Setting("Render mode", Hint = "Use strands for Shader Hair. Splats and Siggraph Mix are experimental.", Options = new[] { "strand", "splat", "mix" }, SubGroup = GroupName, VisibleWhen = nameof(On))]
    public string RenderMode { get; set; } = "strand";

    [Setting("Hair finish preset", Hint = "Overall hair sheen calibration (natural, matte, wasteland, silky, glossy)", Options = new[] { "natural", "matte", "wasteland", "silky", "glossy" }, SubGroup = GroupName, VisibleWhen = nameof(On))]
    public string Finish { get; set; } = "natural";

    [Setting("Specular shine", Hint = "Hair highlight intensity (lower for realistic matte look)", Min = 0, Max = 2.0, Step = 0.05, SubGroup = GroupName, VisibleWhen = nameof(On))]
    public float Shine { get; set; } = 0.42f;

    [Setting("Hair roughness", Hint = "Fiber roughness (higher values scatter highlights more broadly)", Min = 0.15, Max = 1.0, Step = 0.05, SubGroup = GroupName, VisibleWhen = nameof(On))]
    public float Roughness { get; set; } = 0.62f;

    [Setting("Beard shine multiplier", Hint = "Specular multiplier applied to facial hair relative to scalp hair", Min = 0, Max = 1.5, Step = 0.05, SubGroup = GroupName, VisibleWhen = nameof(On))]
    public float BeardShine { get; set; } = 0.42f;

    [Setting("Beard stiffness", Hint = "Shape retention stiffness multiplier for facial hair", Min = 0.3, Max = 2.5, Step = 0.05, SubGroup = GroupName, VisibleWhen = nameof(On))]
    public float BeardStiffness { get; set; } = 1.0f;

    [Setting("Hair stiffness", Hint = "Shape retention stiffness multiplier for scalp hair", Min = 0.3, Max = 3.0, Step = 0.05, SubGroup = GroupName, VisibleWhen = nameof(On))]
    public float HairStiffness { get; set; } = 1.0f;

    [Setting("Strand density", Hint = "Child strands per guide (8 to 80)", Min = 8, Max = 80, Step = 2, SubGroup = GroupName, VisibleWhen = nameof(On))]
    public int Density { get; set; } = 14;

    [Setting("Length multiplier", Hint = "Overall hair and beard length multiplier", Min = 0.5, Max = 1.6, Step = 0.05, SubGroup = GroupName, VisibleWhen = nameof(On))]
    public float Length { get; set; } = 1.0f;

    [Setting("Hair volume", Hint = "Crown root lift, 3D lock fullness, and wave bounce multiplier", Min = 0.3, Max = 2.0, Step = 0.05, SubGroup = GroupName, VisibleWhen = nameof(On))]
    public float Volume { get; set; } = 0.75f;

    [Setting("Strand width", Hint = "Base physical fiber ribbon width", Min = 0.004, Max = 0.025, Step = 0.0005, SubGroup = GroupName, VisibleWhen = nameof(On))]
    public float Width { get; set; } = 0.0118f;

    [Setting("Motion style", Hint = "XPBD scalp hair. Realistic follows movement and weather. Anime adds sweep and longer follow-through.", Options = new[] { "realistic", "anime" }, SubGroup = GroupName, VisibleWhen = nameof(On))]
    public string Motion { get; set; } = "realistic";

    [Setting("Movement response", Hint = "Scales XPBD reaction to running, turning and head movement. Wind is separate.", Min = 0, Max = 2, Step = 0.05, SubGroup = GroupName, VisibleWhen = nameof(On))]
    public float Sway { get; set; } = 1f;

    [Setting("Wind strength", Hint = "XPBD follows outdoor weather. Zero turns off wind. Interiors and portraits stay sheltered.", Min = 0, Max = 3, Step = 0.05, SubGroup = GroupName, VisibleWhen = nameof(On))]
    public float Wind { get; set; } = .8f;

    [Setting("Max distance", Hint = "Maximum camera distance to simulate and render shader hair", Min = 40, Max = 450, Step = 10, SubGroup = GroupName, VisibleWhen = nameof(On))]
    public float MaxDistance { get; set; } = 240f;

    [Setting("Screen edge margin", Hint = "Frustum overscan multiplier before culling hair near screen edges (1.0 = tight, 2.2 = wide, 4.0 = max)", Min = 1.0, Max = 4.0, Step = 0.1, SubGroup = GroupName, VisibleWhen = nameof(On))]
    public float FrustumMargin { get; set; } = 2.2f;

    [Setting("Hide legacy hair meshes", Hint = "Hide vanilla rigid hair and beard cards when GPU strand hair is active", SubGroup = GroupName, VisibleWhen = nameof(On))]
    public bool HideLegacy { get; set; } = true;
}

internal static class ShaderHairOptions
{
    private static ShaderHairModSettings _settings;
    private static ModSettingsGroup _group;
    private static bool _syncing;

    public static void Start(ModContext context)
    {
        if (context == null) return;
        _settings = new ShaderHairModSettings();
        PullFromRuntime();
        _group = context.AddSettings(_settings);
        PushAllToRuntime();
        _group.Changed += s => OnChanged(s.Key);
    }

    private static void PullFromRuntime()
    {
        if (_settings == null) return;
        _settings.On = ShaderHairRuntime.On;
        _settings.Solver = ShaderHairRuntime.SolverMode == "xpbd" ? "xpbd" : "nedo";
        _settings.NedoIterations = Math.Clamp(ShaderHairRuntime.NedoIterations, 1, 16);
        _settings.PortraitHairOn = ShaderHairRuntime.PortraitHairOn;
        _settings.BeardsOn = ShaderHairRuntime.BeardsOn;
        _settings.MaleHairOn = ShaderHairRuntime.MaleHairOn;
        _settings.BeardStyle = BeardStyleToString(ShaderHairRuntime.BeardStyleOverride);
        _settings.Style = NormalizeStyle(ShaderHairRuntime.StyleOverride);
        _settings.BaldChance = Math.Clamp(ShaderHairRuntime.BaldChance, 0f, 0.60f);
        _settings.BeardChance = Math.Clamp(ShaderHairRuntime.BeardChance, 0f, 1.0f);
        _settings.Bangs = BangsToString(ShaderHairRuntime.ShowBangs, ShaderHairRuntime.BangOverride);
        _settings.RenderMode = ShaderHairRuntime.NormalizeMode(ShaderHairRuntime.RenderMode);
        _settings.Finish = NormalizeFinish(ShaderHairRuntime.FinishPreset);
        _settings.Shine = Math.Clamp(ShaderHairRuntime.SpecIntensity, 0f, 2.0f);
        _settings.Roughness = Math.Clamp(ShaderHairRuntime.HairRoughness, 0.15f, 1.0f);
        _settings.BeardShine = Math.Clamp(ShaderHairRuntime.BeardShineMul, 0f, 1.5f);
        _settings.BeardStiffness = Math.Clamp(ShaderHairRuntime.BeardStiffnessMul, 0.3f, 2.5f);
        _settings.HairStiffness = Math.Clamp(ShaderHairRuntime.HairStiffnessMul, 0.3f, 3.0f);
        _settings.Density = Math.Clamp(ShaderHairRuntime.ChildrenPerGuide, 8, 80);
        _settings.Length = Math.Clamp(ShaderHairRuntime.LengthMul, 0.5f, 1.6f);
        _settings.Volume = Math.Clamp(ShaderHairRuntime.VolumeMul, 0.3f, 2.0f);
        _settings.Width = Math.Clamp(ShaderHairRuntime.StrandWidth, 0.004f, 0.025f);
        _settings.Motion = ShaderHairRuntime.AnimeMotion ? "anime" : "realistic";
        _settings.Sway = ShaderHairRuntime.Sway;
        _settings.Wind = Math.Clamp(ShaderHairRuntime.WindStrength, 0f, 3f);
        _settings.MaxDistance = Math.Clamp(ShaderHairRuntime.MaxDistance, 40f, 450f);
        _settings.FrustumMargin = Math.Clamp(ShaderHairRuntime.FrustumMargin, 1.0f, 4.0f);
        _settings.HideLegacy = ShaderHairRuntime.HideLegacyHair;
    }

    private static void PushAllToRuntime()
    {
        if (_settings == null) return;
        ShaderHairRuntime.On = _settings.On;
        ShaderHairRuntime.SolverMode = _settings.Solver == "nedo" ? "nedo" : "xpbd";
        ShaderHairRuntime.NedoIterations = Math.Clamp(_settings.NedoIterations, 1, 16);
        ShaderHairRuntime.PortraitHairOn = _settings.PortraitHairOn;
        ShaderHairRuntime.BeardsOn = _settings.BeardsOn;
        ShaderHairRuntime.MaleHairOn = _settings.MaleHairOn;
        ShaderHairRuntime.BeardStyleOverride = ParseBeardStyle(_settings.BeardStyle);
        ShaderHairRuntime.StyleOverride = NormalizeStyle(_settings.Style);
        ShaderHairRuntime.BaldChance = Math.Clamp(_settings.BaldChance, 0f, 0.60f);
        ShaderHairRuntime.BeardChance = Math.Clamp(_settings.BeardChance, 0f, 1.0f);
        ApplyBangsString(_settings.Bangs);
        ShaderHairRuntime.RenderMode = ShaderHairRuntime.NormalizeMode(_settings.RenderMode);
        ShaderHairRuntime.FinishPreset = NormalizeFinish(_settings.Finish);
        ShaderHairRuntime.SpecIntensity = Math.Clamp(_settings.Shine, 0f, 2.0f);
        ShaderHairRuntime.HairRoughness = Math.Clamp(_settings.Roughness, 0.15f, 1.0f);
        ShaderHairRuntime.BeardShineMul = Math.Clamp(_settings.BeardShine, 0f, 1.5f);
        ShaderHairRuntime.BeardStiffnessMul = Math.Clamp(_settings.BeardStiffness, 0.3f, 2.5f);
        ShaderHairRuntime.HairStiffnessMul = Math.Clamp(_settings.HairStiffness, 0.3f, 3.0f);
        ShaderHairRuntime.ChildrenPerGuide = Math.Clamp(_settings.Density, 8, 80);
        ShaderHairRuntime.LengthMul = Math.Clamp(_settings.Length, 0.5f, 1.6f);
        ShaderHairRuntime.VolumeMul = Math.Clamp(_settings.Volume, 0.3f, 2.0f);
        ShaderHairRuntime.StrandWidth = Math.Clamp(_settings.Width, 0.004f, 0.025f);
        ShaderHairRuntime.AnimeMotion = _settings.Motion == "anime";
        ShaderHairRuntime.Sway = Math.Clamp(_settings.Sway, 0f, 2f);
        ShaderHairRuntime.WindStrength = Math.Clamp(_settings.Wind, 0f, 3f);
        ShaderHairRuntime.MaxDistance = Math.Clamp(_settings.MaxDistance, 40f, 450f);
        ShaderHairRuntime.FrustumMargin = Math.Clamp(_settings.FrustumMargin, 1.0f, 4.0f);
        ShaderHairRuntime.HideLegacyHair = _settings.HideLegacy;
    }

    private static void OnChanged(string key)
    {
        if (_syncing || _settings == null) return;
        _syncing = true;
        try
        {
            switch (key)
            {
                case nameof(ShaderHairModSettings.On):
                    ShaderHairRuntime.On = _settings.On;
                    break;
                case nameof(ShaderHairModSettings.Solver):
                    ShaderHairRuntime.SolverMode = _settings.Solver == "nedo" ? "nedo" : "xpbd";
                    break;
                case nameof(ShaderHairModSettings.NedoIterations):
                    ShaderHairRuntime.NedoIterations = Math.Clamp(_settings.NedoIterations, 1, 16);
                    break;
                case nameof(ShaderHairModSettings.PortraitHairOn):
                    ShaderHairRuntime.PortraitHairOn = _settings.PortraitHairOn;
                    break;
                case nameof(ShaderHairModSettings.BeardsOn):
                    ShaderHairRuntime.BeardsOn = _settings.BeardsOn;
                    ShaderHairRuntime.ForceRegroomAll();
                    break;
                case nameof(ShaderHairModSettings.MaleHairOn):
                    ShaderHairRuntime.MaleHairOn = _settings.MaleHairOn;
                    ShaderHairRuntime.ForceRegroomAll();
                    break;
                case nameof(ShaderHairModSettings.BeardStyle):
                    ShaderHairRuntime.BeardStyleOverride = ParseBeardStyle(_settings.BeardStyle);
                    ShaderHairRuntime.ForceRegroomAll();
                    break;
                case nameof(ShaderHairModSettings.Style):
                    ShaderHairRuntime.StyleOverride = NormalizeStyle(_settings.Style);
                    ShaderHairRuntime.ForceRegroomAll();
                    break;
                case nameof(ShaderHairModSettings.BaldChance):
                    ShaderHairRuntime.BaldChance = Math.Clamp(_settings.BaldChance, 0f, 0.60f);
                    ShaderHairRuntime.InvalidateAssetMeta();
                    break;
                case nameof(ShaderHairModSettings.BeardChance):
                    ShaderHairRuntime.BeardChance = Math.Clamp(_settings.BeardChance, 0f, 1.0f);
                    ShaderHairRuntime.InvalidateAssetMeta();
                    break;
                case nameof(ShaderHairModSettings.Bangs):
                    ApplyBangsString(_settings.Bangs);
                    ShaderHairRuntime.ForceRegroomAll();
                    break;
                case nameof(ShaderHairModSettings.RenderMode):
                    ShaderHairRuntime.RenderMode = ShaderHairRuntime.NormalizeMode(_settings.RenderMode);
                    break;
                case nameof(ShaderHairModSettings.Finish):
                    _settings.Finish = ShaderHairRuntime.ApplyFinishPreset(_settings.Finish);
                    _settings.Shine = ShaderHairRuntime.SpecIntensity;
                    _settings.Roughness = ShaderHairRuntime.HairRoughness;
                    _settings.BeardShine = ShaderHairRuntime.BeardShineMul;
                    break;
                case nameof(ShaderHairModSettings.Shine):
                    ShaderHairRuntime.SpecIntensity = Math.Clamp(_settings.Shine, 0f, 2.0f);
                    break;
                case nameof(ShaderHairModSettings.Roughness):
                    ShaderHairRuntime.HairRoughness = Math.Clamp(_settings.Roughness, 0.15f, 1.0f);
                    break;
                case nameof(ShaderHairModSettings.BeardShine):
                    ShaderHairRuntime.BeardShineMul = Math.Clamp(_settings.BeardShine, 0f, 1.5f);
                    break;
                case nameof(ShaderHairModSettings.BeardStiffness):
                    ShaderHairRuntime.BeardStiffnessMul = Math.Clamp(_settings.BeardStiffness, 0.3f, 2.5f);
                    break;
                case nameof(ShaderHairModSettings.HairStiffness):
                    ShaderHairRuntime.HairStiffnessMul = Math.Clamp(_settings.HairStiffness, 0.3f, 3.0f);
                    break;
                case nameof(ShaderHairModSettings.Density):
                    ShaderHairRuntime.ChildrenPerGuide = Math.Clamp(_settings.Density, 8, 80);
                    break;
                case nameof(ShaderHairModSettings.Length):
                    ShaderHairRuntime.LengthMul = Math.Clamp(_settings.Length, 0.5f, 1.6f);
                    ShaderHairRuntime.ForceRegroomAll();
                    break;
                case nameof(ShaderHairModSettings.Volume):
                    ShaderHairRuntime.VolumeMul = Math.Clamp(_settings.Volume, 0.3f, 2.0f);
                    ShaderHairRuntime.ForceRegroomAll();
                    break;
                case nameof(ShaderHairModSettings.Width):
                    ShaderHairRuntime.StrandWidth = Math.Clamp(_settings.Width, 0.004f, 0.025f);
                    break;
                case nameof(ShaderHairModSettings.Motion):
                    ShaderHairRuntime.AnimeMotion = _settings.Motion == "anime";
                    break;
                case nameof(ShaderHairModSettings.Sway):
                    ShaderHairRuntime.Sway = Math.Clamp(_settings.Sway, 0f, 2f);
                    break;
                case nameof(ShaderHairModSettings.Wind):
                    ShaderHairRuntime.WindStrength = Math.Clamp(_settings.Wind, 0f, 3f);
                    break;
                case nameof(ShaderHairModSettings.MaxDistance):
                    ShaderHairRuntime.MaxDistance = Math.Clamp(_settings.MaxDistance, 40f, 450f);
                    break;
                case nameof(ShaderHairModSettings.FrustumMargin):
                    ShaderHairRuntime.FrustumMargin = Math.Clamp(_settings.FrustumMargin, 1.0f, 4.0f);
                    break;
                case nameof(ShaderHairModSettings.HideLegacy):
                    ShaderHairRuntime.HideLegacyHair = _settings.HideLegacy;
                    break;
                default:
                    PushAllToRuntime();
                    break;
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    private static string BeardStyleToString(ShaderBeardStyle style) => style switch
    {
        ShaderBeardStyle.ElderSensei => "sensei",
        ShaderBeardStyle.FullLong => "full",
        ShaderBeardStyle.ShortFull => "short",
        ShaderBeardStyle.Goatee => "goatee",
        _ => "auto"
    };

    private static ShaderBeardStyle ParseBeardStyle(string value) => (value ?? "auto").Trim().ToLowerInvariant() switch
    {
        "sensei" or "eldersensei" => ShaderBeardStyle.ElderSensei,
        "full" or "fulllong" => ShaderBeardStyle.FullLong,
        "short" or "shortfull" => ShaderBeardStyle.ShortFull,
        "goatee" => ShaderBeardStyle.Goatee,
        _ => ShaderBeardStyle.Auto
    };

    private static string BangsToString(bool show, ShaderBangStyle bang)
    {
        if (!show || bang == ShaderBangStyle.Off) return "off";
        return bang switch
        {
            ShaderBangStyle.Parted => "parted",
            ShaderBangStyle.SideSwept => "sideswept",
            ShaderBangStyle.SweptBack => "sweptback",
            ShaderBangStyle.Wispy => "wispy",
            _ => "auto"
        };
    }

    private static void ApplyBangsString(string value)
    {
        string b = (value ?? "auto").Trim().ToLowerInvariant();
        if (b == "off")
        {
            ShaderHairRuntime.ShowBangs = false;
            ShaderHairRuntime.BangOverride = ShaderBangStyle.Off;
            return;
        }
        ShaderHairRuntime.ShowBangs = true;
        ShaderHairRuntime.BangOverride = b switch
        {
            "parted" => ShaderBangStyle.Parted,
            "sideswept" => ShaderBangStyle.SideSwept,
            "sweptback" => ShaderBangStyle.SweptBack,
            "wispy" => ShaderBangStyle.Wispy,
            _ => ShaderBangStyle.Auto
        };
    }

    private static string NormalizeFinish(string finish) => (finish ?? "natural").Trim().ToLowerInvariant() switch
    {
        "matte" or "wasteland" or "silky" or "glossy" => finish.Trim().ToLowerInvariant(),
        _ => "natural"
    };

    private static string NormalizeStyle(string style)
    {
        string s = (style ?? "auto").Trim().ToLowerInvariant();
        return s switch
        {
            "auto" or "waves" or "queen" or "pony" or "halfup" or "hime" or "twin" or "wolf" or "bob" or "anime" or "lowpony" or "topknot" or "malebuzz" or "maleshort" or "malemedium" or "balding" or "receding" => s,
            _ => "auto"
        };
    }
}
