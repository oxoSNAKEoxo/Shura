using System;
using Sandbox;

namespace SpellVfx;

public enum AlterationPilotMode
{
	InstantHeal,
	ChanneledHeal,
	SelfHeal,
	Densification,
	Purge,
	EquipmentBuff,
	EquipmentDebuff,
	EquipmentBoth
}

[Title( "Alteration Pilot Showcase" ), Category( "Spell VFX" )]
public sealed class AlterationPilotShowcase : Component
{
	[Property] public ClientVfxSystem VfxSystem { get; set; }
	[Property] public GameObject Target { get; set; }
	[Property] public GameObject Caster { get; set; }
	[Property] public GameObject Weapon { get; set; }

	public AlterationPilotMode Mode { get; private set; }
	public bool Interrupted { get; private set; }
	public int StateVersion { get; private set; }

	private CameraComponent _camera;
	private int _primaryHandle;
	private int _secondaryHandle;
	private float _age;
	private float _yaw = -90f;
	private float _distance = 240f;

	protected override void OnEnabled()
	{
		if ( Application.IsHeadless ) return;
		_camera = Scene.Camera;
		PrepareCharacter( Target );
		PrepareCharacter( Caster );
		SetMode( AlterationPilotMode.InstantHeal );
	}

	protected override void OnDisabled()
	{
		StopEffects();
	}

	protected override void OnUpdate()
	{
		if ( Application.IsHeadless ) return;
		float dt = Time.Delta;
		if ( Input.Down( "Left" ) ) _yaw += 75f * dt;
		if ( Input.Down( "Right" ) ) _yaw -= 75f * dt;
		if ( Input.Down( "Forward" ) ) _distance = Math.Clamp( _distance - 160f * dt, 85f, 450f );
		if ( Input.Down( "Backward" ) ) _distance = Math.Clamp( _distance + 160f * dt, 85f, 450f );
		_distance = Math.Clamp( _distance - Input.MouseWheel.y * 16f, 85f, 450f );
		if ( Input.Pressed( "Jump" ) ) Replay();
		UpdateCamera();

		if ( Interrupted ) return;
		_age += dt;
		if ( _age >= 4.5f ) Replay();
	}

	public void SetMode( AlterationPilotMode mode )
	{
		Mode = mode;
		bool equipment = mode is AlterationPilotMode.EquipmentBuff or AlterationPilotMode.EquipmentDebuff or AlterationPilotMode.EquipmentBoth;
		if ( Target.IsValid() ) Target.Enabled = !equipment;
		if ( Weapon.IsValid() ) Weapon.Enabled = equipment;
		if ( Caster.IsValid() ) Caster.Enabled = mode == AlterationPilotMode.ChanneledHeal;
		_distance = equipment ? 150f : mode == AlterationPilotMode.ChanneledHeal ? 280f : 200f;
		Replay();
	}

	public void Replay()
	{
		StopEffects();
		Interrupted = false;
		_age = 0f;
		if ( !VfxSystem.IsValid() ) return;

		switch ( Mode )
		{
			case AlterationPilotMode.InstantHeal:
				_primaryHandle = VfxSystem.BeginAlteration( AlterationEffect.InstantHeal, Target );
				break;
			case AlterationPilotMode.ChanneledHeal:
				_primaryHandle = VfxSystem.BeginAlteration( AlterationEffect.ChanneledHeal, Target, Caster, 3.6f );
				break;
			case AlterationPilotMode.SelfHeal:
				_primaryHandle = VfxSystem.BeginAlteration( AlterationEffect.ChanneledHeal, Target, Target, 3.6f );
				break;
			case AlterationPilotMode.Densification:
				_primaryHandle = VfxSystem.BeginAlteration( AlterationEffect.Densification, Target, duration: 3.6f );
				break;
			case AlterationPilotMode.Purge:
				_primaryHandle = VfxSystem.BeginAlteration( AlterationEffect.Purge, Target );
				break;
			case AlterationPilotMode.EquipmentBuff:
				_primaryHandle = BeginEquipment( AlterationEffect.EquipmentBuff );
				break;
			case AlterationPilotMode.EquipmentDebuff:
				_primaryHandle = BeginEquipment( AlterationEffect.EquipmentDebuff );
				break;
			case AlterationPilotMode.EquipmentBoth:
				_primaryHandle = BeginEquipment( AlterationEffect.EquipmentBuff );
				_secondaryHandle = BeginEquipment( AlterationEffect.EquipmentDebuff );
				break;
		}
		StateVersion++;
	}

	private int BeginEquipment( AlterationEffect effect )
		=> VfxSystem.BeginAlteration( effect, Weapon, duration: 3.6f,
			localAnchor: new Vector3( -7.5f, -0.25f, 0f ), localAxis: new Vector3( -3.5f, -18.75f, 24f ) );

	public void Interrupt()
	{
		StopEffects();
		Interrupted = true;
		StateVersion++;
	}

	private void StopEffects()
	{
		if ( VfxSystem.IsValid() )
		{
			if ( _primaryHandle > 0 ) VfxSystem.EndAlteration( _primaryHandle );
			if ( _secondaryHandle > 0 ) VfxSystem.EndAlteration( _secondaryHandle );
		}
		_primaryHandle = 0;
		_secondaryHandle = 0;
	}

	private static void PrepareCharacter( GameObject character )
	{
		if ( !character.IsValid() ) return;
		var renderer = character.Components.Get<SkinnedModelRenderer>();
		if ( !renderer.IsValid() ) return;
		renderer.UseAnimGraph = false;
		renderer.Sequence.Name = "AvatarMenu_Idle_01";
		renderer.Sequence.PlaybackRate = 0f;
	}

	private void UpdateCamera()
	{
		if ( !_camera.IsValid() ) _camera = Scene.Camera;
		if ( !_camera.IsValid() ) return;
		bool equipment = Mode is AlterationPilotMode.EquipmentBuff or AlterationPilotMode.EquipmentDebuff or AlterationPilotMode.EquipmentBoth;
		Vector3 focus = equipment ? new Vector3( 0f, 0f, 47f )
			: Mode == AlterationPilotMode.ChanneledHeal ? new Vector3( 0f, 0f, 36f ) : new Vector3( 45f, 0f, 36f );
		float angle = _yaw * MathF.PI / 180f;
		float pitch = 10f * MathF.PI / 180f;
		Vector3 offset = new( MathF.Cos( angle ) * MathF.Cos( pitch ), MathF.Sin( angle ) * MathF.Cos( pitch ), MathF.Sin( pitch ) );
		_camera.WorldPosition = focus + offset * _distance;
		_camera.WorldRotation = Rotation.LookAt( (focus - _camera.WorldPosition).Normal, Vector3.Up );
	}
}
