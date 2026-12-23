namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly ObjectProfile LightningThrustMarker = new( Kind: TechniqueObjectKind.Charge, Lifetime: 1.25f )
	{
		AttachVisuals = ( marker, actor, forward ) =>
		{
			var effect = marker.Components.Create<LightningThrustVfx>();
			effect.Actor = actor.GameObject;
			effect.Direction = forward;
		}
	};

	[SkipHotload]
	private static readonly ThrustProfile LightningThrustProfile = new(
		Preparation: 0.45f, Distance: 365f, Speed: 1330f, Damage: 31, Marker: LightningThrustMarker )
	{
		CheckBodyCollision = true,
		LightningImpact = TechniqueId.LightningThrust
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition LightningThrust = new(
		"Percée foudroyante", "Ruée électrique suivie d’une salve au contact", "Après charge du bras, jusqu’à 9,3 m", 5f,
		cast => cast.Actions?.PrepareThrust( cast.FlatForward, LightningThrustProfile ) == true )
	{
		VisualPrefab = "vfx/lightning/spells/lightning-thrust.prefab",
		Audio =
		[
			new( Sound: "audio/techniques/lightning/cast.sound",
				StartOn: TechniqueAudioEvent.Preparation,
				StopOn: TechniqueAudioEvent.Launch | TechniqueAudioEvent.Cancelled | TechniqueAudioEvent.End,
				FollowUntil: TechniqueAudioEvent.Launch,
				FadeOut: 0.08f,
				Volume: 0.75f,
				Pitch: 1.25f ),
			new( Sound: "audio/techniques/lightning/cast.sound",
				StartOn: TechniqueAudioEvent.Launch,
				StopOn: TechniqueAudioEvent.Impact | TechniqueAudioEvent.End,
				FollowUntil: TechniqueAudioEvent.End,
				FadeOut: 0.12f,
				Volume: 0.95f,
				Pitch: 0.9f ),
			new( Sound: "audio/techniques/lightning/impact.sound",
				StartOn: TechniqueAudioEvent.Impact,
				Volume: 1f,
				Pitch: 0.92f )
		]
	};
}
