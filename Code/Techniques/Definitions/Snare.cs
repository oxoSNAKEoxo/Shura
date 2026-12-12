namespace Shura;

internal static partial class TechniqueDefinitions
{

	[SkipHotload]
	private static readonly FieldProfile SnareLink = new( FieldKind.Marker, Lifetime: 0.26f )
	{
		Appearance = new( Tint: new Color( 0.55f, 0.92f, 1f ) ) { Width = 2f }
	};

	private const float SlowMultiplier = 0.55f;

	[SkipHotload]
	private static readonly StatusApplication SnareSlow = new( Status: CombatStatus.Slow, Duration: 2f ) { Multiplier = SlowMultiplier, Feedback = "Ralenti" };
	[SkipHotload]
	private static readonly StatusApplication SnareRoot = new( Status: CombatStatus.Root, Duration: 0.75f ) { Feedback = "Immobilisé" };

	[SkipHotload]
	internal static readonly TechniqueDefinition Snare = new(
		Name: "Entrave",
		Effect: "Ralentissement · maintenir Alt pour immobiliser",
		Trigger: "À la commande",
		Cooldown: 2.2f,
		Execute: CastSnare );

	private static bool CastSnare( TechniqueCast cast )
	{
		var trace = cast.Aim( range: 600f );
		var target = TechniqueCast.FindPlayer( trace );
		if ( !target.IsValid() || target.Components.Get<CombatHealth>()?.IsKnockedOut != false )
			return false;

		target.Components.Get<CombatStatusEffects>().Grant( cast.Alternate ? SnareRoot : SnareSlow );
		cast.DrawLink( cast.Origin, trace.EndPosition, SnareLink );
		return true;
	}
}
