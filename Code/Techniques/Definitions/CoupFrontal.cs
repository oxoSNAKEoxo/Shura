using System;

namespace Shura;

internal static partial class TechniqueDefinitions
{
	internal const float CoupFrontalCooldown = 0.8f;

	internal const float FrontalWindup = 0.25f;
	internal const float FrontalReach = 96f;
	internal const float FrontalHalfAngle = 48f;
	internal const int FrontalDamage = 35;

	[SkipHotload]
	internal static readonly MeleeProfile CoupFrontalSwing = new( Windup: FrontalWindup, Reach: FrontalReach, HalfAngle: FrontalHalfAngle, Damage: FrontalDamage );

	[SkipHotload]
	internal static readonly TechniqueDefinition CoupFrontal = new(
		Name: "Coup frontal",
		Effect: "Dégâts dans un secteur court",
		Trigger: "Après préparation",
		Cooldown: CoupFrontalCooldown,
		Shortcut: "Clic droit" );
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

	protected override void OnUpdate()
	{
		var techniques = Components.Get<TechniqueCaster>();
		if ( IsProxy || !techniques.IsValid() || techniques.Loadout?.MenuOpen == true || !techniques.CanUse( TechniqueId.Frontal ) ||
			(!Input.Pressed( "Attack2" ) && !techniques.Loadout.PressedSlotFor( TechniqueId.Frontal )) ||
			Components.Get<CombatHealth>()?.IsKnockedOut == true ||
			Components.Get<PlayerMovement>()?.BlocksAttacks == true )
			return;

		var controller = Components.Get<PlayerController>();
		if ( controller.IsValid() )
			RequestSwing( controller.EyeAngles.yaw );
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	private void RequestSwing( float yaw )
	{
		var techniques = Components.Get<TechniqueCaster>();
		if ( !techniques.IsValid() || !techniques.CanUse( TechniqueId.Frontal ) ||
			!float.IsFinite( yaw ) || Components.Get<CombatHealth>()?.IsKnockedOut == true ||
			Components.Get<PlayerMovement>()?.BlocksAttacks == true )
			return;

		var controller = Components.Get<PlayerController>();
		if ( !controller.IsValid() )
			return;

		techniques.BeginAction();
		techniques.StartCooldown( TechniqueId.Frontal, MathF.Max( TechniqueDefinitions.CoupFrontalCooldown, WindupDuration ) );
		var facing = Rotation.From( new Angles( 0, MathF.IEEERemainder( yaw, 360f ), 0 ) );
		MeleeSwing.StartSwing( controller, facing, TechniqueDefinitions.CoupFrontalSwing with
		{
			Windup = WindupDuration, Reach = Reach, HalfAngle = HalfAngle, Damage = Damage
		} );
	}
}
