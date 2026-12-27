using System.Numerics;

namespace KlsShaderHair;

internal sealed class CharacterStrandState
{
	public const int GuideCount = 320;

	public const int GuideNodes = 14;

	public const int BodyCapsuleCount = 16;

	public static float GlobalVolumeMul = 0.75f;

	public ShaderHairStyle Style;

	public ShaderBangStyle BangStyle;

	public bool IsBeard;

	public bool IsInterior { get; private set; }
	public float EffectiveWind { get; private set; }

	// The renderer classifies each actor independently, even when looking through a doorway.
	public void SetExposure(bool interior, bool portrait, float requestedWind)
	{
		IsInterior = interior;
		EffectiveWind = (interior || portrait || !float.IsFinite(requestedWind))
			? 0f : System.Math.Clamp(requestedWind, 0f, 3f);
	}

	// Horizontal world axes match WeatherState.WindDirection (X, Z).
	public Vector3 WindWorld { get; private set; }
	private bool _windInitialized;
	public int JawBone = -1;

	internal static Vector2 WindVector(Vector2 direction, float speed)
	{
		float n = direction.LengthSquared();
		if (!float.IsFinite(n) || n < 1e-8f || !float.IsFinite(speed) || speed <= 0) return Vector2.Zero;
		return direction * (System.MathF.Min(speed, 1000f) / System.MathF.Sqrt(n));
	}

	public void SetWeather(bool interior, bool portrait, float gain, Vector2 velocity, float dt)
	{
		float speed = velocity.Length();
		if (interior || portrait || !float.IsFinite(speed) || speed <= 1e-4f || !float.IsFinite(gain) || gain <= 0f)
		{
			WindWorld = Vector3.Zero;
			_windInitialized = true;
			SetExposure(interior, portrait, 0f);
			return;
		}
		// 48 world units/s is the reference breeze from Skinner's Roam.
		float strength = System.MathF.Min(3f, System.MathF.Min(gain, 3f) * System.MathF.Min(speed / 48f, 1.5f));
		if (IsBeard) strength *= BeardStyle == ShaderBeardStyle.FullLong ? .32f : .14f;
		var target = new Vector3(velocity.X, 0f, velocity.Y) * (strength / speed);
		float blend = !_windInitialized || !float.IsFinite(dt) || dt < 0f || dt > 1f
			? 1f : 1f - System.MathF.Exp(-8f * dt);
		WindWorld = Vector3.Lerp(WindWorld, target, blend);
		_windInitialized = true;
		SetExposure(interior, portrait, WindWorld.Length());
	}

	public bool IsFemale = true;

	public float MorphForeheadPad;

	public float MorphCheekPad;

	public float MorphChinZ;

	public bool HasHighCollar;
	public bool FittedScarf;

	public float PersonLenMul = 1.0f;

	public int HairlineCode;

	public float PersonPartOffset;

	public float PersonSweepSign = 1.0f;

	public ShaderBeardStyle BeardStyle;

	public Matrix4x4 JawWorld = Matrix4x4.Identity;

	public readonly float[] JawWeight = new float[320];

	public Vector3 HairColor = new Vector3(0.1f, 0.11f, 0.15f);

	public string CharName = "";

	public string HairLabel = "";

	public readonly Vector3[] Pos = new Vector3[4480];



	public readonly Vector3[] LocalPos = new Vector3[4480];

	public float ShapeStiffness = 1f;
	public bool AnimeMotion;
	public float Sway = 1f;

	public readonly Vector3[] LocalVel = new Vector3[4480];

	public readonly Vector3[] LocalAcc = new Vector3[4480];

	public readonly byte[] InContact = new byte[4480];

	public readonly Vector3[] RestLocal = new Vector3[4480];

	public readonly float[] SegLen = new float[320];

	public readonly int[] Neighbor1 = new int[320];

	public readonly int[] Neighbor2 = new int[320];

	public Vector3 LastHeadWorld;

	public Matrix4x4 LastInvHeadWorld = Matrix4x4.Identity;

	public Matrix4x4 PrevHeadWorld = Matrix4x4.Identity;

	public Matrix4x4 HeadWorld = Matrix4x4.Identity;

	public Matrix4x4 InvHeadWorld = Matrix4x4.Identity;

	public Quaternion PrevHeadRot = Quaternion.Identity;

	public Vector3 SmoothHeadVel;

	public Vector3 PrevHeadVel;

	public float SmoothVertVel;

	public readonly Vector3[] PrevCapA = new Vector3[16];

	public readonly Vector3[] PrevCapB = new Vector3[16];

	public bool HasPrevCapsules;

	public float WorldScale = 1f;

	public float LastDt;

	public float LastHeadSpeed;

	public float LastHeadUp = 1f;

	public int LastSubSteps;

	public long TeleportCount;

	public string LastTpReason = "none";

	public double LastMotionSec = double.NaN;

	public bool Initialized;

	private bool _usingGpuSolver;

	public void SelectSolver(bool useGpu)
	{
		// CPU positions are world-space, GPU positions are head-local. Neither
		// solver has the other's current pose when the distance budget changes.
		if (_usingGpuSolver != useGpu)
		{
			Initialized = false;
			_usingGpuSolver = useGpu;
		}
	}

	public bool CapsulesBound;

	public float ClothPad = 0.16f;

	public long LastSeenFrame;

	public readonly CapsuleDef[] Capsules = new CapsuleDef[16];
}
