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
	internal bool? Spherical { get; init; }
	internal bool AffectsCaster { get; init; } = true;
	internal Knockback? Push { get; init; }
	internal FieldAppearance Appearance { get; init; } = FieldAppearance.Standard;
}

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
		field.Tint = appearance.Tint ?? (kind == FieldKind.Marker ? new Color( 0.55f, 0.92f, 1f ) : new Color( 1f, 0.71f, 0.18f ));
		field.TriggeredTint = appearance.TriggeredTint ?? (profile.Push is not null && profile.Damage == 0 ? new Color( 1f, 0.8f, 0.43f ) : new Color( 1f, 0.31f, 0.5f ));
		field.Width = appearance.Width;
		field.TriggeredWidth = appearance.TriggeredWidth;
		field.PulseFlash = appearance.PulseFlash;
		field._source = source;
		field._profile = profile;
		field._expires = profile.Lifetime;
		field._nextPulse = profile.Delay;

		if ( kind == FieldKind.Wall )
			field.CreateWall( facing );
		else if ( appearance.ShowMarker )
		{
			var line = obj.Components.Create<LineRenderer>();
			line.UseVectorPoints = true;
			line.CastShadows = false;
			if ( kind == FieldKind.Emitter )
				field.CreateEmitterMarker();
		}

		appearance.AttachVisuals?.Invoke( field, facing );
		obj.NetworkSpawn( true, null );
	}

	protected override void OnStart()
	{
		_line = Components.Get<LineRenderer>();
		_thinLine = new Curve( new Curve.Frame( 0.5f, Width ) );
		_thickLine = new Curve( new Curve.Frame( 0.5f, TriggeredWidth ) );
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost || _profile is null )
			return;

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
				if ( !Fired && Targets( Radius ).Any() )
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
				player.Components.Get<CombatHealth>()?.TakeDamage( _profile.Damage, _source, WorldPosition );
			if ( _profile.Push is { } push )
				player.Components.Get<CombatStatusEffects>()?.ApplyDisplacement( player.WorldPosition - WorldPosition, knockback: push );
		}
	}

	protected override void OnUpdate()
	{
		if ( !_line.IsValid() )
			return;

		if ( _displayedPulse != PulseCount )
		{
			_displayedPulse = PulseCount;
			_pulseFlash = PulseFlash;
		}

		var radius = Kind == FieldKind.Wave ? WaveRadius : Radius;
		var flashing = Kind == FieldKind.Emitter ? _pulseFlash > 0f : Fired;
		if ( _lastRenderedRadius == radius && _renderedFire == flashing )
			return;

		_lastRenderedRadius = radius;
		_renderedFire = flashing;
		_line.Width = flashing || Kind == FieldKind.Wave ? _thickLine : _thinLine;
		var color = flashing ? TriggeredTint : Tint;
		_line.Color = new Gradient( new Gradient.ColorFrame( 0.5f, color ) );
		_line.VectorPoints = Kind == FieldKind.Marker
			? [WorldPosition, RayEnd]
			: Outline( radius );
	}

	private List<Vector3> Outline( float radius )
	{
		const int slices = 36;
		var center = WorldPosition + Vector3.Up * (Spherical ? 0f : 2f);
		var points = new List<Vector3>( 2 * (slices + 1) );
		for ( var i = 0; i <= slices; i++ )
			points.Add( center + new Angles( 0, i * 360f / slices, 0 ).Forward * radius );
		if ( Spherical )
		{
			for ( var i = 0; i <= slices; i++ )
				points.Add( center + new Angles( i * 360f / slices, 0, 0 ).Forward * radius );
		}
		else if ( Kind == FieldKind.Delayed && Fired )
		{
			for ( var i = 0; i <= slices; i++ )
				points.Add( center + Vector3.Up * Height + new Angles( 0, i * 360f / slices, 0 ).Forward * radius );
		}
		return points;
	}
}
