namespace Shura;

internal static partial class TechniqueDefinitions
{
	private const float SealArmingSeconds = 5f;
	private const float SealArmedSeconds = 20f;

	internal const float SealDiameterCm = 20f;
	internal const float SealStrokeWidth = 0.45f;
	internal const float SealPulseCount = 3.5f;
	internal const float SealGlowRadius = 30f;
	internal const float SealExplosionScale = 1.75f;

	[SkipHotload]
	internal static readonly FieldProfile ExplosiveSealField = new( Kind: FieldKind.Trap,
		Lifetime: SealArmingSeconds + SealArmedSeconds, Radius: 108f, Damage: 24 )
	{
		Delay = SealArmingSeconds,
		Spherical = true,
		StunDuration = 1f,
		TrapContact = new( Radius: 18f, Height: 16f ),
		Appearance = new()
		{
			ShowMarker = false,
			AttachVisuals = ( field, facing ) =>
			{
				field.WorldRotation = facing;
				field.Components.Create<ExplosiveSealVfx>();
			}
		}
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition ExplosiveSeal = new(
		Name: "Sceau explosif",
		Effect: "Explosion de 2,7 m de rayon et étourdissement de 1 s",
		Trigger: "Armé après 5 s. Explose au passage d’un autre combattant",
		Cooldown: 4f,
		Execute: CastExplosiveSeal )
	{
		VisualPrefab = "vfx/fire/spells/explosive-seal.prefab",
		Audio =
		[
			new( Sound: "audio/techniques/fireball/prepare.sound",
				StartOn: TechniqueAudioEvent.Preparation,
				StopOn: TechniqueAudioEvent.Impact | TechniqueAudioEvent.End,
				MaxDuration: 0.5f,
				FadeOut: 0.12f,
				Volume: 0.55f,
				Pitch: 1.2f ),
			new( Sound: "audio/techniques/fireball/prepare.sound",
				StartOn: TechniqueAudioEvent.Launch,
				MaxDuration: 0.35f,
				FadeOut: 0.1f,
				Volume: 0.65f,
				Pitch: 1.55f ),
			new( Sound: "audio/techniques/fireball/impact.sound",
				StartOn: TechniqueAudioEvent.Impact,
				Volume: 0.95f,
				Pitch: 0.92f )
		]
	};

	private static bool CastExplosiveSeal( TechniqueCast cast )
	{
		var ground = cast.Caster.TraceTerrain( cast.Position + Vector3.Up * 8f, cast.Position - Vector3.Up * 12f );
		if ( !ground.Hit || ground.StartedSolid || ground.Normal.z < GroundTargeting.Standard.MinimumNormalZ )
			return false;

		var along = cast.Facing.Forward - ground.Normal * Vector3.Dot( cast.Facing.Forward, ground.Normal );
		var facing = Rotation.LookAt( along.Normal, ground.Normal );
		TechniqueField.Spawn( cast.Scene, cast.Source, ground.EndPosition, ExplosiveSealField, facing: facing );
		return true;
	}
}
