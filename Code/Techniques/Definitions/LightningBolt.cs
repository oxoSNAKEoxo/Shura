namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly TechniqueDefinition LightningBolt = new(
		Name: "Trait de foudre",
		Effect: "Un éclair relie le lanceur au premier point touché",
		Trigger: "Au lancement, dégâts à la première cible sur la ligne",
		Cooldown: 2f,
		Execute: CastLightningBolt )
	{
		VisualPrefab = "vfx/lightning/spells/lightning-bolt.prefab",
		Audio =
		[
			new( Sound: "audio/techniques/lightning/impact.sound",
				StartOn: TechniqueAudioEvent.Activation,
				Volume: 0.9f,
				Pitch: 1.15f ),
			new( Sound: "audio/techniques/lightning/impact.sound",
				StartOn: TechniqueAudioEvent.Impact,
				Volume: 0.8f,
				Pitch: 0.95f )
		]
	};

	private static bool CastLightningBolt( TechniqueCast cast )
	{
		var start = cast.Origin;
		var trace = cast.Aim( range: 1300f );
		var end = trace.EndPosition;
		var segment = end - start;
		var decoy = TechniqueObject.FindDecoy( cast.Scene, cast.Source, start, end, 0f );
		var along = decoy.IsValid() ? Vector3.Dot( decoy.WorldPosition + Vector3.Up * 36f - start, segment ) : -1f;
		var hitDecoy = along > 0f && along <= segment.LengthSquared;
		if ( hitDecoy )
		{
			end = start + segment * (along / segment.LengthSquared);
			decoy.Dissolve();
		}
		else
		{
			TechniqueCast.FindPlayer( trace )?.Components.Get<CombatHealth>()?.TakeDamage( 20, cast.Source, start );
		}

		LightningStrikeVfx.Show( cast.Scene, start, end );
		if ( trace.Hit || hitDecoy )
		{
			var normal = !hitDecoy && trace.Normal.LengthSquared > 0.01f ? trace.Normal : (start - end).Normal;
			ElementalSpellImpact.Emit( cast.Scene, SpellElement.Lightning, SpellImpactKind.Contact, end + normal * 0.8f, normal, spell: TechniqueId.LightningBolt );
		}
		return true;
	}
}
