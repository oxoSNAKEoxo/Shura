using System;

namespace Shura;

internal static partial class TechniqueDefinitions
{
	/// <summary>UpdateJump, dans PlayerMovement ci-dessous, règle la charge, la posture et l’impulsion.</summary>
	[SkipHotload]
	internal static readonly TechniqueDefinition Jump = new(
		Name: "Saut chargé",
		Effect: "Impulsion verticale",
		Trigger: "Au relâchement d’Espace",
		Cooldown: 0f,
		Shortcut: "Ctrl + Espace", CanEquip: false );
}

public sealed partial class PlayerMovement
{
	private const string JumpAction = "Jump";

	[Property, Range( 0.15f, 2f )]
	public float FullJumpChargeTime { get; set; } = 0.9f;

	[Property, Range( 300f, 800f )]
	public float ChargedJumpSpeed { get; set; } = 620f;

	private bool _chargingJump;
	private bool _duckLockedAfterCharge;
	private TimeSince _jumpChargeElapsed;
	private float _normalJumpSpeed;

	private float JumpCharge => Math.Clamp( (float)_jumpChargeElapsed / FullJumpChargeTime, 0f, 1f );

	private void ReleaseChargePosture()
	{
		if ( _duckLockedAfterCharge && _controller.IsOnGround && !Input.Down( _duckButton ) )
		{
			_duckLockedAfterCharge = false;
			UpdateDuckButton();
		}
	}

	private void UpdateJump()
	{
		var canJump = _controller.UseInputControls && _controller.IsOnGround && _controller.WalkSpeed > 0f &&
			!IsKnockedOut;
		if ( !canJump )
		{
			_chargingJump = false;
			return;
		}

		var crouchHeld = !_localSprint && !_duckLockedAfterCharge &&
			!string.IsNullOrEmpty( _duckButton ) && Input.Down( _duckButton );
		var jumpHeld = Input.Down( JumpAction );

		if ( crouchHeld && jumpHeld )
		{
			if ( !_chargingJump )
				_jumpChargeElapsed = 0f;

			_chargingJump = true;
			return;
		}

		if ( !_chargingJump )
		{
			if ( Input.Pressed( JumpAction ) && _normalJumpSpeed > 0f )
				LaunchJump( _normalJumpSpeed );

			return;
		}

		_chargingJump = false;
		// Releasing Space fires the charge, including when both keys come up together.
		if ( jumpHeld )
			return;

		// Height is proportional to squared launch speed, so the meter grows linearly with height.
		var minSpeedSquared = _normalJumpSpeed * _normalJumpSpeed;
		var maxSpeedSquared = ChargedJumpSpeed * ChargedJumpSpeed;
		var speed = MathF.Sqrt( minSpeedSquared + (maxSpeedSquared - minSpeedSquared) * JumpCharge );

		// Change posture before takeoff. Airborne uncrouching moves the player's feet down.
		_controller.UpdateDucking( false );
		_duckLockedAfterCharge = true;
		UpdateDuckButton();
		LaunchJump( speed );
	}

	private void LaunchJump( float speed )
	{
		_controller.Jump( Vector3.Up * speed );
		_controller.OnJumped();
		GameObject.RunEvent<PlayerController.IEvents>( x => x.OnJumped() );
	}
}
