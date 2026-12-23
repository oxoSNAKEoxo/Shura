using System;

namespace Shura;

internal sealed record ElementalDefenseProfile( TechniqueId Spell, SpellElement Element, float Duration, int Capacity, float Absorption );

public sealed partial class ElementalDefense : Component
{
	[Property] private GameObject Actor { get; set; }
	[Property] private TechniqueId Spell { get; set; }
	[Property] private SpellElement Element { get; set; }
	[Property] private float Duration { get; set; }
	[Sync( SyncFlags.FromHost )] private bool Broken { get; set; }
	[Sync( SyncFlags.FromHost )] private int ContactCount { get; set; }
	[Sync( SyncFlags.FromHost )] private Vector3 ContactPosition { get; set; }

	private PlayerController _controller;
	private int _reserve;
	private float _absorption;
	private TimeSince _age;
	private TimeUntil _ends;
	private TimeSince _sinceContact;
	private int _lastContact;
	private bool _sawBreak;
	private bool _preview;
	private TechniqueAudioPlayback _audio;
	private bool _audioEnded;
	private ModelRenderer _veil;
	private Material _veilMaterial;
	private LineRenderer[] _lines = [];
	private readonly List<VfxReviewEffect> _emitters = [];
	private List<VfxLightEffect> _lights = [];
	private (Color Outer, Color Inner) _colors;
	private const float ScreenWidth = 150f / 2.54f;
	private const float ScreenHeight = 170f / 2.54f;
	private SpellVfxPart _part;
	private Transform[] _flamePoses = [];
	private float ShapeScale => _part?.VisualScale ?? 1f;

	internal static ElementalDefense Start( PlayerController actor, ElementalDefenseProfile profile, bool preview = false )
	{
		var obj = actor.Scene.CreateObject( false );
		obj.Name = $"Défense · {profile.Element}";
		obj.WorldPosition = actor.WorldPosition;
		var effect = obj.Components.Create<ElementalDefense>();
		effect.Actor = actor.GameObject;
		effect._controller = actor;
		effect.Spell = profile.Spell;
		effect.Element = profile.Element;
		effect.Duration = profile.Duration;
		effect._reserve = profile.Capacity;
		effect._absorption = profile.Absorption;
		effect._ends = profile.Duration;
		effect._preview = preview;
		ElementalSpellVfx.Activate( obj, preview );
		return effect;
	}

	private Rotation Facing => Rotation.FromYaw( _controller.EyeAngles.yaw );

	internal int Absorb( int amount, Vector3 origin )
	{
		if ( _reserve <= 0 || Broken || amount <= 0 || !_controller.IsValid() || _ends <= 0f )
			return amount;

		var position = Actor.WorldPosition;
		var facing = Facing;
		var horizontal = (origin - position).WithZ( 0f );
		var incoming = horizontal.LengthSquared > 0.0001f ? horizontal.Normal : facing.Forward;
		if ( Element != SpellElement.Water && Vector3.Dot( incoming, facing.Forward ) < 0.44f )
			return amount;

		var absorbed = Math.Min( _reserve, (int)MathF.Ceiling( amount * _absorption ) );
		_reserve -= absorbed;
		if ( !_preview )
			Actor.Components.Get<CombatFeedback>()?.Report( $"Defense · {absorbed} absorbed", CombatFeedbackKind.Defense );
		var side = Math.Clamp( Vector3.Dot( incoming, facing.Left ), -0.75f, 0.75f );
		var height = Math.Clamp( origin.z - position.z, 22f, 64f );
		var center = position + Vector3.Up * height;
		var contact = Element == SpellElement.Water
			? center + (incoming.LengthSquared > 0.01f ? incoming : facing.Forward) * 22f
			: center + facing.Forward * 26f + facing.Left * (side * ScreenWidth * 0.46f * ShapeScale);
		var normal = Element == SpellElement.Water && incoming.LengthSquared > 0.01f ? incoming : facing.Forward;
		ContactPosition = contact;
		ContactCount++;
		ElementalSpellImpact.Emit( Scene, Element,
			Element == SpellElement.Water ? SpellImpactKind.Ripple : SpellImpactKind.Guard, contact, normal, _preview, Spell );

		if ( _reserve == 0 || Element == SpellElement.Lightning )
		{
			if ( Element == SpellElement.Water )
				ElementalSpellImpact.Emit( Scene, Element, SpellImpactKind.Burst, position + Vector3.Up * 5f, Vector3.Up, _preview, Spell );
			End();
		}
		return amount - absorbed;
	}

	internal void End()
	{
		if ( Broken )
			return;
		Broken = true;
		_ends = 0.32f;
	}

	protected override void OnFixedUpdate()
	{
		if ( !_preview && !Networking.IsHost )
			return;
		if ( !Actor.IsValid() || (Broken && _ends <= 0f) )
			GameObject.Destroy();
		else if ( !Broken && _ends <= 0f )
			End();
	}

}
