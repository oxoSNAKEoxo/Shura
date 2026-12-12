namespace Shura;

internal static partial class TechniqueDefinitions
{
	/// <summary>StartHealing règle le début du canal. TickHealing règle sa cadence, les PV rendus et leur affichage.</summary>
	[SkipHotload]
	internal static readonly TechniqueDefinition ChannelHeal = new(
		Name: "Soin canalisé",
		Effect: "Récupère progressivement des PV",
		Trigger: "Tant que le lanceur reste immobile",
		Cooldown: 6f,
		Execute: CastChannelHeal );

	private static bool CastChannelHeal( TechniqueCast cast ) =>
		cast.Actions?.StartHealing() == true;
}

public sealed partial class TechniqueActions
{
	private TimeUntil _healUntil, _nextHeal;

	internal bool StartHealing()
	{
		_channelOrigin = WorldPosition;
		_healUntil = 2.4f;
		_nextHeal = 0.34f;
		Report( "Soin en cours", CombatFeedbackKind.Heal );
		return true;
	}

	private void TickHealing( bool moved )
	{
		if ( moved )
			_healUntil = 0f;
		if ( _healUntil > 0f && _nextHeal <= 0f )
		{
			_nextHeal = 0.45f;
			var restored = Health.Heal( 6 );
			if ( restored > 0 )
				Report( $"+{restored} PV", CombatFeedbackKind.Heal );
		}
	}
}
