using System;

namespace Shura;

[Flags]
internal enum TechniqueRecast { None = 0, Wire = 1, Mark = 2, Puppet = 4, Swarm = 8 }

public sealed partial class TechniqueActions : Component
{
	internal readonly record struct ActiveChannelSnapshot( float HealUntil, PlayerController Prisoner, TechniqueObject Charge, DragonBreath Breath );

	[Sync( SyncFlags.FromHost )] private TechniqueRecast Recast { get; set; }
	[Sync( SyncFlags.FromHost )] internal bool IsBusy { get; private set; }

	private PlayerController Controller => Components.Get<PlayerController>();
	private PlayerMovement Movement => Components.Get<PlayerMovement>();
	private CombatHealth Health => Components.Get<CombatHealth>();
	private CombatStatusEffects Effects => Components.Get<CombatStatusEffects>();
	private TechniqueCaster Caster => Components.Get<TechniqueCaster>();
	private CombatFeedback Feedback => Components.Get<CombatFeedback>();

	private const float ChannelTolerance = 15f;
	private Vector3 _channelOrigin;
	private DragonBreath _dragonBreath;

	internal bool CanReactivate( TechniqueId technique ) => (Recast & TechniqueCatalog.Get( technique ).Recast) != 0;

	internal bool GroundAt( Vector3 point, float range, out Vector3 position, GroundTargeting targeting = null ) =>
		Caster.TryGround( point, range, Controller.EyePosition, out position, requireLineOfSight: true, targeting ?? GroundTargeting.FromEyes );

	private bool CanOccupy( Vector3 position )
	{
		var clearance = position + Vector3.Up * 2f;
		var trace = Controller.TraceBody( clearance, clearance + Vector3.Up * 1f );
		return !trace.Hit && !trace.StartedSolid;
	}

	private void MoveInstantly( Vector3 position )
	{
		// Update the authority's position immediately, then move the owning controller.
		WorldPosition = position;
		Transform.ClearInterpolation();
		Movement.RelocateForTechnique( position );
	}

	private void ExpirePlaced( TechniqueObject placed, TechniqueId technique )
	{
		var flag = TechniqueCatalog.Get( technique ).Recast;
		if ( placed.IsValid() || (Recast & flag) == 0 )
			return;
		Recast &= ~flag;
		Caster.StartCooldown( technique, TechniqueCatalog.Get( technique ).Cooldown );
	}

	private void UpdateBusy() => IsBusy = _charge.IsValid() || _dragonBreath.IsValid();

	internal ActiveChannelSnapshot CaptureActive() => new( _healUntil, _prisoner, _charge, _dragonBreath );

	internal void FinishCastTransition( ActiveChannelSnapshot previous )
	{
		BreakDisguise();
		if ( previous.HealUntil > 0f && _healUntil == previous.HealUntil )
			_healUntil = 0f;
		if ( previous.Prisoner.IsValid() && previous.Prisoner == _prisoner )
			StopPrison();
		if ( previous.Charge.IsValid() && previous.Charge == _charge )
			CancelCharge();
		if ( previous.Breath.IsValid() && previous.Breath == _dragonBreath )
		{
			_dragonBreath.GameObject.Destroy();
			_dragonBreath = null;
		}
		UpdateBusy();
	}

	internal bool Interrupt()
	{
		var interrupted = _healUntil > 0f || _prisoner.IsValid() || _charge.IsValid() || _dragonBreath.IsValid();
		_healUntil = 0f;
		StopPrison();
		CancelCharge();
		if ( _dragonBreath.IsValid() )
			_dragonBreath.GameObject.Destroy();
		_dragonBreath = null;
		UpdateBusy();
		return interrupted;
	}

	internal void OnDamaged()
	{
		BreakDisguise();
		Interrupt();
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost || !Health.IsValid() )
			return;
		if ( Health.IsKnockedOut )
		{
			OnDamaged();
			EndElementalDefense();
			return;
		}

		TickDisguise();
		var movedWhileChanneling = _channelOrigin.DistanceSquared( WorldPosition ) > ChannelTolerance * ChannelTolerance;
		TickHealing( movedWhileChanneling );
		TickPrison();
		TickCharge();
		ExpirePlaced( _wireAnchor, TechniqueId.Tripwire );
		ExpirePlaced( _mark, TechniqueId.RecallMark );
		ExpirePlaced( _puppet, TechniqueId.Puppet );
		ExpirePlaced( _swarm, TechniqueId.Swarm );
		UpdateBusy();
	}

	protected override void OnDestroy()
	{
		if ( Networking.IsHost )
		{
			StopPrison( showRelease: false );
			EndElementalDefense();
		}
	}

	private void Report( string text, CombatFeedbackKind kind ) => Feedback?.Report( text, kind );
}
