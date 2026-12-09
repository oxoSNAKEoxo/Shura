namespace Shura;

public static class TechniqueDebug
{
	[ConVar( "shura_debug_techniques", Help = "Affiche les tracés de diagnostic des techniques sur ce client." )]
	public static bool DrawTraces { get; set; }

	[ConVar( "shura_debug_audio", Help = "Affiche les sons actifs et les sources audio dans Multiplayer Practice." )]
	public static bool ShowAudio { get; set; } = true;

	internal static void ToggleTraces() => DrawTraces = !DrawTraces;
	internal static void ToggleAudio() => ShowAudio = !ShowAudio;
}
