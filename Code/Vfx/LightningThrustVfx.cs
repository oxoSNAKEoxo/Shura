namespace Shura;

public sealed class LightningThrustVfx : Component
{
	/// <summary>Personnage dont le bras charge l’arc.</summary>
	[Property] public GameObject Actor { get; set; }
	/// <summary>Direction verrouillée pendant la préparation de la ruée.</summary>
	[Property] public Vector3 Direction { get; set; }
	[Sync( SyncFlags.FromHost )] internal bool Traveling { get; set; }

	private LineRenderer _arm;
	private VfxReviewEffect _trail;
	private LightningAuraBoltEmitter _chargeBolts;
	private List<VfxLightEffect> _chargeLights = [];
	private List<VfxLightEffect> _flightLights = [];
	private bool _travelStarted;
	private (Color Outer, Color Inner) _colors;
	private TimeSince _age;
	private SpellVfxPart _flight;
	private TechniqueAudioPlayback _audio;

	protected override void OnStart()
	{
		if ( Application.IsDedicatedServer )
			return;
		_age = 0f;
		if ( GameObject.NetworkMode != NetworkMode.Never )
		{
			_audio = TechniqueAudioPlayback.Create( TechniqueId.LightningThrust );
			if ( !Traveling )
				_audio?.Signal( TechniqueAudioEvent.Preparation, WorldPosition );
		}
		var charge = SpellVfx.Part( TechniqueId.LightningThrust, SpellVfxPhase.Charge, Scene );
		_flight = SpellVfx.Part( TechniqueId.LightningThrust, SpellVfxPhase.Flight, Scene );
		_colors = charge.Tint( SpellElement.Lightning );
		_arm = ElementalSpellVfx.Stroke( Scene, GameObject, "Charge du bras", 1.75f * (charge?.StrokeWidth ?? 1f), charge );
		if ( Actor.IsValid() && !Traveling )
		{
			var facing = Rotation.LookAt( Direction );
			_chargeBolts = charge.SpawnLayer<LightningAuraBoltEmitter>( Scene, null, new Transform( Hand( facing ), facing ) );
			_chargeLights = charge.CloneLights( Scene, new Transform( Hand( facing ), facing ) );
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
			_audio?.Signal( TechniqueAudioEvent.Launch, pose.Position );
			ElementalSpellVfx.Stop( _chargeBolts );
			foreach ( var light in _chargeLights )
				if ( light.IsValid() )
					light.Stop();
			_chargeLights.Clear();
			_flightLights = _flight.CloneLights( Scene, pose );
			_trail = _flight.SpawnLayer<VfxReviewEffect>( Scene, ElementalSpellVfx.LightningRibbon, pose );
			if ( _trail is VfxEffectPlayer player )
				player.Dispatch( VfxEvents.Flight, Context( pose ) );
		}
		_audio?.MoveSource( pose.Position );
		foreach ( var light in _flightLights )
			if ( light.IsValid() )
				light.WorldPosition = pose.Position + Vector3.Up * 32f;
		if ( _trail is VfxEffectPlayer activePlayer )
			activePlayer.Context = Context( pose );
		else if ( _trail.IsValid() )
			_trail.WorldTransform = pose;
	}

	private VfxPlaybackContext Context( Transform pose ) => new()
	{
		Scene = Scene,
		Caster = Actor,
		Origin = pose.Position,
		Direction = Direction,
		ContactNormal = pose.Rotation.Up
	};

	private void UpdateArmCharge( Rotation facing )
	{
		var hand = Hand( facing );
		_audio?.MoveSource( hand );
		var chargeLevel = System.Math.Clamp( 0.35f + (float)_age * 1.5f, 0f, 1f );
		foreach ( var light in _chargeLights )
		{
			if ( !light.IsValid() )
				continue;
			light.WorldPosition = hand;
			light.IntensityScale = chargeLevel;
		}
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
		if ( _audio is not null )
		{
			if ( !_travelStarted )
				_audio.Signal( TechniqueAudioEvent.Cancelled, WorldPosition );
			_audio.Signal( TechniqueAudioEvent.End, WorldPosition );
			_audio = null;
		}
		foreach ( var light in _chargeLights )
			if ( light.IsValid() )
				light.Stop();
		_chargeLights.Clear();
		foreach ( var light in _flightLights )
			if ( light.IsValid() )
				light.Stop();
		_flightLights.Clear();
		ElementalSpellVfx.Stop( _chargeBolts );
		ElementalSpellVfx.Stop( _trail );
	}
}
