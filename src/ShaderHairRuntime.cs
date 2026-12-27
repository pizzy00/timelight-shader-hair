using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using HarmonyLib;
using Meitou.Data;
using Meitou.Data.Characters;
using Meitou.Game.Rendering.Characters;
using Meitou.Game.Rendering.Frame;
using Meitou.Game.Rendering.Gpu;
using Meitou.Game.Rendering.Post;

namespace KlsShaderHair;

internal static class ShaderHairRuntime
{
	public const string Version = "1.0.0";

	public static bool On = true;

	public static bool HideLegacyHair = true;

	public static bool ShowBangs = true;

	public static string StyleOverride = "auto";

	public static string LeafMode = "coexist";

	public static bool LeafPresent;

	public static bool LeafHairActive;

	private static bool _leafProbed;

	private static FieldInfo _leafOnField;

	private static PropertyInfo _leafHairOnProp;

	private static long _leafLastCheckFrame = -1L;

	public static ShaderBangStyle BangOverride = ShaderBangStyle.Auto;

	public static int ChildrenPerGuide = 14;

	public static float LengthMul = 1f;

	public static float VolumeMul
	{
		get => CharacterStrandState.GlobalVolumeMul;
		set => CharacterStrandState.GlobalVolumeMul = value;
	}

	public static float StrandWidth = 0.0118f;

	public static float BaldChance = 0.22f;

	public static float BeardChance = 0.30f;

	private static int _metaVersion = 1;

	public static float WindStrength = .8f;
	public static bool AnimeMotion;
	public static float Sway = 1f;
	private static Vector2 _weatherVelocity;
	private static bool _weatherAvailable;

	public static void WeatherPostfix(Meitou.Data.World.WeatherState __result)
	{
		_weatherAvailable = __result != null;
		_weatherVelocity = _weatherAvailable ? CharacterStrandState.WindVector(__result.WindDirection, __result.WindSpeed) : Vector2.Zero;
	}

	public static float GravityMul = 1.15f;

	public static float SpecIntensity = 0.42f;

	public static string FinishPreset = "natural";

	public static float HairRoughness = 0.62f;

	public static float BeardShineMul = 0.42f;

	public static float BeardStiffnessMul = 1.0f;

	public static float HairStiffnessMul = 1.0f;

	public static string ApplyFinishPreset(string preset)
	{
		string p = (preset ?? "natural").Trim().ToLowerInvariant();
		switch (p)
		{
		case "matte":
			FinishPreset = "matte";
			SpecIntensity = 0.18f;
			HairRoughness = 0.82f;
			BeardShineMul = 0.30f;
			break;
		case "wasteland":
			FinishPreset = "wasteland";
			SpecIntensity = 0.28f;
			HairRoughness = 0.74f;
			BeardShineMul = 0.35f;
			break;
		case "silky":
			FinishPreset = "silky";
			SpecIntensity = 0.72f;
			HairRoughness = 0.44f;
			BeardShineMul = 0.50f;
			break;
		case "glossy":
			FinishPreset = "glossy";
			SpecIntensity = 1.15f;
			HairRoughness = 0.26f;
			BeardShineMul = 0.65f;
			break;
		default:
			FinishPreset = "natural";
			SpecIntensity = 0.42f;
			HairRoughness = 0.62f;
			BeardShineMul = 0.42f;
			break;
		}
		return FinishPreset;
	}

	public static float MaxDistance = 240f;

	public const float MaxBeardDistance = 180f;

	public static float EffectiveMaxBeardDistance => MathF.Max(140f, MaxDistance * 0.75f);

	private const float DistanceHysteresis = 24f;

	private const float BeardDistanceHysteresis = 20f;

	private const int MaxWorldHairChars = 28;

	public static float FrustumMargin = 2.20f;

	private const float CloseNoCullDist = 70f;

	public static int DebugMode = 0;

	public static bool PortraitHairOn = true;

	public static bool BeardsOn = true;

	public static bool MaleHairOn = true;

	public static ShaderBeardStyle BeardStyleOverride = ShaderBeardStyle.Auto;

	public static string RenderMode = "strand";

	public static string SolverMode = "xpbd";

	public static int NedoIterations = 2;

	private const int MaxWorldNedoItems = 4;

	public static bool NyxEyesOn = true;

	public static bool NyxEyesAuto = true;

	public static string NyxActiveMood = "calm";

	public static string NyxOverrideMood = "";

	public static double NyxOverrideUntil = 0.0;

	public static double NyxTalkUntil = 0.0;

	public static Vector3 NyxCustomColor = Vector3.Zero;

	public static bool NyxUseCustomColor = false;

	public static Vector3 NyxCurrentColor = new Vector3(0.18f, 3f, 4.4f);

	public static long NyxEyesFramesDrawn;

	private static double _nyxLastSec = double.NaN;

	private static Vector3 _nyxLastPos;

	private static bool _nyxHasPos;

	public static long FramesDrawn;

	public static long PortraitFramesDrawn;

	public static long CharactersDrawn;

	public static long TotalStrandsDrawn;

	public static long LegacyHairHidden;

	public static long BeardDraws;

	public static long NarratorPortraitDraws;

	public static int DbgLiveCount;

	public static int DbgOffSkipped;

	public static int DbgEligCount;

	public static int DbgDistSkipped;

	public static float DbgMinDist = -1f;

	public static string DbgSample = "";

	public static string DbgDrawInfo = "";

	public static string DbgPortraitDraw = "";

	public static string DbgFrame = "";

	public static string DbgMotion = "";

	public static double UsAvg;

	public static double UsMax;

	public static string LastError = "";

	public static string SplatError = "";

	public static bool ProgramReady;

	public static bool SplatProgramReady;

	private static bool _compileAttempted;

	private static readonly HashSet<AssetPart> ActiveHiddenParts = new HashSet<AssetPart>();

	private static readonly object HiddenLock = new object();

	private static GpuProgram _program;

	private static GpuProgram _splatProgram;
	private static GpuProgram _mixProgram;
	public static bool MixReady { get; private set; }
	public static string MixError { get; private set; } = "";
	public static string NormalizeMode(string mode) => mode switch
	{
		"mix" or "siggraph" or "siggraphmix" => "mix",
		"splat" => "splat",
		_ => "strand"
	};

	private static GpuSetLayout _setLayout;

	private static DeviceBuffer _femaleSdfBuf;

	private static DeviceBuffer _maleSdfBuf;

	private static DeviceBuffer _hairIndices;
	private static int _lastSegments, _lastChildren;
	public static bool PreviewWhite;

	private static NativeFrame _nativeFrame;

	private static long _lastFrameNumber = -1L;

	private static ViewConstants _mainView;

	private static long _mainViewFrame = -1L;

	private static long _mainSceneHairDrawnFrame = -1L;
	private static long _mainSceneHairDrawnViewSeq = -1L;

	private static SceneHost _activeSceneHost;

	private static PassTargets _activeSceneTargets;

	private static bool _inHairHostReopen;

	private static CharacterRenderer _renderer;

	private static bool _inPortraitDraw;

	private static int _portraitIndex = -1;

	private static ViewConstants _portraitView;

	private static bool _portraitViewCaptured;

	private static readonly List<(AssetPart Part, PartShowing PrevShowing)> PortraitHiddenParts = new List<(AssetPart, PartShowing)>(8);

	[Flags]
	private enum ScalpView : byte { None = 0, World = 1, Portrait = 2 }

	private static readonly Dictionary<CharacterAsset, ScalpView> ScalpViews = new(64, ReferenceEqualityComparer.Instance);
	private static Func<CharacterRenderer, HashSet<long>> _gPortraitKeys;
	private static Action<PartMaterial> _markMaterialStale;

	public static long MainViewsCaptured;

	public const long NarratorDrawKey = 0x4B4C534E41525201L;

	private static readonly ConditionalWeakTable<CharacterAsset, AssetHairMeta> AssetMeta = new ConditionalWeakTable<CharacterAsset, AssetHairMeta>();

	private static readonly ConditionalWeakTable<object, CharacterStrandState> States = new ConditionalWeakTable<object, CharacterStrandState>();

	private static readonly ConditionalWeakTable<object, CharacterStrandState> BeardStates = new ConditionalWeakTable<object, CharacterStrandState>();

	private static readonly ConditionalWeakTable<object, CharacterStrandState> PortraitStates = new ConditionalWeakTable<object, CharacterStrandState>();

	private static readonly ConditionalWeakTable<object, CharacterStrandState> PortraitBeardStates = new ConditionalWeakTable<object, CharacterStrandState>();

	private static readonly List<WeakReference<CharacterStrandState>> Recent = new List<WeakReference<CharacterStrandState>>();

	private static readonly object RecentLock = new object();

	private static readonly Vector4[] UploadScratch = new Vector4[4480];

	private static readonly List<(CharacterStrandState State, AssetHairMeta Meta, bool Interior, float HeadSoak, bool UseNedo)> _mainPrepScratch = new(16);

	private static readonly List<(CharacterStrandState State, AssetHairMeta Meta, bool Interior, float HeadSoak, bool UseNedo)> _portPrepScratch = new(2);

	private static readonly List<(CharacterStrandState State, AssetHairMeta Meta, bool Interior, float HeadSoak)> _nedoListScratch = new(16);

	private static readonly List<int> _nedoIdxScratch = new(16);

	private static readonly List<(int Index, float DistSq, bool DoScalp, bool DoBeard)> _candScratch = new(32);

	private static readonly HashSet<object> _drawnScalpStates = new HashSet<object>(ReferenceEqualityComparer.Instance);

	private static readonly HashSet<object> _drawnBeardStates = new HashSet<object>(ReferenceEqualityComparer.Instance);

	private static readonly HashSet<object> _prevScalpStates = new HashSet<object>(ReferenceEqualityComparer.Instance);

	private static readonly HashSet<object> _prevBeardStates = new HashSet<object>(ReferenceEqualityComparer.Instance);

	private static bool _drawnStatesValid;

	private static GpuBufferBinding[] _nedoByIdxScratch = new GpuBufferBinding[16];

	private static Func<CharacterRenderer, Array> _gLive;

	private static Func<CharacterRenderer, int> _gLiveCount;

	private static Func<CharacterRenderer, double> _gMotionSec;

	private static Func<CharacterRenderer, bool> _gDepthPass;

	private static Func<CharacterRenderer, bool> _gMotionPass;

	private static Func<CharacterRenderer, bool> _gVisPass;

	private static Func<CharacterRenderer, int> _gPortraitLive;

	private static Func<CharacterRenderer, GpuTexture> _gPortraitHdr;

	private static Func<CharacterRenderer, GpuTexture> _gPortraitHdrDepth;

	private static Func<CharacterRenderer, Array> _gPartFrames;

	private static Func<CharacterRenderer, Transient> _gBones;

	private static Func<Array, int, CharacterAsset> _gLiveAsset;

	private static Func<Array, int, Matrix4x4> _gLiveWorld;

	private static Func<Array, int, Vector3> _gLiveCentre;

	private static Func<Array, int, object> _gLiveState;

	private static Func<Array, int, bool> _gLiveOffScreen;

	private static Func<Array, int, bool> _gLivePortraitOnly;

	private static Func<Array, int, int> _gLivePartBase;

	private static Func<Array, int, int> _gLiveBoneBase;

	private static Func<Array, int, bool> _gLiveWeaponDrawn;

	private static Func<Array, int, bool> _gLiveBackDrawn;

	private static Func<Array, int, float> _gLiveBlood;

	private static Func<Array, int, bool> _gLiveInterior;

	private static Func<Array, int, uint> _gLiveSoak;

	private static Func<Array, int, long> _gLiveKey;

	private static Action<Array, int, bool> _sPartFrameShows;

	private static Func<object, Matrix4x4[]> _gStateBones;

	private static Func<object, Matrix4x4> _gStateWorld;

	private static bool _bound;

	private static readonly List<string> MissingOptionalFields = new List<string>();

	public static bool BindInternalAccessors()
	{
		if (_bound)
		{
			return true;
		}
		MissingOptionalFields.Clear();
		try
		{
			Type typeFromHandle = typeof(CharacterRenderer);
			_gLive = MakeFieldGetter<CharacterRenderer, Array>(NeedField(typeFromHandle, "_live"));
			_gLiveCount = MakeFieldGetter<CharacterRenderer, int>(NeedField(typeFromHandle, "_liveCount"));
			_gMotionSec = TryFieldGetter<CharacterRenderer, double>(typeFromHandle, "_motionSeconds", static _ => Environment.TickCount64 / 1000.0);
			_gDepthPass = TryFieldGetter<CharacterRenderer, bool>(typeFromHandle, "_depthPass", static _ => false);
			_gMotionPass = TryFieldGetter<CharacterRenderer, bool>(typeFromHandle, "_motionPass", static _ => false);
			_gVisPass = TryFieldGetter<CharacterRenderer, bool>(typeFromHandle, "_visibilityPass", static _ => false);
			_gPortraitKeys = TryFieldGetter<CharacterRenderer, HashSet<long>>(typeFromHandle, "_portraitKeys", static _ => null);
			// Newer renderers skip unchanged material walks. Invalidate that
			// cache as well as the record when a cap actually changes.
			try
			{
				_markMaterialStale = AccessTools.Method(typeof(PartMaterial), "MarkStale", Type.EmptyTypes)
					?.CreateDelegate<Action<PartMaterial>>();
			}
			catch
			{
				_markMaterialStale = null;
			}
			_gPortraitLive = TryFieldGetter<CharacterRenderer, int>(typeFromHandle, "_portraitLive", static _ => -1);
			_gPortraitHdr = TryFieldGetter<CharacterRenderer, GpuTexture>(typeFromHandle, "_portraitHdr", static _ => null);
			_gPortraitHdrDepth = TryFieldGetter<CharacterRenderer, GpuTexture>(typeFromHandle, "_portraitHdrDepth", static _ => null);
			FieldInfo fieldInfo = NeedField(typeFromHandle, "_partFrames");
			_gPartFrames = MakeFieldGetter<CharacterRenderer, Array>(fieldInfo);
			_gBones = MakeFieldGetter<CharacterRenderer, Transient>(NeedField(typeFromHandle, "_bones"));
			Type obj = NeedField(typeFromHandle, "_live").FieldType.GetElementType() ?? throw new MissingMemberException("Live");
			_gLiveAsset = MakeStructArrayFieldGetter<CharacterAsset>(obj, NeedField(obj, "Asset"));
			_gLiveWorld = MakeStructArrayFieldGetter<Matrix4x4>(obj, NeedField(obj, "World"));
			_gLiveCentre = MakeStructArrayFieldGetter<Vector3>(obj, NeedField(obj, "Centre"));
			_gLiveState = MakeStructArrayFieldGetter<object>(obj, NeedField(obj, "State"));
			_gLiveOffScreen = TryStructArrayFieldGetter<bool>(obj, "OffScreen", static (_, _) => false);
			_gLivePortraitOnly = TryStructArrayFieldGetter<bool>(obj, "PortraitOnly", static (_, _) => false);
			_gLivePartBase = MakeStructArrayFieldGetter<int>(obj, NeedField(obj, "PartBase"));
			_gLiveBoneBase = MakeStructArrayFieldGetter<int>(obj, NeedField(obj, "BoneBase"));
			_gLiveWeaponDrawn = TryStructArrayFieldGetter<bool>(obj, "WeaponDrawn", static (_, _) => false);
			_gLiveBackDrawn = TryStructArrayFieldGetter<bool>(obj, "BackDrawn", static (_, _) => false);
			_gLiveBlood = BindLiveBloodGetter(obj);
			_gLiveInterior = TryStructArrayFieldGetter<bool>(obj, "Interior", static (_, _) => false);
			_gLiveSoak = TryStructArrayFieldGetter<uint>(obj, "Soak", static (_, _) => 0u);
			_gLiveKey = TryStructArrayFieldGetter<long>(obj, "Key", static (_, _) => 0L);
			Type obj2 = fieldInfo.FieldType.GetElementType() ?? throw new MissingMemberException("PartFrame");
			_sPartFrameShows = MakeStructArrayFieldSetter<bool>(obj2, NeedField(obj2, "Shows"));
			Type obj3 = AccessTools.Inner(typeFromHandle, "CharState") ?? throw new MissingMemberException("CharState");
			_gStateBones = MakeObjFieldGetter<Matrix4x4[]>(obj3, NeedField(obj3, "Bones"));
			_gStateWorld = MakeObjFieldGetter<Matrix4x4>(obj3, NeedField(obj3, "World"));
			_bound = true;
			if (MissingOptionalFields.Count > 0)
			{
				Log.Info("TimeLight Shader Hair: optional renderer fields using fallback: " + string.Join(", ", MissingOptionalFields));
			}
			return true;
		}
		catch (Exception ex)
		{
			LastError = "BindInternalAccessors: " + ex.GetType().Name + ": " + ex.Message;
			Log.Error(LastError);
			return false;
		}
	}

	private static FieldInfo NeedField(Type t, string name)
	{
		return AccessTools.Field(t, name) ?? throw new MissingFieldException(t.Name + "." + name);
	}

	private static Func<TInst, TVal> TryFieldGetter<TInst, TVal>(Type t, string name, Func<TInst, TVal> fallback)
	{
		FieldInfo fi = AccessTools.Field(t, name);
		if (fi != null && IsCompatibleFieldType<TVal>(fi.FieldType))
		{
			try
			{
				return MakeFieldGetter<TInst, TVal>(fi);
			}
			catch
			{
			}
		}
		MissingOptionalFields.Add(t.Name + "." + name);
		return fallback;
	}

	private static Func<Array, int, TVal> TryStructArrayFieldGetter<TVal>(Type elemType, string name, Func<Array, int, TVal> fallback)
	{
		FieldInfo fi = AccessTools.Field(elemType, name);
		if (fi != null && IsCompatibleFieldType<TVal>(fi.FieldType))
		{
			try
			{
				return MakeStructArrayFieldGetter<TVal>(elemType, fi);
			}
			catch
			{
			}
		}
		MissingOptionalFields.Add(elemType.Name + "." + name);
		return fallback;
	}

	private static Func<Array, int, float> BindLiveBloodGetter(Type elemType)
	{
		FieldInfo fi = AccessTools.Field(elemType, "Blood");
		if (fi != null)
		{
			if (fi.FieldType == typeof(float))
			{
				return MakeStructArrayFieldGetter<float>(elemType, fi);
			}
			if (fi.FieldType == typeof(ulong))
			{
				Func<Array, int, ulong> raw = MakeStructArrayFieldGetter<ulong>(elemType, fi);
				return (arr, i) =>
				{
					ulong packed = raw(arr, i);
					if (packed == 0UL)
					{
						return 0f;
					}
					uint maxByte = 0u;
					for (int b = 0; b < 8; b++)
					{
						uint v = (uint)((packed >> (b * 8)) & 0xFFUL);
						if (v > maxByte)
						{
							maxByte = v;
						}
					}
					return maxByte / 255f;
				};
			}
		}
		MissingOptionalFields.Add(elemType.Name + ".Blood");
		return static (_, _) => 0f;
	}

	private static bool IsCompatibleFieldType<TVal>(Type fieldType)
	{
		Type target = typeof(TVal);
		if (fieldType == target)
		{
			return true;
		}
		return !fieldType.IsValueType && !target.IsValueType && target.IsAssignableFrom(fieldType);
	}

	private static AssetHairMeta GetAssetMeta(CharacterAsset asset, long liveKey = 0L)
	{
		AssetHairMeta meta = AssetMeta.GetValue(asset, (CharacterAsset a) => InspectAsset(a));
		if (meta.MetaVersion != _metaVersion)
		{
			AssetHairMeta refreshed = InspectAsset(asset);
			AssetMeta.Remove(asset);
			AssetMeta.Add(asset, refreshed);
			meta = refreshed;
		}
		if (liveKey == NarratorDrawKey && !meta.IsNarrator)
		{
			meta.IsNarrator = true;
			meta.ForceBald = false;
			meta.ForceCleanShaven = false;
			meta.PersonLenMul = 1.0f;
			meta.PersonPartOffset = 0f;
			meta.PersonSweepSign = 1.0f;
			meta.AutoStyle = ShaderHairStyle.SenseiTopknot;
			meta.AutoBeardStyle = ShaderBeardStyle.ElderSensei;
			meta.HairColor = new Vector3(0.98f, 0.98f, 0.99f);
			meta.BeardColor = new Vector3(0.98f, 0.98f, 0.99f);
		}
		return meta;
	}

	private static uint ComputePersonHash(string charName, string raceName, string hairLabel, string beardLabel, Vector3 col)
	{
		uint h = 2166136261u;
		void MixStr(string s)
		{
			if (string.IsNullOrEmpty(s))
			{
				h ^= 0x9Eu;
				h *= 16777619u;
				return;
			}
			for (int i = 0; i < s.Length; i++)
			{
				h ^= char.ToLowerInvariant(s[i]);
				h *= 16777619u;
			}
		}
		MixStr(charName);
		MixStr(raceName);
		MixStr(hairLabel);
		MixStr(beardLabel);
		uint cr = (uint)Math.Clamp((int)MathF.Round(col.X * 255f), 0, 255);
		uint cg = (uint)Math.Clamp((int)MathF.Round(col.Y * 255f), 0, 255);
		uint cb = (uint)Math.Clamp((int)MathF.Round(col.Z * 255f), 0, 255);
		h ^= cr ^ (cg << 8) ^ (cb << 16);
		h *= 16777619u;
		h ^= h >> 16;
		h *= 0x7FEB352Du;
		h ^= h >> 15;
		return h;
	}

	private static float HashUnit(uint h, uint salt)
	{
		uint x = h ^ (salt * 0x9E3779B9u);
		x ^= x >> 16;
		x *= 0x85EBCA6Bu;
		x ^= x >> 13;
		x *= 0xC2B2AE35u;
		x ^= x >> 16;
		return (x & 0x00FFFFFFu) / 16777216f;
	}

	private static void RefreshLeafState(long frame = 0L)
	{
		if (!_leafProbed)
		{
			_leafProbed = true;
			try
			{
				Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
				for (int i = 0; i < asms.Length; i++)
				{
					Type lt = asms[i].GetType("PZA.LEAF.Meitou.Cloth.Leaf", throwOnError: false);
					if (lt != null)
					{
						_leafOnField = lt.GetField("On", BindingFlags.Public | BindingFlags.Static);
						_leafHairOnProp = asms[i].GetType("PZA.LEAF.Meitou.Cloth.HairConfig", throwOnError: false)?.GetProperty("On", BindingFlags.Public | BindingFlags.Static);
						LeafPresent = true;
						break;
					}
				}
			}
			catch { }
		}
		if (!LeafPresent || (frame >= 0L && _leafLastCheckFrame >= 0L && Math.Abs(frame - _leafLastCheckFrame) < 120L))
		{
			return;
		}
		_leafLastCheckFrame = frame;
		try
		{
			bool leafOn = _leafOnField != null && _leafOnField.GetValue(null) is bool b && b;
			bool hairOn = _leafHairOnProp != null && _leafHairOnProp.GetValue(null) is bool h && h;
			LeafHairActive = leafOn && hairOn;
		}
		catch
		{
			LeafHairActive = false;
		}
	}

	private static bool HasLeafHairBones(SkeletonRig rig)
	{
		if (rig == null || rig.ByHandle == null)
		{
			return false;
		}
		int n = Math.Min(rig.BoneCount, rig.ByHandle.Length);
		for (int i = 0; i < n; i++)
		{
			string bName = rig.ByHandle[i]?.Name;
			if (!string.IsNullOrEmpty(bName) && bName.StartsWith("LEAF_hair", StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		return false;
	}

	private static bool CanRenderScalp(AssetHairMeta meta)
	{
		if (meta == null || !meta.Eligible || !(meta.IsFemale || meta.IsNarrator || MaleHairOn))
		{
			return false;
		}
		if (meta.ForceBald && !meta.IsNarrator && StyleOverride == "auto")
		{
			return false;
		}
		if (LeafMode == "yield" && !meta.IsNarrator && meta.HasLeafHair && LeafHairActive)
		{
			return false;
		}
		return true;
	}

	private static bool CanRenderBeard(AssetHairMeta meta)
	{
		if (meta == null || !BeardsOn || !meta.BeardEligible)
		{
			return false;
		}
		if (meta.ForceCleanShaven && !meta.IsNarrator && !meta.IsChristmasBeard && BeardStyleOverride == ShaderBeardStyle.Auto)
		{
			return false;
		}
		if (LeafMode == "yield" && !meta.IsNarrator && meta.HasLeafHair && LeafHairActive)
		{
			return false;
		}
		return true;
	}

	private static bool ShouldHideForcedBald(AssetHairMeta meta)
	{
		return meta != null && meta.Eligible && meta.ForceBald && !meta.IsNarrator && StyleOverride == "auto" && MaleHairOn && !(LeafMode == "yield" && meta.HasLeafHair && LeafHairActive);
	}

	private static bool ShouldHideForcedCleanShaven(AssetHairMeta meta)
	{
		return meta != null && meta.BeardEligible && meta.ForceCleanShaven && !meta.IsNarrator && !meta.IsChristmasBeard && BeardsOn && BeardStyleOverride == ShaderBeardStyle.Auto && !(LeafMode == "yield" && meta.HasLeafHair && LeafHairActive);
	}

	private static bool IsNyxAsset(CharacterAsset asset)
	{
		if (asset == null)
		{
			return false;
		}
		CharacterAppearance appearance = asset.Appearance;
		object obj;
		if (appearance == null)
		{
			obj = null;
		}
		else
		{
			GameRecord character = appearance.Character;
			obj = ((character != null) ? character.Name : null);
		}
		if (obj == null)
		{
			obj = "";
		}
		string text = (string)obj;
		CharacterAppearance appearance2 = asset.Appearance;
		object obj2;
		if (appearance2 == null)
		{
			obj2 = null;
		}
		else
		{
			GameRecord race = appearance2.Race;
			obj2 = ((race != null) ? race.StringId : null);
		}
		if (obj2 == null)
		{
			obj2 = "";
		}
		if (!((string)obj2).Equals("11-KlsCrimsonBlades.mod", StringComparison.OrdinalIgnoreCase))
		{
			return text.Equals("Nyx", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	private static AssetHairMeta InspectAsset(CharacterAsset asset)
	{
		AssetHairMeta assetHairMeta = new AssetHairMeta
		{
			MetaVersion = _metaVersion
		};
		if (asset == null || asset.Animal || asset.IsIcon || asset.Rig == null || asset.Parts == null)
		{
			return assetHairMeta;
		}
		CharacterAppearance appearance = asset.Appearance;
		object obj;
		if (appearance == null)
		{
			obj = null;
		}
		else
		{
			GameRecord race = appearance.Race;
			obj = ((race != null) ? race.Name : null);
		}
		if (obj == null)
		{
			obj = "";
		}
		string text = (string)obj;
		string text2 = text.ToLowerInvariant();
		assetHairMeta.RaceName = text;
		CharacterAppearance appearance2 = asset.Appearance;
		object obj2;
		if (appearance2 == null)
		{
			obj2 = null;
		}
		else
		{
			GameRecord character = appearance2.Character;
			obj2 = ((character != null) ? character.Name : null);
		}
		if (obj2 == null)
		{
			obj2 = "";
		}
		assetHairMeta.CharName = (string)obj2;
		if (IsNyxAsset(asset) || text2.Contains("skeleton") || text2.Contains("robot") || text2.Contains("hive") || text2.Contains("fog") || text2.Contains("shek"))
		{
			return assetHairMeta;
		}
		bool isFemale = (asset.Appearance != null && asset.Appearance.Female) || (asset.Rig.Handle("L Boob") >= 0);
		assetHairMeta.IsFemale = isFemale;
		assetHairMeta.HasLeafHair = HasLeafHairBones(asset.Rig);

		bool hasChristmasHat = false;
		for (int hi = 0; hi < asset.Parts.Count; hi++)
		{
			AssetPart hp = asset.Parts[hi];
			if (hp != null && ContainsAny(hp.Label ?? "", "kenshmas_hat"))
			{
				hasChristmasHat = true;
				break;
			}
		}

		AssetPart val = null;
		AssetPart beardPart = null;
		List<int> list = new List<int>(2);
		List<int> beardList = new List<int>(2);
		for (int i = 0; i < asset.Parts.Count; i++)
		{
			AssetPart val2 = asset.Parts[i];
			if (val2 == null || val2.IsBody || val2.Showing.IsWeapon || val2.Material == null)
			{
				continue;
			}
			string haystack = val2.Label ?? "";
			if (ContainsAny(haystack, "eyebrow", "horn", "helmet", "hat", "hood", "mask", "turban"))
			{
				continue;
			}
			if (!val2.Material.Strands && ContainsAny(haystack, "bald") && !ContainsAny(haystack, "hairlongbald", "longbald", "hair"))
			{
				continue;
			}
			if (ContainsAny(haystack, "beard", "arkbeard", "ark_beard", "goatee", "mustache", "stache"))
			{
				if (beardPart == null)
				{
					beardPart = val2;
				}
				beardList.Add(i);
			}
			else if (val2.Material.Strands || ContainsAny(haystack, "hair", "arkhair", "ark_hair", "topknot", "pony", "longbald"))
			{
				if (val == null)
				{
					val = val2;
				}
				list.Add(i);
			}
		}

		bool hasSnowWhiteHair = false;
		if (val != null)
		{
			Vector3 hv = val.Material.HairColour;
			if (hv.X > 0.72f && hv.Y > 0.72f && hv.Z > 0.72f)
				hasSnowWhiteHair = true;
		}
		bool looksNarrator = beardPart != null && ContainsAny(beardPart.Label ?? "", "narratorlongbeard", "beard12")
			&& hasSnowWhiteHair && (assetHairMeta.CharName.Equals("Hobbs", StringComparison.OrdinalIgnoreCase) || ContainsAny(val?.Label ?? "", "male03", "specialbrew"));
		assetHairMeta.IsNarrator = looksNarrator;

		Vector3 hashCol = (val != null) ? val.Material.HairColour : ((beardPart != null) ? beardPart.Material.HairColour : Vector3.Zero);
		uint personHash = ComputePersonHash(assetHairMeta.CharName, text, val?.Label ?? "", beardPart?.Label ?? "", hashCol);
		float uBald = HashUnit(personHash, 1u);
		float uStyle = HashUnit(personHash, 2u);
		float uBeard = HashUnit(personHash, 3u);
		float uLen = HashUnit(personHash, 4u);
		float uPart = HashUnit(personHash, 5u);
		float uSweep = HashUnit(personHash, 6u);
		assetHairMeta.HairlineCode = Hairline.Choose(isFemale, HashUnit(personHash, 7u), HashUnit(personHash, 8u));
		assetHairMeta.PersonLenMul = looksNarrator ? 1.0f : (0.78f + 0.36f * uLen);
		assetHairMeta.PersonPartOffset = looksNarrator ? 0f : ((uPart - 0.5f) * 0.44f);
		assetHairMeta.PersonSweepSign = looksNarrator ? 1.0f : (uSweep >= 0.5f ? 1.0f : -1.0f);

		if (val != null)
		{
			string text3 = val.Label ?? "";
			assetHairMeta.HairLabel = text3.Trim();
			string text4 = assetHairMeta.CharName.ToLowerInvariant();
			bool femaleWhitelisted = text4.Contains("yuki") || text4.Contains("rina") || text4.Contains("sora")
				|| ContainsAny(text3, "ark_haircut03", "arkhaircut03", "ark_haircut05", "arkhaircut05", "ark_haircut08", "arkhaircut08", "ark_haircut10", "arkhaircut10", "female04", "female05", "female16", "female17", "female21", "haircut04", "haircut05", "haircut16", "haircut17", "haircut21", "pony");

			if (isFemale && femaleWhitelisted)
			{
				assetHairMeta.Eligible = true;
			}
			else if (!isFemale)
			{
				assetHairMeta.Eligible = true;
			}

			if (assetHairMeta.Eligible)
			{
				assetHairMeta.HairPart = val;
				assetHairMeta.HairPartIndices.AddRange(list);
				Vector3 vector = val.Material.HairColour;
				if (!float.IsFinite(vector.X) || !float.IsFinite(vector.Y) || !float.IsFinite(vector.Z) || vector.LengthSquared() < 1E-06f)
				{
					vector = looksNarrator ? new Vector3(0.93f, 0.93f, 0.95f) : new Vector3(0.1f, 0.11f, 0.14f);
				}
				assetHairMeta.HairColor = looksNarrator
					? new Vector3(0.98f, 0.98f, 0.99f)
					: new Vector3(Math.Clamp(vector.X, 0.025f, 0.99f), Math.Clamp(vector.Y, 0.025f, 0.99f), Math.Clamp(vector.Z, 0.025f, 0.99f));

				float baldRate = Math.Clamp(BaldChance, 0f, 0.60f);
				if (looksNarrator || ContainsAny(text3, "male03", "specialbrew", "topknot", "samurai"))
				{
					assetHairMeta.AutoStyle = ShaderHairStyle.SenseiTopknot;
				}
				else if (!isFemale && ContainsAny(text3, "hairlongbald", "longbald", "monk", "tonsure", "balding"))
				{
					assetHairMeta.ForceBald = uBald < baldRate * 0.6f;
					assetHairMeta.AutoStyle = ShaderHairStyle.MaleBalding;
				}
				else if (!isFemale && ContainsAny(text3, "male07", "male08", "hair07", "hair08", "murderer", "reced"))
				{
					assetHairMeta.ForceBald = uBald < baldRate;
					assetHairMeta.AutoStyle = ShaderHairStyle.MaleReceding;
				}
				else if (!isFemale && ContainsAny(text3, "buzz", "crew", "shaved"))
				{
					assetHairMeta.ForceBald = uBald < baldRate;
					assetHairMeta.AutoStyle = ShaderHairStyle.MaleBuzz;
				}
				else if (text4.Contains("rina") || ContainsAny(text3, "ark_haircut10", "arkhaircut10"))
					assetHairMeta.AutoStyle = ShaderHairStyle.CurtainWaves;
				else if (text4.Contains("sora") || ContainsAny(text3, "female04", "haircut04"))
					assetHairMeta.AutoStyle = ShaderHairStyle.AssassinBob;
				else if (text4.Contains("yuki") || ContainsAny(text3, "ark_haircut03", "arkhaircut03"))
					assetHairMeta.AutoStyle = ShaderHairStyle.HimeHip;
				else if (ContainsAny(text3, "ark_haircut05", "arkhaircut05"))
					assetHairMeta.AutoStyle = ShaderHairStyle.DesertQueen;
				else if (ContainsAny(text3, "ark_haircut08", "arkhaircut08"))
					assetHairMeta.AutoStyle = ShaderHairStyle.HalfUpRonin;
				else if (ContainsAny(text3, "female21", "haircut21", "pony"))
					assetHairMeta.AutoStyle = ShaderHairStyle.SamuraiPony;
				else if (ContainsAny(text3, "female05", "haircut05"))
					assetHairMeta.AutoStyle = ShaderHairStyle.WolfCut;
				else if (ContainsAny(text3, "female16", "haircut16"))
					assetHairMeta.AutoStyle = ShaderHairStyle.TwinKatana;
				else if (ContainsAny(text3, "female17", "haircut17"))
					assetHairMeta.AutoStyle = ShaderHairStyle.LowNomadPony;
				else if (!isFemale && ContainsAny(text3, "ark_haircut", "arkhaircut", "long"))
				{
					assetHairMeta.ForceBald = uBald < baldRate * 0.5f;
					assetHairMeta.AutoStyle = (uStyle < 0.70f) ? ShaderHairStyle.MaleMedium : ShaderHairStyle.MaleShort;
				}
				else if (!isFemale)
				{
					if (uBald < baldRate)
					{
						assetHairMeta.ForceBald = true;
						assetHairMeta.AutoStyle = ShaderHairStyle.MaleBuzz;
					}
					else if (uStyle < 0.28f)
					{
						assetHairMeta.AutoStyle = ShaderHairStyle.MaleBuzz;
					}
					else if (uStyle < 0.58f)
					{
						assetHairMeta.AutoStyle = ShaderHairStyle.MaleShort;
					}
					else if (uStyle < 0.76f)
					{
						assetHairMeta.AutoStyle = ShaderHairStyle.MaleReceding;
					}
					else if (uStyle < 0.90f)
					{
						assetHairMeta.AutoStyle = ShaderHairStyle.MaleMedium;
					}
					else
					{
						assetHairMeta.AutoStyle = ShaderHairStyle.MaleBalding;
					}
				}
				else
				{
					if (uStyle < 0.30f)
						assetHairMeta.AutoStyle = ShaderHairStyle.AssassinBob;
					else if (uStyle < 0.60f)
						assetHairMeta.AutoStyle = ShaderHairStyle.WolfCut;
					else if (uStyle < 0.82f)
						assetHairMeta.AutoStyle = ShaderHairStyle.HalfUpRonin;
					else
						assetHairMeta.AutoStyle = ShaderHairStyle.LowNomadPony;
				}
			}
		}

		assetHairMeta.HasChristmasHat = hasChristmasHat;
		if (beardPart != null)
		{
			string bLabel = (beardPart.Label ?? "").Trim();
			assetHairMeta.BeardEligible = true;
			assetHairMeta.BeardPart = beardPart;
			assetHairMeta.BeardPartIndices.AddRange(beardList);
			assetHairMeta.BeardLabel = bLabel;
			Vector3 bcol = beardPart.Material.HairColour;
			if (!float.IsFinite(bcol.X) || !float.IsFinite(bcol.Y) || !float.IsFinite(bcol.Z) || bcol.LengthSquared() < 1E-06f)
			{
				bcol = looksNarrator ? new Vector3(0.93f, 0.93f, 0.95f) : (val != null ? assetHairMeta.HairColor : new Vector3(0.12f, 0.10f, 0.09f));
			}
			bool isPureWhiteBeard = bcol.X > 0.94f && bcol.Y > 0.94f && bcol.Z > 0.94f;
			bool isChristmasBeard = !looksNarrator && isPureWhiteBeard && (hasChristmasHat || ContainsAny(bLabel, "ark_beard09", "arkbeard09"));
			assetHairMeta.IsChristmasBeard = isChristmasBeard;
			assetHairMeta.BeardColor = (looksNarrator || isChristmasBeard)
				? new Vector3(0.98f, 0.98f, 0.99f)
				: new Vector3(Math.Clamp(bcol.X, 0.025f, 0.99f), Math.Clamp(bcol.Y, 0.025f, 0.99f), Math.Clamp(bcol.Z, 0.025f, 0.99f));

			if (looksNarrator || ContainsAny(bLabel, "narratorlongbeard"))
			{
				assetHairMeta.AutoBeardStyle = ShaderBeardStyle.ElderSensei;
			}
			else if (isChristmasBeard)
			{
				// Exempt Santa beards from BeardChance culling and give a full white Santa beard.
				assetHairMeta.ForceCleanShaven = false;
				assetHairMeta.AutoBeardStyle = ShaderBeardStyle.ElderSensei;
			}
			else
			{
				if (uBeard >= Math.Clamp(BeardChance, 0f, 1f))
				{
					assetHairMeta.ForceCleanShaven = true;
				}
				if (ContainsAny(bLabel, "beard12", "beard11", "ark_beard04", "arkbeard04"))
					assetHairMeta.AutoBeardStyle = ShaderBeardStyle.FullLong;
				else if (ContainsAny(bLabel, "beard01", "beard02", "beard05", "beard09", "goatee", "mustache", "stache"))
					assetHairMeta.AutoBeardStyle = ShaderBeardStyle.Goatee;
				else
					assetHairMeta.AutoBeardStyle = (uStyle < 0.45f) ? ShaderBeardStyle.Goatee : ShaderBeardStyle.ShortFull;
			}
		}

		if (!assetHairMeta.Eligible && !assetHairMeta.BeardEligible)
		{
			return assetHairMeta;
		}
		float fPadM = 0f;
		float cPadM = 0f;
		float chinM = 0f;
		void ScanPoseWeights(IEnumerable<KeyValuePair<string, float>> weights)
		{
			if (weights == null) return;
			foreach (var kv in weights)
			{
				if (string.IsNullOrEmpty(kv.Key)) continue;
				string mk = kv.Key.ToLowerInvariant();
				float mv = kv.Value;
				if ((mk.Contains("cranium") || mk.Contains("skull") || mk.Contains("head_length") || mk.Contains("head_height") || mk.Contains("head_size")))
					fPadM = MathF.Max(fPadM, Math.Clamp(MathF.Abs(mv) * 0.055f, 0f, 0.075f));
				else if (mv > 0f && (mk.Contains("brow") || mk.Contains("forehead")))
					fPadM = MathF.Max(fPadM, Math.Clamp(mv * 0.055f, 0f, 0.075f));
				if (mk.Contains("head_width"))
					cPadM = MathF.Max(cPadM, Math.Clamp(MathF.Abs(mv) * 0.045f, 0f, 0.065f));
				else if (mv > 0f && (mk.Contains("cheek") || mk.Contains("temple") || mk.Contains("jaw_width")))
					cPadM = MathF.Max(cPadM, Math.Clamp(mv * 0.045f, 0f, 0.065f));
				if (mk.Contains("underbite") || mk.Contains("chin_forward"))
					chinM += mv * 0.05f;
				else if (mk.Contains("overbite"))
					chinM -= mv * 0.05f;
			}
		}
		ScanPoseWeights(asset.Morph?.Weights);
		ScanPoseWeights(asset.Appearance?.PoseWeights);
		for (int pi = 0; pi < asset.Parts.Count; pi++)
		{
			AssetPart wp = asset.Parts[pi];
			if (wp != null && !wp.IsBody && ContainsAny(wp.Label ?? "", "wound relief", "skin bruise"))
			{
				fPadM = MathF.Max(fPadM, 0.022f);
				break;
			}
		}
		if (!isFemale && asset.MorphBase != 0)
		{
			fPadM = MathF.Max(fPadM, 0.018f);
			cPadM = MathF.Max(cPadM, 0.012f);
		}
		assetHairMeta.MorphForeheadPad = Math.Clamp(MathF.Max(assetHairMeta.MorphForeheadPad, fPadM), 0f, 0.085f);
		assetHairMeta.MorphCheekPad = Math.Clamp(MathF.Max(assetHairMeta.MorphCheekPad, cPadM), 0f, 0.065f);
		assetHairMeta.MorphChinZ = Math.Clamp(chinM, -0.06f, 0.06f);
		float num = 0.04f;
		for (int j = 0; j < asset.Parts.Count; j++)
		{
			AssetPart val3 = asset.Parts[j];
			if (val3 != null && !val3.IsBody && !val3.Showing.IsWeapon && !list.Contains(j) && !beardList.Contains(j))
			{
				string haystack2 = val3.Label ?? "";
				bool fitted = ContainsAny(haystack2, "assasian1", "assassin1", "assassin's rags");
				if (fitted) assetHairMeta.FittedScarf = true;
				if (fitted || ContainsAny(haystack2, "scarf", "wrap", "tagelmust", "collar", "dustcoat"))
				{
					assetHairMeta.HasHighCollar = true;
					num = MathF.Max(num, 0.22f);
				}
				else if (ContainsAny(haystack2, "plate", "armor", "armour", "coat", "jacket", "cloak", "pauldr", "shoulder", "samurai", "mercenary", "chain", "holy", "crab", "unholy", "pack", "backpack", "bag"))
				{
					if (ContainsAny(haystack2, "plate", "samurai", "coat", "cloak"))
						assetHairMeta.HasHighCollar = true;
					num = MathF.Max(num, 0.18f);
				}
				else if (ContainsAny(haystack2, "shirt", "tunic", "turtleneck", "vest", "gi", "top", "tank", "sleeveless", "bodice", "rag", "cloth", "leather", "ninja", "assassin", "shinobi", "dust", "robe", "haori"))
				{
					num = MathF.Max(num, 0.08f);
				}
			}
		}
		assetHairMeta.ClothPad = num;
		if (PreviewWhite)
			assetHairMeta.HairColor = assetHairMeta.BeardColor = new Vector3(0.98f, 0.98f, 0.99f);
		lock (HiddenLock)
		{
			for (int k = 0; k < list.Count; k++)
			{
				ActiveHiddenParts.Add(asset.Parts[list[k]]);
			}
			for (int k = 0; k < beardList.Count; k++)
			{
				ActiveHiddenParts.Add(asset.Parts[beardList[k]]);
			}
		}
		return assetHairMeta;
	}

	private static bool ContainsAny(string haystack, params string[] needles)
	{
		if (string.IsNullOrEmpty(haystack))
		{
			return false;
		}
		for (int i = 0; i < needles.Length; i++)
		{
			if (haystack.IndexOf(needles[i], StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return true;
			}
		}
		return false;
	}

	private static ShaderHairStyle ResolveStyle(AssetHairMeta meta)
	{
		switch (StyleOverride)
		{
		case "waves":
		case "curtain":
			return ShaderHairStyle.CurtainWaves;
		case "queen":
		case "desert":
			return ShaderHairStyle.DesertQueen;
		case "samurai":
		case "pony":
			return ShaderHairStyle.SamuraiPony;
		case "halfup":
		case "half":
			return ShaderHairStyle.HalfUpRonin;
		case "hime":
			return ShaderHairStyle.HimeHip;
		case "twin":
			return ShaderHairStyle.TwinKatana;
		case "wolf":
			return ShaderHairStyle.WolfCut;
		case "bob":
			return ShaderHairStyle.AssassinBob;
		case "anime":
			return ShaderHairStyle.AnimeFloor;
		case "nomad":
		case "lowpony":
			return ShaderHairStyle.LowNomadPony;
		case "topknot":
		case "sensei":
			return ShaderHairStyle.SenseiTopknot;
		case "maleshort":
			return ShaderHairStyle.MaleShort;
		case "malemedium":
			return ShaderHairStyle.MaleMedium;
		case "balding":
			return ShaderHairStyle.MaleBalding;
		case "receding":
			return ShaderHairStyle.MaleReceding;
		case "malebuzz":
		case "buzz":
			return ShaderHairStyle.MaleBuzz;
		default:
			return meta.AutoStyle;
		}
	}

	private static ShaderBeardStyle ResolveBeardStyle(AssetHairMeta meta)
	{
		if (BeardStyleOverride != ShaderBeardStyle.Auto)
			return BeardStyleOverride;
		return meta.AutoBeardStyle == ShaderBeardStyle.Auto ? ShaderBeardStyle.FullLong : meta.AutoBeardStyle;
	}

	// Compile only on an explicit mode selection. Preserve the strand fallback
	// when an optional program fails, without retrying on every frame.
	private static void PrepareOptionalRenderer()
	{
		if (RenderMode == "splat" && !SplatProgramReady && SplatError == "")
		{
			try
			{
				_splatProgram = _nativeFrame.Program(ShaderHairSplatGlsl.BuildVertex(), ShaderHairSplatGlsl.BuildFragment(), "KlsShaderHair3DGS", (GpuSetLayout[])(object)new GpuSetLayout[1] { _setLayout });
				SplatProgramReady = true;
				SplatError = "";
				Log.Info("Compiled Vulkan GLSL 450 KlsShaderHair3DGS animated 3D Gaussian Splat pipeline cleanly.");
			}
			catch (Exception ex)
			{
				SplatError = "SplatCompile: " + ex.GetType().Name + ": " + ex.Message;
				Log.Error(SplatError);
				SplatProgramReady = false;
			}
		}
		if (RenderMode == "mix" && !MixReady && MixError == "")
		{
			try
			{
				_mixProgram = _nativeFrame.Program(SiggraphMixGlsl.BuildVertex(), SiggraphMixGlsl.BuildFragment(),
					"KlsSiggraphMix", new[] { _setLayout });
				MixReady = true;
				Log.Info("Siggraph Mix Vulkan pipeline ready.");
			}
			catch (Exception ex)
			{
				MixReady = false;
				MixError = "Siggraph Mix: " + ex.Message;
				Log.Error(MixError);
			}
		}
	}

	private static bool EnsureProgram(IGpuContext gpu)
	{
		//IL_001a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0024: Expected O, but got Unknown
		//IL_0031: Unknown result type (might be due to invalid IL or missing references)
		//IL_0036: Unknown result type (might be due to invalid IL or missing references)
		//IL_0043: Unknown result type (might be due to invalid IL or missing references)
		//IL_0048: Unknown result type (might be due to invalid IL or missing references)
		//IL_0054: Unknown result type (might be due to invalid IL or missing references)
		//IL_0059: Unknown result type (might be due to invalid IL or missing references)
		//IL_008a: Unknown result type (might be due to invalid IL or missing references)
		//IL_008f: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00cb: Unknown result type (might be due to invalid IL or missing references)
		if (ProgramReady)
		{
			PrepareOptionalRenderer();
			return true;
		}
		if (_compileAttempted)
		{
			return false;
		}
		_compileAttempted = true;
		try
		{
			_nativeFrame = new NativeFrame(gpu, 0);
			_setLayout = GpuSetLayout.Written((GpuSlot[])(object)new GpuSlot[5]
			{
				new GpuSlot(0u, (GpuSlotKind)1, (GpuStage)1, 1u, false),
				new GpuSlot(1u, (GpuSlotKind)0, (GpuStage)27, 1u, false),
				new GpuSlot(2u, (GpuSlotKind)1, (GpuStage)1, 1u, false),
				new GpuSlot(3u, (GpuSlotKind)0, GpuStage.Fragment, 1u, false),
				new GpuSlot(4u, (GpuSlotKind)0, GpuStage.Fragment, 1u, false)
			});
			_program = _nativeFrame.Program(ShaderHairGlsl.BuildVertex(), ShaderHairGlsl.BuildFragment(), "KlsShaderHair", (GpuSetLayout[])(object)new GpuSetLayout[1] { _setLayout });
			_femaleSdfBuf ??= DeviceBuffer.Create(gpu, (ulong)HeadSdfTable.PackedHalf.Length * 4UL, BufferUse.Storage | BufferUse.TransferDst, "shair_rt_fsdf");
			_maleSdfBuf ??= DeviceBuffer.Create(gpu, (ulong)MaleHeadSdfTable.PackedHalf.Length * 4UL, BufferUse.Storage | BufferUse.TransferDst, "shair_rt_msdf");
			uint[] indices = HairDrawGeometry.BuildIndices();
			_hairIndices ??= DeviceBuffer.Create(gpu, (ulong)indices.Length * 4UL, BufferUse.Index | BufferUse.TransferDst, "shair_quad_indices");
			using (IGpuUploadBatch sdfUp = gpu.Uploads.Begin())
			{
				sdfUp.Write(_hairIndices, 0, MemoryMarshal.AsBytes(indices.AsSpan()));
				sdfUp.Write(_femaleSdfBuf, 0, MemoryMarshal.AsBytes(HeadSdfTable.PackedHalf.AsSpan()));
				sdfUp.Write(_maleSdfBuf, 0, MemoryMarshal.AsBytes(MaleHeadSdfTable.PackedHalf.AsSpan()));
			}
			ProgramReady = true;
			Log.Info("Compiled Vulkan GLSL 450 KlsShaderHair native-lighting pipeline cleanly.");
			PrepareOptionalRenderer();
			return true;
		}
		catch (Exception ex2)
		{
			LastError = "ShaderCompile: " + ex2.GetType().Name + ": " + ex2.Message;
			Log.Error(LastError);
			ProgramReady = false;
			return false;
		}
	}

	private static void ApplyNyxPartMaterials(CharacterAsset asset, Vector3 color, Vector4 alpha, bool enabled)
	{
		for (int i = 0; i < asset.Parts.Count; i++)
		{
			AssetPart part = asset.Parts[i];
			if (part == null || (!part.IsBody && (part.Material == null || part.Material.Shading != 1)) || part.Material == null)
			{
				continue;
			}
			if (enabled)
			{
				Vector3 curCol = part.Material.HairColour;
				Vector4 curAlpha = part.Material.HairAlpha;
				bool changed = MathF.Abs(curCol.X - color.X) > 1e-3f
					|| MathF.Abs(curCol.Y - color.Y) > 1e-3f
					|| MathF.Abs(curCol.Z - color.Z) > 1e-3f
					|| MathF.Abs(curAlpha.X - alpha.X) > 1e-3f
					|| MathF.Abs(curAlpha.Y - alpha.Y) > 1e-3f
					|| MathF.Abs(curAlpha.Z - alpha.Z) > 1e-3f
					|| MathF.Abs(curAlpha.W - alpha.W) > 1e-3f;
				if (changed)
				{
					part.Material.HairColour = color;
					part.Material.HairAlpha = alpha;
					part.Material.RecordEpoch = 0;
				}
			}
			else if (part.Material.HairAlpha.W > 700f)
			{
				part.Material.HairAlpha = Vector4.Zero;
				part.Material.RecordEpoch = 0;
			}
		}
	}

	private static void UpdateNyxLedEyesMaterials(CharacterRenderer renderer)
	{
		if (!_bound || renderer == null)
		{
			return;
		}
		Array array = _gLive(renderer);
		int num = _gLiveCount(renderer);
		if (array == null || num <= 0)
		{
			return;
		}
		double num2 = (double)Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
		bool flag = false;
		for (int i = 0; i < num; i++)
		{
			CharacterAsset val = _gLiveAsset(array, i);
			if (!IsNyxAsset(val) || val.Parts == null)
			{
				continue;
			}
			if (!flag)
			{
				flag = true;
				float num3 = (double.IsNaN(_nyxLastSec) ? 0.016f : ((float)Math.Clamp(num2 - _nyxLastSec, 0.001, 0.2)));
				_nyxLastSec = num2;
				Matrix4x4 matrix4x = _gLiveWorld(array, i);
				float num4 = 0f;
				if (_nyxHasPos)
				{
					num4 = Vector3.Distance(matrix4x.Translation, _nyxLastPos) / MathF.Max(num3, 0.005f);
				}
				_nyxLastPos = matrix4x.Translation;
				_nyxHasPos = true;
				string text;
				int num5;
				Vector3 value;
				if (num2 < NyxOverrideUntil)
				{
					if (NyxUseCustomColor)
					{
						text = "custom";
						num5 = 0;
						value = NyxCustomColor;
					}
					else
					{
						text = NyxOverrideMood;
						(num5, value) = MoodProfile(text);
					}
				}
				else if (NyxEyesAuto)
				{
					float num6 = _gLiveBlood(array, i);
					bool flag2 = _gLiveWeaponDrawn(array, i) || _gLiveBackDrawn(array, i);
					text = ((num6 > 0.3f) ? "afraid" : (flag2 ? "angry" : ((!(num4 > 26f)) ? "calm" : "grim")));
					(num5, value) = MoodProfile(text);
				}
				else
				{
					text = (string.IsNullOrEmpty(NyxOverrideMood) ? "angry" : NyxOverrideMood);
					(num5, value) = MoodProfile(text);
				}
				NyxActiveMood = text;
				float y = ((num2 < NyxTalkUntil) ? 1f : 0f);
				float amount = Math.Clamp(num3 * 7f, 0f, 1f);
				NyxCurrentColor = Vector3.Lerp(NyxCurrentColor, value, amount);
				if (Vector3.DistanceSquared(NyxCurrentColor, value) <= 1e-8f)
				{
					NyxCurrentColor = value;
				}
				ApplyNyxPartMaterials(val, NyxCurrentColor, new Vector4(num5, y, 0f, 777f), NyxEyesOn);
				if (NyxEyesOn)
				{
					NyxEyesFramesDrawn++;
				}
				continue;
			}
			int num7 = ((!NyxUseCustomColor) ? MoodProfile(NyxActiveMood).Id : 0);
			float y2 = ((num2 < NyxTalkUntil) ? 1f : 0f);
			ApplyNyxPartMaterials(val, NyxCurrentColor, new Vector4(num7, y2, 0f, 777f), NyxEyesOn);
		}
	}

	private static Vector4 OrigBeardVec(int ch)
	{
		return ch switch
		{
			0 => new Vector4(1f, 0f, 0f, 0f),
			2 => new Vector4(0f, 0f, 1f, 0f),
			3 => new Vector4(0f, 0f, 0f, 1f),
			_ => new Vector4(0f, 1f, 0f, 0f),
		};
	}

	private static void ApplyScalpCapToAsset(CharacterAsset asset, ScalpView views)
	{
		if (asset == null || asset.Parts == null || IsNyxAsset(asset))
		{
			return;
		}
		AssetHairMeta assetMeta = GetAssetMeta(asset);
		bool flag = views != ScalpView.None && CanRenderScalp(assetMeta);
		bool doBeard = flag && CanRenderBeard(assetMeta);
		ShaderHairStyle resolvedStyle = flag ? ResolveStyle(assetMeta) : assetMeta.AutoStyle;
		float tieMode = flag ? StrandGroom.StyleTieMode(resolvedStyle) : 0f;
		float styleOff = assetMeta.IsFemale ? 0f : (resolvedStyle == ShaderHairStyle.MaleBalding ? 80f : (resolvedStyle == ShaderHairStyle.MaleReceding ? 120f : 40f));
		float beardOff = doBeard ? 160f : 0f;
		for (int i = 0; i < asset.Parts.Count; i++)
		{
			AssetPart val = asset.Parts[i];
			if (val != null && val.IsBody && val.Material != null && val.Material.Shading == 1 && !val.Material.Strands)
			{
				Vector4 cur = val.Material.BeardAlpha;
				if (cur.W < 549.5f)
				{
					int ch = 1;
					if (cur.X >= 0.5f) ch = 0;
					else if (cur.Y >= 0.5f) ch = 1;
					else if (cur.Z >= 0.5f) ch = 2;
					else if (cur.W >= 0.5f) ch = 3;
					assetMeta.OrigBeardChannel = ch;
				}
				if (flag)
				{
					float rCol = Math.Clamp(assetMeta.HairColor.X, 0.025f, 0.98f);
					float gCol = Math.Clamp(assetMeta.HairColor.Y, 0.025f, 0.98f);
					float bCol = Math.Clamp(assetMeta.HairColor.Z, 0.025f, 0.98f);
					float w = 550f + beardOff + styleOff + tieMode * 10f + bCol;
					// Keep the original integer beard channel recoverable by rounding.
					// Codes 0..253 stay below .5 even when stored as a half float.
					float channel = assetMeta.OrigBeardChannel + Hairline.Resolve(assetMeta.HairlineCode, resolvedStyle) / 512f;
					// Colours are strictly positive. Their signs select the views
					// without sacrificing bits from the hairline or beard channel.
					Vector4 next = new Vector4(channel,
						(views & ScalpView.World) != 0 ? rCol : -rCol,
						(views & ScalpView.Portrait) != 0 ? gCol : -gCol, w);
					if (cur.X != next.X || Vector4.DistanceSquared(cur, next) > 1e-6f)
					{
						val.Material.BeardAlpha = next;
						InvalidateScalpMaterial(val.Material);
					}
				}
				else if (cur.W >= 549.5f && cur.W < 900f)
				{
					Vector4 orig = OrigBeardVec(assetMeta.OrigBeardChannel);
					if (Vector4.DistanceSquared(cur, orig) > 1e-6f)
					{
						val.Material.BeardAlpha = orig;
						InvalidateScalpMaterial(val.Material);
					}
				}
			}
		}
	}

	private static void InvalidateScalpMaterial(PartMaterial material)
	{
		if (_markMaterialStale != null) _markMaterialStale(material);
		else material.RecordEpoch = 0;
	}

	private static void UpdateScalpCapMaterials(CharacterRenderer renderer)
	{
		if (!_bound || renderer == null)
		{
			return;
		}
		Array array = _gLive(renderer);
		int num = _gLiveCount(renderer);
		if (array == null || num <= 0)
		{
			return;
		}
		// PoseLive runs before WriteMaterials. DrawPortraitHdr is too late
		// to alter the GPU material. A speaker can share the world asset
		// even when the camera has culled that character's world groom.
		bool ready = On && ProgramReady;
		var portraitKeys = ready && PortraitHairOn ? _gPortraitKeys(renderer) : null;
		ScalpViews.Clear();
		for (int i = 0; i < num; i++)
		{
			var asset = _gLiveAsset(array, i);
			if (asset == null) continue;
			ScalpViews.TryGetValue(asset, out var views);
			bool portraitOnly = _gLivePortraitOnly(array, i);
			if (ready && !portraitOnly && FramesDrawn > 0 &&
				(!_drawnStatesValid || _drawnScalpStates.Contains(_gLiveState(array, i))))
				views |= ScalpView.World;
			if (ready && PortraitHairOn && (portraitOnly || portraitKeys?.Contains(_gLiveKey(array, i)) == true))
				views |= ScalpView.Portrait;
			ScalpViews[asset] = views;
		}
		foreach (var entry in ScalpViews)
			ApplyScalpCapToAsset(entry.Key, entry.Value);
		ScalpViews.Clear();
	}

	public static void PoseLivePostfix(CharacterRenderer __instance)
	{
		if (_bound && __instance != null)
		{
			RefreshLeafState(FramesDrawn);
			_renderer = __instance;
			UpdateNyxLedEyesMaterials(__instance);
			UpdateScalpCapMaterials(__instance);
		}
		if (!_bound || !On || !HideLegacyHair || !ProgramReady || __instance == null)
		{
			return;
		}
		bool canHideShader = FramesDrawn > 0L;
		_renderer = __instance;
		Array array = _gLive(__instance);
		int num = _gLiveCount(__instance);
		Array array2 = _gPartFrames(__instance);
		if (array == null || array2 == null || num <= 0)
		{
			return;
		}
		float maxScalpSq = MaxDistance * MaxDistance;
		float effBeardDist = EffectiveMaxBeardDistance;
		float maxBeardSq = effBeardDist * effBeardDist;
		bool hasEye = _mainViewFrame >= 0L;
		Vector3 eyePos = _mainView.Eye;
		int length = array2.Length;
		for (int i = 0; i < num; i++)
		{
			if (_gLivePortraitOnly(array, i))
			{
				continue;
			}
			CharacterAsset val = _gLiveAsset(array, i);
			if (val == null)
			{
				continue;
			}
			AssetHairMeta assetMeta = GetAssetMeta(val);
			object stObj = _gLiveState(array, i);
			bool inDistScalp = !hasEye || Vector3.DistanceSquared(_gLiveWorld(array, i).Translation, eyePos) <= maxScalpSq;
			bool inDistBeard = !hasEye || Vector3.DistanceSquared(_gLiveWorld(array, i).Translation, eyePos) <= maxBeardSq;
			bool hideScalp = assetMeta.HairPartIndices.Count > 0 && (ShouldHideForcedBald(assetMeta) || (canHideShader && CanRenderScalp(assetMeta) && (_drawnStatesValid ? (stObj != null && _drawnScalpStates.Contains(stObj)) : inDistScalp)));
			bool hideBeard = assetMeta.BeardPartIndices.Count > 0 && (ShouldHideForcedCleanShaven(assetMeta) || (canHideShader && CanRenderBeard(assetMeta) && (_drawnStatesValid ? (stObj != null && _drawnBeardStates.Contains(stObj)) : inDistBeard)));
			if (!hideScalp && !hideBeard)
			{
				continue;
			}
			int num2 = _gLivePartBase(array, i);
			if (hideScalp)
			{
				for (int j = 0; j < assetMeta.HairPartIndices.Count; j++)
				{
					int num3 = num2 + assetMeta.HairPartIndices[j];
					if ((uint)num3 < (uint)length)
					{
						_sPartFrameShows(array2, num3, arg3: false);
						Interlocked.Increment(ref LegacyHairHidden);
					}
				}
			}
			if (hideBeard)
			{
				for (int j = 0; j < assetMeta.BeardPartIndices.Count; j++)
				{
					int num3 = num2 + assetMeta.BeardPartIndices[j];
					if ((uint)num3 < (uint)length)
					{
						_sPartFrameShows(array2, num3, arg3: false);
						Interlocked.Increment(ref LegacyHairHidden);
					}
				}
			}
		}
	}

	private static void RestorePortraitLegacyHair()
	{
		for (int i = 0; i < PortraitHiddenParts.Count; i++)
		{
			var (part, prevShowing) = PortraitHiddenParts[i];
			part.Showing = prevShowing;
		}
		PortraitHiddenParts.Clear();
	}

	public static void DrawPortraitHdrPrefix(CharacterRenderer __instance, int index)
	{
		RestorePortraitLegacyHair();
		_inPortraitDraw = false;
		_portraitIndex = -1;
		_portraitViewCaptured = false;
		if (!_bound || __instance == null)
		{
			return;
		}
		_renderer = __instance;
		Array array = _gLive(__instance);
		int num = _gLiveCount(__instance);
		if (array == null || (uint)index >= (uint)num)
		{
			return;
		}
		CharacterAsset val = _gLiveAsset(array, index);
		if (val == null)
		{
			return;
		}
		if (!On || !PortraitHairOn) return;
		if (!ProgramReady)
		{
			// Keep the native hair for this first draw. Next pose can upload the cap.
			EnsureProgram(__instance.Gpu);
			return;
		}
		long liveKey = _gLiveKey(array, index);
		AssetHairMeta assetMeta = GetAssetMeta(val, liveKey);
		bool doScalp = CanRenderScalp(assetMeta);
		bool doBeard = CanRenderBeard(assetMeta);
		bool hideBald = ShouldHideForcedBald(assetMeta);
		bool hideShaven = ShouldHideForcedCleanShaven(assetMeta);
		if (!doScalp && !doBeard && !hideBald && !hideShaven)
		{
			return;
		}
		_inPortraitDraw = doScalp || doBeard;
		_portraitIndex = _inPortraitDraw ? index : -1;
		if (HideLegacyHair && val.Parts != null)
		{
			if (doScalp || hideBald)
			{
				for (int i = 0; i < assetMeta.HairPartIndices.Count; i++)
				{
					int num2 = assetMeta.HairPartIndices[i];
					if ((uint)num2 < (uint)val.Parts.Count)
					{
						AssetPart val2 = val.Parts[num2];
						if (val2 != null)
						{
							PortraitHiddenParts.Add((val2, val2.Showing));
							val2.Showing = val2.Showing with { Shots = int.MaxValue };
						}
					}
				}
			}
			if (doBeard || hideShaven)
			{
				for (int i = 0; i < assetMeta.BeardPartIndices.Count; i++)
				{
					int num2 = assetMeta.BeardPartIndices[i];
					if ((uint)num2 < (uint)val.Parts.Count)
					{
						AssetPart val2 = val.Parts[num2];
						if (val2 != null)
						{
							PortraitHiddenParts.Add((val2, val2.Showing));
							val2.Showing = val2.Showing with { Shots = int.MaxValue };
						}
					}
				}
			}
		}
	}

	public static void DrawPortraitHdrPostfix(CharacterRenderer __instance, int index)
	{
		try
		{
			if (_inPortraitDraw && _portraitViewCaptured && _portraitIndex == index && _bound && On && PortraitHairOn && __instance != null)
			{
				IGpuContext gpu = __instance.Gpu;
				GpuContext val = (GpuContext)(object)((gpu is GpuContext) ? gpu : null);
				GpuTexture val2 = _gPortraitHdr(__instance);
				GpuTexture val3 = _gPortraitHdrDepth(__instance);
				if (val != null && !val.PassOpen && val2 != null && val3 != null)
				{
					RenderPortraitHair(__instance, val, val2, val3, index, in _portraitView);
				}
			}
		}
		finally
		{
			RestorePortraitLegacyHair();
			_inPortraitDraw = false;
			_portraitIndex = -1;
			_portraitViewCaptured = false;
		}
	}

	public static void DrawPortraitHdrFinalizer(Exception __exception)
	{
		if (__exception != null)
		{
			RestorePortraitLegacyHair();
			_inPortraitDraw = false;
			_portraitIndex = -1;
			_portraitViewCaptured = false;
		}
	}

	public static void RecordDrawsPrefix(CharacterRenderer __instance, in ViewConstants view)
	{
		if (!_bound || !On || __instance == null)
		{
			return;
		}
		_renderer = __instance;
		if (_inPortraitDraw && PortraitHairOn && !_gDepthPass(__instance) && !_gMotionPass(__instance) && _gPortraitLive(__instance) == _portraitIndex && MathF.Abs(view.FogDistance + 5f) > 0.25f)
		{
			_portraitView = view;
			_portraitViewCaptured = true;
			return;
		}
		if (__instance.BlendSeeThrough && !_gDepthPass(__instance) && !_gMotionPass(__instance) && _gPortraitLive(__instance) < 0)
		{
			IGpuContext gpu = __instance.Gpu;
			if (gpu != null)
			{
				_mainView = view;
				_mainViewFrame = gpu.Frame.Number;
				MainViewsCaptured++;
			}
		}
	}

	public static void SceneHostOpenPostfix(SceneHost __instance, int stage, PassTargets targets)
	{
		if (_inHairHostReopen || __instance == null || targets == null)
		{
			return;
		}
		if ((stage == 5 || stage == 6 || stage == 9 || stage == 20) && targets.Formats.Colour == InternalFormat.Rgba16F && !targets.Depth.IsNull && targets.Width >= 640 && targets.Height >= 360)
		{
			_activeSceneHost = __instance;
			_activeSceneTargets = targets;
		}
	}

	public static void DrawSceneCharactersPostfix()
	{
		if (!_bound || !On || _renderer == null || _activeSceneHost == null || _activeSceneTargets == null)
		{
			return;
		}
		IGpuContext gpu = _renderer.Gpu;
		GpuContext val = gpu as GpuContext;
		if (val == null)
		{
			return;
		}
		long number = val.Frame.Number;
		long viewSeq = MainViewsCaptured;
		if (_mainViewFrame != number || _mainSceneHairDrawnViewSeq == viewSeq)
		{
			return;
		}
		PassTargets hairTargets = _activeSceneTargets.Formats.ShadingRate
			? (_activeSceneTargets with
			{
				ShadingRate = default(GpuView),
				ShadingRateTexel = 0,
				Formats = _activeSceneTargets.Formats with { ShadingRate = false }
			})
			: _activeSceneTargets;
		bool wasOpen = _activeSceneHost.IsOpen;
		if (wasOpen)
		{
			_activeSceneHost.Close();
		}
		try
		{
			RenderMainSceneHair(_renderer, val, in hairTargets, in _mainView, "main_scene", allowNedo: true);
			_mainSceneHairDrawnFrame = number;
			_mainSceneHairDrawnViewSeq = viewSeq;
		}
		finally
		{
			if (wasOpen)
			{
				_inHairHostReopen = true;
				try
				{
					_activeSceneHost.Open(20, _activeSceneTargets);
				}
				finally
				{
					_inHairHostReopen = false;
				}
			}
		}
	}

	public static void PrepareSeeThroughPostfix(CharacterRenderer __instance, PassTargets targets)
	{
		if (!_bound || !On || __instance == null)
		{
			return;
		}
		_renderer = __instance;
		IGpuContext gpu = __instance.Gpu;
		GpuContext val = (GpuContext)(object)((gpu is GpuContext) ? gpu : null);
		if (val != null && !val.PassOpen && targets.Width >= 640 && targets.Height >= 360)
		{
			long number = val.Frame.Number;
			long viewSeq = MainViewsCaptured;
			if (_mainViewFrame == number && _mainSceneHairDrawnViewSeq != viewSeq)
			{
				RenderMainSceneHair(__instance, val, in targets, in _mainView, "seethrough", allowNedo: true);
				_mainSceneHairDrawnFrame = number;
				_mainSceneHairDrawnViewSeq = viewSeq;
			}
		}
	}

	private static (int Id, Vector3 HdrColor) MoodProfile(string mood)
	{
		switch ((mood ?? "calm").ToLowerInvariant())
		{
		case "angry":
		case "combat":
		case "fierce":
		case "red":
			return (Id: 1, HdrColor: new Vector3(4.8f, 0.1f, 0.14f));
		case "hyped":
		case "victory":
		case "excited":
		case "gold":
			return (Id: 2, HdrColor: new Vector3(4.5f, 2.75f, 0.16f));
		case "joking":
		case "flirty":
		case "playful":
		case "magenta":
		case "pink":
			return (Id: 3, HdrColor: new Vector3(4.3f, 0.35f, 3.4f));
		case "alert":
		case "amber":
		case "grim":
		case "tactical":
			return (Id: 4, HdrColor: new Vector3(4.2f, 1.15f, 0.08f));
		case "lowhp":
		case "afraid":
		case "danger":
		case "warning":
			return (Id: 5, HdrColor: new Vector3(5f, 0.35f, 0.04f));
		case "indigo":
		case "sad":
		case "blue":
		case "down":
			return (Id: 6, HdrColor: new Vector3(0.22f, 0.55f, 3.8f));
		case "tired":
		case "green":
		case "repair":
		case "emerald":
		case "heal":
			return (Id: 7, HdrColor: new Vector3(0.15f, 3.8f, 1.35f));
		default:
			return (Id: 0, HdrColor: new Vector3(0.18f, 3f, 4.4f));
		}
	}

	public static void SetNyxMood(string mood, double durationSec, bool talking)
	{
		double num = (double)Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
		NyxOverrideMood = (mood ?? "calm").ToLowerInvariant();
		NyxUseCustomColor = false;
		NyxOverrideUntil = num + Math.Clamp(durationSec, 0.5, 120.0);
		if (talking)
		{
			NyxTalkUntil = num + Math.Clamp(durationSec, 0.5, 45.0);
		}
	}

	public static void SetNyxCustomColor(Vector3 rgb, double durationSec)
	{
		double num = (double)Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
		NyxCustomColor = new Vector3(Math.Clamp(rgb.X, 0f, 6f), Math.Clamp(rgb.Y, 0f, 6f), Math.Clamp(rgb.Z, 0f, 6f));
		NyxUseCustomColor = true;
		NyxOverrideUntil = num + Math.Clamp(durationSec, 0.5, 300.0);
	}

	public static void ClearNyxOverride()
	{
		NyxOverrideUntil = 0.0;
		NyxTalkUntil = 0.0;
		NyxUseCustomColor = false;
		NyxEyesAuto = true;
	}

	public static string NyxEyesStatusJson()
	{
		double num = (double)Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
		return JsonSerializer.Serialize(new
		{
			on = NyxEyesOn,
			auto = NyxEyesAuto,
			shader_hook = NyxEyesShaderHook.FragmentPatched,
			mood = NyxActiveMood,
			override_active = (num < NyxOverrideUntil),
			override_left_s = Math.Round(Math.Max(0.0, NyxOverrideUntil - num), 1),
			talking = (num < NyxTalkUntil),
			rgb = new float[3]
			{
				MathF.Round(NyxCurrentColor.X, 2),
				MathF.Round(NyxCurrentColor.Y, 2),
				MathF.Round(NyxCurrentColor.Z, 2)
			},
			frames_drawn = NyxEyesFramesDrawn
		});
	}

	private unsafe static bool TryPrepareCharacterHair(CharacterRenderer renderer, Array live, int index, nint boneBufPtr, double motionSec, Vector3 eye, float maxDistSq, long frameNum, bool isPortrait, bool isBeard, bool allowNedo, ConditionalWeakTable<object, CharacterStrandState> stateTable, out (CharacterStrandState State, AssetHairMeta Meta, bool Interior, float HeadSoak, bool UseNedo) item, out float distSq)
	{
		item = default((CharacterStrandState, AssetHairMeta, bool, float, bool));
		distSq = float.PositiveInfinity;
		CharacterAsset val = _gLiveAsset(live, index);
		if (val == null || !On)
		{
			return false;
		}
		long liveKey = _gLiveKey(live, index);
		AssetHairMeta assetMeta = GetAssetMeta(val, liveKey);
		if (isBeard ? !CanRenderBeard(assetMeta) : !CanRenderScalp(assetMeta))
		{
			return false;
		}
		Matrix4x4 charWorld = _gLiveWorld(live, index);
		distSq = Vector3.DistanceSquared(charWorld.Translation, eye);
		if (!isPortrait && distSq > maxDistSq)
		{
			return false;
		}
		object obj = _gLiveState(live, index);
		if (obj == null || val.Rig == null)
		{
			return false;
		}
		ReadOnlySpan<Matrix4x4> bones = default(ReadOnlySpan<Matrix4x4>);
		int num = 0;
		int num2 = _gLiveBoneBase(live, index);
		if (boneBufPtr != 0 && num2 >= 0 && val.PaletteCount > 0)
		{
			num = Math.Min(val.Rig.BoneCount, val.PaletteCount);
			bones = new ReadOnlySpan<Matrix4x4>((void*)(boneBufPtr + (nint)((long)num2 * 64L)), val.PaletteCount);
		}
		else
		{
			Matrix4x4[] array = _gStateBones(obj);
			if (array == null)
			{
				return false;
			}
			num = Math.Min(val.Rig.BoneCount, array.Length);
			bones = array.AsSpan(0, num);
		}
		int num3 = ((val.HeadBone >= 0 && val.HeadBone < num) ? val.HeadBone : ((num > 21) ? 21 : (-1)));
		if (num3 < 0)
		{
			return false;
		}
		ShaderHairStyle wantStyle = ResolveStyle(assetMeta);
		ShaderBangStyle wantBang = StrandGroom.ResolveBangStyle(wantStyle, BangOverride);
		ShaderBeardStyle wantBeard = ResolveBeardStyle(assetMeta);
		Vector3 wantColor = isBeard ? assetMeta.BeardColor : assetMeta.HairColor;
		string wantLabel = isBeard ? assetMeta.BeardLabel : assetMeta.HairLabel;
		CharacterStrandState value = stateTable.GetValue(obj, delegate
		{
			CharacterStrandState characterStrandState = new CharacterStrandState
			{
				IsBeard = isBeard,
				IsFemale = assetMeta.IsFemale,
				MorphForeheadPad = assetMeta.MorphForeheadPad,
				MorphCheekPad = assetMeta.MorphCheekPad,
				MorphChinZ = assetMeta.MorphChinZ,
				HasHighCollar = assetMeta.HasHighCollar,
				FittedScarf = assetMeta.FittedScarf,
				PersonLenMul = assetMeta.PersonLenMul,
				HairlineCode = assetMeta.HairlineCode,
				PersonPartOffset = assetMeta.PersonPartOffset,
				PersonSweepSign = assetMeta.PersonSweepSign,
				Style = wantStyle,
				BangStyle = wantBang,
				BeardStyle = wantBeard,
				HairColor = wantColor,
				CharName = assetMeta.CharName,
				HairLabel = wantLabel
			};
			lock (RecentLock)
			{
				if (Recent.Count > 128)
				{
					Recent.RemoveAll((WeakReference<CharacterStrandState> wr) => !wr.TryGetTarget(out var _));
				}
				Recent.Add(new WeakReference<CharacterStrandState>(characterStrandState));
				return characterStrandState;
			}
		});
		if (value.HairlineCode != assetMeta.HairlineCode || value.IsBeard != isBeard || value.IsFemale != assetMeta.IsFemale || value.HasHighCollar != assetMeta.HasHighCollar || value.FittedScarf != assetMeta.FittedScarf || MathF.Abs(value.MorphForeheadPad - assetMeta.MorphForeheadPad) > 0.005f || MathF.Abs(value.MorphCheekPad - assetMeta.MorphCheekPad) > 0.005f || MathF.Abs(value.MorphChinZ - assetMeta.MorphChinZ) > 0.005f || MathF.Abs(value.PersonLenMul - assetMeta.PersonLenMul) > 0.005f || MathF.Abs(value.PersonPartOffset - assetMeta.PersonPartOffset) > 0.005f || MathF.Abs(value.PersonSweepSign - assetMeta.PersonSweepSign) > 0.5f || value.Style != wantStyle || value.BangStyle != wantBang || value.BeardStyle != wantBeard || value.CharName != assetMeta.CharName || value.HairLabel != wantLabel)
		{
			value.IsBeard = isBeard;
			value.IsFemale = assetMeta.IsFemale;
			value.MorphForeheadPad = assetMeta.MorphForeheadPad;
			value.MorphCheekPad = assetMeta.MorphCheekPad;
			value.MorphChinZ = assetMeta.MorphChinZ;
			value.HasHighCollar = assetMeta.HasHighCollar;
			value.FittedScarf = assetMeta.FittedScarf;
			value.PersonLenMul = assetMeta.PersonLenMul;
			value.HairlineCode = assetMeta.HairlineCode;
			value.PersonPartOffset = assetMeta.PersonPartOffset;
			value.PersonSweepSign = assetMeta.PersonSweepSign;
			value.Style = wantStyle;
			value.BangStyle = wantBang;
			value.BeardStyle = wantBeard;
			value.CharName = assetMeta.CharName;
			value.HairLabel = wantLabel;
			value.CapsulesBound = false;
			value.Initialized = false;
			NedoHairSolver.MarkPendingReset(value);
		}
		value.HairColor = wantColor;
		value.LastSeenFrame = frameNum;
		float num4 = (double.IsNaN(value.LastMotionSec) ? 0f : ((float)(motionSec - value.LastMotionSec)));
		if (num4 < 0f && num4 > -0.05f)
		{
			num4 = 0f;
		}
		if (isPortrait)
		{
			if (num4 < 0f)
			{
				num4 = 0f;
			}
			else if (num4 > 0.06f)
			{
				num4 = 0.033f;
			}
		}
		value.LastMotionSec = motionSec;
		float simT = (float)(motionSec % 3600.0);
		float camDist = MathF.Sqrt(distSq);
		bool interior = !isPortrait && _gLiveInterior(live, index);
		GpuContext gpuCtx = renderer.Gpu as GpuContext;
		bool preparedNedo = allowNedo && SolverMode == "nedo" && NedoHairSolver.EnsureAvailable(gpuCtx);
		float effLenMul = LengthMul * (assetMeta.IsNarrator ? 1.0f : value.PersonLenMul);
		value.SelectSolver(preparedNedo);
		if (preparedNedo) value.SetExposure(interior, isPortrait, WindStrength);
		else value.SetWeather(interior, isPortrait, WindStrength, _weatherVelocity, num4);
		if (preparedNedo)
		{
			StrandGroom.PrepareForGpuSolver(value, val.Rig, bones, num, in charWorld, num3, num4, effLenMul, assetMeta.ClothPad);
		}
		else
		{
			value.AnimeMotion = !isBeard && !isPortrait && AnimeMotion;
			value.Sway = isBeard || isPortrait ? 1f : Sway;
			value.ShapeStiffness = isBeard ? BeardStiffnessMul : HairStiffnessMul;
			StrandGroom.StepPhysics(value, val.Rig, bones, num, in charWorld, num3, num4, simT, GravityMul, effLenMul, assetMeta.ClothPad, camDist);
		}
		float item3 = 0f;
		if (!isPortrait)
		{
			uint num5 = _gLiveSoak(live, index);
			item3 = Math.Clamp((float)(num5 & 0x3F) * 0.5f - 18f, 0f, 1f) * (float)((num5 >> 6) & 0x1F) / 31f;
		}
		item = (value, assetMeta, value.IsInterior, item3, preparedNedo);
		return true;
	}

	private unsafe static void SubmitHairDraws(GpuContext gpu, in PassTargets targets, in ViewConstants view, DrawState drawState, double motionSec, List<(CharacterStrandState State, AssetHairMeta Meta, bool Interior, float HeadSoak, bool UseNedo)> list, bool isPortrait, int portraitIndex, bool skipPhysicsStep = false, string passTag = "seethrough")
	{
		Vector3 eye = view.Eye;
		Matrix4x4 viewProjection = view.ViewProjection;
		Vector3 lightDir = view.LightDir;
		Vector3 fogColour = view.FogColour;
		float fogDistance = view.FogDistance;
		AttachmentFormats formats = targets.Formats;
		bool flag = RenderMode == "splat" && SplatProgramReady;
		bool mix = RenderMode == "mix" && MixReady;
		GpuProgram val = mix ? _mixProgram : (flag ? _splatProgram : _program);
		GraphicsPipelineDesc val2 = drawState.Pipeline(val, VertexLayout.Empty, (PrimitiveType)4, formats, mix ? "KlsSiggraphMix" : isPortrait ? "KlsShaderHairPortrait" : (flag ? "KlsShaderHair3DGS" : "KlsShaderHair"));
		GpuPipeline val3 = gpu.Pipelines.Get(in val2);
		FrameBinding val4 = _nativeFrame.Prepare(in view, default(ReadOnlySpan<GpuBufferBinding>));
		GpuBufferBinding[] nedoByIndex = null;
		if (SolverMode == "nedo" && NedoHairSolver.Ready)
		{
			// Paused actors only need their existing pose transformed for the new eye.
			// A newly visible actor in the same frame still needs its first simulation.
			for (int pass = 0; pass < 2; pass++)
			{
				bool reuse = pass == 0;
				_nedoListScratch.Clear();
				_nedoIdxScratch.Clear();
				for (int ni = 0; ni < list.Count; ni++)
				{
					var entry = list[ni];
					if (!entry.UseNedo) continue;
					bool frozen = skipPhysicsStep || (!isPortrait && NedoHairSolver.CanReusePose(entry.State));
					if (frozen != reuse) continue;
					_nedoListScratch.Add((entry.State, entry.Meta, entry.Interior, entry.HeadSoak));
					_nedoIdxScratch.Add(ni);
				}
				if (_nedoListScratch.Count == 0) continue;
				var rawBindings = reuse
					? NedoHairSolver.ReprojectEye(gpu, _nedoListScratch, eye)
					: NedoHairSolver.StepBatch(gpu, _nedoListScratch, eye, motionSec, GravityMul, NedoIterations, isPortrait);
				if (rawBindings == null) continue;
				if (nedoByIndex == null)
				{
					if (_nedoByIdxScratch.Length < list.Count)
						_nedoByIdxScratch = new GpuBufferBinding[Math.Max(list.Count, _nedoByIdxScratch.Length * 2)];
					Array.Clear(_nedoByIdxScratch, 0, list.Count);
					nedoByIndex = _nedoByIdxScratch;
				}
				for (int nk = 0; nk < _nedoIdxScratch.Count; nk++)
					nedoByIndex[_nedoIdxScratch[nk]] = rawBindings[nk];
			}
		}
		if (!isPortrait && (FramesDrawn % 30L == 0L || string.IsNullOrEmpty(DbgFrame)))
		{
			FrameConstants constants = _nativeFrame.Constants;
			DbgFrame = $"sunL=({constants.AtmoSunLight.X:0.00},{constants.AtmoSunLight.Y:0.00},{constants.AtmoSunLight.Z:0.00}) light=({constants.AtmoLight.X:0.00},{constants.AtmoLight.Y:0.00},{constants.AtmoLight.Z:0.00},{constants.AtmoLight.W:0.00}) params=({constants.AtmoParams.X:0.0},{constants.AtmoParams.Y:0.0},{constants.AtmoParams.Z:0.0},{constants.AtmoParams.W:0.0}) maps=({constants.AtmoMaps.X:0.0},{constants.AtmoMaps.Y:0.0},{constants.AtmoMaps.Z:0.0},{constants.AtmoMaps.W:0.0}) wet=({constants.WeatherWet.X:0.00},{constants.WeatherWet.Y:0.00},{constants.WeatherWet.Z:0.00},{constants.WeatherWet.W:0.0}) gi=({constants.GiParams.X:0.0},{constants.GiParams.Y:0.0},{constants.GiParams.Z:0.0},{constants.GiParams.W:0.0}) haze=({constants.AtmoHaze.X:0.0},{constants.AtmoHaze.Y:0.0},{constants.AtmoHaze.Z:0.0},{constants.AtmoHaze.W:0.0000}) alt=({constants.AtmoAltitude.X:0.00},{constants.AtmoAltitude.Y:0.00}) fog=({constants.AtmoFog.X:0.0},{constants.AtmoFog.Y:0.0},{constants.AtmoFog.Z:0.00}) fogD={fogDistance:0.0} tex=({constants.AtmoIrradiance},{constants.AtmoAmbientMap})";
		}
		IGpuCommandList val5 = gpu.BeginNative(isPortrait ? "KlsShaderHairPortrait" : "KlsShaderHair");
		RenderingDesc val6 = targets.Rendering;
		val5.BeginRendering(in val6, false);
		try
		{
			val5.BeginLabel(isPortrait ? "KlsShaderHairPortrait" : "KlsShaderHair");
			drawState.Record(val5, targets, (FrontFaceDirection?)null);
			val5.BindPipeline(val3);
			NativeFrame.Record(val5, val, in val4);
			val5.BindIndexBuffer(_hairIndices.Binding(gpu.Frame), IndexKind.U32);
			Span<GpuBinding> span = stackalloc GpuBinding[5];
			span[3] = GpuBinding.Uniform(3u, val4.Bindings[0].Buffer);
			span[4] = GpuBinding.Uniform(4u, val4.Bindings[4].Buffer);
			GpuBufferBinding femSdfBind = _femaleSdfBuf.Binding(gpu.Frame);
			GpuBufferBinding maleSdfBind = _maleSdfBuf.Binding(gpu.Frame);
			int num2 = Math.Clamp(ChildrenPerGuide, 8, 80);
			for (int i = 0; i < list.Count; i++)
			{
				var (characterStrandState, _, flag2, num3, _) = list[i];
				float waveAmp, clumpRad, widthMul = 1f;
				if (characterStrandState.IsBeard)
				{
					BeardGroom.StyleDefaults(characterStrandState.BeardStyle, out waveAmp, out clumpRad, out widthMul);
				}
				else
				{
					StrandGroom.StyleDefaults(characterStrandState.Style, out var _, out waveAmp, out clumpRad, out var _, out var _, out var _);
				}
				GpuBufferBinding nodeBinding;
				if (nedoByIndex != null && nedoByIndex[i].Buffer.Index != 0)
				{
					nodeBinding = nedoByIndex[i];
				}
				else
				{
					GuideRoot[] activeRoots = characterStrandState.IsBeard ? BeardGroom.RootsFor(characterStrandState.IsFemale) : StrandGroom.RootsFor(characterStrandState.IsFemale);
					for (int j = 0; j < 320; j++)
					{
						float num4 = activeRoots[j].Zone;
						float num5 = characterStrandState.SegLen[j] * 13f * characterStrandState.WorldScale;
						int num6 = j * 14;
						for (int k = 0; k < 14; k++)
						{
							Vector3 value = characterStrandState.Pos[num6 + k] - eye;
							float w = k switch
							{
								3 => num5,
								2 => characterStrandState.Neighbor2[j],
								1 => characterStrandState.Neighbor1[j],
								0 => num4,
								_ => 0f,
							};
							UploadScratch[num6 + k] = new Vector4(value, w);
						}
					}
					nodeBinding = gpu.Frame.WriteConstants((ReadOnlySpan<byte>)MemoryMarshal.AsBytes(UploadScratch.AsSpan()), 16uL).Binding;
				}
				Vector3 value2 = characterStrandState.Capsules[0].AWorld - eye;
				Vector3 value3 = characterStrandState.Capsules[0].BWorld - eye;
				Matrix4x4 headWorld = characterStrandState.HeadWorld;
				headWorld.Translation -= eye;
				if (!Matrix4x4.Invert(headWorld, out var result))
				{
					result = Matrix4x4.Identity;
				}
				float worldScale = characterStrandState.WorldScale;
				Vector3 value4 = Vector3.Lerp(characterStrandState.HairColor, new Vector3(0.88f, 0.92f, 1f), 0.55f);
				float num7 = value2.Length();
				bool isBuzz = !characterStrandState.IsBeard && characterStrandState.Style == ShaderHairStyle.MaleBuzz;
				bool isShortScalp = !characterStrandState.IsBeard && (isBuzz || characterStrandState.Style == ShaderHairStyle.MaleShort || characterStrandState.Style == ShaderHairStyle.MaleBalding || characterStrandState.Style == ShaderHairStyle.MaleReceding || characterStrandState.Style == ShaderHairStyle.SenseiTopknot);
				bool isShortBeard = characterStrandState.IsBeard && (characterStrandState.BeardStyle == ShaderBeardStyle.ShortFull || characterStrandState.BeardStyle == ShaderBeardStyle.Goatee);
				int activeSegs;
				int num8;
				float lodWidthBoost;
				if (isPortrait)
				{
					if (isShortBeard)
					{
						activeSegs = 8;
						num8 = Math.Clamp(Math.Min(num2, 14), 10, 14);
					}
					else if (characterStrandState.IsBeard)
					{
						activeSegs = 10;
						num8 = Math.Clamp(Math.Min(num2, 16), 12, 16);
					}
					else if (isBuzz)
					{
						activeSegs = 6;
						num8 = Math.Clamp(Math.Min(num2, 14), 10, 14);
					}
					else if (isShortScalp)
					{
						activeSegs = 8;
						num8 = Math.Clamp(Math.Min(num2, 16), 12, 16);
					}
					else
					{
						activeSegs = 11;
						num8 = Math.Clamp(Math.Min(num2, 16), 12, 18);
					}
					lodWidthBoost = 1.06f;
				}
				else if (isShortBeard)
				{
					if (num7 <= 16f)
					{
						activeSegs = 6;
						num8 = Math.Clamp(num2, 10, 14);
						lodWidthBoost = 1.06f;
					}
					else if (num7 <= 38f)
					{
						activeSegs = 5;
						num8 = 8;
						lodWidthBoost = 1.14f;
					}
					else if (num7 <= 85f)
					{
						activeSegs = 4;
						num8 = 6;
						lodWidthBoost = 1.22f;
					}
					else
					{
						activeSegs = 4;
						num8 = 4;
						lodWidthBoost = 1.30f;
					}
				}
				else if (characterStrandState.IsBeard)
				{
					if (num7 <= 18f)
					{
						activeSegs = 9;
						num8 = Math.Clamp(num2, 12, 16);
						lodWidthBoost = 1.06f;
					}
					else if (num7 <= 40f)
					{
						activeSegs = 6;
						num8 = 8;
						lodWidthBoost = 1.14f;
					}
					else if (num7 <= 85f)
					{
						activeSegs = 5;
						num8 = 6;
						lodWidthBoost = 1.22f;
					}
					else
					{
						activeSegs = 4;
						num8 = 4;
						lodWidthBoost = 1.30f;
					}
				}
				else if (isShortScalp)
				{
					if (num7 <= 18f)
					{
						activeSegs = isBuzz ? 5 : 6;
						num8 = Math.Clamp(num2, 10, 16);
						lodWidthBoost = 1.06f;
					}
					else if (num7 <= 42f)
					{
						activeSegs = isBuzz ? 4 : 5;
						num8 = Math.Clamp(num2 * 9 / 14, 7, 10);
						lodWidthBoost = 1.14f;
					}
					else if (num7 <= 115f)
					{
						activeSegs = 4;
						num8 = 6;
						lodWidthBoost = 1.22f;
					}
					else
					{
						activeSegs = 4;
						num8 = 4;
						lodWidthBoost = 1.32f;
					}
				}
				else if (num7 <= 18f)
				{
					activeSegs = 12;
					num8 = Math.Clamp(num2, 10, 16);
					lodWidthBoost = 1.05f;
				}
				else if (num7 <= 40f)
				{
					activeSegs = 8;
					num8 = Math.Clamp(num2 * 10 / 14, 7, 11);
					lodWidthBoost = 1.12f;
				}
				else if (num7 <= 68f)
				{
					activeSegs = 6;
					num8 = 6;
					lodWidthBoost = 1.20f;
				}
				else if (num7 <= 115f)
				{
					activeSegs = 4;
					num8 = 5;
					lodWidthBoost = 1.26f;
				}
				else
				{
					activeSegs = 4;
					num8 = 4;
					lodWidthBoost = 1.34f;
				}
				HairDrawGeometry.ApplyLod(flag, num2, ref num8, ref activeSegs);
				if (mix) num8 = HairDrawGeometry.MixChildren(num8);
				if (i == 0 && !isPortrait)
				{
					_lastChildren = num8;
					_lastSegments = activeSegs;
				}
				uint num9 = (uint)(320 * num8);
				if (i == 0 && (isPortrait ? (PortraitFramesDrawn % 30L == 0L || string.IsNullOrEmpty(DbgPortraitDraw)) : (FramesDrawn % 30L == 0L || string.IsNullOrEmpty(DbgDrawInfo))))
				{
					Vector4 vector = Vector4.Transform(new Vector4(value2, 1f), viewProjection);
					float num10 = ((MathF.Abs(vector.W) > 1E-05f) ? (1f / vector.W) : 0f);
					if (isPortrait)
					{
						DbgPortraitDraw = $"portrait idx={portraitIndex} {targets.Width}x{targets.Height} ws={worldScale:0.000} hd={num7:0.0} lod={num8} ndc=({vector.X * num10:0.00},{vector.Y * num10:0.00},{vector.Z * num10:0.00}) w={vector.W:0.0} cmp={drawState.Compare}";
					}
					else
					{
						DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(51, 11);
						defaultInterpolatedStringHandler.AppendLiteral("pass=");
						defaultInterpolatedStringHandler.AppendFormatted(passTag);
						defaultInterpolatedStringHandler.AppendLiteral(" ");
						defaultInterpolatedStringHandler.AppendFormatted(targets.Width);
						defaultInterpolatedStringHandler.AppendLiteral("x");
						defaultInterpolatedStringHandler.AppendFormatted(targets.Height);
						defaultInterpolatedStringHandler.AppendLiteral(" cc=");
						defaultInterpolatedStringHandler.AppendFormatted(formats.ColourCount);
						defaultInterpolatedStringHandler.AppendLiteral(" ws=");
						defaultInterpolatedStringHandler.AppendFormatted(worldScale, "0.000");
						defaultInterpolatedStringHandler.AppendLiteral(" hd=");
						defaultInterpolatedStringHandler.AppendFormatted(num7, "0.0");
						defaultInterpolatedStringHandler.AppendLiteral(" lod=");
						defaultInterpolatedStringHandler.AppendFormatted(num8);
						defaultInterpolatedStringHandler.AppendLiteral(" ndc=(");
						defaultInterpolatedStringHandler.AppendFormatted(vector.X * num10, "0.00");
						defaultInterpolatedStringHandler.AppendLiteral(",");
						defaultInterpolatedStringHandler.AppendFormatted(vector.Y * num10, "0.00");
						defaultInterpolatedStringHandler.AppendLiteral(",");
						defaultInterpolatedStringHandler.AppendFormatted(vector.Z * num10, "0.00");
						defaultInterpolatedStringHandler.AppendLiteral(") w=");
						defaultInterpolatedStringHandler.AppendFormatted(vector.W, "0.0");
						defaultInterpolatedStringHandler.AppendLiteral(" cmp=");
						defaultInterpolatedStringHandler.AppendFormatted<DepthFunction>(drawState.Compare);
						DbgDrawInfo = defaultInterpolatedStringHandler.ToStringAndClear();
						DbgMotion = $"{characterStrandState.CharName} dt={characterStrandState.LastDt:0.0000} sub={characterStrandState.LastSubSteps} spd={characterStrandState.LastHeadSpeed:0.0} up={characterStrandState.LastHeadUp:0.00} tp={characterStrandState.TeleportCount}({characterStrandState.LastTpReason})";
					}
				}
				HairUniformBlock reference = new HairUniformBlock
				{
					ViewProjection = viewProjection,
					HeadWorld = headWorld,
					InvHeadWorld = result,
					EyeAndTime = new Vector4(Vector3.Zero, (float)(motionSec % 3600.0)),
					LightDirAndSpec = new Vector4((lightDir.LengthSquared() > 0.0001f) ? Vector3.Normalize(lightDir) : new Vector3(0.4f, 0.8f, -0.4f), SpecIntensity),
					BaseColorAndWidth = new Vector4(characterStrandState.HairColor, StrandWidth * worldScale * widthMul),
					SheenColorAndWave = new Vector4(value4, waveAmp * worldScale),
					HeadCapAAndRadius = new Vector4(value2, 0.95f * worldScale),
					HeadCapBAndClump = new Vector4(value3, clumpRad * worldScale),
					FogColorAndDist = new Vector4(fogColour, fogDistance),
					CountsAndWind = new Vector4(320f, num8, characterStrandState.EffectiveWind, characterStrandState.IsBeard ? (characterStrandState.BeardStyle == ShaderBeardStyle.ElderSensei ? 3f : 2f) : ((ShowBangs && characterStrandState.BangStyle != ShaderBangStyle.Off) ? 1f : 0f))
				};
				bool wrapFit = characterStrandState.FittedScarf && characterStrandState.IsFemale && !characterStrandState.IsBeard;
				for (int l = 0; l < 16; l++)
				{
					ref CapsuleDef reference2 = ref characterStrandState.Capsules[l];
					Vector3 vector2 = reference2.AWorld - eye;
					Vector3 vector3 = reference2.BWorld - eye;
					int num11 = l * 4;
					float effR = ((reference2.LiveRadius > 0.001f) ? reference2.LiveRadius : reference2.Radius);
					// Allow for ribbon spread between guide nodes along the
					// sleeves, rear shoulder seam and lower edge of the shirt.
					if (wrapFit && effR > .001f)
						effR += StrandGroom.FibreAllowance(l);
					reference.CapA[num11] = vector2.X;
					reference.CapA[num11 + 1] = vector2.Y;
					reference.CapA[num11 + 2] = vector2.Z;
					reference.CapA[num11 + 3] = ((effR > 0.001f) ? ((effR + 0.028f) * worldScale) : 0f);
					reference.CapB[num11] = vector3.X;
					reference.CapB[num11 + 1] = vector3.Y;
					reference.CapB[num11 + 2] = vector3.Z;
					reference.CapB[num11 + 3] = 0f;
				}
				reference.CapB[3] = (flag2 ? 1f : 0f);
				reference.CapB[7] = num3;
				reference.CapB[11] = DebugMode;
				reference.CapB[15] = targets.Width;
				reference.CapB[19] = targets.Height;
				reference.CapB[23] = Math.Clamp(HairRoughness, 0.15f, 1.0f);
				reference.CapB[27] = characterStrandState.IsBeard ? Math.Clamp(BeardShineMul, 0f, 1.5f) : 1f;
				float effVol = (!characterStrandState.IsBeard && characterStrandState.Style == ShaderHairStyle.SenseiTopknot) ? (VolumeMul * 0.55f) : VolumeMul;
				reference.CapB[31] = Math.Clamp(effVol, 0.3f, 2.0f);
				reference.CapB[35] = activeSegs;
				reference.CapB[39] = lodWidthBoost;
				reference.CapB[43] = characterStrandState.IsBeard ? 0f : Math.Clamp(characterStrandState.MorphForeheadPad, 0f, 0.085f);
				reference.CapB[47] = isPortrait ? 1f : 0f;
				reference.CapB[51] = wrapFit ? 1f : 0f;

				ReadOnlySpan<HairUniformBlock> span2 = MemoryMarshal.CreateReadOnlySpan(in reference, 1);
				Transient val9 = gpu.Frame.WriteConstants(MemoryMarshal.AsBytes(span2), 256uL);
				ref GpuBinding reference3 = ref span[0];
				GpuBufferBinding binding = nodeBinding;
				reference3 = GpuBinding.Storage(0u, in binding);
				ref GpuBinding reference4 = ref span[1];
				binding = val9.Binding;
				reference4 = GpuBinding.Uniform(1u, in binding);
				ref GpuBinding reference5 = ref span[2];
				binding = characterStrandState.IsFemale ? femSdfBind : maleSdfBind;
				reference5 = GpuBinding.Storage(2u, in binding);
				val5.BindProgramResources(val, 2u, (ReadOnlySpan<GpuBinding>)span);
				val5.DrawIndexed((uint)(activeSegs * 6), num9, flag ? (uint)HairDrawGeometry.FirstSplat : 0u, 0, 0u);
			}
			val5.EndLabel();
		}
		finally
		{
			val5.EndRendering();
			gpu.EndNative(val5);
		}
		if (isPortrait)
		{
			PortraitFramesDrawn++;
			return;
		}
		if (!skipPhysicsStep)
		{
			FramesDrawn++;
			CharactersDrawn += list.Count;
			TotalStrandsDrawn += list.Count * 320 * Math.Clamp(ChildrenPerGuide, 8, 80);
		}
	}

	private unsafe static void RenderPortraitHair(CharacterRenderer renderer, GpuContext gpu, GpuTexture hdr, GpuTexture depth, int index, in ViewConstants view)
	{
		try
		{
			if (!EnsureProgram((IGpuContext)(object)gpu))
			{
				return;
			}
			Array array = _gLive(renderer);
			int num = _gLiveCount(renderer);
			if (array == null || (uint)index >= (uint)num)
			{
				return;
			}
			nint pointer = (nint)_gBones(renderer).Pointer;
			double wallSec = (double)Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
			var list = _portPrepScratch;
			list.Clear();
			if (TryPrepareCharacterHair(renderer, array, index, pointer, wallSec, view.Eye, MaxDistance * MaxDistance, gpu.Frame.Number, isPortrait: true, isBeard: false, allowNedo: true, PortraitStates, out var itemScalp, out var _))
			{
				list.Add(itemScalp);
			}
			if (TryPrepareCharacterHair(renderer, array, index, pointer, wallSec, view.Eye, MaxDistance * MaxDistance, gpu.Frame.Number, isPortrait: true, isBeard: true, allowNedo: true, PortraitBeardStates, out var itemBeard, out var _))
			{
				list.Add(itemBeard);
				BeardDraws++;
			}
			if (list.Count == 0)
			{
				return;
			}
			long liveKey = _gLiveKey(array, index);
			if (liveKey == NarratorDrawKey || list[0].Item2.IsNarrator)
			{
				NarratorPortraitDraws++;
			}
			PassTargets targets = PassTargets.Of(hdr, depth);
			AttachmentFormats formats = targets.Formats;
			DrawState drawState = DrawState.Scene(in formats, (ColorMask)15) with
			{
				Cull = (CullMode)0,
				DepthTest = true,
				DepthWrite = true,
				Blend = BlendState.Off
			};
			SubmitHairDraws(gpu, in targets, in view, drawState, wallSec, list, isPortrait: true, index, skipPhysicsStep: false, passTag: "portrait");
		}
		catch (Exception ex)
		{
			LastError = "RenderPortrait: " + ex.GetType().Name + ": " + ex.Message;
			Log.Error(LastError);
		}
	}

	private unsafe static void RenderMainSceneHair(CharacterRenderer renderer, GpuContext gpu, in PassTargets targets, in ViewConstants view, string passTag, bool allowNedo)
	{
		long timestamp = Stopwatch.GetTimestamp();
		try
		{
			long number = gpu.Frame.Number;
			if (!EnsureProgram((IGpuContext)(object)gpu))
			{
				return;
			}
			if (number == _lastFrameNumber)
			{
				if (_mainPrepScratch.Count > 0)
				{
					AttachmentFormats stereoFormats = targets.Formats;
					DrawState stereoDrawState = DrawState.SceneDepth(in stereoFormats, (ColorMask)15) with
					{
						Cull = (CullMode)0,
						DepthTest = true,
						DepthWrite = true,
						Blend = BlendState.Off
					};
					double stereoMotionSec = _gMotionSec(renderer);
					SubmitHairDraws(gpu, in targets, in view, stereoDrawState, stereoMotionSec, _mainPrepScratch, isPortrait: false, -1, skipPhysicsStep: true, passTag: passTag);
				}
				return;
			}
			Array array = _gLive(renderer);
			int num = _gLiveCount(renderer);
			if (array == null || num <= 0)
			{
				_mainPrepScratch.Clear();
				_lastFrameNumber = number;
				return;
			}
			_prevScalpStates.Clear();
			foreach (object stPrev in _drawnScalpStates) _prevScalpStates.Add(stPrev);
			_prevBeardStates.Clear();
			foreach (object stPrev in _drawnBeardStates) _prevBeardStates.Add(stPrev);

			Vector3 eye = view.Eye;
			Matrix4x4 viewProjection = view.ViewProjection;
			double motionSec = _gMotionSec(renderer);
			float maxDistSq = MaxDistance * MaxDistance;
			float exitScalpDist = MaxDistance + DistanceHysteresis;
			float exitScalpDistSq = exitScalpDist * exitScalpDist;
			nint pointer = (nint)_gBones(renderer).Pointer;
			var list = _mainPrepScratch;
			list.Clear();
			bool captureSample = (FramesDrawn % 30L == 0L) || string.IsNullOrEmpty(DbgSample);
			int num2 = 0;
			int num3 = 0;
			int num4 = 0;
			float num5 = float.PositiveInfinity;
			string text = "";
			_candScratch.Clear();
			float effBeardDist = EffectiveMaxBeardDistance;
			float maxBeardDistSq = effBeardDist * effBeardDist;
			float exitBeardDist = effBeardDist + BeardDistanceHysteresis;
			float exitBeardDistSq = exitBeardDist * exitBeardDist;
			for (int i = 0; i < num; i++)
			{
				if (_gLivePortraitOnly(array, i))
				{
					num2++;
					continue;
				}
				CharacterAsset val = _gLiveAsset(array, i);
				if (val == null || !On)
				{
					continue;
				}
				long liveKey = _gLiveKey(array, i);
				AssetHairMeta assetMeta = GetAssetMeta(val, liveKey);
				if (captureSample && text.Length < 220)
				{
					string value = "";
					if (val.Parts != null)
					{
						for (int j = 0; j < val.Parts.Count; j++)
						{
							AssetPart val2 = val.Parts[j];
							if (val2 != null && val2.Material != null && (val2.Material.Strands || ContainsAny(val2.Label, "hair", "arkhair", "beard", "arkbeard")))
							{
								value = $"{val2.Label}[S={val2.Material.Strands}]";
								break;
							}
						}
					}
					if (!string.IsNullOrEmpty(value))
					{
						string text2 = text;
						DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(11, 5);
						defaultInterpolatedStringHandler.AppendFormatted(assetMeta.CharName);
						defaultInterpolatedStringHandler.AppendLiteral("(");
						defaultInterpolatedStringHandler.AppendFormatted(assetMeta.RaceName);
						defaultInterpolatedStringHandler.AppendLiteral(",F=");
						CharacterAppearance appearance = val.Appearance;
						defaultInterpolatedStringHandler.AppendFormatted((appearance != null) ? new bool?(appearance.Female) : ((bool?)null));
						defaultInterpolatedStringHandler.AppendLiteral(",E=");
						defaultInterpolatedStringHandler.AppendFormatted(CanRenderScalp(assetMeta) || CanRenderBeard(assetMeta));
						defaultInterpolatedStringHandler.AppendLiteral(":");
						defaultInterpolatedStringHandler.AppendFormatted(value);
						defaultInterpolatedStringHandler.AppendLiteral("); ");
						text = text2 + defaultInterpolatedStringHandler.ToStringAndClear();
					}
				}
				bool doScalp = CanRenderScalp(assetMeta);
				bool doBeard = CanRenderBeard(assetMeta);
				if (!doScalp && !doBeard)
				{
					continue;
				}
				Vector3 charTr = _gLiveWorld(array, i).Translation;
				float distSq = Vector3.DistanceSquared(charTr, eye);
				if (distSq < num5) num5 = distSq;
				object stObj = _gLiveState(array, i);
				bool wasScalpActive = _drawnStatesValid && stObj != null && _prevScalpStates.Contains(stObj);
				bool wasBeardActive = _drawnStatesValid && stObj != null && _prevBeardStates.Contains(stObj);
				float candScalpLimitSq = wasScalpActive ? exitScalpDistSq : maxDistSq;
				float candBeardLimitSq = wasBeardActive ? exitBeardDistSq : maxBeardDistSq;
				bool candScalp = doScalp && distSq <= candScalpLimitSq;
				bool candBeard = doBeard && distSq <= candBeardLimitSq;
				if (!candScalp && !candBeard)
				{
					num4++;
					continue;
				}
				// Keep hair active near camera/screen edges so flowing strands never pop in and out when the character body crosses a tight 0-margin edge.
				if (distSq > CloseNoCullDist * CloseNoCullDist)
				{
					Vector3 headApproxRel = charTr + new Vector3(0f, 14f, 0f) - eye;
					Vector4 clip = Vector4.Transform(new Vector4(headApproxRel, 1f), viewProjection);
					float margin = Math.Clamp(FrustumMargin, 1.0f, 4.0f);
					float boundW = MathF.Max(clip.W, 1.0f) * margin;
					if (clip.W <= -4.0f || MathF.Abs(clip.X) > boundW || MathF.Abs(clip.Y) > boundW)
					{
						num2++;
						continue;
					}
				}
				num3++;
				_candScratch.Add((i, distSq, candScalp, candBeard));
			}
			_candScratch.Sort((a, b) => a.DistSq.CompareTo(b.DistSq));
			_drawnScalpStates.Clear();
			_drawnBeardStates.Clear();
			int charCap = Math.Min(_candScratch.Count, MaxWorldHairChars);
			int nedoCount = 0;
			for (int ci = 0; ci < charCap; ci++)
			{
				var cand = _candScratch[ci];
				object candSt = _gLiveState(array, cand.Index);
				if (cand.DoScalp)
				{
					bool useNedo = allowNedo && nedoCount < MaxWorldNedoItems && cand.DistSq <= 2500f;
					if (TryPrepareCharacterHair(renderer, array, cand.Index, pointer, motionSec, eye, exitScalpDistSq, number, isPortrait: false, isBeard: false, allowNedo: useNedo, States, out var itemScalp, out _))
					{
						list.Add(itemScalp);
						if (candSt != null) _drawnScalpStates.Add(candSt);
						if (itemScalp.UseNedo) nedoCount++;
					}
				}
				if (cand.DoBeard)
				{
					bool useNedo = allowNedo && nedoCount < MaxWorldNedoItems && cand.DistSq <= 2500f;
					if (TryPrepareCharacterHair(renderer, array, cand.Index, pointer, motionSec, eye, exitBeardDistSq, number, isPortrait: false, isBeard: true, allowNedo: useNedo, BeardStates, out var itemBeard, out _))
					{
						list.Add(itemBeard);
						if (candSt != null) _drawnBeardStates.Add(candSt);
						if (itemBeard.UseNedo) nedoCount++;
						BeardDraws++;
					}
				}
			}
			_drawnStatesValid = true;
			DbgLiveCount = num;
			DbgOffSkipped = num2;
			DbgEligCount = num3;
			DbgDistSkipped = num4;
			DbgMinDist = (float.IsFinite(num5) ? MathF.Sqrt(num5) : (-1f));
			if (!string.IsNullOrEmpty(text))
			{
				DbgSample = text;
			}
			if (list.Count == 0)
			{
				_lastFrameNumber = number;
				return;
			}
			_lastFrameNumber = number;
			AttachmentFormats formats = targets.Formats;
			DrawState drawState = DrawState.SceneDepth(in formats, (ColorMask)15) with
			{
				Cull = (CullMode)0,
				DepthTest = true,
				DepthWrite = true,
				Blend = BlendState.Off
			};
			SubmitHairDraws(gpu, in targets, in view, drawState, motionSec, list, isPortrait: false, -1, skipPhysicsStep: false, passTag: passTag);
		}
		catch (Exception ex)
		{
			LastError = "RenderMain: " + ex.GetType().Name + ": " + ex.Message;
			Log.Error(LastError);
			ProgramReady = false;
		}
		finally
		{
			double totalMicroseconds = Stopwatch.GetElapsedTime(timestamp).TotalMicroseconds;
			UsAvg = ((UsAvg <= 0.0) ? totalMicroseconds : (UsAvg * 0.96 + totalMicroseconds * 0.04));
			if (FramesDrawn > 10 && totalMicroseconds > UsMax)
			{
				UsMax = totalMicroseconds;
			}
		}
	}

	public static void InvalidateAssetMeta()
	{
		Interlocked.Increment(ref _metaVersion);
		ForceRegroomAll();
	}

	public static void ForceRegroomAll()
	{
		lock (RecentLock)
		{
			for (int i = 0; i < Recent.Count; i++)
			{
				if (Recent[i].TryGetTarget(out var target))
				{
					target.Initialized = false;
					NedoHairSolver.MarkPendingReset(target);
				}
			}
		}
	}

	public static string StatusJson()
	{
		int num = 0;
		lock (RecentLock)
		{
			for (int i = 0; i < Recent.Count; i++)
			{
				if (Recent[i].TryGetTarget(out var _))
				{
					num++;
				}
			}
		}
		return JsonSerializer.Serialize(new
		{
			mod = "kls-shader-hair",
			version = Version,
			missing_optional_fields = MissingOptionalFields.Count,
			on = On,
			portrait_on = PortraitHairOn,
			beards_on = BeardsOn,
			male_hair_on = MaleHairOn,
			beard_style = BeardStyleOverride.ToString().ToLowerInvariant(),
			shader_ready = ProgramReady,
			splat_ready = SplatProgramReady,
			mix_ready = MixReady,
			mix_error = MixError,
			active_renderer = RenderMode == "mix" && MixReady ? "mix" : RenderMode == "splat" && SplatProgramReady ? "splat" : "strand",
			render_mode = RenderMode,
			solver = (SolverMode == "nedo" && NedoHairSolver.Ready) ? "nedo" : "xpbd",
			solver_requested = SolverMode,
			nedo_ready = NedoHairSolver.Ready,
			nedo_iters = NedoIterations,
			nedo_us_avg = Math.Round(NedoHairSolver.UsAvg, 1),
			nedo_error = NedoHairSolver.LastError,
			nedo_diag = NedoHairSolver.LastDiag,
			scalp_hook = NyxEyesShaderHook.FragmentPatched,
			hide_legacy = HideLegacyHair,
			leaf_present = LeafPresent,
			leaf_hair_on = LeafHairActive,
			leaf_mode = LeafMode,
			style = StyleOverride,
			bang_style = BangOverride.ToString(),
			strands_per_char = 320 * _lastChildren,
			splats_per_char = RenderMode == "splat" && SplatProgramReady ? 320 * _lastChildren * _lastSegments : 0,
			last_children = _lastChildren,
			last_segments = _lastSegments,
			preview_white = PreviewWhite,
			density = ChildrenPerGuide,
			length = MathF.Round(LengthMul, 2),
			volume = MathF.Round(VolumeMul, 2),
			width = MathF.Round(StrandWidth, 3),
			motion = AnimeMotion ? "anime" : "realistic",
			sway = Sway,
			wind = MathF.Round(WindStrength, 2),
			weather_sampled = _weatherAvailable,
			weather_wind_xz = new[] { _weatherVelocity.X, _weatherVelocity.Y },
			weather_speed = _weatherVelocity.Length(),
			shine = MathF.Round(SpecIntensity, 2),
			finish = FinishPreset,
			roughness = MathF.Round(HairRoughness, 2),
			beard_shine = MathF.Round(BeardShineMul, 2),
			beard_stiffness = MathF.Round(BeardStiffnessMul, 2),
			hair_stiffness = MathF.Round(HairStiffnessMul, 2),
			max_distance = MathF.Round(MaxDistance, 0),
			max_beard_distance = MathF.Round(EffectiveMaxBeardDistance, 0),
			frustum_margin = MathF.Round(FrustumMargin, 2),
			max_chars = MaxWorldHairChars,
			bald_rate = MathF.Round(BaldChance, 2),
			beard_rate = MathF.Round(BeardChance, 2),
			bangs = ShowBangs,
			tracked_chars = num,
			frames_drawn = FramesDrawn,
			portrait_frames = PortraitFramesDrawn,
			narrator_portrait_draws = NarratorPortraitDraws,
			beard_draws = BeardDraws,
			main_views = MainViewsCaptured,
			chars_drawn = CharactersDrawn,
			legacy_hidden = LegacyHairHidden,
			dbg_live = DbgLiveCount,
			dbg_off = DbgOffSkipped,
			dbg_elig = DbgEligCount,
			dbg_dist_skip = DbgDistSkipped,
			dbg_min_dist = MathF.Round(DbgMinDist, 1),
			dbg_draw = DbgDrawInfo,
			dbg_portrait = DbgPortraitDraw,
			dbg_motion = DbgMotion,
			dbg_frame = DbgFrame,
			dbg_sample = DbgSample,
			us_avg = Math.Round(UsAvg, 1),
			us_max = Math.Round(UsMax, 1),
			error = LastError,
			splat_error = SplatError
		});
	}

	// Explicit diagnostic only. No GPU readback or per-frame recording cost.
	public static string GuideSnapshot(string name)
	{
		if (SolverMode != "xpbd") return "Choose xpbd for CPU guide inspection";
		lock (RecentLock)
		{
			CharacterStrandState best = null;
			foreach (var weak in Recent)
			{
				if (!weak.TryGetTarget(out var a) || a.IsBeard || !a.Initialized ||
					!string.Equals(a.CharName, name, StringComparison.OrdinalIgnoreCase)) continue;
				if (best == null || a.LastSeenFrame > best.LastSeenFrame) best = a;
			}
			if (best == null) return "No matching visible groom";
			var xyz = new short[best.Pos.Length * 3];
			for (int i = 0; i < best.Pos.Length; i++)
			{
				var q = Vector3.Transform(best.Pos[i], best.InvHeadWorld);
				xyz[3*i] = Pack(q.X);
				xyz[3*i+1] = Pack(q.Y);
				xyz[3*i+2] = Pack(q.Z);
			}
			return JsonSerializer.Serialize(new { frame = best.LastSeenFrame, style = best.Style.ToString(),
				data = Convert.ToBase64String(MemoryMarshal.AsBytes(xyz.AsSpan())) });
		}
		static short Pack(float x) => (short)Math.Clamp(MathF.Round(x * 1000f), -32767f, 32767f);
	}

	public static string InspectJson()
	{
		List<object> list = new List<object>();
		lock (RecentLock)
		{
			int num = Recent.Count - 1;
			while (num >= 0 && list.Count < 10)
			{
				if (Recent[num].TryGetTarget(out var target))
				{
					list.Add(new
					{
						name = target.CharName,
						hair = target.HairLabel,
						is_beard = target.IsBeard,
						is_female = target.IsFemale,
						style = target.IsBeard ? target.BeardStyle.ToString() : target.Style.ToString(),
						beard_style = target.BeardStyle.ToString(),
						bangs = target.BangStyle.ToString(),
						rgb = new float[3]
						{
							MathF.Round(target.HairColor.X, 3),
							MathF.Round(target.HairColor.Y, 3),
							MathF.Round(target.HairColor.Z, 3)
						},
						interior = target.IsInterior,
						effective_wind = target.EffectiveWind,
						last_frame = target.LastSeenFrame
					});
				}
				num--;
			}
		}
		return JsonSerializer.Serialize(list);
	}

	private static Func<TInst, TVal> MakeFieldGetter<TInst, TVal>(FieldInfo fi)
	{
		if (!IsCompatibleFieldType<TVal>(fi.FieldType))
		{
			throw new InvalidOperationException($"Field {fi.DeclaringType?.Name}.{fi.Name} has type {fi.FieldType.Name}, expected {typeof(TVal).Name}");
		}
		DynamicMethod dynamicMethod = new DynamicMethod("g_" + fi.Name, typeof(TVal), new Type[1] { typeof(TInst) }, fi.DeclaringType, skipVisibility: true);
		ILGenerator iLGenerator = dynamicMethod.GetILGenerator();
		iLGenerator.Emit(OpCodes.Ldarg_0);
		iLGenerator.Emit(OpCodes.Ldfld, fi);
		iLGenerator.Emit(OpCodes.Ret);
		return (Func<TInst, TVal>)dynamicMethod.CreateDelegate(typeof(Func<TInst, TVal>));
	}

	private static Func<object, TVal> MakeObjFieldGetter<TVal>(Type owner, FieldInfo fi)
	{
		if (!IsCompatibleFieldType<TVal>(fi.FieldType))
		{
			throw new InvalidOperationException($"Field {owner.Name}.{fi.Name} has type {fi.FieldType.Name}, expected {typeof(TVal).Name}");
		}
		DynamicMethod dynamicMethod = new DynamicMethod("og_" + fi.Name, typeof(TVal), new Type[1] { typeof(object) }, owner, skipVisibility: true);
		ILGenerator iLGenerator = dynamicMethod.GetILGenerator();
		iLGenerator.Emit(OpCodes.Ldarg_0);
		iLGenerator.Emit(OpCodes.Castclass, owner);
		iLGenerator.Emit(OpCodes.Ldfld, fi);
		iLGenerator.Emit(OpCodes.Ret);
		return (Func<object, TVal>)dynamicMethod.CreateDelegate(typeof(Func<object, TVal>));
	}

	private static Func<Array, int, TVal> MakeStructArrayFieldGetter<TVal>(Type elemType, FieldInfo fi)
	{
		if (!IsCompatibleFieldType<TVal>(fi.FieldType))
		{
			throw new InvalidOperationException($"Field {elemType.Name}.{fi.Name} has type {fi.FieldType.Name}, expected {typeof(TVal).Name}");
		}
		DynamicMethod dynamicMethod = new DynamicMethod("ag_" + fi.Name, typeof(TVal), new Type[2]
		{
			typeof(Array),
			typeof(int)
		}, elemType, skipVisibility: true);
		ILGenerator iLGenerator = dynamicMethod.GetILGenerator();
		iLGenerator.Emit(OpCodes.Ldarg_0);
		iLGenerator.Emit(OpCodes.Castclass, elemType.MakeArrayType());
		iLGenerator.Emit(OpCodes.Ldarg_1);
		iLGenerator.Emit(OpCodes.Ldelema, elemType);
		iLGenerator.Emit(OpCodes.Ldfld, fi);
		iLGenerator.Emit(OpCodes.Ret);
		return (Func<Array, int, TVal>)dynamicMethod.CreateDelegate(typeof(Func<Array, int, TVal>));
	}

	private static Action<Array, int, TVal> MakeStructArrayFieldSetter<TVal>(Type elemType, FieldInfo fi)
	{
		if (!IsCompatibleFieldType<TVal>(fi.FieldType))
		{
			throw new InvalidOperationException($"Field {elemType.Name}.{fi.Name} has type {fi.FieldType.Name}, expected {typeof(TVal).Name}");
		}
		DynamicMethod dynamicMethod = new DynamicMethod("as_" + fi.Name, null, new Type[3]
		{
			typeof(Array),
			typeof(int),
			typeof(TVal)
		}, elemType, skipVisibility: true);
		ILGenerator iLGenerator = dynamicMethod.GetILGenerator();
		iLGenerator.Emit(OpCodes.Ldarg_0);
		iLGenerator.Emit(OpCodes.Castclass, elemType.MakeArrayType());
		iLGenerator.Emit(OpCodes.Ldarg_1);
		iLGenerator.Emit(OpCodes.Ldelema, elemType);
		iLGenerator.Emit(OpCodes.Ldarg_2);
		iLGenerator.Emit(OpCodes.Stfld, fi);
		iLGenerator.Emit(OpCodes.Ret);
		return (Action<Array, int, TVal>)dynamicMethod.CreateDelegate(typeof(Action<Array, int, TVal>));
	}
}
