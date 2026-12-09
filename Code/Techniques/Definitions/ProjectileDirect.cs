using System;

namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly SimpleProjectileVisuals DirectProjectileVisuals = new(
		Model: "models/dev/sphere.vmdl", TrailDuration: 0.16f,
		ChargeTint: new Color( 1f, 0.62f, 0.12f ), FlightTint: new Color( 0.16f, 0.9f, 1f ) );

	internal const float ProjectileDirectCooldown = 1.3f;
	internal const float DirectChargeDuration = 0.4f;
	internal const float DirectSpeed = 850f;
	internal const float DirectRange = 1500f;
	internal const int DirectDamage = 20;

	[SkipHotload]
	internal static readonly ProjectileProfile DirectProjectile = new( Launch: new(
		ChargeDuration: DirectChargeDuration,
		Speed: DirectSpeed,
		Range: DirectRange,
		Damage: DirectDamage ) )
	{
		SimpleVisuals = DirectProjectileVisuals
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition ProjectileDirect = new(
		Name: "Projectile direct",
		Effect: "Dégâts à la cible touchée",
		Trigger: "À l’impact, après la charge",
		Cooldown: ProjectileDirectCooldown,
		Shortcut: "Clic gauche", Projectile: DirectProjectile );
}

[Alias( "Shura.PracticeProjectileAttack" )]
public sealed class BasicProjectileAttack : Component
{
	[Property, Range( 0.05f, 2f )]
	public float ChargeDuration { get; set; } = TechniqueDefinitions.DirectChargeDuration;

	[Property, Range( 100f, 2000f )]
	public float TravelSpeed { get; set; } = TechniqueDefinitions.DirectSpeed;

	[Property, Range( 100f, 4000f )]
	public float TravelDistance { get; set; } = TechniqueDefinitions.DirectRange;

	[Property, Range( 1, CombatHealth.MaxHealth )]
	public int Damage { get; set; } = TechniqueDefinitions.DirectDamage;

	protected override void OnUpdate()
	{
		var techniques = Components.Get<TechniqueCaster>();
		if ( IsProxy || !techniques.IsValid() || techniques.Loadout?.MenuOpen == true || !techniques.CanUse( TechniqueId.Projectile ) ||
			(!Input.Pressed( "Attack1" ) && !techniques.Loadout.PressedSlotFor( TechniqueId.Projectile )) ||
			Components.Get<CombatHealth>()?.IsKnockedOut == true ||
			Components.Get<PlayerMovement>()?.BlocksAttacks == true )
			return;

		var controller = Components.Get<PlayerController>();
		var camera = Scene.Camera;
		if ( !controller.IsValid() || !camera.IsValid() )
			return;

		var ray = camera.ScreenNormalToRay( new Vector3( 0.5f, 0.5f, 0f ) );
		var cameraOffset = (controller.EyeTransform.Position - ray.Position).Length;
		var end = ray.Position + ray.Forward * (TravelDistance + cameraOffset);
		var hit = Scene.Trace.Ray( ray.Position, end )
			.IgnoreGameObjectHierarchy( GameObject )
			.Run();
		RequestCast( hit.Hit ? hit.EndPosition : end, ray.Forward );
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	private void RequestCast( Vector3 aimPoint, Vector3 cameraForward )
	{
		var directionLengthSquared = cameraForward.LengthSquared;
		var techniques = Components.Get<TechniqueCaster>();
		if ( Components.Get<CombatHealth>()?.IsKnockedOut == true || Components.Get<PlayerMovement>()?.BlocksAttacks == true ||
			!techniques.IsValid() || !techniques.CanUse( TechniqueId.Projectile ) || !float.IsFinite( aimPoint.LengthSquared ) ||
			!float.IsFinite( directionLengthSquared ) || directionLengthSquared < 0.5f || directionLengthSquared > 1.5f )
			return;

		var controller = Components.Get<PlayerController>();
		if ( !controller.IsValid() )
			return;

		techniques.BeginAction();
		techniques.StartCooldown( TechniqueId.Projectile, MathF.Max( TechniqueDefinitions.ProjectileDirectCooldown, ChargeDuration ) );
		CombatProjectile.StartCast( controller, aimPoint, cameraForward.Normal, TechniqueId.Projectile,
			new ProjectileLaunch( ChargeDuration: ChargeDuration, Speed: TravelSpeed, Range: TravelDistance, Damage: Damage ) );
	}
}
