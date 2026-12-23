using System;

namespace Shura;

internal static class BrightnessCalibration
{
	[ConVar( "shura_brightness_override" )]
	public static bool OverrideEnabled { get; set; } = true;

	internal const float DeepShadowLinear = 0.0012f;
	internal const float TargetShadowLinear = 0.0045f;
	internal const float ClearShadowLinear = 0.018f;

	/// <summary>
	/// Evaluates a neutral gray linear input through Borealis's ACES tonemapper and sRGB encoding
	/// (matching pp_uber.shader ToneMapping_Aces + SrgbLinearToGamma) for live UI calibration.
	/// </summary>
	internal static string EvaluateAcesSrgbCss( float baseLinear, float exposureEv )
	{
		var scalar = MathF.Pow( 2f, exposureEv );
		var r = baseLinear * scalar;
		var g = r;
		var b = r;

		// ACES m1 * rgb (from pp_uber.shader ToneMapping_Aces)
		var v0 = 0.59719f * r + 0.07600f * g + 0.02840f * b;
		var v1 = 0.35458f * r + 0.90834f * g + 0.13383f * b;
		var v2 = 0.04823f * r + 0.01566f * g + 0.83777f * b;

		var a0 = v0 * (v0 + 0.0245786f) - 0.000090537f;
		var a1 = v1 * (v1 + 0.0245786f) - 0.000090537f;
		var a2 = v2 * (v2 + 0.0245786f) - 0.000090537f;

		var b0 = v0 * (0.983729f * v0 + 0.4329510f) + 0.238081f;
		var b1 = v1 * (0.983729f * v1 + 0.4329510f) + 0.238081f;
		var b2 = v2 * (0.983729f * v2 + 0.4329510f) + 0.238081f;

		var q0 = a0 / b0;
		var q1 = a1 / b1;
		var q2 = a2 / b2;

		// ACES m2 * q
		var outR = Math.Clamp( 1.60475f * q0 - 0.10208f * q1 - 0.00327f * q2, 0f, 1f );
		var outG = Math.Clamp( -0.53108f * q0 + 1.10813f * q1 - 0.07276f * q2, 0f, 1f );
		var outB = Math.Clamp( -0.07367f * q0 - 0.00605f * q1 + 1.07602f * q2, 0f, 1f );

		var srgbR = LinearToSrgbByte( outR );
		var srgbG = LinearToSrgbByte( outG );
		var srgbB = LinearToSrgbByte( outB );

		return $"rgb({srgbR}, {srgbG}, {srgbB})";
	}

	internal static string FormatExposureLabel( float ev )
	{
		var sign = ev >= 0f ? "+" : "";
		return $"{sign}{ev:0.00} EV";
	}

	private static int LinearToSrgbByte( float linear )
	{
		var srgb = linear <= 0.0031308f
			? linear * 12.92f
			: 1.055f * MathF.Pow( linear, 1f / 2.4f ) - 0.055f;
		return Math.Clamp( (int)MathF.Round( srgb * 255f ), 0, 255 );
	}
}
