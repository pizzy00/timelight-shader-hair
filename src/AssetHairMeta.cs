using System.Collections.Generic;
using System.Numerics;
using Meitou.Game.Rendering.Characters;

namespace KlsShaderHair;

internal sealed class AssetHairMeta
{
	public bool Eligible;

	public int MetaVersion;

	public bool ForceBald;

	public bool ForceCleanShaven;

	public float PersonLenMul = 1.0f;

	public int HairlineCode;

	public float PersonPartOffset;

	public float PersonSweepSign = 1.0f;

	public AssetPart HairPart;

	public readonly List<int> HairPartIndices = new List<int>();

	public ShaderHairStyle AutoStyle;

	public Vector3 HairColor;

	public string HairLabel = "";

	public string CharName = "";

	public string RaceName = "";

	public float ClothPad = 0.16f;

	public bool HasHighCollar;
	public bool FittedScarf;

	public float MorphForeheadPad;

	public float MorphCheekPad;

	public float MorphChinZ;

	public bool IsFemale;

	public bool IsNarrator;

	public bool IsChristmasBeard;

	public bool HasChristmasHat;

	public bool HasLeafHair;

	public bool BeardEligible;

	public AssetPart BeardPart;

	public readonly List<int> BeardPartIndices = new List<int>();

	public ShaderBeardStyle AutoBeardStyle;

	public Vector3 BeardColor;

	public string BeardLabel = "";

	public int OrigBeardChannel = 1;
}
