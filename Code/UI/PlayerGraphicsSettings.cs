using System;

namespace Shura;

internal static class PlayerGraphicsSettings
{
	private const string FilePath = "shura-graphics-settings.json";

	internal const int CurrentOnboardingVersion = 2;
	internal const float MinExposureOffset = -0.5f;
	internal const float MaxExposureOffset = 2.0f;
	internal const float DefaultExposureOffset = 0f;

	private sealed record Preferences(
		bool NativeTaaEnabled = false,
		bool GuidanceAcknowledged = false,
		float ExposureOffset = DefaultExposureOffset,
		int OnboardingVersion = 0 );

	private static Preferences _current;
	private static Preferences Current => _current ??= Load();

	internal static bool NativeTaaEnabled => Current.NativeTaaEnabled;
	internal static bool GuidanceAcknowledged => !NeedsOnboarding;
	internal static bool NeedsOnboarding => Current.OnboardingVersion < CurrentOnboardingVersion;
	internal static float ExposureOffset => Math.Clamp( Current.ExposureOffset, MinExposureOffset, MaxExposureOffset );

	internal static bool SetNativeTaa( bool enabled ) => Save( Current with { NativeTaaEnabled = enabled } );

	internal static bool SetExposureOffset( float offset )
	{
		var clamped = Math.Clamp( offset, MinExposureOffset, MaxExposureOffset );
		var snapped = MathF.Round( clamped * 20f ) / 20f;
		return Save( Current with { ExposureOffset = snapped } );
	}

	internal static bool ResetExposureOffset() => SetExposureOffset( DefaultExposureOffset );

	internal static bool AcknowledgeOnboarding() =>
		Save( Current with { GuidanceAcknowledged = true, OnboardingVersion = CurrentOnboardingVersion } );

	internal static bool ResetOnboarding() =>
		Save( Current with { GuidanceAcknowledged = false, OnboardingVersion = 0 } );

	internal static bool AcknowledgeGuidance() => AcknowledgeOnboarding();
	internal static bool ResetGuidance() => ResetOnboarding();

	private static Preferences Load()
	{
		try
		{
			if ( FileSystem.Data.FileExists( FilePath ) )
				return FileSystem.Data.ReadJson<Preferences>( FilePath ) ?? new();
		}
		catch ( System.Exception ex )
		{
			Log.Warning( $"Could not load Shura graphics settings: {ex.Message}" );
		}

		return new();
	}

	private static bool Save( Preferences preferences )
	{
		_current = preferences;
		try
		{
			FileSystem.Data.WriteJson( FilePath, preferences );
			return true;
		}
		catch ( System.Exception ex )
		{
			Log.Warning( $"Could not save Shura graphics settings: {ex.Message}" );
			return false;
		}
	}
}
