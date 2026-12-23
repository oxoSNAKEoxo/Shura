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
	private bool IsPreparing => Scene.GetAllComponents<CombatProjectile>().Any( p => p.IsPreparingFor( GameObject ) ) ||
		Scene.GetAllComponents<MeleeSwing>().Any( s => s.IsPreparingFor( GameObject ) ) ||
		Actions?.IsBusy == true;
	private bool ActionLocked => Health?.IsKnockedOut != false ||
		Components.Get<CombatStatusEffects>()?.IsStunned == true || Components.Get<PlayerMovement>()?.BlocksAttacks == true || IsPreparing;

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
		if ( Input.Pressed( "Attack1" ) )
			TryRequestTechnique( -1, (int)TechniqueId.Frontal );
	}

	private bool TryRequestTechnique( int slot, int selection )
	{
		var isBasicMelee = slot == -1 && selection == (int)TechniqueId.Frontal &&
			Components.Get<BasicMeleeAttack>() is { IsValid: true, Enabled: true };
		if ( !isBasicMelee && (slot < 0 || TechniqueCatalog.Find( selection )?.CanCastFromSlot != true || !Loadout.HasEquipped( (TechniqueId)selection )) )
			return false;
		if ( ActionLocked )
		{
			if ( Scene.GetAllComponents<CaptureMatch>().FirstOrDefault() is { IsValid: true, Phase: MatchPhase.Waiting or MatchPhase.Finished } )
				return true;
			if ( Health?.IsKnockedOut == false )
				SetFeedback( Components.Get<CombatStatusEffects>()?.IsStunned == true
					? "Cannot act while stunned"
					: IsPreparing ? "Already casting a technique" : "Technique unavailable while sprinting or dashing" );
			return true;
		}
		if ( Cooldown( selection ) > 0f )
		{
			SetFeedback( "Technique on cooldown" );
			return true;
		}

		var controller = Components.Get<PlayerController>();
		if ( !controller.IsValid() )
			return false;
		if ( isBasicMelee )
		{
			RequestTechnique( -1, selection, Vector3.Zero, Rotation.FromYaw( controller.EyeAngles.yaw ).Forward, false );
			return true;
		}

		var camera = Scene.Camera;
		if ( !camera.IsValid() )
			return false;
		var ray = camera.ScreenNormalToRay( new Vector3( 0.5f, 0.5f, 0f ) );
		var aim = Scene.Trace.Ray( ray.Position, ray.Position + ray.Forward * 2400f )
			.IgnoreGameObjectHierarchy( GameObject ).Run();
		RequestTechnique( slot, selection, aim.EndPosition, ray.Forward, false );
		return true;
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	private void RequestTechnique( int slot, int selection, Vector3 point, Vector3 cameraForward, bool alternate )
	{
		if ( !Loadout.IsValid() || slot < -1 || slot >= TechniqueLoadout.SlotCount || ActionLocked ||
			!float.IsFinite( point.LengthSquared ) || !float.IsFinite( cameraForward.LengthSquared ) ||
			cameraForward.LengthSquared < 0.5f || cameraForward.LengthSquared > 1.5f )
			return;

		var controller = Components.Get<PlayerController>();
		if ( !controller.IsValid() )
			return;

		if ( slot == -1 )
		{
			if ( selection != (int)TechniqueId.Frontal )
				return;
			var melee = Components.Get<BasicMeleeAttack>();
			if ( !melee.IsValid() || !melee.Enabled )
				return;
			if ( Cooldown( selection ) > 0f )
			{
				ShowFeedback( "Technique on cooldown" );
				return;
			}
			var meleeDirection = cameraForward.Normal;
			if ( meleeDirection.WithZ( 0 ).LengthSquared < 0.5f )
				return;
			BeginAction();
			melee.Swing( controller, Rotation.LookAt( meleeDirection.WithZ( 0 ) ) );
			StartCooldown( TechniqueId.Frontal, MathF.Max( TechniqueCatalog.Get( TechniqueId.Frontal ).Cooldown, melee.WindupDuration ) );
			return;
		}

		if ( selection != Loadout.TechniqueAt( slot ) || TechniqueCatalog.Find( selection )?.CanCastFromSlot != true )
			return;
		var technique = (TechniqueId)selection;
		if ( !Loadout.HasEquipped( technique ) )
			return;
		if ( !CanUse( technique ) )
		{
			ShowFeedback( "Technique on cooldown" );
			return;
		}

		var definition = TechniqueCatalog.Get( technique );
		var direction = cameraForward.Normal;
		var previous = Actions?.CaptureActive();

		var cast = new TechniqueCast( this, point, direction, alternate );
		if ( definition.Execute?.Invoke( cast ) ?? cast.LaunchProjectile( technique ) )
		{
			if ( previous.HasValue )
				Actions?.FinishCastTransition( previous.Value );
			else
				Actions?.BreakDisguise();
			if ( definition.Audio.Any( sound => (sound.StartOn & TechniqueAudioEvent.Activation) != 0 ) )
				PlayActivationAudio( technique, cast.Origin );
			if ( Actions?.CanReactivate( technique ) != true )
				StartCooldown( technique, definition.Cooldown );
		}
		else
			ShowFeedback( "Target or location out of range" );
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
			Components.Get<CombatFeedback>()?.Report( "Interrupted", CombatFeedbackKind.Control );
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
