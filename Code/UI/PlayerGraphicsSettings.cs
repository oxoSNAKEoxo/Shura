namespace Shura;

internal static class PlayerGraphicsSettings
{
	private const string FilePath = "shura-graphics-settings.json";

	private sealed record Preferences( bool NativeTaaEnabled = false, bool GuidanceAcknowledged = false );

	private static Preferences _current;
	private static Preferences Current => _current ??= Load();

	internal static bool NativeTaaEnabled => Current.NativeTaaEnabled;
	internal static bool GuidanceAcknowledged => Current.GuidanceAcknowledged;

	internal static bool SetNativeTaa( bool enabled ) => Save( Current with { NativeTaaEnabled = enabled } );
	internal static bool AcknowledgeGuidance() => Save( Current with { GuidanceAcknowledged = true } );
	internal static bool ResetGuidance() => Save( Current with { GuidanceAcknowledged = false } );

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
