using System.Numerics;
using System.Runtime.InteropServices;

namespace KlsShaderHair;

[StructLayout(LayoutKind.Sequential, Pack = 16)]
internal struct HairUniformBlock
{
	public Matrix4x4 ViewProjection;

	public Matrix4x4 HeadWorld;

	public Matrix4x4 InvHeadWorld;

	public Vector4 EyeAndTime;

	public Vector4 LightDirAndSpec;

	public Vector4 BaseColorAndWidth;

	public Vector4 SheenColorAndWave;

	public Vector4 HeadCapAAndRadius;

	public Vector4 HeadCapBAndClump;

	public Vector4 FogColorAndDist;

	public Vector4 CountsAndWind;

	public unsafe fixed float CapA[64];

	public unsafe fixed float CapB[64];
}
