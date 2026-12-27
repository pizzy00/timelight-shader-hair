using System;
using System.Numerics;
using Meitou.Data.Characters;

namespace KlsShaderHair;

internal static class StrandGroom
{
	public static readonly Vector3 SkullCenter = new Vector3(-0.035f, 18.2f, 0.04f);

	public static readonly Vector3 MaleSkullCenter = new Vector3(-0.045f, 18.35f, 0.04f);

	public static readonly GuideRoot[] Roots = SkullRootsTable.Roots;

	public static GuideRoot[] RootsFor(bool isFemale) => isFemale ? Roots : MaleSkullRootsTable.Roots;

	internal static float FibreAllowance(int slot) => slot switch
	{
		10 or 11 => .036f,
		12 or 13 => .102f,
		14 => .060f,
		6 => .031f,
		_ => 0f
	};

	public static Vector3 SkullCenterFor(bool isFemale) => isFemale ? SkullCenter : MaleSkullCenter;

	public static float SampleSdf(bool isFemale, Vector3 lp, out Vector3 normal)
		=> isFemale ? HeadSdfTable.SampleWithNormal(lp, out normal) : MaleHeadSdfTable.SampleWithNormal(lp, out normal);

	public static Vector3 ProjectSdf(bool isFemale, Vector3 lp, float clearance, int iters = 3)
		=> isFemale ? HeadSdfTable.ProjectToClearance(lp, clearance, iters) : MaleHeadSdfTable.ProjectToClearance(lp, clearance, iters);

	public static bool PushOutSdf(bool isFemale, ref Vector3 lp, float clearance, out Vector3 normal)
		=> isFemale ? HeadSdfTable.PushOut(ref lp, clearance, out normal) : MaleHeadSdfTable.PushOut(ref lp, clearance, out normal);

	[ThreadStatic]
	private static bool _settling;

	private static readonly Vector3[] CohesionScratch = new Vector3[4480];

	// All 320 guides use the same arc-length fractions, including substeps.
	private readonly struct NodeProfile
	{
		public readonly float Drag, SideHold, Hold, Run, Rise, Turn;
		public NodeProfile(float t)
		{
			Drag = MathF.Pow(t, .72f);
			SideHold = MathF.Pow(1f - t, 1.85f);
			Hold = MathF.Pow(1f - t, 2.25f);
			Run = MathF.Pow(t, .65f);
			Rise = MathF.Pow(t, .85f);
			Turn = MathF.Pow(t, .75f);
		}
	}
	private static readonly NodeProfile[] Profile = MakeProfiles();

	private static NodeProfile[] MakeProfiles()
	{
		var nodes = new NodeProfile[CharacterStrandState.GuideNodes];
		for (int i = 0; i < nodes.Length; i++) nodes[i] = new NodeProfile(i / (nodes.Length - 1f));
		return nodes;
	}

	// Only prepare these values once per capsule and pose. The extra radius
	// covers both the 0.028 contact margin and the 0.09 velocity barrier.
	internal readonly struct LocalCapsule
	{
		public readonly Vector3 A, Axis, Centre;
		public readonly float InvLengthSquared, Radius, BoundSquared;

		public LocalCapsule(Vector3 a, Vector3 b, float radius)
		{
			A = a;
			Axis = b - a;
			Centre = (a + b) * .5f;
			Radius = radius;
			float lenSq = Axis.LengthSquared();
			InvLengthSquared = lenSq > 1e-6f ? 1f / lenSq : 0f;
			float bound = MathF.Sqrt(lenSq) * .5f + radius + .12f;
			BoundSquared = bound * bound;
		}
	}

	private static int FindBone(SkeletonRig rig, int fallback, params string[] names)
	{
		if (rig != null)
		{
			for (int i = 0; i < names.Length; i++)
			{
				int num = rig.Handle(names[i]) ?? (-1);
				if (num >= 0 && num < rig.BoneCount)
				{
					return num;
				}
			}
		}
		return fallback;
	}

	private static Vector3 BindOf(SkeletonRig rig, int bone, Vector3 fallback)
	{
		if (rig != null && rig.BindPosition != null && bone >= 0 && bone < rig.BindPosition.Length)
		{
			return rig.BindPosition[bone];
		}
		return fallback;
	}

	public static void BindCapsules(CharacterStrandState st, SkeletonRig rig, int headBone, float clothPad)
	{
		st.JawBone = FindBone(rig, headBone, "Bip01 Jaw", "Jaw");
		int num = FindBone(rig, headBone, "Bip01 Head", "Head");
		int num2 = FindBone(rig, Math.Max(0, num - 1), "Bip01 Neck", "Neck");
		int num3 = FindBone(rig, 14, "Bip01 Spine2", "Spine2");
		int num4 = FindBone(rig, 13, "Bip01 Spine1", "Spine1");
		int num5 = FindBone(rig, 1, "Bip01 Pelvis", "Pelvis");
		int fallback = FindBone(rig, num3, "Bip01 L Clavicle", "L Clavicle");
		int fallback2 = FindBone(rig, num3, "Bip01 R Clavicle", "R Clavicle");
		int num6 = FindBone(rig, fallback, "Bip01 L UpperArm", "L UpperArm");
		int num7 = FindBone(rig, fallback2, "Bip01 R UpperArm", "R UpperArm");
		int num8 = FindBone(rig, num6, "Bip01 L Forearm", "L Forearm");
		int num9 = FindBone(rig, num7, "Bip01 R Forearm", "R Forearm");
		int num10 = FindBone(rig, num8, "Bip01 L Hand", "L Hand");
		int num11 = FindBone(rig, num9, "Bip01 R Hand", "R Hand");
		Vector3 vector = BindOf(rig, num2, new Vector3(-0.04f, 16.55f, -0.02f));
		Vector3 vector2 = BindOf(rig, num3, new Vector3(-0.04f, 14.2f, -0.05f));
		Vector3 vector3 = BindOf(rig, num4, new Vector3(-0.04f, 12.1f, -0.05f));
		Vector3 vector4 = BindOf(rig, num5, new Vector3(-0.04f, 10.2f, -0.1f));
		Vector3 vector5 = BindOf(rig, num6, new Vector3(1.66f, 15.05f, -0.4f));
		Vector3 vector6 = BindOf(rig, num7, new Vector3(-1.74f, 15.05f, -0.4f));
		Vector3 vector7 = BindOf(rig, num8, new Vector3(1.72f, 12.4f, -0.68f));
		Vector3 vector8 = BindOf(rig, num9, new Vector3(-1.8f, 12.4f, -0.68f));
		Vector3 bLocal = BindOf(rig, num10, new Vector3(1.78f, 9.9f, -0.4f));
		Vector3 bLocal2 = BindOf(rig, num11, new Vector3(-1.86f, 9.9f, -0.4f));
		float num12 = Math.Clamp(clothPad, 0.03f, 0.24f);
		bool highCollar = st.HasHighCollar || clothPad >= 0.18f;
		float y = 0.5f * (vector2.Y + vector3.Y) + 0.35f;
		CapsuleDef[] capsules = st.Capsules;
		if (st.IsFemale && !st.IsBeard)
		{
			capsules[0] = new CapsuleDef
			{
				BoneA = num,
				BoneB = num,
				ALocal = new Vector3(-0.035f, 18.28f, 0.14f),
				BLocal = new Vector3(-0.035f, 17.78f, 0.2f),
				Radius = 0.8f,
				IsHead = true
			};
			capsules[1] = new CapsuleDef
			{
				BoneA = num,
				BoneB = num,
				ALocal = new Vector3(-0.035f, 17.88f, 0.54f),
				BLocal = new Vector3(-0.035f, 17.32f, 0.56f),
				Radius = 0.78f,
				IsHead = true
			};
		}
		else
		{
			capsules[0] = new CapsuleDef
			{
				BoneA = num,
				BoneB = num,
				ALocal = new Vector3(-0.045f, 18.42f, 0.14f),
				BLocal = new Vector3(-0.045f, 17.88f, 0.22f),
				Radius = 0.85f + MathF.Max(0f, st.MorphForeheadPad) * 0.5f,
				IsHead = true
			};
			capsules[1] = new CapsuleDef
			{
				BoneA = num,
				BoneB = num,
				ALocal = new Vector3(-0.045f, 17.95f, 0.54f),
				BLocal = new Vector3(-0.045f, 17.30f, 0.56f + MathF.Max(0f, st.MorphChinZ) * 0.5f),
				Radius = (st.IsBeard ? 0.52f : 0.78f) + MathF.Max(0f, st.MorphCheekPad) * 0.5f,
				IsHead = true
			};
		}
		capsules[2] = new CapsuleDef
		{
			BoneA = num2,
			BoneB = num,
			ALocal = vector + new Vector3(0f, -0.35f, -0.24f),
			BLocal = new Vector3(st.IsFemale ? -0.04f : -0.045f, 16.95f, -0.18f),
			Radius = st.IsBeard ? 0.54f : (highCollar ? (0.66f + num12 * 0.22f) : (0.58f + num12 * 0.20f))
		};
		if (st.IsFemale && !st.IsBeard)
		{
			// Keep the throat protected while the head pitches independently
			// of the neck. The old rear offset exposed the front on turns.
			capsules[2].BoneB = num2;
			capsules[2].ALocal = vector + new Vector3(0f, -.06f, .025f);
			capsules[2].BLocal = vector + new Vector3(0f, .91f, .095f);
			capsules[2].Radius = .66f + num12 * .48f;
		}
		capsules[3] = new CapsuleDef
		{
			BoneA = num3,
			BoneB = num3,
			ALocal = new Vector3(-1.04f, vector2.Y + 0.68f, vector2.Z - 0.31f),
			BLocal = new Vector3(0.96f, vector2.Y + 0.68f, vector2.Z - 0.31f),
			Radius = 1.08f + num12 * 0.5f
		};
		capsules[4] = new CapsuleDef
		{
			BoneA = num3,
			BoneB = num3,
			ALocal = new Vector3(-0.9f, vector2.Y - 0.12f, vector2.Z + 0.52f),
			BLocal = new Vector3(0.82f, vector2.Y - 0.12f, vector2.Z + 0.52f),
			Radius = 0.98f + num12 * 0.5f
		};
		capsules[5] = new CapsuleDef
		{
			BoneA = num3,
			BoneB = num4,
			ALocal = new Vector3(-0.9f, y + 0.2f, vector2.Z - 0.18f),
			BLocal = new Vector3(0.82f, y + 0.2f, vector2.Z - 0.18f),
			Radius = 1.06f + num12 * 0.5f
		};
		capsules[6] = new CapsuleDef
		{
			BoneA = num4,
			BoneB = num4,
			ALocal = new Vector3(-0.82f, vector3.Y + 0.22f, vector3.Z + 0.08f),
			BLocal = new Vector3(0.74f, vector3.Y + 0.22f, vector3.Z + 0.08f),
			Radius = 1.05f + num12 * 0.5f
		};
		capsules[7] = new CapsuleDef
		{
			BoneA = num5,
			BoneB = num5,
			ALocal = new Vector3(-0.92f, vector4.Y + 0.45f, vector4.Z - 0.18f),
			BLocal = new Vector3(0.84f, vector4.Y + 0.45f, vector4.Z - 0.18f),
			Radius = 1.22f + num12 * 0.5f
		};
		capsules[8] = new CapsuleDef
		{
			BoneA = num3,
			BoneB = num6,
			ALocal = new Vector3(0.74f, vector.Y - 1.02f, -0.54f),
			BLocal = vector5 + new Vector3(0f, 0.22f, -0.16f),
			Radius = 0.62f + num12 * 0.4f
		};
		capsules[9] = new CapsuleDef
		{
			BoneA = num3,
			BoneB = num7,
			ALocal = new Vector3(-0.82f, vector.Y - 1.02f, -0.54f),
			BLocal = vector6 + new Vector3(0f, 0.22f, -0.16f),
			Radius = 0.62f + num12 * 0.4f
		};
		capsules[10] = new CapsuleDef
		{
			BoneA = num6,
			BoneB = num8,
			ALocal = vector5 + new Vector3(0f, 0f, -0.08f),
			BLocal = vector7,
			Radius = 0.6f + num12 * 0.35f
		};
		capsules[11] = new CapsuleDef
		{
			BoneA = num7,
			BoneB = num9,
			ALocal = vector6 + new Vector3(0f, 0f, -0.08f),
			BLocal = vector8,
			Radius = 0.6f + num12 * 0.35f
		};
		capsules[12] = new CapsuleDef
		{
			BoneA = num8,
			BoneB = num10,
			ALocal = vector7,
			BLocal = bLocal,
			Radius = 0.44f + num12 * 0.25f
		};
		capsules[13] = new CapsuleDef
		{
			BoneA = num9,
			BoneB = num11,
			ALocal = vector8,
			BLocal = bLocal2,
			Radius = 0.44f + num12 * 0.25f
		};
		// A continuous upper back and collar. Two diagonal capsules left an opening
		// at the nape, pinching locks between the shoulders as the torso rotated.
		float centre = st.IsFemale ? -.035f : -.045f;
		float rear = highCollar ? -.98f : -.77f;
		float collar = highCollar ? .78f : .64f;
		capsules[14] = new CapsuleDef
		{
			BoneA = num3, BoneB = num3,
			ALocal = new Vector3(centre - 1.08f, vector.Y - 1.22f, rear+.10f),
			BLocal = new Vector3(centre + 1.08f, vector.Y - 1.22f, rear+.10f),
			Radius = .89f + num12 * .55f
		};
		capsules[15] = new CapsuleDef
		{
			BoneA = num3, BoneB = num3,
			ALocal = new Vector3(centre - .83f, vector.Y - .42f, rear+.13f),
			BLocal = new Vector3(centre + .83f, vector.Y - .42f, rear+.13f),
			Radius = collar + num12 * .5f
		};
		// Spine2 is below the chest on the female rig. Fit the upper torso
		// relative to the base of the neck, then animate it with Spine2.
		// The same capsule slots feed both XPBD and the rendered fibres.
		if (st.IsFemale && !st.IsBeard)
		{
			CapsuleDef Across(float halfWidth, float belowNeck, float depth, float radius)
			{
				Vector3 mid = new Vector3(centre, vector.Y - belowNeck, depth);
				Vector3 extent = Vector3.UnitX * halfWidth;
				return new CapsuleDef { BoneA = num3, BoneB = num3,
					ALocal = mid - extent, BLocal = mid + extent, Radius = radius };
			}
			capsules[4] = Across(.88f, 2.17f, .43f, .98f + num12 * .84f);
			capsules[6] = Across(.77f, 3.54f, .13f, .94f + num12 * .68f);
			if (st.FittedScarf)
			{
				// Thin fabric follows the shoulder slope more closely than plate.
				// Overlap the rear arcs across the shoulder blades and lower shirt.
				capsules[3] = Across(.98f, 2.18f, -.46f, 1.22f);
				capsules[6] = Across(.91f, 3.44f, -.36f, 1.28f);
				capsules[5] = Across(.87f, 1.06f, .28f, .88f);
				capsules[14] = Across(1.04f, 1.15f, -.47f, 1.06f);
				// The wrap extends past the bare head SDF. Use the secondary
				// head slot for the cloth only on this outfit.
				capsules[1].ALocal = new Vector3(centre,17.36f,-.26f);
				capsules[1].BLocal = new Vector3(centre,17.35f,.61f);
				capsules[1].Radius = 1.005f + MathF.Max(st.MorphCheekPad,0f);
				// The seams follow the clavicles, not the swinging upper arms.
				CapsuleDef Seam(int bone,float side) => new CapsuleDef {
					BoneA = num3, BoneB = bone,
					ALocal = new Vector3(centre+side*.89f,vector.Y-.57f,-.555f),
					BLocal = new Vector3(centre+side*1.71f,vector.Y-.62f,-.29f),
					Radius = .89f };
				capsules[8] = Seam(fallback,1f);
				capsules[9] = Seam(fallback2,-1f);
				// The sleeve flares just behind the bent elbow during a run.
				capsules[10].Radius += .115f;
				capsules[11].Radius += .115f;
				capsules[12].Radius += .145f;
				capsules[13].Radius += .145f;
				capsules[15] = Across(1.00f, .13f, -.18f, .91f);
			}
		}
		st.ClothPad = clothPad;
		st.CapsulesBound = true;
	}

	public static ShaderBangStyle StyleBangDefault(ShaderHairStyle style)
	{
		return style switch
		{
			ShaderHairStyle.DesertQueen => ShaderBangStyle.SweptBack, 
			ShaderHairStyle.SamuraiPony => ShaderBangStyle.SweptBack, 
			ShaderHairStyle.HalfUpRonin => ShaderBangStyle.SweptBack, 
			ShaderHairStyle.HimeHip => ShaderBangStyle.Wispy, 
			ShaderHairStyle.TwinKatana => ShaderBangStyle.SweptBack, 
			ShaderHairStyle.WolfCut => ShaderBangStyle.Parted, 
			ShaderHairStyle.AssassinBob => ShaderBangStyle.SideSwept, 
			ShaderHairStyle.AnimeFloor => ShaderBangStyle.SweptBack, 
			ShaderHairStyle.LowNomadPony => ShaderBangStyle.SweptBack, 
			ShaderHairStyle.SenseiTopknot => ShaderBangStyle.SweptBack, 
			ShaderHairStyle.MaleShort => ShaderBangStyle.SweptBack, 
			ShaderHairStyle.MaleMedium => ShaderBangStyle.SweptBack, 
			ShaderHairStyle.MaleBalding => ShaderBangStyle.SweptBack, 
			ShaderHairStyle.MaleReceding => ShaderBangStyle.SweptBack, 
			ShaderHairStyle.MaleBuzz => ShaderBangStyle.SweptBack, 
			_ => ShaderBangStyle.Parted,  
		};
	}

	public static ShaderBangStyle ResolveBangStyle(ShaderHairStyle style, ShaderBangStyle overrideBang)
	{
		if (overrideBang != ShaderBangStyle.Auto)
		{
			return overrideBang;
		}
		return StyleBangDefault(style);
	}

	public static Matrix4x4 ApplyHeadFrameAdjust(in Matrix4x4 rawHeadWorld, bool isFemale, bool isBeard)
	{
		// Exact 1:1 bone space for both female and male now that MaleHeadSdfTable, MaleSkullRootsTable,
		// and BeardGroom are baked in true human_male.mesh bind coordinates.
		return rawHeadWorld;
	}

	public static float StyleTieMode(ShaderHairStyle style)
	{
		return style switch
		{
			ShaderHairStyle.SamuraiPony => 1f, 
			ShaderHairStyle.HalfUpRonin => 1f, 
			ShaderHairStyle.SenseiTopknot => 1f, 
			ShaderHairStyle.TwinKatana => 2f, 
			ShaderHairStyle.LowNomadPony => 3f, 
			_ => 0f, 
		};
	}

	public static void StyleDefaults(ShaderHairStyle style, out float baseLen, out float waveAmp, out float clumpRad, out float bangLen, out float sideLen, out int tieMode)
	{
		switch (style)
		{
		case ShaderHairStyle.DesertQueen:
			baseLen = 5.4f;
			waveAmp = 0.052f;
			clumpRad = 0.048f;
			bangLen = 0.72f;
			sideLen = 1.65f;
			tieMode = 3;
			break;
		case ShaderHairStyle.SamuraiPony:
			baseLen = 5.4f;
			waveAmp = 0.036f;
			clumpRad = 0.044f;
			bangLen = 0.65f;
			sideLen = 1.6f;
			tieMode = 1;
			break;
		case ShaderHairStyle.HalfUpRonin:
			baseLen = 5.2f;
			waveAmp = 0.042f;
			clumpRad = 0.046f;
			bangLen = 0.68f;
			sideLen = 1.55f;
			tieMode = 3;
			break;
		case ShaderHairStyle.HimeHip:
			baseLen = 5.6f;
			waveAmp = 0.022f;
			clumpRad = 0.042f;
			bangLen = 0.62f;
			sideLen = 1.65f;
			tieMode = 0;
			break;
		case ShaderHairStyle.TwinKatana:
			baseLen = 5.0f;
			waveAmp = 0.038f;
			clumpRad = 0.044f;
			bangLen = 0.68f;
			sideLen = 1.6f;
			tieMode = 2;
			break;
		case ShaderHairStyle.WolfCut:
			baseLen = 3.8f;
			waveAmp = 0.048f;
			clumpRad = 0.048f;
			bangLen = 0.72f;
			sideLen = 1.45f;
			tieMode = 5;
			break;
		case ShaderHairStyle.AssassinBob:
			baseLen = 2.15f;
			waveAmp = 0.026f;
			clumpRad = 0.042f;
			bangLen = 0.65f;
			sideLen = 1.35f;
			tieMode = 0;
			break;
		case ShaderHairStyle.AnimeFloor:
			baseLen = 6.2f;
			waveAmp = 0.028f;
			clumpRad = 0.044f;
			bangLen = 0.68f;
			sideLen = 1.8f;
			tieMode = 0;
			break;
		case ShaderHairStyle.LowNomadPony:
			baseLen = 5.2f;
			waveAmp = 0.036f;
			clumpRad = 0.044f;
			bangLen = 0.68f;
			sideLen = 1.5f;
			tieMode = 4;
			break;
		case ShaderHairStyle.SenseiTopknot:
			baseLen = 3.7f;
			waveAmp = 0.014f;
			clumpRad = 0.034f;
			bangLen = 0.65f;
			sideLen = 1.25f;
			tieMode = 6;
			break;
		case ShaderHairStyle.MaleBuzz:
			baseLen = 0.62f;
			waveAmp = 0.008f;
			clumpRad = 0.036f;
			bangLen = 0.32f;
			sideLen = 0.34f;
			tieMode = 5;
			break;
		case ShaderHairStyle.MaleShort:
			baseLen = 1.35f;
			waveAmp = 0.016f;
			clumpRad = 0.034f;
			bangLen = 0.55f;
			sideLen = 0.55f;
			tieMode = 5;
			break;
		case ShaderHairStyle.MaleMedium:
			baseLen = 1.95f;
			waveAmp = 0.024f;
			clumpRad = 0.040f;
			bangLen = 0.62f;
			sideLen = 0.90f;
			tieMode = 5;
			break;
		case ShaderHairStyle.MaleBalding:
			baseLen = 2.15f;
			waveAmp = 0.020f;
			clumpRad = 0.038f;
			bangLen = 0.45f;
			sideLen = 1.15f;
			tieMode = 5;
			break;
		case ShaderHairStyle.MaleReceding:
			baseLen = 1.95f;
			waveAmp = 0.022f;
			clumpRad = 0.040f;
			bangLen = 0.58f;
			sideLen = 0.95f;
			tieMode = 5;
			break;
		default:
			baseLen = 5.0f;
			waveAmp = 0.042f;
			clumpRad = 0.046f;
			bangLen = 0.68f;
			sideLen = 1.65f;
			tieMode = 0;
			break;
		}
	}

	public static void BuildRestGroom(CharacterStrandState st, in Matrix4x4 headToWorld, float lengthMul, bool resetLive)
	{
		bool isFemale = st.IsFemale;
		GuideRoot[] roots = RootsFor(isFemale);
		Vector3 skullCen = SkullCenterFor(isFemale);
		float yShift = isFemale ? 0f : 0.145f;
		float fPad = MathF.Max(0f, st.MorphForeheadPad);
		float cPad = MathF.Max(0f, st.MorphCheekPad);

		StyleDefaults(st.Style, out var baseLen, out var _, out var _, out var bangLen, out var sideLen, out var tieMode);
		ShaderBangStyle shaderBangStyle = ((st.BangStyle == ShaderBangStyle.Auto) ? StyleBangDefault(st.Style) : st.BangStyle);
		Vector3 vector = new Vector3(skullCen.X, 18.18f + yShift, -1f);
		Vector3 vector2 = new Vector3(0.92f, 18.38f + yShift, -0.72f);
		Vector3 vector3 = new Vector3(-0.99f, 18.38f + yShift, -0.72f);
		Vector3 vector4 = new Vector3(skullCen.X, 17.38f + yShift, -1.02f);
		Vector3 vectorTopknot = new Vector3(skullCen.X, 19.42f + yShift, -0.24f);
		bool isBalding = st.Style == ShaderHairStyle.MaleBalding;
		bool isReceding = st.Style == ShaderHairStyle.MaleReceding;
		bool isMaleBuzz = st.Style == ShaderHairStyle.MaleBuzz;
		bool isMaleShort = st.Style == ShaderHairStyle.MaleShort;
		bool isMaleMed = st.Style == ShaderHairStyle.MaleMedium;
		bool noGapPart = isMaleBuzz || isMaleShort || isMaleMed || isBalding || isReceding;
		float sweepSign = st.PersonSweepSign >= 0f ? 1f : -1f;
		float partOff = Math.Clamp(st.PersonPartOffset, -0.24f, 0.24f);
		float volMul = Math.Clamp(CharacterStrandState.GlobalVolumeMul, 0.3f, 2.0f);
		bool isWolf = st.Style == ShaderHairStyle.WolfCut;
		bool isBob = st.Style == ShaderHairStyle.AssassinBob;
		bool isQueen = st.Style == ShaderHairStyle.DesertQueen;
		Span<int> span = stackalloc int[320];
		for (int i = 0; i < 320; i++)
		{
			GuideRoot rawRoot = roots[i];
			Vector3 rPos = rawRoot.Pos;
			int rZone = rawRoot.Zone;
			if (isBalding)
			{
				// Intentional male horseshoe fringe: evacuate bald crown/forehead dome completely so zero strands grow on top!
				float dxC = rPos.X - skullCen.X;
				if (rPos.Y > 18.58f && rPos.Z > -0.45f || (rZone == 2 && rPos.Z > 0.20f))
				{
					float signX = (dxC != 0f ? (dxC >= 0f ? 1f : -1f) : (rawRoot.Rand >= 0.5f ? 1f : -1f));
					if (i % 5 < 2)
					{
						// Back crown fringe arc (Y = 18.35..18.70, Z < -0.58)
						float bx = Math.Clamp(dxC * 1.15f, -0.82f, 0.82f);
						float bz = -0.68f - (1f - MathF.Abs(bx) / 0.90f) * 0.34f;
						float by = 18.35f + 0.32f * rawRoot.Rand;
						rPos = ProjectSdf(isFemale, new Vector3(skullCen.X + bx, by, bz), 0.028f + cPad);
					}
					else
					{
						// Side temple fringe (Y = 18.18..18.55, Z = -0.48..+0.20)
						float sz = -0.46f + 0.62f * rawRoot.Rand;
						float sy = 18.22f + 0.24f * (1f - Math.Clamp((sz + 0.46f) / 0.62f, 0f, 1f));
						rPos = ProjectSdf(isFemale, new Vector3(skullCen.X + signX * 0.92f, sy, sz), 0.028f + cPad);
					}
					rZone = 1;
				}
			}
			else if (fPad > 0.001f || cPad > 0.001f)
			{
				float extra = (rPos.Y >= 18.22f + yShift) ? fPad : ((MathF.Abs(rPos.X - skullCen.X) > 0.52f && rPos.Y < 18.55f + yShift) ? cPad : fPad * 0.5f);
				if (extra > 0.001f)
					rPos = ProjectSdf(isFemale, rPos, 0.016f + extra);
			}
			if (!isBalding && !st.IsBeard && rawRoot.Pos.Z > .16f)
			{
				rPos = Hairline.Fit(rawRoot with { Pos = rPos }, isFemale, Hairline.Resolve(st.HairlineCode, st.Style), fPad);
			}
			if (!isBalding && !st.IsBeard)
				rPos = Hairline.FitSide(rPos,isFemale,rawRoot.Rand,cPad);
			// Roots below the scarf hem are hidden. Start the visible part of
			// the lock where it exits the cloth, constant in head space.
			if (st.FittedScarf && isFemale && !st.IsBeard && st.CapsulesBound)
			{
				// Keep the emergence line above the folded band as the head
				// tilts. Roots stay in head space and never chase the shoulder.
				if (rPos.Y < 17.88f)
				{
					rPos.Y = 17.79f + .09f*rawRoot.Rand;
					rPos = ProjectSdf(isFemale,rPos,.027f);
				}
				ref readonly var wrap = ref st.Capsules[1];
				Vector3 along = wrap.BLocal - wrap.ALocal;
				Vector3 axis = wrap.ALocal + along * Math.Clamp(Vector3.Dot(rPos-wrap.ALocal,along)/MathF.Max(along.LengthSquared(),1e-6f),0f,1f);
				Vector3 outward = rPos-axis;
				float distance = outward.Length();
				if (distance < wrap.Radius+.036f && distance>1e-5f)
					rPos = axis + outward * ((wrap.Radius+.036f)/distance);
			}
			GuideRoot guideRoot = new GuideRoot(rPos, rawRoot.Norm, rZone, rawRoot.Rand);
			bool num = !isBalding && !isReceding && guideRoot.Zone == 2;
			bool flag = !isBalding && guideRoot.Zone == 1;
			bool flag2 = tieMode == 3 && guideRoot.Pos.Y >= 18.42f + yShift;
			bool flag3 = tieMode == 1 || tieMode == 2 || tieMode == 4 || tieMode == 6;
			bool flag4 = !flag3 && tieMode != 3 && (shaderBangStyle == ShaderBangStyle.Parted || shaderBangStyle == ShaderBangStyle.SideSwept);
			bool flag5 = num && !flag4 && shaderBangStyle != ShaderBangStyle.SweptBack;
			bool flag6 = flag && !flag4 && !flag3;
			bool flag7 = !flag5 && !flag6 && (flag3 || flag2);
			float num2 = ((shaderBangStyle == ShaderBangStyle.SideSwept) ? (skullCen.X + 0.3f * sweepSign) : (skullCen.X + partOff));
			if (flag4)
			{
				// Opposite banks of a curtain part must not share interpolated
				// children over the eyes. Keep crown bridging behind the fringe.
				bool bridgeCenter = guideRoot.Pos.Z < .18f && guideRoot.Pos.Y >= 18.60f + yShift && MathF.Abs(guideRoot.Pos.X - num2) < 0.24f;
				int num3 = ((!bridgeCenter && (!(guideRoot.Pos.Z < -0.1f) || !(guideRoot.Pos.Y >= 18.55f + yShift)) && guideRoot.Pos.X >= num2) ? 1 : 0);
				span[i] = num3 << 3;
			}
			else
			{
				bool splitLR = (tieMode == 2) || flag6 || (flag5 && shaderBangStyle == ShaderBangStyle.Parted);
				int num3 = (splitLR && guideRoot.Pos.X >= skullCen.X) ? 1 : 0;
				span[i] = (int)((flag5 ? 1u : 0u) | ((flag6 ? 1u : 0u) << 1) | ((flag7 ? 1u : 0u) << 2)) | (num3 << 3);
			}
			float num4 = Math.Clamp((MathF.Abs(guideRoot.Pos.X - skullCen.X) - 0.25f) / 0.45f, 0f, 1f);
			float num5 = baseLen * lengthMul;
			if (flag4)
			{
				float num6 = Math.Clamp((guideRoot.Pos.Z - 0.12f) / 0.96f, 0f, 1f);
				float num7 = 1f - Math.Clamp(MathF.Abs(guideRoot.Pos.X - num2) / 0.78f, 0f, 1f);
				float frontShort = noGapPart ? 0.56f : ((shaderBangStyle == ShaderBangStyle.SideSwept) ? 0.58f : 0.64f);
				float num8 = frontShort * num6 * (0.35f + 0.65f * num7);
				float vLayer = 1f - 0.12f * num4;
				num5 = baseLen * lengthMul * (1f - num8) * vLayer * (0.84f + 0.28f * guideRoot.Rand);
				if (tieMode == 5)
				{
					num5 *= (noGapPart ? (0.82f + 0.30f * guideRoot.Rand) : (0.68f + 0.4f * guideRoot.Rand));
				}
				else if (guideRoot.Zone == 3)
				{
					num5 *= ((st.Style == ShaderHairStyle.AssassinBob) ? 0.68f : 0.84f);
				}
			}
			else if (!flag5)
			{
				num5 = (flag6 ? (flag3 ? (1.15f + 0.35f * guideRoot.Rand) : (sideLen * (0.86f + 0.28f * guideRoot.Rand) * Math.Clamp(lengthMul, 0.7f, 1.25f))) : ((tieMode == 5) ? (num5 * (noGapPart ? (0.82f + 0.32f * guideRoot.Rand) : (0.58f + 0.52f * guideRoot.Rand))) : ((guideRoot.Zone != 3) ? (num5 * (0.84f + 0.28f * guideRoot.Rand)) : (num5 * ((st.Style == ShaderHairStyle.AssassinBob) ? (0.68f + 0.16f * guideRoot.Rand) : (0.8f + 0.2f * guideRoot.Rand))))));
			}
			else if (shaderBangStyle == ShaderBangStyle.Parted)
			{
				float num9 = Math.Clamp(MathF.Abs(guideRoot.Pos.X - skullCen.X) / 0.55f, 0f, 1f);
				num5 = bangLen * (0.68f + 0.54f * num9) * (0.9f + 0.18f * guideRoot.Rand);
			}
			else if (shaderBangStyle == ShaderBangStyle.SideSwept)
			{
				float num10 = Math.Clamp((guideRoot.Pos.X - skullCen.X + 0.65f) / 1.3f, 0f, 1f);
				num5 = bangLen * (0.64f + 0.34f * (1f - num10) + 0.26f * num4) * (0.9f + 0.18f * guideRoot.Rand);
			}
			else
			{
				num5 = ((shaderBangStyle == ShaderBangStyle.Wispy) ? (0.78f * (0.72f + 0.3f * guideRoot.Rand)) : (bangLen * (0.82f + 0.22f * guideRoot.Rand))) * (1f + 0.28f * num4);
			}
			int lockSeed = ((int)MathF.Floor((guideRoot.Pos.X + 2f) * 3.8f) * 73) ^ ((int)MathF.Floor((guideRoot.Pos.Z + 2f) * 3.8f) * 151) ^ ((int)MathF.Floor((guideRoot.Pos.Y - 16f) * 3.2f) * 293);
			float lockRand = ((uint)(lockSeed * 1103515245 + 12345) & 0xFFFFu) / 65535f;
			float lockPhase = lockRand * (MathF.PI * 2f);
			float regionPhase = (guideRoot.Pos.X >= skullCen.X ? 0.2f : 2.1f) + guideRoot.Pos.Z * 1.15f + (lockRand - 0.5f) * 0.90f;
			SampleSdf(isFemale, guideRoot.Pos, out Vector3 rootOutN);
			float crownW = Math.Clamp((guideRoot.Pos.Y - (18.22f + yShift)) / 0.82f, 0f, 1f);
			float crownLiftW = crownW * crownW * (3f - 2f * crownW);
			float frontW = Math.Clamp((guideRoot.Pos.Z + 0.15f) / 0.70f, 0f, 1f);

			if (isWolf && !flag5)
			{
				if (guideRoot.Pos.Y >= 18.70f + yShift)
					num5 *= (0.42f + 0.24f * lockRand);
				else if (guideRoot.Pos.Z > -0.05f)
					num5 *= (0.50f + 0.22f * lockRand);
				else
					num5 *= (0.96f + 0.22f * lockRand);
			}
			else if (isQueen && !flag5 && frontW > 0.42f && guideRoot.Pos.Y < 18.72f + yShift)
			{
				num5 *= (0.58f + 0.26f * lockRand);
			}
			else if (isMaleBuzz && !flag5)
			{
				if (guideRoot.Zone == 3 || guideRoot.Pos.Y < 18.58f + yShift)
					num5 *= (0.48f + 0.16f * guideRoot.Rand);
				else
					num5 *= (0.64f + 0.20f * lockRand);
			}
			else if (isMaleShort && !flag5)
			{
				if (guideRoot.Zone == 3 || guideRoot.Pos.Y < 18.58f + yShift)
					num5 *= (0.56f + 0.20f * guideRoot.Rand);
				else
					num5 *= (0.78f + 0.30f * lockRand);
			}
			else if ((isMaleMed || isReceding) && !flag5)
			{
				if (guideRoot.Zone == 3)
					num5 *= (0.78f + 0.22f * guideRoot.Rand);
				else
					num5 *= (0.80f + 0.34f * lockRand);
			}

			float num11 = num5 / 13f;
			st.SegLen[i] = num11;
			float num12 = ((guideRoot.Pos.X >= skullCen.X) ? 1f : (-1f));
			Vector3 vector5 = tieMode switch
			{
				6 => vectorTopknot, 
				4 => vector4, 
				2 => (num12 > 0f) ? vector2 : vector3, 
				_ => vector, 
			};
			for (int j = 0; j < 14; j++)
			{
				Vector3 lp;
				Vector3 normal;
				if (j == 0)
				{
					lp = guideRoot.Pos;
					if (flag4 && guideRoot.Pos.Z < .54f && guideRoot.Pos.Z >= -0.35f && guideRoot.Pos.Y >= 18.55f + yShift)
					{
						float dxP = lp.X - num2;
						float axP = MathF.Abs(dxP);
						if (axP < 0.28f)
						{
							float sgnP = (dxP >= 0f) ? 1f : -1f;
							float tP = axP / 0.28f;
							float pulledAx = 0.22f * MathF.Pow(tP, 1.55f);
							lp.X = num2 + sgnP * pulledAx;
							lp = ProjectSdf(isFemale, lp, 0.018f + fPad);
						}
					}
				}
				else if (flag7)
				{
					if (j <= 3)
					{
						float num19 = j switch
						{
							2 => 0.55f, 
							1 => 0.22f, 
							_ => 0.88f, 
						};
						Vector3 vector6 = guideRoot.Pos - skullCen;
						Vector3 vector7 = vector5 - skullCen;
						float num20 = MathF.Max(vector6.Length(), 0.25f);
						float num21 = MathF.Max(vector7.Length(), 0.25f);
						Vector3 vector8 = vector6 / num20;
						Vector3 vector9 = vector7 / num21;
						float num22 = ((guideRoot.Pos.Z > -0.22f && guideRoot.Pos.Y < 18.48f + yShift) ? (0.06f * MathF.Sin(num19 * (float)Math.PI)) : 0f);
						Vector3 vector10 = new Vector3(0f, ((Vector3.Dot(vector8, vector9) < -0.9f) ? 0.11f : 0f) + MathF.Sin(num19 * (float)Math.PI) * ((tieMode == 6) ? 0.12f : ((tieMode == 4) ? 0.05f : 0.07f)) * volMul + num22, 0f);
						Vector3 vector11 = Vector3.Normalize(Vector3.Lerp(vector8, vector9, num19) + vector10);
						lp = skullCen + vector11 * (num20 + (num21 - num20) * num19);
						float knotClear = (tieMode == 6) ? (0.022f + 0.018f * volMul * MathF.Sin(num19 * (float)Math.PI)) : (0.024f + 0.036f * volMul * MathF.Sin(num19 * (float)Math.PI));
						lp = ProjectSdf(isFemale, lp, knotClear + fPad);
						if (j == 3)
						{
							lp = Vector3.Lerp(lp, vector5, 0.68f);
							PushOutSdf(isFemale, ref lp, (tieMode == 6) ? 0.022f : 0.020f, out normal);
						}
					}
					else if (tieMode == 6)
					{
						int num23 = j - 3;
						float arch = MathF.Sin(MathF.Min((float)num23 / 3.8f, 1f) * (float)Math.PI);
						float x = vector5.X + (guideRoot.Pos.X - skullCen.X) * 0.10f + MathF.Sin(num23 * 0.6f + lockPhase) * 0.05f * volMul;
						float y = vector5.Y + arch * (0.36f * volMul) - (float)Math.Max(0, num23 - 2) * num11 * 0.68f;
						float z = vector5.Z - (float)num23 * num11 * 0.62f;
						lp = new Vector3(x, y, z);
					}
					else
					{
						int num23 = j - 3;
						float tTail = MathF.Min(1f, (float)num23 / 10f);
						float fanBell = MathF.Sin(tTail * MathF.PI);
						float num24 = MathF.Exp((float)(-num23) * 0.24f) * ((tieMode == 4) ? 0.34f : 0.78f) * volMul;
						float waveX = MathF.Sin((float)num23 * 0.78f + regionPhase * 0.55f) * 0.18f * volMul * MathF.Min(1f, (float)num23 / 3.5f);
						float waveZ = MathF.Cos((float)num23 * 0.68f + regionPhase * 0.45f) * 0.13f * volMul * MathF.Min(1f, (float)num23 / 3.5f);
						float x = vector5.X + ((tieMode == 2) ? (num12 * (0.18f * MathF.Min(num23, 4f))) : 0f) + (guideRoot.Pos.X - skullCen.X) * (0.28f + 0.52f * fanBell) * volMul + waveX;
						float y = vector5.Y - (float)num23 * num11 * 0.90f + num24 * 0.52f;
						float z = vector5.Z - ((tieMode == 4) ? 0.42f : 0.78f) * volMul * MathF.Min((float)num23 * 0.35f, 1f) - (float)num23 * num11 * 0.14f + (guideRoot.Pos.Z + 0.3f) * 0.16f * fanBell * volMul + waveZ;
						lp = new Vector3(x, y, z);
					}
				}
				else
				{
					float num25 = (float)j / 13f;
					Vector3 lp2 = st.RestLocal[i * 14 + (j - 1)];
					Vector3 vector12;
					if (flag4)
					{
						float num26 = ((guideRoot.Pos.X >= num2) ? 1f : (-1f));
						float num27 = Math.Clamp((lp2.Y - 18.62f) / 0.48f, 0f, 1f);
						float num28 = Math.Clamp((guideRoot.Pos.Z + 0.2f) / 0.65f, 0f, 1f);
						float num29 = Math.Clamp((guideRoot.Pos.Z + 0.25f) / 0.45f, 0f, 1f);
						float num30 = skullCen.X + num26 * 0.84f;
						float num31 = num26 * (num30 - lp2.X);
						if (lp2.Y >= 18.30f + yShift && lp2.Z > 0.05f && num31 > 0f)
						{
							float num32 = Math.Clamp(num31 / 0.55f, 0f, 1f);
							float x2 = num26 * (0.15f + 0.28f * num32) * (j == 1 ? 0.24f : 1f);
							float y2 = (j == 1 ? -0.42f : -0.76f) + 0.16f * num32;
							// The first segment fans up and away from the part before
							// falling to the temple. Prevent a notch below the root fan.
							if (j == 1 && guideRoot.Pos.Z > .76f)
							{
								float inner=Math.Clamp(1f-MathF.Abs(guideRoot.Pos.X-num2)/.42f,0f,1f);
								y2 += .38f*inner;
								x2 += .10f*num26*inner;
							}
							float z2 = -0.26f - 0.18f * num32;
							vector12 = Vector3.Normalize(new Vector3(x2, y2, z2));
						}
						else if (lp2.Y > 17.25f + yShift && lp2.Z > 0.12f && num31 > 0f)
						{
							float num32 = Math.Clamp(num31 / 0.55f, 0f, 1f);
							float x2 = num26 * (0.28f + 0.56f * num32);
							float y2 = -0.74f + 0.14f * num32;
							float z2 = -0.32f - 0.22f * num32;
							vector12 = Vector3.Normalize(new Vector3(x2, y2, z2));
						}
						else if (guideRoot.Zone == 3)
						{
							vector12 = Vector3.Normalize(new Vector3(num12 * 0.08f, -0.92f, (lp2.Y > 16.5f) ? (-0.28f) : (-0.14f)));
						}
						else
						{
							float num33 = num26 * (0.22f + 0.40f * num28) * num27 * num29 * j switch
							{
								2 => 0.72f, 
								1 => 0.35f, 
								_ => 1f, 
							};
							float shoulderFlare = num26 * (0.10f * Math.Clamp((guideRoot.Pos.Z + 0.05f) / 0.55f, 0f, 1f) * Math.Clamp((lp2.Y - 14.8f) / 2.2f, 0f, 1f) * Math.Clamp((18.2f - lp2.Y) / 1.0f, 0f, 1f));
							float x3 = num26 * (noGapPart ? 0.08f : 0.14f) * num28 * Math.Clamp((lp2.Y - 17.5f) / 1.4f, 0f, 1f) + num33 * (noGapPart ? 0.55f : 1f) + shoulderFlare;
							float y3 = -0.92f + (noGapPart ? 0.22f : 0.38f) * num27;
							float num34 = Math.Clamp((guideRoot.Pos.Z - 0.1f) / 0.65f, 0f, 1f);
							float zFrontSide = -0.24f;
							float zBack = (guideRoot.Pos.Z <= 0.12f) ? ((lp2.Y > 14.5f) ? (-0.28f) : (-0.16f)) : ((guideRoot.Pos.Z > 0.28f) ? zFrontSide : ((lp2.Y > 15f) ? (-0.26f) : (-0.14f)));
							float z3 = ((lp2.Y > 17.4f) ? (-0.42f + 0.12f * num34) : zBack);
							vector12 = Vector3.Normalize(new Vector3(x3, y3, z3));
						}
					}
					else if (flag5)
					{
						float num35 = Math.Clamp((MathF.Abs(guideRoot.Pos.X - skullCen.X) - 0.24f) / 0.4f, 0f, 1f);
						switch (shaderBangStyle)
						{
						case ShaderBangStyle.Parted:
						{
							float num36 = (0.96f + 0.42f * (1f - num25)) * (1f - 0.45f * num35);
							vector12 = Vector3.Normalize(new Vector3(num12 * num36, -0.50f - 0.34f * num25, -0.24f - 0.18f * num25 - 0.16f * num35));
							break;
						}
						case ShaderBangStyle.SideSwept:
						{
							float x4 = Math.Clamp((guideRoot.Pos.X - skullCen.X + 0.65f) / 1.3f, 0f, 1f);
							vector12 = Vector3.Normalize(new Vector3((-0.34f - 0.56f * MathF.Sin(MathF.Min(x4, 1f) * (float)Math.PI * 0.85f)) * (1f - 0.30f * num25), -0.54f - 0.32f * num25, -0.22f - 0.18f * num25 - 0.16f * num35));
							break;
						}
						default:
							vector12 = Vector3.Normalize(new Vector3(num12 * 0.22f, -0.82f, -0.38f - 0.14f * num25));
							break;
						}
					}
					else if (flag6)
					{
						if (flag3)
						{
							vector12 = Vector3.Normalize(new Vector3(num12 * 0.08f, -0.97f, -0.14f));
						}
						else
						{
							float num37 = Math.Clamp((guideRoot.Pos.Z + 0.12f) / 0.55f, 0f, 1f);
							vector12 = Vector3.Normalize(new Vector3(num12 * (0.26f * (1f - num25) + 0.14f * num37), -0.90f, -0.28f - 0.14f * num37));
						}
					}
					else if (guideRoot.Zone == 3)
					{
						vector12 = Vector3.Normalize(new Vector3(num12 * 0.08f, -0.92f, (lp2.Y > 16.5f) ? (-0.28f) : (-0.14f)));
					}
					else if (shaderBangStyle == ShaderBangStyle.SideSwept)
					{
						float num38 = Math.Clamp((lp2.Y - 18.62f) / 0.48f, 0f, 1f);
						float num39 = Math.Clamp((guideRoot.Pos.Z - 0.1f) / 0.5f, 0f, 1f);
						float num40 = Math.Clamp((guideRoot.Pos.X - skullCen.X + 0.6f) / 1.2f, 0f, 1f);
						float num41 = -0.52f * (1f - 0.5f * num40);
						float num42 = -0.12f * (1f - num40) + 0.08f * num40;
						float x5 = num42 + (num41 - num42) * num38;
						float y4 = -0.90f + 0.54f * num38;
						float z4 = ((lp2.Y > 17.4f) ? ((-0.26f + 0.18f * num39) * (1f - 0.3f * num38) - 0.06f * num38) : ((lp2.Y > 15f) ? (-0.18f) : (-0.06f)));
						vector12 = Vector3.Normalize(new Vector3(x5, y4, z4));
					}
					else if (shaderBangStyle == ShaderBangStyle.SweptBack && guideRoot.Pos.Z > 0.05f && j <= 4)
					{
						vector12 = Vector3.Normalize(new Vector3(num12 * 0.15f, 0.28f * (1f - num25), -0.78f));
					}
					else
					{
						float num43 = Math.Clamp((lp2.Y - 18.62f) / 0.48f, 0f, 1f);
						float num44 = Math.Clamp(MathF.Abs(guideRoot.Pos.X - skullCen.X) / 0.28f, 0f, 1f);
						float sweptCenterFade = (shaderBangStyle == ShaderBangStyle.SweptBack) ? Math.Clamp((MathF.Abs(guideRoot.Pos.X - skullCen.X) - 0.16f) / 0.32f, 0f, 1f) : 1f;
						float num45 = ((shaderBangStyle == ShaderBangStyle.SweptBack) ? 0f : Math.Clamp((guideRoot.Pos.Z + 0.05f) / 0.55f, 0f, 1f));
						float num46 = ((MathF.Abs(guideRoot.Pos.X - skullCen.X) > 0.04f) ? num12 : ((guideRoot.Rand >= 0.5f) ? 1f : (-1f)));
						float num47 = num46 * (0.24f + 0.38f * num44 + 0.36f * num45) * sweptCenterFade * j switch
						{
							2 => 0.68f, 
							1 => 0.32f, 
							_ => 1f, 
						};
						float num48 = num46 * (0.14f + 0.12f * num44) * sweptCenterFade * Math.Clamp((lp2.Y - 17.65f) / 1.35f, 0f, 1f);
						float x6 = num48 + (num47 - num48) * num43;
						float y5 = -0.90f + 0.52f * num43;
						float num49 = ((shaderBangStyle == ShaderBangStyle.SweptBack) ? 0f : Math.Clamp((guideRoot.Pos.Z - 0.15f) / 0.45f, 0f, 1f));
						float zBack2 = (guideRoot.Pos.Z <= 0.15f) ? ((lp2.Y > 14.5f) ? (-0.22f) : (-0.12f)) : ((lp2.Y > 15f) ? (-0.18f) : (-0.08f));
						float z5 = ((lp2.Y > 17.4f) ? (-0.28f + 0.2f * num49) : zBack2);
						vector12 = Vector3.Normalize(new Vector3(x6, y5, z5));
					}

					// Apply crown-focused root lift (preventing wide temple tenting), region-coherent 3D S-wave sculpting, and tip silhouettes
					float baseLift = isWolf ? 0.11f : (isQueen ? 0.09f : (isBob ? 0.08f : (isMaleMed ? 0.08f : (isReceding ? 0.07f : (isMaleShort ? 0.05f : (isMaleBuzz ? 0.025f : (isBalding ? 0.03f : 0.07f)))))));
					float liftAmt = baseLift * volMul * (0.10f + 0.90f * crownLiftW);
					if (isMaleShort || isMaleBuzz || isMaleMed)
					{
						if (guideRoot.Pos.Y >= 18.58f + yShift && guideRoot.Zone != 3)
						{
							float backProg = Math.Clamp((0.55f - lp2.Z) / 1.25f, 0f, 1f);
							float sideOut = Math.Clamp((MathF.Abs(guideRoot.Pos.X - skullCen.X) - 0.36f) / 0.42f, 0f, 1f) * num12;
							// Let medium-length tips drop along the temples instead of projecting outwards.
							if (isMaleMed) backProg = MathF.Max(backProg, Math.Clamp((num25 - 0.12f) * 2.8f, 0f, 1f));
							float normPush = isMaleBuzz ? 0.02f : 0.04f;
							Vector3 combDir = Vector3.Normalize(
								new Vector3(0.08f * sweepSign * (1f - backProg) + sideOut * (isMaleMed ? 0.12f : (isMaleBuzz ? 0.18f : 0.24f)) + 0.035f * MathF.Sin(lockPhase),
											-0.08f - 0.78f * backProg,
											-0.84f + 0.48f * backProg)
								+ rootOutN * (normPush * (1f - num25)));
							vector12 = combDir;
						}
						else
						{
							// Tapered short sides/nape comb cleanly downward along scalp
							vector12 = Vector3.Normalize(Vector3.Lerp(vector12, new Vector3(num12 * 0.06f, -0.96f, -0.20f), isMaleBuzz ? 0.55f : 0.45f));
						}
					}
					else
					{
						float rootArcW = Math.Clamp(1.0f - (float)(j - 1) / 4.0f, 0f, 1f);
						Vector3 vertOut = new Vector3(rootOutN.X * 0.38f, rootOutN.Y * 0.75f + 0.65f, rootOutN.Z * 0.55f);
						if ((isMaleMed || isReceding) && crownW > 0.35f)
							vertOut += new Vector3(num12 * 0.14f, 0.20f, -0.36f);
						else if (isQueen && guideRoot.Pos.Z < 0.05f)
							vertOut += new Vector3(0f, 0.10f, -0.20f);
						Vector3 liftDir = Vector3.Normalize(vertOut);
						vector12 = Vector3.Normalize(vector12 + liftDir * (liftAmt * rootArcW * 0.95f));
					}

					Vector3 lockTan = Vector3.Normalize(new Vector3(MathF.Cos(regionPhase), 0.08f, MathF.Sin(regionPhase)));
					float waveAmpL = (isQueen ? 0.08f : (isWolf ? 0.07f : (isMaleMed ? 0.045f : (isBob ? 0.028f : (isMaleBuzz ? 0.006f : (isMaleShort ? 0.014f : 0.040f)))))) * volMul * Math.Clamp((num25 - 0.12f) / 0.42f, 0f, 1f);
					float waveCycles = (isMaleShort || isMaleBuzz) ? 3.5f : 12.8f;
					vector12 += lockTan * (MathF.Sin(num25 * waveCycles + regionPhase) * waveAmpL)
					          + rootOutN * (MathF.Cos(num25 * (waveCycles * 0.85f) + regionPhase) * waveAmpL * 0.22f);

					if (isWolf && j >= 7)
					{
						float flipW = (float)(j - 7) / 6f;
						vector12 += rootOutN * (0.10f * flipW * volMul) + new Vector3(num12 * 0.08f * flipW * volMul, 0.04f * flipW, -0.10f * flipW);
					}
					else if (isBob && j >= 4)
					{
						if (j <= 8)
							vector12 += rootOutN * (0.04f * volMul);
						else
							vector12 -= new Vector3(num12 * 0.42f * ((float)(j - 8) / 5f), 0f, 0f);
					}
					vector12 = Vector3.Normalize(vector12);

					float num50 = num11 / 3f;
					for (int k = 0; k < 3; k++)
					{
						Vector3 vector13 = vector12;
						Vector3 normal2;
						float num51 = SampleSdf(isFemale, lp2, out normal2);
						if (num51 < 0.050f)
						{
							float num52 = Vector3.Dot(vector13, normal2);
							if (num52 < 0f)
							{
								vector13 -= normal2 * num52;
							}
							float num53 = vector13.Length();
							vector13 = ((num53 > 0.0001f) ? (vector13 / num53) : new Vector3(0f, -1f, 0f));
						}
						lp2 += vector13 * num50;
						bool flag8 = lp2.Y >= 17.3f && lp2.Y <= 18.25f && MathF.Abs(lp2.X - skullCen.X) > 0.58f && lp2.Z >= -0.4f && lp2.Z <= 0.24f;
						if (num51 < 0.25f)
						{
							PushOutSdf(isFemale, ref lp2, flag8 ? 0.085f : (j <= 2 ? (0.016f + fPad * 0.85f) : (0.020f + fPad * 0.65f)), out normal);
						}
					}
					lp = lp2;
				}
				if (j >= 1)
				{
					if (lp.Y >= 17.05f + yShift && lp.Y <= 18.22f + yShift && lp.Z > 0.16f && (!flag5 || lp.Y < 18.15f + yShift))
					{
						float dxF = lp.X - skullCen.X;
						float axF = MathF.Abs(dxF);
						if (axF < 0.86f)
						{
							float sgnF = dxF >= 0f ? 1f : -1f;
							float pushX = MathF.Min(0.86f - axF, 0.22f);
							float pushZ = MathF.Min(lp.Z - 0.12f, 0.22f);
							lp.X += sgnF * pushX;
							lp.Z -= MathF.Max(pushZ, 0f);
						}
					}
					bool flag9 = !flag7 && lp.Y >= 17.3f && lp.Y <= 18.25f && MathF.Abs(lp.X - skullCen.X) > 0.58f && lp.Z >= -0.4f && lp.Z <= 0.24f;
					PushOutSdf(isFemale, ref lp, flag9 ? 0.085f : (j <= 2 ? (0.016f + fPad * 0.85f) : (0.020f + fPad * 0.65f)), out normal);
				}
				int num54 = i * 14 + j;
				st.RestLocal[num54] = lp;
			}
			float chordSum = 0f;
			for (int j = 1; j < 14; j++)
			{
				chordSum += Vector3.Distance(st.RestLocal[i * 14 + j], st.RestLocal[i * 14 + j - 1]);
			}
			if (chordSum > 0.05f)
			{
				st.SegLen[i] = chordSum / 13f;
			}
			for (int j = 0; j < 14; j++)
			{
				int num54 = i * 14 + j;
				Vector3 lp = st.RestLocal[num54];
				if (resetLive)
				{
					st.LocalPos[num54] = lp;
					st.LocalVel[num54] = Vector3.Zero;
					st.LocalAcc[num54] = Vector3.Zero;
					st.Pos[num54] = Vector3.Transform(lp, headToWorld);


				}
			}
		}
		for (int l = 0; l < 320; l++)
		{
			Vector3 vector14 = st.RestLocal[l * 14];
			Vector3 value = st.RestLocal[l * 14 + 5];
			Vector3 value2 = st.RestLocal[l * 14 + 11];
			int num55 = span[l];
			int num56 = l;
			float num57 = float.PositiveInfinity;
			for (int m = 0; m < 320; m++)
			{
				if (m != l && span[m] == num55)
				{
					float num58 = Vector3.DistanceSquared(vector14, st.RestLocal[m * 14]);
					if (!(num58 >= 0.36f) && !(num58 >= num57) && !(Vector3.DistanceSquared(value, st.RestLocal[m * 14 + 5]) >= 2.1025002f) && !(Vector3.DistanceSquared(value2, st.RestLocal[m * 14 + 11]) >= 4f))
					{
						num57 = num58;
						num56 = m;
					}
				}
			}
			int num59 = num56;
			if (num56 != l)
			{
				Vector3 vector15 = Vector3.Normalize(st.RestLocal[num56 * 14] - vector14 + new Vector3(0f, 1E-05f, 0f));
				float num60 = float.PositiveInfinity;
				int num61 = num56;
				float num62 = float.PositiveInfinity;
				for (int n = 0; n < 320; n++)
				{
					if (n == l || n == num56 || span[n] != num55)
					{
						continue;
					}
					float num63 = Vector3.DistanceSquared(vector14, st.RestLocal[n * 14]);
					if (num63 >= 0.36f || Vector3.DistanceSquared(value, st.RestLocal[n * 14 + 5]) >= 2.1025002f || Vector3.DistanceSquared(value2, st.RestLocal[n * 14 + 11]) >= 4f)
					{
						continue;
					}
					if (num63 < num62)
					{
						num62 = num63;
						num61 = n;
					}
					if (num63 < num60)
					{
						Vector3 vector16 = Vector3.Normalize(st.RestLocal[n * 14] - vector14 + new Vector3(0f, 1E-05f, 0f));
						if (MathF.Abs(Vector3.Dot(vector15, vector16)) < 0.92f)
						{
							num60 = num63;
							num59 = n;
						}
					}
				}
				if (num59 == num56)
				{
					num59 = num61;
				}
			}
			st.Neighbor1[l] = num56;
			st.Neighbor2[l] = num59;
		}
		st.Initialized = true;
	}

	private static Vector3 CollideSkullLocal(bool isFemale, Vector3 lp, float clearance, bool earBoost, out bool hit, out Vector3 nL, out float signedDist)
	{
		if (lp.X < HeadSdfTable.BMin.X - 0.12f || lp.X > HeadSdfTable.BMax.X + 0.12f || lp.Y < HeadSdfTable.BMin.Y - 0.12f || lp.Y > HeadSdfTable.BMax.Y + 0.12f || lp.Z < HeadSdfTable.BMin.Z - 0.12f || lp.Z > HeadSdfTable.BMax.Z + 0.12f)
		{
			hit = false;
			nL = Vector3.UnitY;
			signedDist = 1f;
			return lp;
		}
		Vector3 cen = SkullCenterFor(isFemale);
		float num = clearance;
		if (earBoost && lp.Y >= 17.3f && lp.Y <= 18.25f && MathF.Abs(lp.X - cen.X) > 0.58f && lp.Z >= -0.4f && lp.Z <= 0.24f)
		{
			num = MathF.Max(clearance, 0.11f);
		}
		float num2 = (signedDist = SampleSdf(isFemale, lp, out nL));
		if (num2 < num)
		{
			lp += nL * (num - num2);
			if (num2 < num - 0.04f)
			{
				Vector3 normal;
				float num3 = SampleSdf(isFemale, lp, out normal);
				if (num3 < num - 0.002f)
				{
					lp += normal * (num - num3);
					nL = normal;
				}
			}
			hit = true;
			signedDist = num;
			return lp;
		}
		hit = false;
		return lp;
	}

	internal static Vector3 CollideCapsulesLocal(Vector3 lp, ReadOnlySpan<LocalCapsule> localCaps, float margin, Vector3 capBndCen, float capBndR2, out bool hit, out Vector3 lastNormal, out float minBarrierH)
	{
		hit = false;
		lastNormal = Vector3.Zero;
		minBarrierH = float.PositiveInfinity;
		if (Vector3.DistanceSquared(lp, capBndCen) > capBndR2)
		{
			return lp;
		}
		foreach (ref readonly var cap in localCaps)
		{
			if (Vector3.DistanceSquared(lp, cap.Centre) > cap.BoundSquared) continue;
			float t = Math.Clamp(Vector3.Dot(lp - cap.A, cap.Axis) * cap.InvLengthSquared, 0f, 1f);
			Vector3 axisPoint = cap.A + cap.Axis * t;
			Vector3 delta = lp - axisPoint;
			float distSq = delta.LengthSquared();
			float radius = cap.Radius + margin;
			float barrier = radius + .09f;
			if (distSq >= barrier * barrier) continue;
			float distance = MathF.Sqrt(distSq);
			float gap = distance - radius;
			if (gap >= minBarrierH && gap >= 0f) continue;
			lastNormal = distance > 1e-5f ? delta / distance : -Vector3.UnitZ;
			minBarrierH = MathF.Max(0f, gap);
			if (gap < 0f)
			{
				lp = axisPoint + lastNormal * radius;
				hit = true;
			}
		}
		return lp;
	}

	// Curved opening from the part at the hairline to the temples.
	// Use root side throughout the lock so motion cannot flip it across the nose.
	internal static Vector3 ClearFringe(Vector3 p, GuideRoot root, bool female, float part, float split)
	{
		float side = root.Pos.X >= split ? 1f : -1f;
		float y = p.Y - (female ? 0f : .145f);
		if (p.Z <= .35f || y >= 18.96f || y < 16.3f) return p;
		float t = Math.Clamp((18.96f - y) / .74f, 0f, 1f);
		float gate = Math.Clamp((p.Z - .35f) / .31f, 0f, 1f) * Math.Clamp((y - 16.3f) / .95f, 0f, 1f);
		t = t * t * (3f - 2f * t);
		float cx = (female ? -.035f : -.045f) + part * (1f - t);
		float halfWidth = (.71f + .065f * root.Rand) * t * gate;
		if (halfWidth > 0 && side * (p.X - cx) < halfWidth)
		{
			// A lock already outside the opposite temple must never snap across.
			if (side * (p.X - cx) > -.42f) p.X = cx + side * halfWidth;
		}
		return p;
	}

	public static void StepPhysics(CharacterStrandState st, SkeletonRig rig, ReadOnlySpan<Matrix4x4> bones, int boneCount, in Matrix4x4 charWorld, int headBone, float dt, float simT, float gravityMul, float lengthMul, float clothPad, float camDist)
	{
		if (headBone < 0 || headBone >= boneCount)
		{
			return;
		}
		if (!st.CapsulesBound || MathF.Abs(st.ClothPad - clothPad) > 0.02f)
		{
			BindCapsules(st, rig, headBone, clothPad);
		}
		Matrix4x4 rawHead = bones[headBone] * charWorld;
		Matrix4x4 headToWorld = (st.HeadWorld = ApplyHeadFrameAdjust(in rawHead, st.IsFemale, st.IsBeard));
		int jawBone = st.JawBone;
		Matrix4x4 rawJaw = (jawBone >= 0 && jawBone < boneCount) ? (bones[jawBone] * charWorld) : rawHead;
		st.JawWorld = ApplyHeadFrameAdjust(in rawJaw, st.IsFemale, st.IsBeard);
		if (!Matrix4x4.Invert(headToWorld, out var result))
		{
			result = Matrix4x4.Identity;
		}
		st.InvHeadWorld = result;
		// All moustaches are fitted to the upper lip.
		// Keep its fitted curve in head space. Only the beard follows the jaw.
		Matrix4x4 jawToHead = st.IsBeard ? (st.JawWorld * result) : Matrix4x4.Identity;
		Vector3 scale = new Vector3(rawHead.M11, rawHead.M12, rawHead.M13);
		float num = scale.Length();
		if (!float.IsFinite(num) || num < 0.01f)
		{
			num = 1f;
		}
		st.WorldScale = num;
		float num2 = headToWorld.M22 / num;
		float num3 = Math.Clamp((num2 + 0.2f) / 0.9f, 0f, 1f);
		float num4 = num3 * num3 * (3f - 2f * num3);
		st.LastHeadUp = num2;
		Vector3 skullCen = SkullCenterFor(st.IsFemale);
		Vector3 vector = Vector3.Transform(skullCen, headToWorld);
		float num5 = ((float.IsFinite(dt) && dt > 0f) ? dt : 0f);
		float num6 = MathF.Max(28f, 190f * MathF.Min(MathF.Max(num5, 0.016f), 0.65f)) * num;
		Vector3 vector2 = (st.Initialized ? (vector - st.LastHeadWorld) : Vector3.Zero);
		StyleDefaults(st.Style, out _, out var _, out var _, out var _, out var sideLen, out var tieMode);
		ShaderBangStyle shaderBangStyle = ((st.BangStyle == ShaderBangStyle.Auto) ? StyleBangDefault(st.Style) : st.BangStyle);
		float part = shaderBangStyle == ShaderBangStyle.SideSwept ? .3f * st.PersonSweepSign : st.PersonPartOffset;
		GuideRoot[] activeRoots = RootsFor(st.IsFemale);
		bool openFringe = !st.IsBeard && tieMode is not (1 or 2 or 3 or 4 or 6)
			&& shaderBangStyle is ShaderBangStyle.Parted or ShaderBangStyle.SideSwept;
		bool flag = !st.Initialized;
		bool flag2 = !float.IsFinite(dt) || dt < 0f || dt > 5f;
		bool flag3 = !flag && vector2.LengthSquared() > num6 * num6;
		bool flag4 = !_settling && (flag || flag2 || flag3);
		for (int i = 0; i < 16; i++)
		{
			ref CapsuleDef reference = ref st.Capsules[i];
			int num7 = ((reference.BoneA >= 0 && reference.BoneA < boneCount) ? reference.BoneA : headBone);
			int num8 = ((reference.BoneB >= 0 && reference.BoneB < boneCount) ? reference.BoneB : num7);
			Matrix4x4 matrix4x = bones[num7] * charWorld;
			Matrix4x4 matrix = ((num7 == num8) ? matrix4x : (bones[num8] * charWorld));
			reference.AWorld = Vector3.Transform(reference.ALocal, matrix4x);
			reference.BWorld = Vector3.Transform(reference.BLocal, matrix);
			float sxA = MathF.Sqrt(matrix4x.M11 * matrix4x.M11 + matrix4x.M12 * matrix4x.M12 + matrix4x.M13 * matrix4x.M13);
			float szA = MathF.Sqrt(matrix4x.M31 * matrix4x.M31 + matrix4x.M32 * matrix4x.M32 + matrix4x.M33 * matrix4x.M33);
			float sxB = MathF.Sqrt(matrix.M11 * matrix.M11 + matrix.M12 * matrix.M12 + matrix.M13 * matrix.M13);
			float szB = MathF.Sqrt(matrix.M31 * matrix.M31 + matrix.M32 * matrix.M32 + matrix.M33 * matrix.M33);
			float sA = MathF.Sqrt(MathF.Max(sxA * szA, 0.0001f));
			float sB = MathF.Sqrt(MathF.Max(sxB * szB, 0.0001f));
			float maxRel = (i == 2 || i == 8 || i == 9 || i == 14 || i == 15) ? 1.15f : 1.38f;
			float relScale = Math.Clamp(0.5f * (sA + sB) / MathF.Max(num, 0.01f), 0.92f, maxRel);
			reference.LiveRadius = ((reference.Radius > 0.001f) ? (reference.Radius * relScale) : 0f);
		}
		bool wrapped = st.FittedScarf && st.IsFemale && !st.IsBeard && st.Capsules[1].LiveRadius > .001f;
		Span<LocalCapsule> span = stackalloc LocalCapsule[15];
		Vector3 zero = Vector3.Zero;
		int num9 = 0;
		for (int j = 2; j < (wrapped ? 17 : 16); j++)
		{
			// Keep the neck at span[0] and project the face wrap last.
			ref readonly var capsule = ref st.Capsules[j == 16 ? 1 : j];
			if (!(capsule.LiveRadius > .001f)) continue;
			var local = new LocalCapsule(Vector3.Transform(capsule.AWorld, result),
				Vector3.Transform(capsule.BWorld, result), capsule.LiveRadius);
			span[num9++] = local;
			zero += local.Centre;
		}
		span = span.Slice(0, num9);
		Vector3 vector5 = num9 > 0 ? zero / num9 : new Vector3(-.04f, 13.5f, 0f);
		float num10 = 1f;
		foreach (ref readonly var cap in span)
		{
			float extent = MathF.Max(Vector3.Distance(cap.A, vector5), Vector3.Distance(cap.A + cap.Axis, vector5));
			num10 = MathF.Max(num10, extent + cap.Radius + .25f);
		}
		float capBndR = num10 * num10;
		Quaternion rotation;
		Vector3 translation;
		bool flag5 = Matrix4x4.Decompose(headToWorld, out scale, out rotation, out translation);
		bool hit;
		float baseLen;
		if (flag4)
		{
			if (st.IsBeard)
			{
				BeardGroom.BuildRestBeardGroom(st, in headToWorld, lengthMul, resetLive: true);
			}
			else
			{
				BuildRestGroom(st, in headToWorld, lengthMul, resetLive: true);
			}
			GuideRoot[] beardRoots = st.IsBeard ? BeardGroom.RootsFor(st.IsFemale) : activeRoots;
			for (int l = 0; l < 320; l++)
			{
				if (st.IsBeard && beardRoots[l].Zone == 0) continue;
				float segInit = st.SegLen[l];
				for (int m = 1; m < 14; m++)
				{
					int num13 = l * 14 + m;
					Vector3 prevInit = st.LocalPos[num13 - 1];
					Vector3 rawInit = st.LocalPos[num13];
					Vector3 dInit = rawInit - prevInit;
					float dInitLen = dInit.Length();
					Vector3 lp = ((m >= 1 && dInitLen > 1E-05f) ? (prevInit + dInit * (segInit / dInitLen)) : rawInit);
					for (int p = 0; p < 2; p++)
					{
						lp = CollideSkullLocal(st.IsFemale, lp, 0.026f, earBoost: false, out hit, out translation, out baseLen);
						lp = CollideCapsulesLocal(lp, span, 0.025f, vector5, capBndR, out hit, out translation, out baseLen);
					}
					if (openFringe && m >= 2 && num2 > .35f && activeRoots[l].Pos.Z > .10f)
						lp = ClearFringe(lp, activeRoots[l], st.IsFemale, part, skullCen.X + part);
					st.LocalPos[num13] = lp;
					st.LocalVel[num13] = Vector3.Zero;
					st.LocalAcc[num13] = Vector3.Zero;
					st.Pos[num13] = Vector3.Transform(lp, headToWorld);
				}
			}
			Array.Clear(st.InContact);
			st.SmoothHeadVel = Vector3.Zero;
			st.PrevHeadVel = Vector3.Zero;
			st.SmoothVertVel = 0f;
			st.PrevHeadRot = (flag5 ? rotation : Quaternion.Identity);
			st.PrevHeadWorld = headToWorld;
			st.LastHeadWorld = vector;
			st.LastInvHeadWorld = result;
			for (int n = 0; n < 16; n++)
			{
				st.PrevCapA[n] = st.Capsules[n].AWorld;
				st.PrevCapB[n] = st.Capsules[n].BWorld;
			}
			st.HasPrevCapsules = true;
			st.TeleportCount++;
			st.LastTpReason = (flag ? "init" : (flag2 ? "dt" : "jump"));
			st.LastDt = num5;
			st.LastSubSteps = 0;
			st.LastHeadSpeed = 0f;
			if (!(num4 < 0.95f) || camDist > 45f)
			{
				st.Initialized = true;
				return;
			}
			st.Initialized = true;
			_settling = true;
			try
			{
				for (int num14 = 0; num14 < 2; num14++)
				{
					StepPhysics(st, rig, bones, boneCount, in charWorld, headBone, 1f / 30f, simT + (float)(num14 + 1) * (1f / 30f), gravityMul, lengthMul, clothPad, camDist);
				}
				return;
			}
			finally
			{
				_settling = false;
			}
		}
		if (dt < 1E-05f || camDist > 42f)
		{
			for (int num15 = 0; num15 < 4480; num15++)
			{
				st.Pos[num15] = Vector3.Transform(st.LocalPos[num15], headToWorld);
			}
			st.PrevHeadWorld = headToWorld;
			st.LastHeadWorld = vector;
			st.LastInvHeadWorld = result;
			st.LastDt = dt;
			st.LastSubSteps = 0;
			return;
		}
		bool anime = st.AnimeMotion && !st.IsBeard;
		float shapeRetention = num4 * Math.Clamp(st.ShapeStiffness, .3f, 3f);
		float sway = float.IsFinite(st.Sway) ? Math.Clamp(st.Sway, 0f, 2f) : 1f;
		float num16 = MathF.Min(dt, 1f / 30f);
		int num17 = camDist <= 24f && num16 > 1f / 60f + .0001f ? 2 : 1;
		bool flag6 = camDist <= 36f;
		float num18 = num16 / (float)num17;
		float num19 = num18 * num18;
		float num20 = 1f / MathF.Max(num18, 0.0001f);
		float num21 = 98.1f * gravityMul;
		float num22 = 24f;
		float num23 = 0.09f;
		Vector3 value = vector2 / MathF.Max(dt, 0.0001f);
		float num24 = 120f * num;
		float num25 = value.Length();
		if (num25 > num24)
		{
			value *= num24 / num25;
		}
		float amount = 1f - MathF.Exp(-20f * num16);
		Vector3 previousVelocity = st.SmoothHeadVel;
		Vector3 vector6 = (st.SmoothHeadVel = (st.PrevHeadVel = Vector3.Lerp(st.SmoothHeadVel, value, amount)));
		float num26 = MathF.Sqrt(vector6.X * vector6.X + vector6.Z * vector6.Z) / MathF.Max(num, 0.01f);
		float num27 = 1f - 0.58f * Math.Clamp((num26 - 12f) / 65f, 0f, 1f);
		st.LastTpReason = "none";
		st.LastDt = dt;
		st.LastSubSteps = num17;
		st.LastHeadSpeed = num26;
		float num28 = Math.Clamp((num2 - 0.35f) / 0.5f, 0f, 1f);
		Vector3 vector7 = Vector3.TransformNormal(-Vector3.UnitY, result);
		float num29 = vector7.Length();
		vector7 = ((num29 > 1E-05f) ? (vector7 / num29) : (-Vector3.UnitY));
		Vector3 vector8 = Vector3.Zero;
		if (num26 > 6f)
		{
			Vector3 vector9 = Vector3.TransformNormal(new Vector3(0f - vector6.X, 0f, 0f - vector6.Z), result);
			float num30 = vector9.Length();
			vector8 = Vector3.Normalize(Vector3.Lerp((num30 > 1E-05f) ? (vector9 / num30) : (-Vector3.UnitZ), -Vector3.UnitZ, 0.25f)) * (MathF.Tanh(num26 / 85f) * 48f);
		}
		// The solver works in head space. Account for lateral acceleration, not
		// just forward speed. Limit the response to turns and abrupt starts.
		Vector3 inertia = Vector3.Zero;
		if (!st.IsBeard && num2 > .35f && dt > .0001f)
		{
			Vector3 acceleration = Vector3.TransformNormal((previousVelocity - vector6) / dt, result);
			float lateral = Math.Clamp(acceleration.X, -135f, 135f);
			inertia = new Vector3(lateral * .72f, 0f, Math.Clamp(acceleration.Z, -65f, 65f) * .34f);
		}
		float num31 = vector6.Y / MathF.Max(num, 0.01f);
		float value2 = (num31 - st.SmoothVertVel) / MathF.Max(dt, 0.0001f);
		st.SmoothVertVel = num31;
		Vector3 vector10 = -vector7 * Math.Clamp(value2, -20f, 20f);
		Vector3 vector11 = Vector3.Zero;
		if (flag5)
		{
			Quaternion quaternion = st.PrevHeadRot;
			if (Quaternion.Dot(quaternion, rotation) < 0f)
			{
				quaternion = -quaternion;
			}
			Quaternion quaternion2 = Quaternion.Conjugate(quaternion) * rotation;
			float num32 = Math.Clamp(quaternion2.W, -1f, 1f);
			float num33 = MathF.Sqrt(Math.Max(0f, 1f - num32 * num32));
			if (num33 > 0.0001f)
			{
				float num34 = Math.Clamp(2f * MathF.Atan2(num33, num32) / MathF.Max(dt, 0.016f), -3.5f, 3.5f);
				vector11 = new Vector3(quaternion2.X, quaternion2.Y, quaternion2.Z) * (num34 / num33);
			}
			st.PrevHeadRot = rotation;
		}
		else
		{
			st.PrevHeadRot = Quaternion.Identity;
		}
		// Weather is already gated per actor. Gusts scale actual flow, so
		// an idle actor in a sheltered room never receives an ambient force.
		Vector3 localFlow = Vector3.TransformNormal(st.WindWorld * num, result);
		float phase = simT * 2.45f + vector.X * .014f + vector.Z * .021f;
		float gust = 1f + .31f * MathF.Sin(phase) + .17f * MathF.Sin(phase * 2.37f);
		Vector3 vector13 = localFlow * (4.2f * gust);
		Vector3 windAcceleration = localFlow * (1.6f * gust);
		// Cap pressure in storms. The response at reference wind is a
		// fraction of gravity. Never normalize a zero weather vector.
		float pressure = (anime ? 93f : 56f) / (1f + .37f * st.EffectiveWind);
		Vector3 breeze = localFlow * (pressure * gust);
		float freeDamping = MathF.Exp(-(anime ? 2.8f : 4.35f) * num18);
		float slide = MathF.Exp(-(anime ? 6f : 10f) * num18);
		float num36 = MathF.Exp(-7.5f * num18);
		float cohesion = 1f - MathF.Pow(st.IsBeard ? .9f : (anime ? .963f : .945f), 60f * num16);
		Span<Vector3> span2 = stackalloc Vector3[14];
		Span<bool> span3 = stackalloc bool[14];
		Span<float> span4 = stackalloc float[14];
		Span<Vector3> span5 = stackalloc Vector3[14];
		bool isBalding = !st.IsBeard && st.Style == ShaderHairStyle.MaleBalding;
		bool isReceding = !st.IsBeard && st.Style == ShaderHairStyle.MaleReceding;
		for (int num37 = 0; num37 < num17; num37++)
		{
			for (int num38 = 0; num38 < 320; num38++)
			{
				GuideRoot guideRoot = st.IsBeard ? BeardGroom.RootsFor(st.IsFemale)[num38] : activeRoots[num38];
				if (st.IsBeard && guideRoot.Zone == 0) continue;
				int num39 = num38 * 14;
				float num40 = st.SegLen[num38];
				float jawW = st.IsBeard ? st.JawWeight[num38] : 0f;
				bool num41 = !st.IsBeard && !isBalding && !isReceding && guideRoot.Zone == 2;
				bool flag7 = !st.IsBeard && !isBalding && guideRoot.Zone == 1;
				bool flag8 = !st.IsBeard && tieMode == 3 && guideRoot.Pos.Y >= 18.42f;
				bool flag9 = !st.IsBeard && (tieMode == 1 || tieMode == 2 || tieMode == 4 || tieMode == 6);
				bool flag10 = openFringe;
				bool flag11 = !st.IsBeard && num41 && !flag10 && shaderBangStyle != ShaderBangStyle.SweptBack;
				bool flag12 = !st.IsBeard && flag7 && !flag10 && (!flag9 || (tieMode != 6 && guideRoot.Pos.Z >= 0.12f && guideRoot.Pos.Z <= 0.34f && guideRoot.Pos.Y <= 18.3f && guideRoot.Rand < 0.55f));
				bool flag13 = !st.IsBeard && !flag11 && !flag12 && (flag9 || flag8);
				// Short cuts and bangs need less travel. Neighboring locks have
				// similar exposure while loose ends lag behind head rotation.
				float freedom = st.IsBeard ? 0f : Math.Clamp((num40 * 13f - .9f) / 3.8f, 0f, 1f);
				if (flag11 || flag12) freedom *= .35f;
				float exposure = .9f + .2f * guideRoot.Rand;
				Vector3 flow = Vector3.Lerp(windAcceleration, breeze * exposure, freedom);
				float response = (anime ? 1.7f : 1f) * sway;
				float num42 = skullCen.X + part;
				Vector3 rootTarget = (st.IsBeard && jawW > 0.001f) ? Vector3.Lerp(st.RestLocal[num39], Vector3.Transform(st.RestLocal[num39], jawToHead), jawW) : st.RestLocal[num39];
				st.LocalPos[num39] = rootTarget;
				st.LocalVel[num39] = Vector3.Zero;
				st.LocalAcc[num39] = Vector3.Zero;
				for (int num43 = 1; num43 < 14; num43++)
				{
					int num44 = num39 + num43;
					if (flag13 && num43 <= 3)
					{
						st.LocalPos[num44] = st.RestLocal[num44];
						st.LocalVel[num44] = Vector3.Zero;
						st.LocalAcc[num44] = Vector3.Zero;
						span2[num43] = st.RestLocal[num44];
						continue;
					}
					Vector3 vector14 = st.LocalPos[num44];
					span2[num43] = vector14;
					float num45 = (float)num43 / 13f;
					ref readonly var profile = ref Profile[num43];
					float num47 = (flag11 ? (0.4f * num45) : (flag12 ? (0.38f * num45) : (0.14f + 0.86f * num45)));
					float num48 = (flag11 ? (0.34f * num45) : (flag12 ? (0.42f * num45) : profile.Drag));
					float num49 = (flag11 ? (0.3f * (1f - 0.65f * num45) * num28) : (flag12 ? (0.38f * profile.SideHold * num28) : (0.4f * profile.Hold * num28)));
					float num50 = num21 * (1f - num49);
					if (num2 > 0.1f && st.InContact[num44] != 0 && MathF.Abs(Vector3.Dot(st.LocalVel[num44], vector7)) < 3f)
					{
						num50 *= 0.55f;
					}
					Vector3 vector15 = st.LocalVel[num44] - vector13;
					float num51 = vector15.Length();
					float num52 = (0.55f + 0.012f * num51) * num48;
					Vector3 vector16 = -vector15 * num52;
					float num53 = vector16.LengthSquared();
					if (num53 > 3600f)
					{
						vector16 *= 60f / MathF.Sqrt(num53);
					}
					float num54 = (flag11 ? 0.3f : (flag12 ? 0.45f : 0.7f)) * profile.Run;
					float num55 = (flag11 ? 0.3f : 0.55f) * profile.Rise;
					Vector3 vector17 = Vector3.Zero;
					if (vector11.LengthSquared() > 1E-06f)
					{
						vector17 = -Vector3.Cross(vector11, vector14 - skullCen) * 1.4f;
						float num56 = vector17.LengthSquared();
						if (num56 > 484f)
						{
							vector17 *= 22f / MathF.Sqrt(num56);
						}
						vector17 *= (flag11 ? 0.25f : 0.65f) * profile.Turn;
					}
					float loose = freedom * num45 * num45;
					Vector3 movement = vector8 * num54 + vector10 * num55 + vector17;
					if (!st.IsBeard)
					{
						// In head space an upward step accelerates loose hair downward.
						Vector3 lift = vector7 * Math.Clamp(value2, -75f, 75f);
						movement += (lift - vector10) * (num55 * freedom);
						movement += (inertia * 1.45f + vector17 * 2f) * loose;
						if (num2 > .35f) movement += vector8 * (1.55f * loose);
						movement *= sway + (response - sway) * freedom;
					}
					Vector3 vector19 = vector7 * num50 + movement + vector16 + flow * num47;
					Vector3 vector20 = st.LocalAcc[num44];
					Vector3 vector21 = vector19 * (20f / 33f) + vector20 * 0.39393938f;
					Vector3 vector22 = vector14 + st.LocalVel[num44] * num18 + (vector20 * 0.13269052f + vector21 * 0.36730948f) * num19;
					st.LocalAcc[num44] = vector21;
					Vector3 vector23 = vector22 - vector14;
					float num57 = vector23.LengthSquared();
					if (num57 > 0.115600005f)
					{
						vector22 = vector14 + vector23 * (0.34f / MathF.Sqrt(num57));
					}
					float num58 = 0f;
					if (st.IsBeard)
					{
						num58 = (num43 <= 5)
							? (54f * (1f - (float)num43 / 6.5f) * (0.75f + 0.25f * num28))
							: 10f;
					}
					else if (flag11)
					{
						num58 = ((num43 <= 4) ? (26f * (1f - (float)num43 / 5f)) : 3.5f);
					}
					else if (flag12)
					{
						num58 = ((!flag9) ? ((num43 <= 4) ? (21f * (1f - (float)num43 / 5f) * (0.45f + 0.55f * num28)) : 0f) : ((num43 <= 5) ? (26f * (1f - (float)num43 / 6f)) : 6f));
					}
					else if (flag13 && num43 <= 6)
					{
						num58 = num43 switch
						{
							5 => 16f, 
							4 => 44f, 
							_ => 5f, 
						};
					}
					else if (flag10 && guideRoot.Pos.Z > 0.3f && num43 <= 4)
					{
						num58 = num43 switch
						{
							2 => 32f, 
							1 => 55f, 
							_ => 18f * (1f - (float)(num43 - 2) / 3f) * num27, 
						};
					}
					else if (!flag13 && guideRoot.Zone == 3)
					{
						num58 = ((num43 > 4) ? 3.5f : ((num43 <= 2) ? (30f * (1f - (float)num43 / 5f)) : (24f * (1f - (float)num43 / 5f) * num27)));
					}
					else if (!flag13 && num43 <= 5)
					{
						num58 = ((num43 <= 2) ? (62f * (1f - (float)num43 / 6f) * (0.72f + 0.28f * num28)) : (42f * MathF.Pow(1f - (float)num43 / 6f, 1.25f) * (0.72f + 0.28f * num28) * num27));
					}
					num58 *= shapeRetention * (1f - loose * (anime ? .8f : .45f));
					if (num58 > 0.05f)
					{
						float num59 = 1f - MathF.Exp((0f - num58) * num18);
						Vector3 restTgt = (st.IsBeard && jawW > 0.001f) ? Vector3.Lerp(st.RestLocal[num44], Vector3.Transform(st.RestLocal[num44], jawToHead), jawW) : st.RestLocal[num44];
						vector22 += (restTgt - vector22) * num59;
					}
					st.LocalPos[num44] = vector22;
				}
				int num60 = ((!flag13) ? 1 : 4);
				span3.Clear();
				span5.Clear();
				for (int num61 = num60; num61 < 14; num61++)
				{
					span4[num61] = float.PositiveInfinity;
				}
				for (int num62 = 0; num62 < 2; num62++)
				{
					for (int num63 = num60; num63 < 14; num63++)
					{
						int num64 = num39 + num63 - 1;
						int num65 = num39 + num63;
						Vector3 vector24 = st.LocalPos[num65] - st.LocalPos[num64];
						float num66 = vector24.Length();
						Vector3 lp2 = ((num66 > 1E-05f) ? (st.LocalPos[num64] + vector24 * (num40 / num66)) : (st.LocalPos[num64] + vector7 * num40));
						lp2 = CollideSkullLocal(st.IsFemale, lp2, 0.026f, !flag13, out var hit2, out var nL, out var signedDist);
						float num67 = signedDist - 0.026f;
						if (hit2)
						{
							span3[num63] = true;
							num67 = 0f;
						}
						if (num62 == 1 && num67 < span4[num63])
						{
							span4[num63] = num67;
							span5[num63] = nL;
						}
						if (num62 == 1)
						{
							if (flag13 && num63 >= 4 && lp2.Z > 0.25f && lp2.Y > 16.85f && lp2.Y < 18.85f)
							{
								lp2.Z = 0.25f;
								span3[num63] = true;
							}
							if (flag10 && guideRoot.Pos.Z > .10f && num63 >= 2 && num2 > .35f)
							{
								Vector3 guided = ClearFringe(lp2, guideRoot, st.IsFemale, part, num42);
								if (guided.X != lp2.X) span3[num63] = true;
								lp2 = guided;
							}
							if (flag6 && (num63 >= 2 || flag13))
							{
								lp2 = CollideCapsulesLocal(lp2, span, 0.028f, vector5, capBndR, out var hit3, out var lastNormal, out var minBarrierH);
								if (num63 >= 2)
								{
									Vector3 segMid = 0.5f * (st.LocalPos[num64] + lp2);
									Vector3 midOut = CollideCapsulesLocal(segMid, span, 0.028f, vector5, capBndR, out var midHit, out var midN, out var midH);
									if (midHit)
									{
										lp2 += (midOut - segMid) * 1.02f;
										lp2 = CollideCapsulesLocal(lp2, span, 0.028f, vector5, capBndR, out var hit3b, out var lastNormalB, out var minBarrierHB);
										hit3 = true;
										if (hit3b)
										{
											lastNormal = lastNormalB;
										}
										minBarrierH = MathF.Min(minBarrierH, minBarrierHB);
									}
									else if (midH < minBarrierH)
									{
										minBarrierH = midH;
										lastNormal = midN;
									}
								}
								if (hit3)
								{
									span3[num63] = true;
								}
								if (minBarrierH < span4[num63])
								{
									span4[num63] = minBarrierH;
									span5[num63] = lastNormal;
								}
							}
						}
						st.LocalPos[num65] = lp2;
					}
					if (num62 == 0)
					{
						int num70 = (flag13 ? (num60 + 2) : (num60 + 1));
						float amount2 = (flag13 ? 0.08f : 0.14f);
						for (int num71 = num70; num71 < 13; num71++)
						{
							int num72 = num39 + num71;
							st.LocalPos[num72] = Vector3.Lerp(st.LocalPos[num72], 0.5f * (st.LocalPos[num72 - 1] + st.LocalPos[num72 + 1]), amount2);
						}
					}
				}
				for (int num73 = num60; num73 < 14; num73++)
				{
					int num74 = num39 + num73;
					float mobility = freedom * Math.Clamp((num73 - 2) / 6f, 0f, 1f);
					float damping = num36 + mobility * (freeDamping - num36);
					Vector3 vector25 = (st.LocalPos[num74] - span2[num73]) * (num20 * damping);
					float num75 = span4[num73];
					if (num75 < num23 && span5[num73].LengthSquared() > 1E-06f)
					{
						Vector3 vector26 = span5[num73];
						float num76 = -0.35f * MathF.Max(num75, 0f) * num20;
						float num77 = Vector3.Dot(vector25, vector26);
						if (num77 < num76)
						{
							vector25 += vector26 * (num76 - num77);
						}
						if (num75 <= 0.008f)
						{
							vector25 *= .84f + mobility * .16f;
						}
					}
					if (span3[num73])
					{
						// Keep sliding motion but suppress rebound from projection.
						Vector3 normal = span5[num73];
						float glide = normal.LengthSquared() > .5f ? mobility * (slide - .32f) : 0f;
						vector25 = vector25 * .32f + (vector25 - normal * Vector3.Dot(vector25, normal)) * glide;
					}
					float num78 = vector25.Length();
					if (num78 > num22)
					{
						vector25 *= num22 / num78;
					}
					st.LocalVel[num74] = vector25;
					st.InContact[num74] = (byte)((span3[num73] || num75 <= 0.015f) ? 1 : 0);
				}
			}
		}
		if (camDist <= 95f)
		{
			Array.Copy(st.LocalPos, CohesionScratch, 4480);
			for (int num79 = 0; num79 < 320; num79++)
			{
				GuideRoot guideRoot2 = st.IsBeard ? BeardGroom.RootsFor(st.IsFemale)[num79] : activeRoots[num79];
				if (st.IsBeard && guideRoot2.Zone == 0) continue;
				bool num80 = !st.IsBeard && !isBalding && !isReceding && guideRoot2.Zone == 2;
				bool flag14 = !st.IsBeard && !isBalding && guideRoot2.Zone == 1;
				bool flag15 = !st.IsBeard && tieMode == 3 && guideRoot2.Pos.Y >= 18.42f;
				bool flag16 = !st.IsBeard && (tieMode == 1 || tieMode == 2 || tieMode == 4 || tieMode == 6);
				bool flag17 = openFringe;
				bool num81 = !st.IsBeard && num80 && !flag17 && shaderBangStyle != ShaderBangStyle.SweptBack;
				bool flag18 = !st.IsBeard && flag14 && !flag17 && (!flag16 || (tieMode != 6 && guideRoot2.Pos.Z >= 0.12f && guideRoot2.Pos.Z <= 0.34f && guideRoot2.Pos.Y <= 18.3f && guideRoot2.Rand < 0.55f));
				bool flag19 = !st.IsBeard && !num81 && !flag18 && (flag16 || flag15);
				int num82 = st.Neighbor1[num79];
				int num83 = st.Neighbor2[num79];
				bool flag20 = num82 != num79 && MathF.Abs(st.SegLen[num82] - st.SegLen[num79]) < 0.25f;
				bool flag21 = num83 != num79 && num83 != num82 && MathF.Abs(st.SegLen[num83] - st.SegLen[num79]) < 0.25f;
				if (!flag20 && !flag21)
				{
					continue;
				}
				int num84 = num79 * 14;
				int num85 = num82 * 14;
				int num86 = num83 * 14;
				for (int num87 = (flag19 ? 5 : 2); num87 < 14; num87++)
				{
					Vector3 value3 = CohesionScratch[num84 + num87];
					Vector3 zero2 = Vector3.Zero;
					int num88 = 0;
					if (flag20)
					{
						Vector3 vector27 = CohesionScratch[num85 + num87];
						if (Vector3.DistanceSquared(value3, vector27) < 2.25f)
						{
							// Converge to nearby motion without collapsing the groom into a single line.
							if (!st.IsBeard && !flag19)
								vector27.X += Math.Clamp(st.RestLocal[num84+num87].X - st.RestLocal[num85+num87].X,-.35f,.35f) * .72f;
							zero2 += vector27;
							num88++;
						}
					}
					if (flag21)
					{
						Vector3 vector28 = CohesionScratch[num86 + num87];
						if (Vector3.DistanceSquared(value3, vector28) < 2.25f)
						{
							if (!st.IsBeard && !flag19)
								vector28.X += Math.Clamp(st.RestLocal[num84+num87].X - st.RestLocal[num86+num87].X,-.35f,.35f) * .72f;
							zero2 += vector28;
							num88++;
						}
					}
					if (num88 > 0)
					{
						st.LocalPos[num84 + num87] = Vector3.Lerp(value3, zero2 / num88, cohesion * ((float)num87 / 13f));
					}
				}
				float num89 = st.SegLen[num79];
				for (int num90 = ((!flag19) ? 1 : 4); num90 < 14; num90++)
				{
					int num91 = num84 + num90 - 1;
					int num92 = num84 + num90;
					Vector3 vector29 = st.LocalPos[num92] - st.LocalPos[num91];
					float num93 = vector29.Length();
					Vector3 lp3 = ((num93 > 1E-05f) ? (st.LocalPos[num91] + vector29 * (num89 / num93)) : (st.LocalPos[num91] + vector7 * num89));
					lp3 = CollideSkullLocal(st.IsFemale, lp3, 0.026f, !flag19, out hit, out translation, out sideLen);
					if (num90 >= 2 || flag19)
					{
						lp3 = CollideCapsulesLocal(lp3, span, 0.028f, vector5, capBndR, out _, out _, out _);
					}
					if (flag17 && guideRoot2.Pos.Z > .10f && num90 >= 2 && num2 > .35f)
						lp3 = ClearFringe(lp3, guideRoot2, st.IsFemale, part, skullCen.X + part);
					// Shoulder projection can return a point to the throat. Give
					// the neck final priority, including the first free node.
					if (wrapped && span.Length>0 && Vector3.DistanceSquared(lp3,span[^1].Centre)<span[^1].BoundSquared)
						lp3 = CollideCapsulesLocal(lp3,span.Slice(span.Length-1,1),.028f,vector5,capBndR,out _,out _,out _);
					if (st.IsFemale && !st.IsBeard && span.Length>0 && st.Capsules[2].LiveRadius>.001f &&
						Vector3.DistanceSquared(lp3,span[0].Centre) < span[0].BoundSquared)
						lp3 = CollideCapsulesLocal(lp3,span.Slice(0,1),.028f,vector5,capBndR,out _,out _,out _);
					st.LocalPos[num92] = lp3;
				}
			}
		}
		for (int num94 = 0; num94 < 4480; num94++)
		{
			st.Pos[num94] = Vector3.Transform(st.LocalPos[num94], headToWorld);
		}
		st.PrevHeadWorld = headToWorld;
		st.LastHeadWorld = vector;
		st.LastInvHeadWorld = result;
		for (int num95 = 0; num95 < 16; num95++)
		{
			st.PrevCapA[num95] = st.Capsules[num95].AWorld;
			st.PrevCapB[num95] = st.Capsules[num95].BWorld;
		}
		st.HasPrevCapsules = true;
	}

	public static void PrepareForGpuSolver(CharacterStrandState st, SkeletonRig rig, ReadOnlySpan<Matrix4x4> bones, int boneCount, in Matrix4x4 charWorld, int headBone, float dt, float lengthMul, float clothPad)
	{
		if (headBone < 0 || headBone >= boneCount)
			return;
		if (!st.CapsulesBound || MathF.Abs(st.ClothPad - clothPad) > 0.02f)
			BindCapsules(st, rig, headBone, clothPad);

		Matrix4x4 rawHead = bones[headBone] * charWorld;
		Matrix4x4 headToWorld = (st.HeadWorld = ApplyHeadFrameAdjust(in rawHead, st.IsFemale, st.IsBeard));
		int jawBone = st.JawBone;
		Matrix4x4 rawJaw = (jawBone >= 0 && jawBone < boneCount) ? (bones[jawBone] * charWorld) : rawHead;
		st.JawWorld = ApplyHeadFrameAdjust(in rawJaw, st.IsFemale, st.IsBeard);
		if (!Matrix4x4.Invert(headToWorld, out var invHead))
			invHead = Matrix4x4.Identity;
		st.InvHeadWorld = invHead;

		float ws = new Vector3(rawHead.M11, rawHead.M12, rawHead.M13).Length();
		if (!float.IsFinite(ws) || ws < 0.01f)
			ws = 1f;
		st.WorldScale = ws;
		st.LastHeadUp = headToWorld.M22 / ws;

		Vector3 skullWorld = Vector3.Transform(SkullCenterFor(st.IsFemale), headToWorld);
		float safeDt = (float.IsFinite(dt) && dt > 0f) ? dt : 0f;
		float jumpLim = MathF.Max(45f, 260f * MathF.Min(MathF.Max(safeDt, 0.016f), 0.65f)) * ws;
		Vector3 headDelta = st.Initialized ? (skullWorld - st.LastHeadWorld) : Vector3.Zero;
		bool isInit = !st.Initialized;
		bool badDt = !float.IsFinite(dt) || dt < 0f || dt > 5f;
		bool jumped = !isInit && headDelta.LengthSquared() > jumpLim * jumpLim;

		for (int i = 0; i < 16; i++)
		{
			ref CapsuleDef c = ref st.Capsules[i];
			int ba = (c.BoneA >= 0 && c.BoneA < boneCount) ? c.BoneA : headBone;
			int bb = (c.BoneB >= 0 && c.BoneB < boneCount) ? c.BoneB : ba;
			Matrix4x4 ma = bones[ba] * charWorld;
			Matrix4x4 mb = (ba == bb) ? ma : (bones[bb] * charWorld);
			c.AWorld = Vector3.Transform(c.ALocal, ma);
			c.BWorld = Vector3.Transform(c.BLocal, mb);
			float sxA = MathF.Sqrt(ma.M11 * ma.M11 + ma.M12 * ma.M12 + ma.M13 * ma.M13);
			float szA = MathF.Sqrt(ma.M31 * ma.M31 + ma.M32 * ma.M32 + ma.M33 * ma.M33);
			float sxB = MathF.Sqrt(mb.M11 * mb.M11 + mb.M12 * mb.M12 + mb.M13 * mb.M13);
			float szB = MathF.Sqrt(mb.M31 * mb.M31 + mb.M32 * mb.M32 + mb.M33 * mb.M33);
			float sA = MathF.Sqrt(MathF.Max(sxA * szA, 0.0001f));
			float sB = MathF.Sqrt(MathF.Max(sxB * szB, 0.0001f));
			float maxRel = (i == 2 || i == 8 || i == 9 || i == 14 || i == 15) ? 1.15f : 1.38f;
			float relScale = Math.Clamp(0.5f * (sA + sB) / MathF.Max(ws, 0.01f), 0.92f, maxRel);
			c.LiveRadius = (c.Radius > 0.001f) ? (c.Radius * relScale) : 0f;
		}

		if (isInit || badDt || jumped)
		{
			if (st.IsBeard)
			{
				BeardGroom.BuildRestBeardGroom(st, in headToWorld, lengthMul, resetLive: true);
			}
			else
			{
				BuildRestGroom(st, in headToWorld, lengthMul, resetLive: true);
			}
			st.Initialized = true;
			st.TeleportCount++;
			st.LastTpReason = isInit ? "init" : (badDt ? "dt" : "jump");
		}
		else
		{
			st.LastTpReason = "none";
		}

		st.LastDt = safeDt;
		st.PrevHeadWorld = headToWorld;
		st.LastHeadWorld = skullWorld;
		st.LastInvHeadWorld = invHead;
	}
}
