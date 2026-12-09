namespace Shura;

public partial class FireAuraEffect
{
	// Tables from the active data interfaces in NS_AuraFX_Fire.T3D.
	private static readonly float[] RadiusLut =
	[
		0.000000f, 0.146322f, 0.283311f, 0.405707f, 0.508245f, 0.585662f, 0.633967f, 0.671825f,
		0.707109f, 0.739902f, 0.770286f, 0.798345f, 0.824161f, 0.847818f, 0.869398f, 0.888985f,
		0.906662f, 0.922512f, 0.936617f, 0.949061f, 0.959927f, 0.969297f, 0.977256f, 0.983885f,
		0.989268f, 0.993488f, 0.996628f, 0.998771f, 1.000000f,
	];
}
