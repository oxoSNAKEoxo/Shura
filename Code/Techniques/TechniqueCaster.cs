using System;

namespace Shura;

[Alias( "Shura.PracticeTechniqueUser" )]
public sealed partial class TechniqueCaster : Component
{
	[Property, Title( "Variante visuelle du Jet d’eau" )]
	public PrefabFile WaterJetVisual { get; set; }

	internal string Feedback { get; private set; }

	private readonly Dictionary<TechniqueId, TimeUntil> _cooldowns = new();
	private TimeUntil _feedbackFor;
	internal TechniqueLoadout Loadout => Components.Get<TechniqueLoadout>();
	private CombatHealth Health => Components.Get<CombatHealth>();
	private TechniqueActions Actions => Components.Get<TechniqueActions>();
	private bool ActionLocked => Health?.IsKnockedOut != false ||
		Components.Get<CombatStatusEffects>()?.IsStunned == true || Components.Get<PlayerMovement>()?.BlocksAttacks == true;

	internal TimeUntil Cooldown( int technique ) => technique == (int)TechniqueId.Dash
		? Components.Get<PlayerMovement>().DashRecharge : _cooldowns.GetValueOrDefault( (TechniqueId)technique );

	internal bool CanUse( TechniqueId technique ) => Loadout?.HasEquipped( technique ) == true && Cooldown( (int)technique ) <= 0f;
	internal bool ReadyToReactivate( int technique ) => Actions?.CanReactivate( (TechniqueId)technique ) == true;

	internal void StartCooldown( TechniqueId technique, float duration )
	{
		_cooldowns[technique] = duration;
		if ( IsProxy )
			ShowCooldown( (int)technique, duration );
	}

	[Rpc.Owner( NetFlags.HostOnly )]
	private void ShowCooldown( int technique, float duration ) => _cooldowns[(TechniqueId)technique] = duration;

	protected override void OnUpdate()
	{
		if ( IsProxy || Components.Get<PracticeTrainingBot>().IsValid() )
			return;

		if ( _feedbackFor <= 0f )
			Feedback = null;

		if ( !Loadout.IsValid() || Loadout.HandleMenuInput() )
			return;

		for ( var slot = 0; slot < TechniqueLoadout.SlotCount; slot++ )
		{
			if ( TechniqueLoadout.SlotPressed( slot ) )
			{
				if ( TryRequestTechnique( slot, Loadout.TechniqueAt( slot ) ) )
					return;
			}
		}
		if ( Input.Pressed( "Attack1" ) && TryRequestTechnique( -1, (int)TechniqueId.Projectile ) )
			return;
		if ( Input.Pressed( "Attack2" ) )
			TryRequestTechnique( -1, (int)TechniqueId.Frontal );
	}

	private bool TryRequestTechnique( int slot, int selection )
	{
		var projectile = Components.Get<BasicProjectileAttack>();
		var melee = Components.Get<BasicMeleeAttack>();
		if ( !SupportsInput( slot, selection, projectile, melee ) || !Loadout.HasEquipped( (TechniqueId)selection ) )
			return false;
		if ( ActionLocked )
		{
			if ( Health?.IsKnockedOut == false )
				SetFeedback( Components.Get<CombatStatusEffects>()?.IsStunned == true
					? "Impossible d’agir pendant l’étourdissement" : "Technique indisponible pendant le sprint ou la ruée" );
			return true;
		}
		if ( Cooldown( selection ) > 0f )
		{
			SetFeedback( "Technique en recharge" );
			return true;
		}

		var controller = Components.Get<PlayerController>();
		if ( !controller.IsValid() )
			return false;
		if ( selection == (int)TechniqueId.Frontal )
		{
			RequestTechnique( slot, selection, Vector3.Zero, Rotation.FromYaw( controller.EyeAngles.yaw ).Forward, false );
			return true;
		}

		var camera = Scene.Camera;
		if ( !camera.IsValid() )
			return false;
		var ray = camera.ScreenNormalToRay( new Vector3( 0.5f, 0.5f, 0f ) );
		var range = selection == (int)TechniqueId.Projectile
			? projectile.TravelDistance + (controller.EyeTransform.Position - ray.Position).Length
			: 2400f;
		var aim = Scene.Trace.Ray( ray.Position, ray.Position + ray.Forward * range )
			.IgnoreGameObjectHierarchy( GameObject ).Run();
		RequestTechnique( slot, selection, aim.EndPosition, ray.Forward, Input.Down( "Walk" ) );
		return true;
	}

	private static bool SupportsInput( int slot, int selection, BasicProjectileAttack projectile, BasicMeleeAttack melee ) =>
		(TechniqueId)selection switch
		{
			TechniqueId.Projectile => projectile.IsValid() && projectile.Enabled,
			TechniqueId.Frontal => melee.IsValid() && melee.Enabled,
			_ => slot >= 0 && TechniqueCatalog.Find( selection )?.CanCastFromSlot == true
		};

	[Rpc.Host( NetFlags.OwnerOnly )]
	private void RequestTechnique( int slot, int selection, Vector3 point, Vector3 cameraForward, bool alternate )
	{
		if ( !Loadout.IsValid() || slot < -1 || slot >= TechniqueLoadout.SlotCount || ActionLocked ||
			!float.IsFinite( point.LengthSquared ) || !float.IsFinite( cameraForward.LengthSquared ) ||
			cameraForward.LengthSquared < 0.5f || cameraForward.LengthSquared > 1.5f )
			return;

		if ( slot >= 0 && selection != Loadout.TechniqueAt( slot ) )
			return;
		var projectile = Components.Get<BasicProjectileAttack>();
		var melee = Components.Get<BasicMeleeAttack>();
		var controller = Components.Get<PlayerController>();
		if ( !SupportsInput( slot, selection, projectile, melee ) || !controller.IsValid() )
			return;
		var technique = (TechniqueId)selection;
		if ( !Loadout.HasEquipped( technique ) )
			return;
		if ( !CanUse( technique ) )
		{
			ShowFeedback( "Technique en recharge" );
			return;
		}

		var definition = TechniqueCatalog.Get( technique );
		var direction = cameraForward.Normal;
		if ( technique == TechniqueId.Frontal && direction.WithZ( 0 ).LengthSquared < 0.5f )
			return;
		BeginAction();
		if ( technique == TechniqueId.Projectile )
		{
			projectile.Cast( controller, point, direction );
			StartCooldown( technique, MathF.Max( definition.Cooldown, projectile.ChargeDuration ) );
			return;
		}
		if ( technique == TechniqueId.Frontal )
		{
			melee.Swing( controller, Rotation.LookAt( direction.WithZ( 0 ) ) );
			StartCooldown( technique, MathF.Max( definition.Cooldown, melee.WindupDuration ) );
			return;
		}

		var cast = new TechniqueCast( this, point, direction, alternate );
		if ( definition.Execute?.Invoke( cast ) ?? cast.LaunchProjectile( technique ) )
		{
			if ( definition.Audio.Any( sound => (sound.StartOn & TechniqueAudioEvent.Activation) != 0 ) )
				PlayActivationAudio( technique, cast.Origin );
			if ( Actions?.CanReactivate( technique ) != true )
				StartCooldown( technique, definition.Cooldown );
		}
		else
			ShowFeedback( "Cible ou emplacement hors de portée" );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void PlayActivationAudio( TechniqueId technique, Vector3 position )
	{
		if ( Application.IsDedicatedServer )
			return;

		foreach ( var sound in TechniqueCatalog.Get( technique ).Audio )
		{
			if ( (sound.StartOn & TechniqueAudioEvent.Activation) != 0 )
				TechniqueAudioPlayback.Play( sound, position );
		}
	}

	internal bool TryGround( Vector3 point, float range, Vector3 sightOrigin, out Vector3 position,
		bool requireLineOfSight, GroundTargeting targeting )
	{
		position = default;
		if ( WorldPosition.DistanceSquared( point ) > range * range )
			return false;

		var ground = TraceTerrain( point + Vector3.Up * targeting.ProbeAbove, point - Vector3.Up * targeting.ProbeBelow );
		if ( !ground.Hit || ground.Normal.z < targeting.MinimumNormalZ )
			return false;

		if ( requireLineOfSight && TraceTerrain( sightOrigin, ground.EndPosition + Vector3.Up * targeting.SightClearance ).Hit )
			return false;

		position = ground.EndPosition + Vector3.Up * targeting.PlacementOffset;
		return true;
	}

	internal SceneTraceResult TraceTerrain( Vector3 begin, Vector3 end )
	{
		var trace = Scene.Trace.Ray( begin, end );
		foreach ( var player in Scene.GetAllComponents<PlayerController>() )
			trace = trace.IgnoreGameObjectHierarchy( player.GameObject );
		return trace.Run();
	}

	internal bool InterruptPreparation()
	{
		var interrupted = Actions?.Interrupt() == true;
		interrupted |= InterruptCombo();
		foreach ( var projectile in Scene.GetAllComponents<CombatProjectile>().Where( p => p.IsPreparingFor( GameObject ) ).ToArray() )
		{
			projectile.GameObject.Destroy();
			interrupted = true;
		}
		foreach ( var swing in Scene.GetAllComponents<MeleeSwing>().Where( p => p.IsPreparingFor( GameObject ) ).ToArray() )
		{
			swing.GameObject.Destroy();
			interrupted = true;
		}
		if ( interrupted )
			Components.Get<CombatFeedback>()?.Report( "Interrompu", CombatFeedbackKind.Control );
		return interrupted;
	}

	internal void BeginAction()
	{
		Actions?.BreakDisguise();
		Actions?.Interrupt();
	}

	[Rpc.Owner( NetFlags.HostOnly )]
	internal void ShowFeedback( string value ) => SetFeedback( value );

	private void SetFeedback( string value )
	{
		Feedback = value;
		_feedbackFor = 1.5f;
	}
}
