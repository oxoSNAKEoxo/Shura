using System;
using System.Linq;

namespace Shura;

[Alias( "Shura.PracticeMovement" )]
public sealed partial class PlayerMovement : Component, PlayerController.IEvents
{
	private const string SprintAction = "Run";
	private const float CollisionSkin = 0.5f;

	[Sync] private bool IsDashing { get; set; }

	private PlayerController _controller;
	private bool _controllerInitialized;
	private string _duckButton;
	private bool _enablePressing;
	private bool _localSprint;
	private bool _hostMovementLock;
	private bool _releaseAfterJump;
	private float _normalRun;
	private float _normalSprint;
	private float _normalCrouch;
	private Vector3 _travelDestination, _travelExit;
	private float _travelSpeed;
	private CaptureMatch _captureMatch;
	private bool _lockedForWaiting;

	private bool IsMatchLocked
	{
		get
		{
			if ( !_captureMatch.IsValid() )
				_captureMatch = Scene?.GetAllComponents<CaptureMatch>().FirstOrDefault();
			return _captureMatch.IsValid() && _captureMatch.Phase is MatchPhase.Waiting or MatchPhase.Finished;
		}
	}

	private bool IsTrainingMenuOpen => !IsProxy && Components.Get<TechniqueLoadout>()?.MenuOpen == true;
	private bool IsMovementLocked => IsMatchLocked || IsTrainingMenuOpen;

	internal bool BlocksAttacks => IsProxy ? (_hostMovementLock || IsMatchLocked || IsDashing) : IsMovementLocked || IsDashing || _travelSpeed > 0f || WantsSprint( Input.Down( SprintAction ) );
	internal int JumpChargePercent => _chargingJump ? (int)MathF.Round( JumpCharge * 100f ) : -1;
	internal TimeUntil DashRecharge => _nextDash;

	protected override void OnStart()
	{
		EnsureController();
	}

	private bool EnsureController()
	{
		if ( !_controller.IsValid() )
			_controller = Components.Get<PlayerController>();
		if ( !_controller.IsValid() )
			return false;

		if ( !_controllerInitialized )
		{
			_controllerInitialized = true;
			_duckButton = _controller.DuckButton;
			_enablePressing = _controller.EnablePressing;
			_normalJumpSpeed = _controller.JumpSpeed;
			_normalRun = _controller.WalkSpeed;
			_normalSprint = _controller.RunSpeed;
			_normalCrouch = _controller.DuckedSpeed;
			// The movement component resolves Space once, before either jump can fire.
			_controller.JumpSpeed = 0f;
		}

		return true;
	}

	void PlayerController.IEvents.PreInput()
	{
		if ( !EnsureController() )
			return;

		if ( IsMovementLocked )
		{
			ApplyWaitingLock();
			return;
		}

		var speed = Components.Get<CombatStatusEffects>()?.SpeedScale ?? 1f;
		_controller.WalkSpeed = _normalRun * speed;
		_controller.RunSpeed = _normalSprint * speed;
		_controller.DuckedSpeed = _normalCrouch * speed;
		if ( speed <= 0f )
		{
			CancelDash();
			if ( _travelSpeed > 0f )
				EndTravel( false );
			_controller.WishVelocity = Vector3.Zero;
			if ( _controller.Body.IsValid() )
				_controller.Body.Velocity = Vector3.Up * _controller.Body.Velocity.z;
		}

		var held = Input.Down( SprintAction );
		if ( Input.Pressed( SprintAction ) )
			_releaseAfterJump = false;

		UpdateSprint( WantsSprint( held ) );
		UpdateJump();
		TryStartDash();
	}

	protected override void OnFixedUpdate()
	{
		if ( IsProxy || !EnsureController() )
			return;

		if ( IsMovementLocked )
		{
			ApplyWaitingLock();
			return;
		}
		else if ( _lockedForWaiting )
		{
			_lockedForWaiting = false;
			if ( _travelSpeed <= 0f )
				_controller.UseInputControls = !IsKnockedOut;
			SetHostMovementLock( _localSprint || IsDashing );
		}
		if ( (Components.Get<CombatStatusEffects>()?.SpeedScale ?? 1f) <= 0f )
		{
			CancelDash();
			if ( _travelSpeed > 0f )
				EndTravel( false );
			_controller.WishVelocity = Vector3.Zero;
			if ( _controller.Body.IsValid() )
				_controller.Body.Velocity = Vector3.Up * _controller.Body.Velocity.z;
			return;
		}
		if ( _travelSpeed > 0f )
		{
			AdvanceTechniqueTravel();
			return;
		}
		AdvanceDash();
	}

	void PlayerController.IEvents.OnJumped()
	{
		_releaseAfterJump = true;
		UpdateSprint( false );
	}

	private bool IsKnockedOut => Components.Get<CombatHealth>()?.IsKnockedOut == true;

	private void ApplyWaitingLock()
	{
		if ( !_lockedForWaiting )
		{
			_lockedForWaiting = true;
			UpdateSprint( false );
			CancelDash();
			if ( _travelSpeed > 0f )
				EndTravel( false );
			_controller.UseInputControls = false;
			_holdingJump = false;
			_chargingJump = false;
			SetHostMovementLock( true );
		}

		_controller.WishVelocity = Vector3.Zero;
		if ( _controller.Body.IsValid() )
			_controller.Body.Velocity = Vector3.Up * _controller.Body.Velocity.z;
	}

	[Rpc.Owner( NetFlags.HostOnly )]
	internal void RelocateForTechnique( Vector3 position ) => Relocate( position );

	private void Relocate( Vector3 position )
	{
		if ( !EnsureController() )
			return;
		if ( _travelSpeed > 0f )
			EndTravel( false );
		CancelDash();
		_controller.WorldPosition = position;
		_controller.Transform.ClearInterpolation();
		_controller.WishVelocity = Vector3.Zero;
		if ( _controller.Body.IsValid() )
			_controller.Body.Velocity = Vector3.Zero;
	}

	[Rpc.Owner( NetFlags.HostOnly )]
	internal void TravelForTechnique( Vector3 start, Vector3 destination, float speed, Vector3 exit )
	{
		if ( !_controller.IsValid() || IsKnockedOut )
			return;
		Relocate( start );
		_travelDestination = destination;
		_travelExit = exit;
		_travelSpeed = speed;
		_controller.UseInputControls = false;
		SetHostMovementLock( true );
	}

	[Rpc.Owner( NetFlags.HostOnly )]
	internal void StopTechniqueTravel()
	{
		if ( _travelSpeed > 0f )
			EndTravel( false );
	}

	private void AdvanceTechniqueTravel()
	{
		if ( IsKnockedOut )
		{
			EndTravel( false );
			return;
		}
		var start = _controller.WorldPosition;
		var offset = _travelDestination - start;
		var distance = offset.Length;
		var step = MathF.Min( distance, _travelSpeed * Time.Delta );
		var direction = offset.Normal;
		if ( _controller.Body.IsValid() )
			_controller.Body.Velocity = Vector3.Zero;
		_controller.PreventGrounding( 0.1f );
		var lift = Vector3.Up * DashClearance;
		var trace = _controller.TraceBody( start + lift, start + lift + direction * step );
		if ( !trace.StartedSolid )
			_controller.WorldPosition = start + direction * (trace.Hit ? MathF.Max( 0f, trace.Distance - CollisionSkin ) : step);
		if ( trace.Hit || trace.StartedSolid || step >= distance - 0.01f )
			EndTravel( true );
	}

	private void EndTravel( bool launch )
	{
		_travelSpeed = 0f;
		_controller.UseInputControls = !IsKnockedOut;
		SetHostMovementLock( _localSprint || IsDashing );
		if ( launch && _travelExit.LengthSquared > 1f )
			_controller.Jump( _travelExit );
	}

	private bool WantsSprint( bool held ) =>
		held && !_releaseAfterJump && _controller.IsValid() && _controller.UseInputControls &&
		_controller.IsOnGround && !_controller.IsDucking && _controller.RunSpeed > 0f && Input.AnalogMove.LengthSquared > 0.01f;

	private void UpdateSprint( bool sprinting )
	{
		if ( _localSprint == sprinting )
			return;

		_localSprint = sprinting;
		_controller.AltMoveButton = sprinting ? SprintAction : string.Empty;
		UpdateDuckButton();
		_controller.EnablePressing = !sprinting && _enablePressing;
		SetHostMovementLock( sprinting || IsDashing );
	}

	private void UpdateDuckButton() =>
		_controller.DuckButton = _localSprint ? string.Empty : _duckButton;

	// The owner sends movement locks on the same reliable channel as attack requests.
	[Rpc.Host( NetFlags.OwnerOnly )]
	private void SetHostMovementLock( bool locked ) => _hostMovementLock = locked;
}
