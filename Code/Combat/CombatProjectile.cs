using System;

namespace Shura;

public sealed class CombatProjectile : Component
{
	internal enum CastPhase
	{
		Charging,
		Flying,
		WorldImpact,
		PlayerImpact,
		Parried
	}

	[Sync] private CastPhase Phase { get; set; }
	[Sync] private Vector3 ImpactPosition { get; set; }
	[Sync] private Vector3 ImpactNormal { get; set; }
	[Sync] private float ChargeProgress { get; set; }
	[Sync] private bool Slows { get; set; }
	[Sync] private bool Reflected { get; set; }
	[Sync] private string VisualPrefabPath { get; set; }
	[Property, Sync] private TechniqueId Technique { get; set; } = TechniqueId.Projectile;
	private TechniqueDefinition Definition => TechniqueCatalog.Get( Technique );
	private ProjectileProfile Profile => Definition.Projectile;
	private bool HasPhaseEffects => Profile.Visuals is not null;
	private float CollisionRadius => Profile.TraceRadius;
	private PlayerController _caster;
	private Vector3 _aimPoint;
	private Vector3 _cameraForward;
	private Vector3 _direction;
	private Vector3 _launchOrigin;
	private TimeUntil _phaseEnds;
	private float _speed;
	private float _initialRange;
	private float _remainingRange;
	private int _damage;
	private float _slowDuration;
	private ModelRenderer _renderer;
	private TrailRenderer _trail;
	private ProjectileVfx _vfx;
	private TechniqueAudioPlayback _audio;
	private bool _audioLaunched;
	private bool _wasReflected;

	internal static void StartCast( PlayerController caster, Vector3 aimPoint, Vector3 cameraForward,
		TechniqueId technique, ProjectileLaunch launchOverride = null )
	{
		var obj = caster.Scene.CreateObject( false );
		obj.Name = "Projectile d’essai";
		var projectile = obj.Components.Create<CombatProjectile>();
		projectile._caster = caster;
		projectile.Technique = technique;
		if ( technique == TechniqueId.WaterJet )
			projectile.VisualPrefabPath = caster.Components.Get<TechniqueCaster>()?.WaterJetVisual?.ResourcePath;
		var profile = projectile.Profile;
		var launch = launchOverride ?? profile.Launch;
		projectile._aimPoint = aimPoint;
		projectile._cameraForward = cameraForward;
		projectile._direction = projectile.AimFrom( projectile.MuzzleOrigin() );
		projectile._phaseEnds = launch.ChargeDuration;
		projectile._speed = launch.Speed;
		projectile._initialRange = launch.Range;
		projectile._remainingRange = launch.Range;
		projectile._damage = launch.Damage;
		projectile._slowDuration = launch.SlowDuration;
		projectile.Slows = launch.SlowDuration > 0f;
		obj.WorldPosition = projectile.ChargePosition();
		if ( projectile.HasPhaseEffects )
			obj.WorldRotation = Rotation.LookAt( projectile._direction );
		else
		{
			obj.WorldScale = new Vector3( profile.SimpleVisuals.ChargeScale );
			obj.Components.Create<ModelRenderer>().Model = Model.Load( profile.SimpleVisuals.Model );
			var trail = obj.Components.Create<TrailRenderer>();
			trail.Emitting = false;
			trail.LifeTime = profile.SimpleVisuals.TrailDuration;
			trail.PointDistance = profile.SimpleVisuals.TrailPointDistance;
			trail.MaxPoints = profile.SimpleVisuals.TrailMaxPoints;
			trail.Width = new Curve( new Curve.Frame( 0.5f, profile.SimpleVisuals.TrailWidth ) );
		}
		obj.NetworkSpawn( true, null );
	}

	protected override void OnStart()
	{
		_renderer = Components.Get<ModelRenderer>();
		_trail = Components.Get<TrailRenderer>();
		if ( !Application.IsDedicatedServer && Definition.Audio.Count > 0 )
		{
			_audio ??= new( Definition.Audio );
			if ( !_audioLaunched && Phase == CastPhase.Charging )
				_audio.Signal( TechniqueAudioEvent.Preparation, WorldPosition );
		}
	}

	protected override void OnUpdate()
	{
		if ( Application.IsDedicatedServer )
			return;

		if ( IsProxy )
		{
			if ( Reflected && !_wasReflected )
			{
				_wasReflected = true;
				Transform.ClearInterpolation();
			}
			if ( Phase is CastPhase.PlayerImpact or CastPhase.WorldImpact or CastPhase.Parried )
			{
				Transform.ClearInterpolation();
				WorldPosition = ImpactPosition;
			}
		}

		_audio?.MoveSource( WorldPosition );
		if ( HasPhaseEffects )
		{
			_vfx ??= new ProjectileVfx( Scene, Profile.Visuals, Profile.Explosion?.Radius ?? 0f, VisualPrefabPath );
			_vfx.Update( Phase, WorldTransform, ChargeProgress, ImpactNormal );
			return;
		}

		if ( !_renderer.IsValid() || !_trail.IsValid() )
			return;
		var flying = Phase == CastPhase.Flying;
		if ( flying && !_trail.Emitting )
			Transform.ClearInterpolation();
		_trail.Emitting = flying;
		var visuals = Profile.SimpleVisuals;
		_renderer.Tint = Phase switch
		{
			CastPhase.Flying when Reflected => visuals.ReflectedTint,
			CastPhase.Charging when Slows && !visuals.OverrideSlowTint => visuals.SlowTint,
			CastPhase.Charging => visuals.ChargeTint,
			CastPhase.Flying when Slows && !visuals.OverrideSlowTint => visuals.SlowTint,
			CastPhase.Flying => visuals.FlightTint,
			CastPhase.PlayerImpact when Slows => visuals.SlowTint,
			CastPhase.PlayerImpact => visuals.PlayerImpactTint,
			CastPhase.Parried => visuals.ParriedTint,
			_ => visuals.WorldImpactTint
		};
	}

	protected override void OnDisabled()
	{
		_vfx?.Release();
		_vfx = null;
		if ( _audio is { } audio )
		{
			if ( !_audioLaunched && Phase == CastPhase.Charging )
				audio.Signal( TechniqueAudioEvent.Cancelled, WorldPosition );
			audio.Signal( TechniqueAudioEvent.End, WorldPosition );
			_audio = null;
		}
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost )
			return;

		if ( Phase == CastPhase.Charging )
		{
			if ( !_caster.IsValid() || _caster.Components.Get<CombatHealth>()?.IsKnockedOut == true ||
				_caster.Components.Get<PlayerMovement>()?.BlocksAttacks == true )
			{
				GameObject.Destroy();
				return;
			}

			var muzzle = MuzzleOrigin();
			_direction = AimFrom( muzzle );
			WorldPosition = Profile.ChargeAtMuzzle ? muzzle : OffsetChargePosition();
			if ( HasPhaseEffects )
			{
				ChargeProgress = Math.Clamp( _phaseEnds.Fraction, 0f, 1f );
				WorldRotation = Rotation.LookAt( _direction );
			}
			if ( _phaseEnds > 0f )
				return;

			WorldPosition = muzzle;
			_launchOrigin = muzzle;
			if ( HasPhaseEffects )
				Transform.ClearInterpolation();
			else
				WorldScale = new Vector3( CollisionRadius * 2f / 64f );
			Phase = CastPhase.Flying;
			if ( Definition.Audio.Count > 0 )
				PlayAudioEvent( TechniqueAudioEvent.Launch, muzzle );
		}

		if ( Phase == CastPhase.Flying )
			Advance();
		else if ( _phaseEnds <= 0f )
			GameObject.Destroy();
	}

	private Vector3 MuzzleOrigin() => MuzzleOrigin( _caster, Profile, _cameraForward, CollisionRadius );

	internal static Vector3 MuzzleOrigin( PlayerController caster, ProjectileProfile profile, Vector3 forward, float collisionRadius )
	{
		if ( profile.Muzzle == ProjectileMuzzle.Chest )
		{
			var chest = caster.WorldPosition.WithZ( caster.EyePosition.z - profile.EyeDrop );
			var flatForward = forward.WithZ( 0f ).Normal;
			if ( flatForward.LengthSquared < 0.001f )
				flatForward = Rotation.FromYaw( caster.EyeAngles.yaw ).Forward;
			var destination = chest + flatForward * profile.ChestDistance;
			var clearance = caster.Scene.Trace.Sphere( collisionRadius, chest, destination )
				.IgnoreGameObjectHierarchy( caster.GameObject ).Run();
			return clearance.StartedSolid ? chest : clearance.EndPosition;
		}

		if ( profile.Muzzle == ProjectileMuzzle.Hand && caster.GameObject.GetComponentsInChildren<SkinnedModelRenderer>()
			.FirstOrDefault( renderer => renderer.Model is not null && renderer.BoneMergeTarget is null ) is { } body &&
			body.TryGetBoneTransform( profile.HandBone, out var hand ) )
		{
			return hand.Position + forward * (collisionRadius + profile.HandClearance);
		}
		return caster.EyeTransform.Position - Vector3.Up * profile.EyeDrop;
	}

	private Vector3 AimFrom( Vector3 muzzle )
	{
		var towardPoint = _aimPoint - muzzle;
		// A camera obstruction behind the caster must not reverse the cast.
		if ( Vector3.Dot( towardPoint, _cameraForward ) <= 0.001f || !float.IsFinite( towardPoint.LengthSquared ) )
			return _cameraForward;

		return towardPoint.Normal;
	}

	private Vector3 ChargePosition()
	{
		return Profile.ChargeAtMuzzle ? MuzzleOrigin() : OffsetChargePosition();
	}

	private Vector3 OffsetChargePosition()
	{
		var horizontalAim = _direction.WithZ( 0f );
		return _caster.EyeTransform.Position + horizontalAim * Profile.ChargeForwardOffset + Vector3.Up * Profile.ChargeUpOffset;
	}

	private void Advance()
	{
		var step = MathF.Min( _speed * Time.Delta, _remainingRange );
		var end = WorldPosition + _direction * step;
		var trace = Scene.Trace.Sphere( CollisionRadius, WorldPosition, end ).UseHitPosition( Profile.TraceSurface );
		if ( _caster.IsValid() )
			trace = trace.IgnoreGameObjectHierarchy( _caster.GameObject );
		if ( !Profile.CollidesWithPlayers )
		{
			foreach ( var player in Scene.GetAllComponents<PlayerController>() )
				trace = trace.IgnoreGameObjectHierarchy( player.GameObject );
		}

		var hit = trace.Run();
		var segmentEnd = hit.Hit ? hit.EndPosition : end;
		if ( Profile.DispersedByWind && TechniqueObject.Disperses( Scene, WorldPosition, segmentEnd, _direction ) )
		{
			GameObject.Destroy();
			return;
		}
		if ( Profile.CollidesWithDecoys )
		{
			var decoy = TechniqueObject.FindDecoy( Scene, _caster.IsValid() ? _caster.GameObject : null, WorldPosition, segmentEnd, CollisionRadius );
			if ( decoy.IsValid() )
			{
				var contact = decoy.WorldPosition + Vector3.Up * 36f;
				decoy.Dissolve();
				Impact( contact, CastPhase.WorldImpact, -_direction );
				return;
			}
		}
		if ( hit.Hit || hit.StartedSolid )
		{
			var target = hit.GameObject?.Components.GetInAncestorsOrSelf<PlayerController>();
			var impact = target.IsValid() ? CastPhase.PlayerImpact : CastPhase.WorldImpact;
			if ( target.IsValid() )
			{
				if ( Profile.Deflectable && target.Components.Get<TechniqueActions>()?.TryDeflect() == true )
				{
					_caster = target;
					_direction = target.EyeAngles.Forward;
					if ( HasPhaseEffects )
						WorldRotation = Rotation.LookAt( _direction );
					_launchOrigin = hit.EndPosition;
					_remainingRange = _initialRange;
					WorldPosition = hit.EndPosition + _direction * (CollisionRadius + Profile.DeflectionClearance);
					Transform.ClearInterpolation();
					Reflected = true;
					return;
				}
				var health = target.Components.Get<CombatHealth>();
				var casterObj = _caster.IsValid() ? _caster.GameObject : null;
				var parried = false;
				if ( (Profile.DealsContactDamage ?? Profile.Explosion is null) &&
					health?.TakeDamage( _damage, casterObj, _launchOrigin ) is DamageResult.Parried or DamageResult.Substituted )
				{
					impact = CastPhase.Parried;
					parried = true;
				}
				if ( !parried && Slows && health?.IsKnockedOut == false )
					target.Components.Get<CombatStatusEffects>()?.Grant( new StatusApplication( CombatStatus.Slow, _slowDuration ) { Multiplier = Profile.SlowMultiplier } );
			}
			var contact = Profile.UseSurfaceContact && hit.Hit && !hit.StartedSolid
				? hit.HitPosition : hit.EndPosition;
			Impact( contact, impact, hit.Normal );
			return;
		}

		WorldPosition = end;
		_remainingRange -= step;
		if ( _remainingRange > 0f )
			return;
		if ( Profile.DetonateAtRange )
			Impact( end, CastPhase.WorldImpact, -_direction );
		else
			GameObject.Destroy();
	}

	private void Impact( Vector3 position, CastPhase phase, Vector3 normal )
	{
		ImpactNormal = normal.LengthSquared > 0.01f ? normal.Normal : -_direction;
		if ( Profile.Explosion is { } blast )
		{
			TechniqueField.Spawn( Scene, _caster.IsValid() ? _caster.GameObject : null, position,
				Profile.UseLaunchDamageForExplosion ? blast with { Damage = _damage } : blast );
		}
		ImpactPosition = position;
		Phase = phase;
		WorldPosition = position;
		if ( Definition.Audio.Count > 0 )
			PlayAudioEvent( TechniqueAudioEvent.Impact, position );
		if ( !HasPhaseEffects )
			WorldScale = new Vector3( Profile.SimpleVisuals.ImpactScale );
		_phaseEnds = Profile.ImpactLifetime;
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void PlayAudioEvent( TechniqueAudioEvent phase, Vector3 position )
	{
		if ( Application.IsDedicatedServer )
			return;

		_audioLaunched |= phase == TechniqueAudioEvent.Launch;
		_audio ??= new( Definition.Audio );
		_audio.Signal( phase, position );
	}

	internal bool IsPreparingFor( GameObject player ) => Phase == CastPhase.Charging && _caster?.GameObject == player;
}
