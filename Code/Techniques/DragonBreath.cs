using System;

namespace Shura;

public sealed class DragonBreath : Component
{
	/// <summary>Le lanceur dont la bouche et le regard pilotent le souffle.</summary>
	[Property] private GameObject Actor { get; set; }
	/// <summary>Portée du souffle, en unités s&box.</summary>
	[Property] public float Range { get; set; } = TechniqueDefinitions.DragonBreathRange;
	/// <summary>Angle du centre jusqu’au bord du cône, en degrés.</summary>
	[Property] public float HalfAngle { get; set; } = TechniqueDefinitions.DragonBreathHalfAngle;
	/// <summary>Durée d’émission du souffle, en secondes.</summary>
	[Property] public float Duration { get; set; } = TechniqueDefinitions.DragonBreathDuration;
	/// <summary>Temps nécessaire pour que le front des flammes atteigne sa portée maximale.</summary>
	[Property] public float FrontTravelSeconds { get; set; } = TechniqueDefinitions.DragonBreathFrontTravelSeconds;
	/// <summary>Dégâts de chaque impulsion du souffle.</summary>
	[Property] public int PulseDamage { get; set; } = TechniqueDefinitions.DragonBreathPulseDamage;
	/// <summary>Temps entre deux impulsions de dégâts, en secondes.</summary>
	[Property] public float PulseInterval { get; set; } = TechniqueDefinitions.DragonBreathPulseInterval;
	/// <summary>Nombre de flammes par seconde dans chaque branche du souffle.</summary>
	[Property] public float FlameRate { get; set; } = TechniqueDefinitions.DragonBreathFlameRate;

	private static readonly Vector2[] Lanes = [Vector2.Zero, new( -0.78f, 0.12f ), new( 0.78f, 0.12f ),
		new( -0.41f, -0.53f ), new( 0.41f, -0.53f ), new( 0f, 0.62f )];
	private readonly List<(CascadeFireballEmitter Emitter, Transform LocalPose, Vector2 Speed, float Reach)> _flames = [];
	private List<VfxLightEffect> _lights = [];
	private Rotation _relativeAim;
	private PlayerController _actor;
	private TechniqueCaster _caster;
	private TimeSince _age;
	private TimeUntil _nextPulse;
	private bool _preview;
	private TechniqueAudioPlayback _audio;

	internal static DragonBreath Start( TechniqueCast cast )
	{
		var actor = cast.Controller;
		var mouth = Mouth( actor );
		var direction = (cast.Point - mouth).Normal;
		if ( Vector3.Dot( direction, cast.Direction ) < 0.1f )
			direction = cast.Direction;

		var obj = cast.Scene.CreateObject( false );
		obj.Name = "Souffle du dragon";
		obj.WorldPosition = mouth;
		obj.WorldRotation = Facing( direction );
		var breath = obj.Components.Create<DragonBreath>();
		breath.Actor = cast.Source;
		breath._actor = actor;
		breath._caster = cast.Caster;
		breath._relativeAim = actor.EyeAngles.ToRotation().Inverse * obj.WorldRotation;
		obj.NetworkSpawn( true, null );
		return breath;
	}

	internal static Vector3 Mouth( PlayerController actor ) => actor.EyePosition - Vector3.Up * 5f;

	internal static void Preview( Scene scene, PlayerController actor, Rotation facing )
	{
		var obj = ElementalSpellVfx.Local( scene, "Souffle du dragon" );
		obj.WorldPosition = Mouth( actor );
		obj.WorldRotation = facing;
		var breath = obj.Components.Create<DragonBreath>();
		breath.Actor = actor.GameObject;
		breath._preview = true;
		obj.Enabled = true;
	}

	private static Rotation Facing( Vector3 direction ) =>
		Rotation.LookAt( direction, MathF.Abs( direction.z ) > 0.95f ? Vector3.Left : Vector3.Up );

	protected override void OnStart()
	{
		_age = 0f;
		_nextPulse = 0f;
		if ( Application.IsDedicatedServer )
			return;
		if ( !_preview )
		{
			_audio = TechniqueAudioPlayback.Create( TechniqueId.DragonBreath );
			_audio?.Signal( TechniqueAudioEvent.Launch, WorldPosition );
		}

		var part = SpellVfx.Part( TechniqueId.DragonBreath, SpellVfxPhase.Main, Scene );
		_lights = part.CloneLights( Scene, WorldTransform );
		if ( part?.UsesLayers == true )
		{
			var templates = part.Layers<CascadeFireballEmitter>().ToArray();
			for ( var i = 0; i < templates.Length; i++ )
			{
				var template = templates[i];
				var pose = template.LocalTransform;
				var reach = Range * (i == 0 ? 1f : 0.91f);
				_flames.Add( (part.SpawnLayer<CascadeFireballEmitter>( Scene, null, BreathPose( pose ), index: i, applyLocalPose: false ),
					pose, template.ForwardSpeedRangeCm, reach) );
			}
			return;
		}
		for ( var i = 0; i < Lanes.Length; i++ )
		{
			var main = i == 0;
			var pose = LanePose( i, out var clearance );
			var flame = part.SpawnLayer<CascadeFireballEmitter>( Scene, ElementalSpellVfx.FireDust, pose, flame =>
			{
				flame.EmissionDuration = Duration;
				flame.SpawnRate = FlameRate * (main ? 2f : 1f);
				flame.DistancePerParticleCm = 0f;
				flame.SpawnCenterOffsetCm = Vector3.Zero;
				flame.FireDustAxialSpawnRangeCm = new( 0f, 6f );
				flame.MinimumFireDustSpawnRadiusCm = 0f;
				flame.SpawnRadiusCm = main ? 8f : 15f;
				flame.RadialSpeedFactor = 0.85f;
				flame.LifetimeRangeSeconds = new( FrontTravelSeconds * 0.71f, FrontTravelSeconds );
				flame.ForwardSpeedRangeCm = LaneSpeed( clearance, main );
				flame.SizeMinCm = main ? new( 25f, 34f ) : new( 33f, 40f );
				flame.SizeMaxCm = main ? new( 82f, 105f ) : new( 95f, 115f );
				flame.FireEmissionIntensity = main ? 220f : 145f;
				part?.Apply( flame );
			} );
			var local = new Transform( Vector3.Zero, WorldRotation.Inverse * pose.Rotation );
			_flames.Add( (flame, local, LaneSpeed( Range * (main ? 1f : 0.91f), main ), Range * (main ? 1f : 0.91f)) );
		}
	}

	protected override void OnFixedUpdate()
	{
		if ( _preview || !Networking.IsHost )
			return;
		if ( !_caster.IsValid() || !_actor.IsValid() || _age >= Duration ||
			_actor.Components.Get<CombatHealth>()?.IsKnockedOut == true ||
			_actor.Components.Get<CombatStatusEffects>()?.IsStunned == true ||
			_actor.Components.Get<PlayerMovement>()?.BlocksAttacks == true )
		{
			GameObject.Destroy();
			return;
		}

		WorldPosition = Mouth( _actor );
		WorldRotation = _actor.EyeAngles.ToRotation() * _relativeAim;
		if ( _nextPulse > 0f )
			return;

		_nextPulse = MathF.Max( 0.02f, PulseInterval );
		var reach = Range * Math.Clamp( _age / MathF.Max( FrontTravelSeconds, 0.01f ), 0f, 1f );
		foreach ( var target in Scene.GetAllComponents<PlayerController>() )
		{
			var health = target.Components.Get<CombatHealth>();
			if ( target == _actor || health?.IsKnockedOut != false )
				continue;
			var torso = target.WorldPosition + (target.EyePosition - target.WorldPosition) * 0.67f;
			if ( !CanReach( torso, reach ) && !CanReach( target.EyePosition, reach ) )
				continue;
			health.TakeDamage( PulseDamage, Actor, WorldPosition );
			if ( !IsValid )
				break;
		}
	}

	private bool CanReach( Vector3 point, float reach )
	{
		var delta = point - WorldPosition;
		var dot = Vector3.Dot( WorldRotation.Forward, delta.Normal );
		var withinCone = delta.LengthSquared <= reach * reach && dot >= MathF.Cos( HalfAngle * MathF.PI / 180f );
		if ( !withinCone )
			return false;
		var wall = _caster.TraceTerrain( WorldPosition, point );
		return !wall.Hit && !wall.StartedSolid;
	}

	protected override void OnUpdate()
	{
		_audio?.MoveSource( WorldPosition );
		if ( _lights.Count > 0 )
		{
			var reach = Clearance( WorldTransform, Range ) * Math.Clamp( (float)_age / MathF.Max( FrontTravelSeconds, 0.01f ), 0.2f, 1f );
			var lightPos = WorldPosition + WorldRotation.Forward * (reach * 0.55f);
			foreach ( var light in _lights )
				if ( light.IsValid() )
					light.WorldPosition = lightPos;
		}
		foreach ( var lane in _flames )
		{
			var flame = lane.Emitter;
			if ( !flame.IsValid() )
				continue;
			var pose = BreathPose( lane.LocalPose );
			flame.WorldTransform = pose;
			flame.ForwardSpeedRangeCm = lane.Speed * (Clearance( pose, lane.Reach ) / MathF.Max( lane.Reach, 0.01f ));
		}
	}

	private Transform LanePose( int index, out float clearance )
	{
		var spread = MathF.Tan( HalfAngle * MathF.PI / 180f );
		var lane = Lanes[index] * spread;
		var direction = (WorldRotation.Forward + WorldRotation.Left * lane.x + WorldRotation.Up * lane.y).Normal;
		var length = Range * (index == 0 ? 1f : 0.91f);
		var pose = new Transform( WorldPosition, Facing( direction ) );
		clearance = Clearance( pose, length );
		return pose;
	}

	private Transform BreathPose( Transform local ) =>
		new( WorldTransform.PointToWorld( local.Position ), WorldRotation * local.Rotation, local.Scale );

	private float Clearance( Transform pose, float length )
	{
		var caster = Actor?.Components.Get<TechniqueCaster>();
		if ( caster.IsValid() )
		{
			var hit = caster.TraceTerrain( pose.Position, pose.Position + pose.Rotation.Forward * length );
			if ( hit.Hit || hit.StartedSolid )
				return MathF.Max( 0f, hit.Distance - 14f );
		}
		return length;
	}

	private Vector2 LaneSpeed( float clearance, bool main )
	{
		var speed = clearance * 2.54f / MathF.Max( FrontTravelSeconds, 0.01f );
		return new Vector2( speed * (main ? 0.7f : 0.52f), speed );
	}

	protected override void OnDisabled()
	{
		_audio?.Signal( TechniqueAudioEvent.End, WorldPosition );
		_audio = null;
		foreach ( var light in _lights )
			if ( light.IsValid() )
				light.Stop();
		_lights.Clear();
		foreach ( var flame in _flames )
			ElementalSpellVfx.Stop( flame.Emitter );
		_flames.Clear();
	}
}
