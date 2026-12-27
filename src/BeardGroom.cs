using System;
using System.Numerics;
using Meitou.Data.Characters;

namespace KlsShaderHair;

internal static class BeardGroom
{
	public static readonly GuideRoot[] Roots;
	public static readonly float[] RootJawWeight;
	public static readonly GuideRoot[] FemaleRoots;
	public static readonly float[] FemaleRootJawWeight;

	public static GuideRoot[] RootsFor(bool isFemale) => isFemale ? FemaleRoots : Roots;

	static BeardGroom()
	{
		BuildRoots(isFemale: false, out Roots, out RootJawWeight);
		BuildRoots(isFemale: true, out FemaleRoots, out FemaleRootJawWeight);
	}

	private static float SampleSdf(bool isFemale, Vector3 p, out Vector3 n)
		=> isFemale ? HeadSdfTable.SampleWithNormal(p, out n) : MaleHeadSdfTable.SampleWithNormal(p, out n);

	private static Vector3 ProjectSdf(bool isFemale, Vector3 p, float clear, int iters)
		=> isFemale ? HeadSdfTable.ProjectToClearance(p, clear, iters) : MaleHeadSdfTable.ProjectToClearance(p, clear, iters);

	private static void PushOutSdf(bool isFemale, ref Vector3 p, float clear, out Vector3 n)
	{
		if (isFemale) HeadSdfTable.PushOut(ref p, clear, out n);
		else MaleHeadSdfTable.PushOut(ref p, clear, out n);
	}

	private static float FindFemaleSurfaceZ(float x, float y, float zMin, float zMax, float clearance)
	{
		float lo = zMin;
		float hi = zMax;
		// Only bisect if the front bound is outside the SDF; otherwise fall back safely.
		if (HeadSdfTable.Sample(new Vector3(x, y, hi)) <= clearance)
			return hi;
		for (int iter = 0; iter < 12; iter++)
		{
			float mid = 0.5f * (lo + hi);
			if (HeadSdfTable.Sample(new Vector3(x, y, mid)) >= clearance)
				hi = mid;
			else
				lo = mid;
		}
		return hi;
	}

	private static float Smoothstep(float e0, float e1, float x)
	{
		float t = Math.Clamp((x - e0) / MathF.Max(e1 - e0, 1e-5f), 0f, 1f);
		return t * t * (3f - 2f * t);
	}

	private static float Hash(int a, int b)
	{
		uint h = (uint)(a * 374761393 + b * 668265263 + 1442695041);
		h = (h ^ (h >> 13)) * 1274126177u;
		h ^= h >> 16;
		return (h & 0x00FFFFFFu) / 16777215f;
	}

	private static void BuildRoots(bool isFemale, out GuideRoot[] roots, out float[] jawW)
	{
		// Anatomical human_male.mesh / human_female.mesh facial hair placement (320 guides matching KlsShaderHair buffer contract):
		//   Male mesh profile: upper lip Y=17.46..17.70 Z_max=+1.31, mouth Y=17.32..17.46, chin Y=16.95..17.32 Z_max=+1.21
		//   Female mesh profile: fuller cheek/chin in +Z (+0.52 at Y=17.0, +0.08 at Y=17.6), centered around cx=-0.035f
		//   Zone 0 (56 guides) : Upper lip mustache + curved corners (JawWeight = 0.0, mouth seam clear!)
		//   Zone 1 (116 guides): Chin + soul patch + full front beard (JawWeight = 1.0, moves rigidly with Bip01 Jaw)
		//   Zone 2 (116 guides): Left/right jawline + lower cheeks + sideburn fade (JawWeight 0.15..0.90)
		//   Zone 3 (32 guides) : Under-chin neck beard fill (JawWeight = 1.0)
		var localRoots = new GuideRoot[320];
		var localJaw = new float[320];
		float cx = isFemale ? -0.035f : -0.045f;
		int idx = 0;

		void AddGuide(Vector3 rawPos, int zone, float jw, float clear, int seedA, int seedB)
		{
			if (idx >= 320) return;
			Vector3 p = ProjectSdf(isFemale, rawPos, clear, 4);
			PushOutSdf(isFemale, ref p, clear, out Vector3 n);
			localRoots[idx] = new GuideRoot(p, n, zone, Hash(seedA, seedB));
			localJaw[idx] = Math.Clamp(jw, 0f, 1f);
			idx++;
		}

		// Zone 0: 2D mustache + mouth-corner strip strictly below nose base and above upper lip (56 guides: 28 per side)
		for (int i = 0; i < 56; i++)
		{
			int sIdx = i / 2; // 0..27 per side (14 cols x 2 rows)
			int col = sIdx / 2;
			int row = sIdx % 2;
			float sideSign = (i % 2 == 0) ? 1f : -1f;
			float u = (col + 0.25f) / 14f;
			float r1 = Hash(i, 11);
			float r2 = Hash(i, 23);
			float v = (row + 0.20f + 0.60f * r2) / 2f;
			float ax = 0.015f + u * 0.43f + (r1 - 0.5f) * 0.018f;
			float x = cx + sideSign * ax;
			float yTop = 17.68f - 0.16f * u * u;
			float yBot = 17.61f - 0.14f * u * u;
			float y = yBot + v * (yTop - yBot);
			float z = (isFemale ? FindFemaleSurfaceZ(x, y, 0.40f, 1.60f, 0.014f) : (1.40f - 0.24f * u * u)) + (r1 - 0.5f) * 0.020f;
			float jw = u > 0.72f ? Smoothstep(0.72f, 1.0f, u) * 0.35f : 0f;
			AddGuide(new Vector3(x, y, z), 0, jw, 0.0125f, i, 101);
		}

		// Zone 1: Dense staggered 29x4 chin + soul patch + mouth-corner join (116 guides)
		for (int i = 0; i < 116; i++)
		{
			int row = i % 4; // 0=bottom chin .. 3=under lower lip
			int col = i / 4; // 0..28
			float r1 = Hash(i, 37);
			float r2 = Hash(i, 53);
			float r3 = Hash(i, 71);
			float stagger = (row % 2 == 1) ? 0.5f : 0f;
			float uX = (col + 0.25f + stagger * 0.5f + (r1 - 0.5f) * 0.35f) / 29f;
			float signedX = Math.Clamp(uX * 2f - 1f, -1f, 1f);
			float dx = signedX * 0.46f;
			float ax = MathF.Abs(dx);
			float x = cx + dx;
			float v = (row + 0.22f + 0.56f * r2) / 4f; // 0=bottom chin, 1=under lower lip
			float soul = 1f - Smoothstep(0.14f, 0.32f, ax);
			float cornerRise = Smoothstep(0.28f, 0.45f, ax);
			float maxY = 17.27f + 0.09f * soul + 0.16f * cornerRise;
			float y = 16.88f + v * (maxY - 16.88f);
			float z = (isFemale ? FindFemaleSurfaceZ(x, y, 0.20f, 1.60f, 0.016f) : (1.28f - 0.36f * (ax / 0.46f) - 0.08f * (1f - v))) + (r3 - 0.5f) * 0.022f;
			AddGuide(new Vector3(x, y, z), 1, 1f, 0.0125f, i, 202);
		}

		// Zone 2: True 2D cheek, jawline, and sideburn grid (116 guides: 58 per side, 15 cols x 4 height bands)
		for (int i = 0; i < 116; i++)
		{
			int sIdx = i / 2; // 0..57 per side
			int col = sIdx / 4; // 0..14
			int row = sIdx % 4; // 0..3
			float sideSign = (i % 2 == 0) ? 1f : -1f;
			float r1 = Hash(i, 89);
			float r2 = Hash(i, 97);
			float uAlong = MathF.Min(1f, (col + 0.35f) / 14.5f);
			float vH = (row + 0.15f + 0.70f * r2) / 4f;
			float xOff = (isFemale ? 0.33f : 0.30f) + 0.44f * MathF.Sin(MathF.Min(uAlong * 1.12f, 1f) * (MathF.PI * 0.5f)) + (r1 - 0.5f) * 0.03f;
			float x = cx + sideSign * xOff;
			float yBot = 16.86f + 0.36f * uAlong;
			float yTop = 17.38f + 0.56f * uAlong;
			float y = yBot + vH * (yTop - yBot);
			float zBase = 1.06f - 0.96f * uAlong - 0.06f * (1f - vH);
			float z = (isFemale ? FindFemaleSurfaceZ(x, y, MathF.Max(-0.80f, zBase - 0.15f), 1.55f, 0.016f) : zBase) + (r1 - 0.5f) * 0.03f;
			float jw = Math.Clamp(0.92f - 0.78f * uAlong - 0.18f * vH, 0.10f, 0.95f);
			AddGuide(new Vector3(x, y, z), 2, jw, 0.0125f, i, 303);
		}

		// Zone 3: Under-chin neck/throat beard fill (32 guides)
		for (int i = 0; i < 32; i++)
		{
			float r1 = Hash(i, 113);
			float r2 = Hash(i, 127);
			float u = (i + 0.5f) / 32f * 2f - 1f;
			float dx = u * 0.42f + (r1 - 0.5f) * 0.03f;
			float x = cx + dx;
			float y = 16.80f + r2 * 0.16f;
			float z = (isFemale ? FindFemaleSurfaceZ(x, y, 0.10f, 1.55f, 0.016f) : (0.56f + (1f - MathF.Abs(u) * 0.45f) * 0.46f)) + (r1 - 0.5f) * 0.03f;
			AddGuide(new Vector3(x, y, z), 3, 1f, 0.0125f, i, 404);
		}
		roots = localRoots;
		jawW = localJaw;
	}

	public static void StyleDefaults(ShaderBeardStyle style, out float waveAmp, out float clumpRad, out float widthMul)
	{
		switch (style)
		{
		case ShaderBeardStyle.ElderSensei:
			waveAmp = 0.016f;
			clumpRad = 0.030f;
			widthMul = 0.64f;
			break;
		case ShaderBeardStyle.FullLong:
			waveAmp = 0.028f;
			clumpRad = 0.038f;
			widthMul = 0.62f;
			break;
		case ShaderBeardStyle.Goatee:
			waveAmp = 0.020f;
			clumpRad = 0.030f;
			widthMul = 0.58f;
			break;
		default: // ShortFull
			waveAmp = 0.020f;
			clumpRad = 0.038f;
			widthMul = 0.68f;
			break;
		}
	}

	// The male face bends sharply away from the lip near each commissure.
	// Fit depth along Z so the coarse head SDF cannot move a root onto the
	// nose or down into the moving lip. X is distance from the facial centre.
	private static float LipDepth(float x, float y)
	{
		float corner = MathF.Max(0f, x - .34f);
		return 1.306f - 1.55f*x*x - 3.4f*corner*corner
			- .031f*Smoothstep(17.61f,17.71f,y)
			- .060f*Smoothstep(.31f,.46f,x)*(1f-Smoothstep(17.32f,17.50f,y));
	}

	private static void BuildMoustache(CharacterStrandState st, int i, float pad)
	{
		// Two staggered rows on each side. Keep the middle nearly vertical,
		// then sweep outward and turn down only beyond the speaking aperture.
		bool isFem = st.IsFemale;
		float cx = isFem ? -0.035f : -0.045f;
		float side = (i & 1) == 0 ? 1f : -1f;
		int row = (i >> 1) & 1;
		float u = ((i >> 2) + .12f + .34f*row) / 13.6f;
		float x0 = (isFem ? .390f : .366f) * u;
		float jitter = (isFem ? FemaleRoots[i].Rand : Roots[i].Rand) - .5f;
		float y0 = 17.655f + .044f*row - .151f*u*u + jitter*.015f;
		float sweep = Smoothstep(.015f,.53f,u);
		float x1 = x0 + .005f + sweep*((isFem ? .132f : .124f) - .077f*Smoothstep(.60f,1f,u)) + .009f*jitter;
		float y1 = 17.573f - .055f*Smoothstep(.035f,.32f,x1)
			- .205f*Smoothstep(.30f,.43f,x1) + .022f*row + .016f*jitter;
		// Trim the outer tips for the shorter styles. The goatee ends
		// above the shaved cheek instead of reaching down beside the jaw.
		float trim = st.BeardStyle switch
		{
			ShaderBeardStyle.Goatee => .105f,
			ShaderBeardStyle.ShortFull => .050f,
			_ => 0f
		};
		y1 += trim * Smoothstep(.30f, .42f, x1);
		float arc = 0f;
		int start = i*14;
		for (int j=0; j<14; j++)
		{
			float t = j/13f;
			float x = float.Lerp(x0,x1,t + .38f*sweep*t*(1f-t));
			float y = float.Lerp(y0,y1,t - .43f*sweep*t*(1f-t));
			float lift = .028f + .012f*row + .014f*MathF.Sin(t*MathF.PI) + .006f*jitter;
			float wx = cx + side * x;
			float padLift = pad * Smoothstep(.24f, .43f, x) * .45f;
			Vector3 point;
			if (isFem)
			{
				float clear = 0.016f + lift * 0.75f + padLift;
				float zSurf = FindFemaleSurfaceZ(wx, y, 0.20f, 1.60f, clear);
				point = new Vector3(wx, y, zSurf);
				HeadSdfTable.PushOut(ref point, clear, out _);
			}
			else
			{
				float z = LipDepth(x, y) + lift + padLift;
				point = new Vector3(wx, y, z);
			}
			st.RestLocal[start+j] = point;
			if (j > 0) arc += Vector3.Distance(point,st.RestLocal[start+j-1]);
		}
		st.SegLen[i] = arc/13f;
		st.JawWeight[i] = 0f;
		// Keep each sampling triangle on one side of the lip, joining the
		// rows at the same column and the next column of the same row.
		st.Neighbor1[i] = i ^ 2;
		st.Neighbor2[i] = i < 52 ? i+4 : i-4;
	}

	public static void BuildRestBeardGroom(CharacterStrandState st, in Matrix4x4 headToWorld, float lengthMul, bool resetLive)
	{
		ShaderBeardStyle style = st.BeardStyle == ShaderBeardStyle.Auto ? ShaderBeardStyle.FullLong : st.BeardStyle;
		bool isFem = st.IsFemale;
		GuideRoot[] activeRoots = isFem ? FemaleRoots : Roots;
		float[] activeJawW = isFem ? FemaleRootJawWeight : RootJawWeight;
		float cx = isFem ? -0.035f : -0.045f;
		float lenScale = Math.Clamp(lengthMul, 0.55f, 1.50f);
		float chinZOff = st.MorphChinZ;
		float cheekPad = MathF.Max(0f, st.MorphCheekPad);
		float collarLift = (st.HasHighCollar || st.ClothPad >= 0.18f) ? 0.14f : 0f;

		for (int i = 0; i < 320; i++)
		{
			GuideRoot root = activeRoots[i];
			if (root.Zone == 0)
			{
				BuildMoustache(st, i, cheekPad);
				continue;
			}
			st.JawWeight[i] = activeJawW[i];
			float dx = root.Pos.X - cx;
			float ax = MathF.Abs(dx);
			float xNorm = Math.Clamp(ax / 0.55f, 0f, 1f);
			Vector3 rStart = root.Pos;
			if (style == ShaderBeardStyle.ElderSensei && root.Zone == 1 && (i & 3) == 3)
			{
				// Round the chin edge below the lower lip. Fade the jaw
				// movement on the cheek where the moustache meets the beard.
				float corner = Smoothstep(.255f,.412f,ax);
				float top = 17.255f + .069f*(1f-Smoothstep(.06f,.22f,ax)) + .172f*corner;
				rStart.Y = top + .018f*(root.Rand-.5f);
				float minZ = isFem ? FindFemaleSurfaceZ(rStart.X, rStart.Y, 0.30f, 1.60f, 0.022f) : (1.226f - 1.53f * ax * ax);
				rStart.Z = MathF.Max(rStart.Z, minZ);
				rStart = ProjectSdf(isFem, rStart, .022f, 3);
				st.JawWeight[i] = 1f - .64f*corner;
			}
			if (MathF.Abs(chinZOff) > 0.001f && (root.Zone == 1 || root.Zone == 3))
			{
				rStart.Z += chinZOff;
				PushOutSdf(isFem, ref rStart, 0.011f, out _);
			}
			else if (cheekPad > 0.001f && root.Zone == 2)
			{
				rStart = ProjectSdf(isFem, rStart, 0.010f + cheekPad, 2);
			}

			float hNorm = Math.Clamp((root.Pos.Y - 16.92f) / 0.90f, 0f, 1f);
			float backNorm = Math.Clamp((0.95f - root.Pos.Z) / 0.90f, 0f, 1f);
			float jawFull = (1f - 0.74f * Smoothstep(0.22f, 0.90f, hNorm)) * (1f - 0.58f * Smoothstep(0.42f, 0.96f, backNorm));

			float len;
			if (style == ShaderBeardStyle.ElderSensei)
			{
				if (root.Zone == 1 || root.Zone == 3)
				{
					// Deep cascading chest-length rounded-U Sensei beard
					float taper = 1f - 0.34f * xNorm * xNorm;
					len = (1.62f + 0.62f * root.Rand) * taper * lenScale;
				}
				else
				{
					// Layered cheek-to-jaw transition fusing seamlessly with Zone 1 chin length
					len = (1.22f + 0.40f * root.Rand) * jawFull * lenScale;
				}
			}
			else if (style == ShaderBeardStyle.FullLong)
			{
				if (root.Zone == 1 || root.Zone == 3)
				{
					len = (0.56f + 0.24f * root.Rand) * (1f - 0.22f * xNorm * xNorm) * lenScale;
				}
				else
				{
					len = (0.46f + 0.20f * root.Rand) * jawFull * lenScale;
				}
			}
			else if (style == ShaderBeardStyle.Goatee)
			{
				if (root.Zone == 1 || root.Zone == 3)
				{
					len = (ax > 0.30f) ? 0.008f : ((0.30f + 0.18f * root.Rand) * (1f - 0.55f * Smoothstep(0.14f, 0.30f, ax)) * lenScale);
				}
				else
				{
					// Goatee keeps cheeks close-shaven with tiny stubs outside goatee perimeter
					len = (ax > 0.35f || root.Pos.Y > 17.26f) ? 0.008f : ((0.030f + 0.020f * root.Rand) * lenScale);
				}
			}
			else // ShortFull
			{
				if (root.Zone == 1 || root.Zone == 3)
					len = (0.28f + 0.16f * root.Rand) * (1f - 0.18f * xNorm * xNorm) * lenScale;
				else
					len = (0.24f + 0.14f * root.Rand) * jawFull * lenScale;
			}

			float segLen = len / 13f;
			st.SegLen[i] = segLen;
			float organicShift = (root.Rand - 0.5f) * 0.08f;
			float volMul = Math.Clamp(CharacterStrandState.GlobalVolumeMul, 0.3f, 2.0f);
			int bLockId = ((int)MathF.Floor((rStart.X + 2f) * 4.5f) * 73) ^ ((int)MathF.Floor((rStart.Y - 15f) * 4.5f) * 151) ^ ((int)MathF.Floor((rStart.Z + 2f) * 4.5f) * 293);
			float bLockRand = ((uint)(bLockId * 1103515245 + 12345) & 0xFFFFu) / 65535f;
			float bLockPhase = bLockRand * MathF.PI * 2f;
			SampleSdf(isFem, rStart, out Vector3 rootOutN);

			for (int j = 0; j < 14; j++)
			{
				Vector3 lp;
				if (j == 0)
				{
					lp = rStart;
				}
				else
				{
					float t = (float)j / 13f;
					Vector3 prev = st.RestLocal[i * 14 + (j - 1)];
					Vector3 dir;
					if (root.Zone == 1 || root.Zone == 3)
					{
						// Rounded U-shaped chin beard with soft organic drape, outward volume, and macro-lock wave
						float signX = dx >= 0f ? 1f : -1f;
						float pinchAmt = style == ShaderBeardStyle.ElderSensei ? 0.14f : 0.06f;
						float taperX = -signX * pinchAmt * xNorm * t + MathF.Sin(t * 7.2f + bLockPhase) * (0.040f + 0.030f * t) * volMul;
						float puff = (1f - Smoothstep(0.05f, 0.45f, t)) * (style == ShaderBeardStyle.ElderSensei || style == ShaderBeardStyle.FullLong ? 0.045f : 0.030f) * volMul;
						float tipSettle = 1f - Smoothstep(0.42f, 0.88f, t);
						float fwdZ = style == ShaderBeardStyle.ElderSensei
							? ((0.05f + 0.04f * MathF.Sin(t * MathF.PI) + puff + collarLift * 0.40f) * tipSettle - 0.02f * Smoothstep(0.60f, 1.0f, t) + organicShift * 0.25f)
							: ((0.04f * (1f - t) + 0.015f + puff + collarLift * 0.30f) * tipSettle);
						dir = Vector3.Normalize(new Vector3(taperX + organicShift * 0.35f, -0.97f, fwdZ));
					}
					else
					{
						// Cheek & jawline strands lift softly off skin before curving smoothly around jaw
						float signX = dx >= 0f ? 1f : -1f;
						float inX = -signX * (style == ShaderBeardStyle.Goatee ? 0.34f : (0.12f + 0.08f * t)) + MathF.Sin(t * 6.5f + bLockPhase) * 0.03f * volMul;
						float puff = (1f - Smoothstep(0.05f, 0.45f, t)) * (style == ShaderBeardStyle.Goatee ? 0.015f : 0.05f) * volMul;
						float fwdZ = style == ShaderBeardStyle.Goatee ? 0.02f : (0.05f * (1f - t) + 0.02f + collarLift * 0.18f + organicShift * 0.3f);
						Vector3 baseDir = Vector3.Normalize(new Vector3(inX, -0.94f, fwdZ) + rootOutN * puff);
						dir = baseDir;
					}

					lp = prev + dir * segLen;
					float segClear = (style == ShaderBeardStyle.Goatee && root.Zone == 2) ? 0.009f : (j <= 5 ? 0.011f : 0.014f);
					PushOutSdf(isFem, ref lp, segClear + cheekPad * 0.4f, out _);
				}

				st.RestLocal[i * 14 + j] = lp;
			}
		}

		// Link Zone 0 strictly within Zone 0 (so strands never bridge across mouth!),
		// and allow Zones 1/2/3 to link seamlessly across each other across chin & cheeks.
		for (int i = 0; i < 320; i++)
		{
			GuideRoot ri = activeRoots[i];
			if (ri.Zone == 0) continue; // Paired by BuildMoustache.
			float signI = ri.Pos.X >= cx ? 1f : -1f;
			int best1 = i;
			int best2 = i;
			float bestD1 = float.PositiveInfinity;
			float bestD2 = float.PositiveInfinity;
			bool iLive = st.SegLen[i] * 13f >= 0.025f;
			for (int k = 0; k < 320; k++)
			{
				if (k == i) continue;
				bool kLive = st.SegLen[k] * 13f >= 0.025f;
				if (iLive != kLive) continue;
				GuideRoot rk = activeRoots[k];
				if (rk.Zone == 0) continue;
				if ((rk.Pos.X >= cx ? 1f : -1f) != signI && MathF.Abs(ri.Pos.X - cx) > 0.24f) continue;

				float d2 = Vector3.DistanceSquared(style == ShaderBeardStyle.ElderSensei ? st.RestLocal[i*14] : ri.Pos,
					style == ShaderBeardStyle.ElderSensei ? st.RestLocal[k*14] : rk.Pos);
				if (d2 < bestD1)
				{
					bestD2 = bestD1;
					best2 = best1;
					bestD1 = d2;
					best1 = k;
				}
				else if (d2 < bestD2)
				{
					bestD2 = d2;
					best2 = k;
				}
			}
			st.Neighbor1[i] = best1;
			st.Neighbor2[i] = best2;
		}

		if (!resetLive) return;

		for (int i = 0; i < 320; i++)
		{
			int baseIdx = i * 14;
			for (int j = 0; j < 14; j++)
			{
				Vector3 lp = st.RestLocal[baseIdx + j];
				st.LocalPos[baseIdx + j] = lp;
				st.Pos[baseIdx + j] = Vector3.Transform(lp, headToWorld);


				st.LocalVel[baseIdx + j] = Vector3.Zero;
				st.LocalAcc[baseIdx + j] = Vector3.Zero;
				st.InContact[baseIdx + j] = 0;
			}
		}
	}
}
