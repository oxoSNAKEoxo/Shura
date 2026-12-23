using System;

namespace Shura;

internal enum FieldKind
{
	Explosion, Delayed, Wave, Trap, Emitter, Marker, Wall
}

internal sealed record FieldProfile( FieldKind Kind, float Lifetime, float Radius = 0f, float Height = 0f, int Damage = 0 )
{
	internal float Delay { get; init; }
	internal float Period { get; init; } = 0.65f;
	internal float TrapAfterTrigger { get; init; } = 0.32f;
	internal TrapContact? TrapContact { get; init; }
	internal bool? Spherical { get; init; }
	internal bool AffectsCaster { get; init; } = true;
	internal Knockback? Push { get; init; }
	internal float StunDuration { get; init; }
	internal FieldAppearance Appearance { get; init; } = FieldAppearance.Standard;
}

internal readonly record struct TrapContact( float Radius, float Height );

internal sealed record FieldAppearance( Color? Tint = null, Color? TriggeredTint = null )
{
	internal static readonly FieldAppearance Standard = new();
	internal bool ShowMarker { get; init; } = true;
	internal float Width { get; init; } = 2f;
	internal float TriggeredWidth { get; init; } = 5f;
	internal float PulseFlash { get; init; } = 0.17f;
	internal Action<TechniqueField, Rotation> AttachVisuals { get; init; }
}

public sealed partial class TechniqueField : Component
{
	[Property] private FieldKind Kind { get; set; }
	[Property] private float Radius { get; set; }
	[Property] private float Height { get; set; }
	[Property] private Vector3 RayEnd { get; set; }
	[Property] private Color Tint { get; set; }
	[Property] private Color TriggeredTint { get; set; }
	[Sync] private bool Fired { get; set; }
	[Sync] private float WaveRadius { get; set; }
	[Sync] private int PulseCount { get; set; }
	[Sync] internal float ArmingProgress { get; private set; }

	internal bool HasFired => Fired;
	internal float EffectRadius => Radius;

	[Property] private float Width { get; set; }
	[Property] private float TriggeredWidth { get; set; }
	[Property] private float PulseFlash { get; set; }
	[Property] private bool Spherical { get; set; }

	private Curve _thinLine;
	private Curve _thickLine;
	private GameObject _source;
	private FieldProfile _profile;
	private TimeUntil _expires;
	private TimeUntil _nextPulse;
	private readonly HashSet<Guid> _waveHits = new();
	private LineRenderer _line;
	private bool _renderedFire;
	private float _lastRenderedRadius = -1f;
	private int _displayedPulse;
	private TimeUntil _pulseFlash;

	internal static void SpawnMarker( Scene scene, GameObject source, Vector3 start, Vector3 end, float lifetime, FieldAppearance appearance = null ) =>
		Spawn( scene, source, start, new FieldProfile( FieldKind.Marker, lifetime )
		{
			Appearance = appearance ?? FieldAppearance.Standard
		}, rayEnd: end );

	internal static void Spawn( Scene scene, GameObject source, Vector3 position, FieldProfile profile,
		Vector3 rayEnd = default, Rotation facing = default )
	{
		var kind = profile.Kind;
		var appearance = profile.Appearance;
		var obj = scene.CreateObject( false );
		obj.Name = $"Technique · {kind}";
		obj.WorldPosition = position;
		var field = obj.Components.Create<TechniqueField>();
		field.Kind = kind;
		field.Radius = profile.Radius;
		field.Height = profile.Height;
		field.Spherical = profile.Spherical ?? kind == FieldKind.Explosion;
		field.RayEnd = rayEnd;
		field._source = source;
		field._profile = profile;
		field._expires = profile.Lifetime;
		field._nextPulse = profile.Delay;

		field.ConfigurePresentation( profile, appearance, facing );
		obj.NetworkSpawn( true, null );
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost || _profile is null )
			return;

		if ( Kind == FieldKind.Trap && !_source.IsValid() )
		{
			GameObject.Destroy();
			return;
		}

		if ( _expires <= 0f )
		{
			GameObject.Destroy();
			return;
		}

		if ( Kind == FieldKind.Wave )
		{
			if ( WaveRadius >= Radius )
				return;

			var previous = WaveRadius;
			WaveRadius = MathF.Min( Radius, WaveRadius + Radius * Time.Delta / MathF.Max( _profile.Period, Time.Delta ) );
			ApplyEffects( WaveRadius, previous );
			return;
		}

		if ( _profile.Appearance.AttachVisuals is not null && !Fired )
			ArmingProgress = _profile.Delay > 0f ? Math.Clamp( _nextPulse.Fraction, 0f, 1f ) : 1f;
		if ( _nextPulse > 0f )
			return;

		switch ( Kind )
		{
			case FieldKind.Explosion:
			case FieldKind.Delayed:
				if ( !Fired )
					Fire();
				break;
			case FieldKind.Trap:
				if ( !Fired && HasTrapContact() )
				{
					Fire();
					_expires = _profile.TrapAfterTrigger;
				}
				break;
			case FieldKind.Emitter:
				Fire();
				_nextPulse = _profile.Period;
				break;
		}
	}

	private bool HasTrapContact()
	{
		if ( _profile.TrapContact is not { } contact )
			return Targets( Radius ).Any();

		var up = WorldRotation.Up;
		return Scene.GetAllComponents<PlayerController>().Any( player =>
		{
			if ( player.GameObject == _source || player.Components.Get<CombatHealth>()?.IsKnockedOut != false )
				return false;

			var offset = player.WorldPosition - WorldPosition;
			var height = Vector3.Dot( offset, up );
			return MathF.Abs( height ) <= contact.Height &&
				(offset - up * height).LengthSquared <= contact.Radius * contact.Radius;
		} );
	}

	private void Fire()
	{
		ApplyEffects( Radius, 0f );
		Fired = true;
		PulseCount++;
	}

	private IEnumerable<PlayerController> Targets( float radius ) => Scene.GetAllComponents<PlayerController>()
		.Where( p => p.Components.Get<CombatHealth>()?.IsKnockedOut == false &&
			(_profile.AffectsCaster || p.GameObject != _source) &&
			TechniqueArea.Intersects( p, WorldPosition, radius, Height, Spherical ) );

	private void ApplyEffects( float radius, float inner )
	{
		foreach ( var player in Targets( radius ) )
		{
			if ( Kind == FieldKind.Wave )
			{
				var outerEdge = (player.WorldPosition - WorldPosition).WithZ( 0 ).Length + player.BodyRadius;
				if ( outerEdge < inner || !_waveHits.Add( player.GameObject.Id ) )
					continue;
			}
			if ( _profile.Damage > 0 )
			{
				var health = player.Components.Get<CombatHealth>();
				if ( health?.TakeDamage( _profile.Damage, _source, WorldPosition ) == DamageResult.Damaged &&
					!health.IsKnockedOut && _profile.StunDuration > 0f )
					player.Components.Get<CombatStatusEffects>()?.Grant( CombatStatus.Stun, _profile.StunDuration );
			}
			if ( _profile.Push is { } push )
				player.Components.Get<CombatStatusEffects>()?.ApplyDisplacement( player.WorldPosition - WorldPosition, knockback: push );
		}
	}

}
