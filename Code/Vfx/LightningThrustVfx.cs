namespace Shura;

public sealed class LightningThrustVfx : Component
{
	/// <summary>Personnage dont le bras charge l’arc.</summary>
	[Property] public GameObject Actor { get; set; }
	/// <summary>Direction verrouillée pendant la préparation de la ruée.</summary>
	[Property] public Vector3 Direction { get; set; }
	[Sync( SyncFlags.FromHost )] internal bool Traveling { get; set; }

	private LineRenderer _arm;
	private LightningRibbonEmitter _trail;
	private LightningAuraBoltEmitter _chargeBolts;
	private LightningSpriteEmitter[] _wake = [];
	private bool _travelStarted;
	private (Color Outer, Color Inner) _colors;
	private TimeSince _age;
	private SpellVfxPart _flight;

	protected override void OnStart()
	{
		if ( Application.IsDedicatedServer )
			return;
		_age = 0f;
		var charge = SpellVfx.Part( TechniqueId.LightningThrust, SpellVfxPhase.Charge, Scene );
		_flight = SpellVfx.Part( TechniqueId.LightningThrust, SpellVfxPhase.Flight, Scene );
		_colors = charge.Tint( SpellElement.Lightning );
		_arm = ElementalSpellVfx.Stroke( Scene, GameObject, "Charge du bras", 1.75f * (charge?.StrokeWidth ?? 1f), charge );
		if ( Actor.IsValid() && !Traveling )
		{
			var facing = Rotation.LookAt( Direction );
			_chargeBolts = charge.SpawnLayer<LightningAuraBoltEmitter>( Scene, null, new Transform( Hand( facing ), facing ) );
		}
	}

	protected override void OnUpdate()
	{
		if ( !_arm.IsValid() || !Actor.IsValid() )
			return;
		var pose = new Transform( Actor.WorldPosition + Vector3.Up * 5f, Rotation.LookAt( Direction ) );
		if ( Traveling )
		{
			UpdateTravel( pose );
			return;
		}

		UpdateArmCharge( pose.Rotation );
	}

	private void UpdateTravel( Transform pose )
	{
		_arm.Enabled = false;
		if ( !_travelStarted )
		{
			_travelStarted = true;
			ElementalSpellVfx.Stop( _chargeBolts );
			_trail = _flight.SpawnLayer<LightningRibbonEmitter>( Scene, ElementalSpellVfx.LightningRibbon, pose, ribbon =>
			{
				ribbon.EndpointCm = Vector3.Zero;
				ribbon.WidthCm = 26f;
				ribbon.Lifetime = 0.28f;
				ribbon.SpawnRate = 110f;
				ribbon.Continuous = true;
				_flight?.Apply( ribbon );
			} );
			var count = _flight?.Layers<LightningSpriteEmitter>().Count() ?? 0;
			_wake = Enumerable.Range( 0, count ).Select( index =>
				_flight.SpawnLayer<LightningSpriteEmitter>( Scene, null, pose, index: index ) ).ToArray();
		}
		if ( _trail.IsValid() )
			_trail.WorldTransform = pose;
		foreach ( var emitter in _wake )
			if ( emitter.IsValid() )
				emitter.WorldTransform = pose;
	}

	private void UpdateArmCharge( Rotation facing )
	{
		var hand = Hand( facing );
		if ( _chargeBolts.IsValid() )
			_chargeBolts.WorldTransform = new Transform( hand, facing );
		_arm.VectorPoints = ElementalSpellVfx.Arc( hand - Direction * 16f, hand + Direction * 7f,
			(facing.Left + Vector3.Up).Normal, 6f, _age, 8 );
		ElementalSpellVfx.SetColor( _arm, _colors, System.Math.Clamp( 0.35f + (float)_age * 1.5f, 0f, 1f ) );
	}

	private Vector3 Hand( Rotation facing )
	{
		var body = Actor.Components.Get<PlayerController>()?.Renderer;
		if ( body.IsValid() && body.TryGetBoneTransform( "hand_R", out var bone ) )
			return bone.Position;
		return Actor.WorldPosition + Vector3.Up * 40f + Direction * 12f - facing.Left * 13f;
	}

	protected override void OnDisabled()
	{
		ElementalSpellVfx.Stop( _chargeBolts );
		ElementalSpellVfx.Stop( _trail );
		foreach ( var emitter in _wake )
			ElementalSpellVfx.Stop( emitter );
	}
}
