namespace Shura;

public sealed class PracticeTrainingBot : Component
{
	private const float PatrolLength = 320f;
	private const float PatrolSpeed = 120f;
	private const float AttackRange = 235f;
	private const float MeleeRange = 90f;
	private const float AttackInterval = 1.8f;

	[Property] public PracticeBotRole Role { get; private set; }

	private Transform _home;
	private TimeUntil _nextAttack;
	private bool _returning;
	private bool _nextShotSlows;
	private PlayerController _controller;
	private CombatHealth _health;
	private CombatStatusEffects _effects;

	internal string Label => LabelFor( Role );

	internal static string LabelFor( PracticeBotRole role ) => role switch
	{
		PracticeBotRole.Patrol => "Patrol",
		PracticeBotRole.Attacker => "Attacker",
		_ => "Dummy"
	};

	internal void Configure( PracticeBotRole role, Transform home )
	{
		Role = role;
		_home = home;
		_nextAttack = 0.8f;
	}

	protected override void OnStart()
	{
		_controller = Components.Get<PlayerController>();
		_health = Components.Get<CombatHealth>();
		_effects = Components.Get<CombatStatusEffects>();
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost || !_controller.IsValid() || !_health.IsValid() || !_effects.IsValid() )
			return;

		if ( _health.IsKnockedOut || _effects.IsStunned || !_controller.IsOnGround )
		{
			_controller.WishVelocity = Vector3.Zero;
			if ( _controller.Body.IsValid() )
				_controller.Body.Velocity = Vector3.Up * _controller.Body.Velocity.z;
			return;
		}

		if ( _effects.SpeedScale <= 0f && _controller.Body.IsValid() )
			_controller.Body.Velocity = Vector3.Up * _controller.Body.Velocity.z;

		if ( Role == PracticeBotRole.Patrol )
			Patrol();
		else if ( Role == PracticeBotRole.Attacker )
			AttackNearbyPlayer();
	}

	private void Patrol()
	{
		var far = _home.Position + _home.Rotation.Forward * PatrolLength;
		var destination = _returning ? _home.Position : far;
		if ( (destination - WorldPosition).WithZ( 0 ).LengthSquared < 16f * 16f )
		{
			_returning = !_returning;
			destination = _returning ? _home.Position : far;
		}

		var direction = (destination - WorldPosition).WithZ( 0 ).Normal;
		_controller.WishVelocity = direction * PatrolSpeed * _effects.SpeedScale;
		if ( _effects.SpeedScale <= 0f )
			return;
		_controller.EyeAngles = Rotation.LookAt( direction, Vector3.Up ).Angles();
	}

	private void AttackNearbyPlayer()
	{
		if ( _nextAttack > 0f )
			return;

		var target = Scene.GetAllComponents<CombatHealth>()
			.Where( health => !health.IsKnockedOut && !health.Components.Get<PracticeTrainingBot>().IsValid() &&
				health.WorldPosition.DistanceSquared( WorldPosition ) <= AttackRange * AttackRange )
			.OrderBy( health => health.WorldPosition.DistanceSquared( WorldPosition ) )
			.FirstOrDefault();
		if ( !target.IsValid() )
			return;

		var origin = WorldPosition + Vector3.Up * 50f;
		var aim = target.WorldPosition + Vector3.Up * 44f;
		if ( target.Components.Get<TechniqueActions>()?.Camouflaged == true ||
			TechniqueObject.Obscures( Scene, origin, aim ) )
			return;
		var trace = Scene.Trace.Ray( origin, aim ).IgnoreGameObjectHierarchy( GameObject ).Run();
		if ( trace.Hit && trace.GameObject?.Components.GetInAncestorsOrSelf<CombatHealth>() != target )
			return;

		var direction = (aim - origin).Normal;
		_controller.EyeAngles = Rotation.LookAt( direction, Vector3.Up ).Angles();
		var facing = Rotation.FromYaw( _controller.EyeAngles.yaw );
		if ( target.WorldPosition.DistanceSquared( WorldPosition ) <= MeleeRange * MeleeRange )
			MeleeSwing.StartSwing( _controller, facing, new MeleeProfile( 0.65f, 96f, 48f, 18 ) );
		else
		{
			CombatProjectile.StartCast( _controller, aim, direction, TechniqueId.Projectile,
				new ProjectileLaunch( 0.6f, 850f, 1500f, _nextShotSlows ? 0 : 14, _nextShotSlows ? 4f : 0f ) );
			_nextShotSlows = !_nextShotSlows;
		}

		_nextAttack = AttackInterval;
	}

	internal void ReturnHome()
	{
		WorldPosition = _home.Position;
		WorldRotation = _home.Rotation;
		Transform.ClearInterpolation();
		_controller.EyeAngles = _home.Rotation.Angles();
		_controller.WishVelocity = Vector3.Zero;
		_controller.Body.Velocity = Vector3.Zero;
		_returning = false;
		_nextShotSlows = false;
		_nextAttack = 0.8f;
		_effects.Clear();
	}
}
