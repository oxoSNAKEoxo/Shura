namespace Shura;

internal static partial class TechniqueDefinitions
{

	[SkipHotload]
	private static readonly FieldProfile InterruptLink = new( FieldKind.Marker, Lifetime: 0.26f )
	{
		Appearance = new( Tint: new Color( 0.55f, 0.92f, 1f ) ) { Width = 2f }
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition Interrupt = new(
		Name: "Interruption",
		Effect: "Coupe une attaque en préparation",
		Trigger: "Si la cible prépare une attaque interruptible",
		Cooldown: 1.7f,
		Execute: CastInterrupt );

	private static bool CastInterrupt( TechniqueCast cast )
	{
		var trace = cast.Aim( range: 600f );
		var target = TechniqueCast.FindPlayer( trace );
		if ( !target.IsValid() || target.Components.Get<CombatHealth>()?.IsKnockedOut != false )
			return false;

		if ( target.Components.Get<TechniqueCaster>()?.InterruptPreparation() != true )
			cast.Caster.ShowFeedback( "Aucune action à interrompre" );
		cast.DrawLink( cast.Origin, trace.EndPosition, InterruptLink );
		return true;
	}
}
