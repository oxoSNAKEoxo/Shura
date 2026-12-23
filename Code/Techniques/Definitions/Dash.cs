using System;

namespace Shura;

internal static partial class TechniqueDefinitions
{
	internal const float DashCooldown = 1.6f;

	/// <summary>Les réglages du raccourci et de la pose sont dans PlayerMovement ci-dessous. CreateDashTrail règle la traînée.</summary>
	[SkipHotload]
	internal static readonly TechniqueDefinition Dash = new(
		Name: "Ruée",
		Effect: "Déplacement très rapide",
		Trigger: "À la commande",
		Cooldown: DashCooldown );
}

public sealed partial class PlayerMovement
{
	private const float DashDuration = 0.14f;
	private const float DashPoseDuration = 0.22f;
	private const float DashClearance = 1.5f;

	[Property, Range( 80f, 400f )]
	public float DashDistance { get; set; } = 340f;

	private TimeUntil _nextDash;
	private Vector3 _dashDirection;
	private float _dashRemaining;
	private TrailRenderer _dashTrail;
	private TimeSince _dashPoseElapsed;
	private Vector3 _dashPoseDirection;
	private bool _dashPoseActive;

	private void AdvanceDash()
	{
		if ( !IsDashing )
			return;

		if ( IsKnockedOut )
		{
			EndDash();
			return;
		}

		var step = MathF.Min( _dashRemaining, DashDistance * Time.Delta / DashDuration );
		var start = _controller.WorldPosition;
		var end = start + _dashDirection * step;
		var clearance = Vector3.Up * DashClearance;
		var trace = _controller.TraceBody( start + clearance, end + clearance );
		if ( !trace.StartedSolid )
		{
			var distance = trace.Hit ? MathF.Max( 0f, trace.Distance - CollisionSkin ) : step;
			_controller.WorldPosition = start + _dashDirection * distance;
		}

		_dashRemaining -= step;
		if ( trace.Hit || trace.StartedSolid || _dashRemaining <= 0.01f )
			EndDash();
	}

	protected override void OnUpdate()
	{
		if ( Application.IsDedicatedServer )
			return;

		if ( IsDashing && !_dashTrail.IsValid() )
			CreateDashTrail();

		if ( !_dashTrail.IsValid() )
			return;

		_dashTrail.WorldPosition = WorldPosition + Vector3.Up * 42f;
		_dashTrail.Emitting = IsDashing;
	}

	protected override void OnDestroy()
	{
		if ( _dashTrail.IsValid() )
			_dashTrail.GameObject.Destroy();
	}

	private void TryStartDash()
	{
		var techniques = Components.Get<TechniqueCaster>();
		if ( !techniques.IsValid() || techniques.Loadout?.MenuOpen == true || !techniques.CanUse( TechniqueId.Dash ) ||
			!techniques.Loadout.PressedSlotFor( TechniqueId.Dash ) || IsDashing || _localSprint || _chargingJump ||
			Input.Down( JumpAction ) || !_controller.UseInputControls || !_controller.IsOnGround ||
			_controller.IsDucking || _controller.WalkSpeed <= 0f || IsKnockedOut )
			return;

		var facing = new Angles( 0, _controller.EyeAngles.yaw, 0 ).ToRotation();
		var input = Input.AnalogMove;
		var move = new Vector3( input.x, input.y, 0f );
		_dashDirection = move.LengthSquared > 0.01f ? (facing * move).Normal : facing.Forward;
		_dashRemaining = DashDistance;
		_nextDash = TechniqueDefinitions.DashCooldown;
		_controller.UseInputControls = false;
		_controller.WishVelocity = Vector3.Zero;
		if ( _controller.Body.IsValid() )
			_controller.Body.Velocity = Vector3.Up * _controller.Body.Velocity.z;
		IsDashing = true;
		SetHostMovementLock( true );
		PlayDashPose( _dashDirection );
	}

	private void EndDash()
	{
		IsDashing = false;
		_controller.UseInputControls = !IsKnockedOut;
		SetHostMovementLock( _localSprint );
	}

	internal void CancelDash()
	{
		if ( IsDashing )
			EndDash();
	}

	[Rpc.Broadcast( NetFlags.OwnerOnly )]
	private void PlayDashPose( Vector3 direction )
	{
		if ( !float.IsFinite( direction.LengthSquared ) || direction.LengthSquared < 0.0001f )
			return;

		_dashPoseDirection = direction.Normal;
		_dashPoseElapsed = 0f;
		_dashPoseActive = true;
	}

	protected override void OnPreRender()
	{
		var renderer = _controller?.Renderer;
		if ( !_dashPoseActive || !renderer.IsValid() )
			return;

		var elapsed = (float)_dashPoseElapsed;
		var yaw = Rotation.FromYaw( renderer.WorldRotation.Angles().yaw );
		if ( elapsed >= DashPoseDuration )
		{
			renderer.WorldRotation = yaw;
			_dashPoseActive = false;
			return;
		}

		var weight = MathF.Min( elapsed / 0.035f, 1f ) * (1f - elapsed / DashPoseDuration);
		var forward = Vector3.Dot( _dashPoseDirection, yaw.Forward );
		var side = Vector3.Dot( _dashPoseDirection, yaw.Right );
		renderer.WorldRotation = yaw * Rotation.From( new Angles( forward * weight * 8f, 0, side * weight * 8f ) );

		var step = 320f * weight;
		// The practice Human model uses the legacy locomotion graph.
#pragma warning disable CS0618
		renderer.Set( "move_groundspeed", step );
		renderer.Set( "move_x", forward * step );
		renderer.Set( "move_y", side * step );
#pragma warning restore CS0618
	}

	private void CreateDashTrail()
	{
		var obj = Scene.CreateObject( false );
		obj.Name = "Traînée de ruée";
		obj.NetworkMode = NetworkMode.Never;
		obj.WorldPosition = WorldPosition + Vector3.Up * 42f;
		_dashTrail = obj.Components.Create<TrailRenderer>();
		_dashTrail.LifeTime = 0.18f;
		_dashTrail.PointDistance = 6f;
		_dashTrail.MaxPoints = 24;
		_dashTrail.CastShadows = false;
		_dashTrail.Width = new Curve( new Curve.Frame( 0.5f, 6f ) );
		_dashTrail.Color = new Gradient( new Gradient.ColorFrame( 0.5f, new Color( 0.81f, 0.84f, 1f ) ) );
		obj.Enabled = true;
	}
}
