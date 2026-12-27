using System.Numerics;

namespace KlsShaderHair;

internal struct CapsuleDef
{
	public int BoneA;

	public int BoneB;

	public Vector3 ALocal;

	public Vector3 BLocal;

	public Vector3 AWorld;

	public Vector3 BWorld;

	public float Radius;

	public float LiveRadius;

	public bool IsHead;
}
