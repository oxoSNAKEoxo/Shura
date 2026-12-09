namespace Shura;

internal static partial class TechniqueDefinitions
{
	internal const float SlowMultiplier = 0.55f;

	[SkipHotload]
	private static readonly StatusApplication SnareSlow = new( Status: CombatStatus.Slow, Duration: 2f ) { Multiplier = SlowMultiplier };
	[SkipHotload]
	private static readonly StatusApplication SnareRoot = new( Status: CombatStatus.Root, Duration: 0.75f );

	[SkipHotload]
	internal static readonly TechniqueDefinition Entrave = new(
		Name: "Entrave",
		Effect: "Ralentissement · maintenir Alt pour immobiliser",
		Trigger: "À la commande",
		Cooldown: 2.2f,
		Execute: CastEntrave );

	private static bool CastEntrave( TechniqueCast cast )
	{
		var trace = cast.Aim( range: 600f );
		var target = TechniqueCast.FindPlayer( trace );
		if ( !target.IsValid() || target.Components.Get<CombatHealth>()?.IsKnockedOut != false )
			return false;

		target.Components.Get<CombatStatusEffects>().Grant( cast.Alternate ? SnareRoot : SnareSlow );
		cast.DrawLink( cast.Origin, trace.EndPosition );
		return true;
	}
}
