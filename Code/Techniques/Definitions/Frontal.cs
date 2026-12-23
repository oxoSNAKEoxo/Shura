namespace Shura;

internal static partial class TechniqueDefinitions
{
	internal const float FrontalCooldown = 0.8f;

	internal const float FrontalWindup = 0.25f;
	internal const float FrontalReach = 96f;
	internal const float FrontalHalfAngle = 48f;
	internal const int FrontalDamage = 35;

	[SkipHotload]
	internal static readonly MeleeProfile FrontalSwing = new( Windup: FrontalWindup, Reach: FrontalReach, HalfAngle: FrontalHalfAngle, Damage: FrontalDamage )
	{
		Appearance = MeleeAppearance.Standard,
		PlayFrontalGesture = true
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition Frontal = new(
		Name: "Melee Strike",
		Effect: "Damage in a short frontal arc",
		Trigger: "After preparation",
		Cooldown: FrontalCooldown,
		Shortcut: "Right Click" );
}

[Alias( "Shura.PracticeMeleeAttack" )]
public sealed class BasicMeleeAttack : Component
{
	[Property, Range( 0.05f, 1f )]
	public float WindupDuration { get; set; } = TechniqueDefinitions.FrontalWindup;

	[Property, Range( 40f, 160f )]
	public float Reach { get; set; } = TechniqueDefinitions.FrontalReach;

	[Property, Range( 15f, 75f )]
	public float HalfAngle { get; set; } = TechniqueDefinitions.FrontalHalfAngle;

	[Property, Range( 1, CombatHealth.MaxHealth )]
	public int Damage { get; set; } = TechniqueDefinitions.FrontalDamage;

	internal void Swing( PlayerController controller, Rotation facing )
	{
		MeleeSwing.StartSwing( controller, facing, TechniqueDefinitions.FrontalSwing with
		{
			Windup = WindupDuration, Reach = Reach, HalfAngle = HalfAngle, Damage = Damage
		} );
	}
}
