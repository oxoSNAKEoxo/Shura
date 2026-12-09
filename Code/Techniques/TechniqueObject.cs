using System;

namespace Shura;

internal enum TechniqueObjectKind
{
	Decoy, Anchor, Puppet, Wire, Mist, Wind, GroundBind, Swarm, Sound, Water, Plate, Disguise, Charge
}

internal sealed record ObjectLine( Color Tint, float Width = 5f )
{
	internal static readonly ObjectLine Standard = new( new Color( 0.4f, 0.92f, 0.86f ) );
}

internal sealed record ObjectModel( string Path, Vector3 Offset, Vector3 Scale, Color Tint );

internal sealed record ObjectProfile( TechniqueObjectKind Kind, float Lifetime, float Radius = 0f )
{
	internal ObjectLine Line { get; init; } = ObjectLine.Standard;
	internal ObjectModel Model { get; init; }
	internal Vector3 FollowOffset { get; init; } = Vector3.Up * 40f;
	internal float RedirectSpeed { get; init; } = 190f;
	internal float PulsePeriod { get; init; }
	internal int PulseDamage { get; init; }
	internal float ContactHeight { get; init; }
	internal float ContactPadding { get; init; }
	internal float StatusDuration { get; init; }
	internal float WindFacingDot { get; init; } = -0.15f;
}

public sealed partial class TechniqueObject : Component
{
	[Property] internal TechniqueObjectKind Kind { get; private set; }
	[Property] internal float Radius { get; private set; }
	[Property] private Vector3 End { get; set; }
	[Sync] private float Progress { get; set; }

	internal GameObject Source { get; private set; }
	private PlayerController _follow;
	private Vector3 _velocity;
	private Vector3 _destination;
	private ObjectProfile _profile;
	private TimeUntil _expires;
	private TimeUntil _nextPulse;
	private readonly HashSet<Guid> _hit = new();
	private LineRenderer _line;
	internal static TechniqueObject Spawn( GameObject source, Vector3 position, ObjectProfile profile,
		Vector3 end = default, Vector3 velocity = default, PlayerController follow = null )
	{
		var obj = source.Scene.CreateObject( false );
		obj.Name = $"Technique · {profile.Kind}";
		obj.WorldPosition = position;
		var effect = obj.Components.Create<TechniqueObject>();
		effect.Kind = profile.Kind;
		effect._profile = profile;
		effect.Source = source;
		effect.Radius = profile.Radius;
		effect.End = end;
		effect._follow = follow;
		effect._velocity = velocity;
		effect._expires = profile.Lifetime;
		effect._nextPulse = 0f;
		effect.CreateVisual();
		obj.NetworkSpawn( true, null );
		return effect;
	}

	private void CreateVisual()
	{
		if ( _profile.Model is { } model )
		{
			AddModel( model.Path, model.Offset, model.Scale, model.Tint );
			return;
		}

		switch ( Kind )
		{
			case TechniqueObjectKind.Decoy:
				CreateDecoyVisual();
				break;
			case TechniqueObjectKind.Puppet:
				CreatePuppetVisual();
				break;
			case TechniqueObjectKind.Disguise:
				CreateDisguiseVisual();
				break;
			case TechniqueObjectKind.Mist: break;
			case TechniqueObjectKind.Swarm:
				CreateSwarmVisual();
				break;
			case TechniqueObjectKind.Plate:
				CreatePlateVisual();
				break;
			default:
				CreateLine();
				break;
		}
	}

	private void CreateLine()
	{
		var line = Components.Create<LineRenderer>();
		line.UseVectorPoints = true;
		line.CastShadows = false;
		line.Width = new Curve( new Curve.Frame( 0.5f, _profile.Line.Width ) );
		line.Color = new Gradient( new Gradient.ColorFrame( 0.5f, _profile.Line.Tint ) );
	}

	private void AddModel( string path, Vector3 offset, Vector3 scale, Color tint )
	{
		var child = Scene.CreateObject( true );
		child.SetParent( GameObject, false );
		child.LocalPosition = offset;
		child.LocalScale = scale;
		var renderer = child.Components.Create<ModelRenderer>();
		renderer.Model = Model.Load( path );
		renderer.Tint = tint;
	}

	protected override void OnStart()
	{
		_line = Components.Get<LineRenderer>();
		if ( Kind == TechniqueObjectKind.Mist && !Application.IsDedicatedServer )
			CreateMist();
	}

	protected override void OnUpdate()
	{
		if ( Kind == TechniqueObjectKind.Mist )
			UpdateMist();
		if ( !_line.IsValid() )
			return;

		var center = WorldPosition;
		_line.VectorPoints = Kind switch
		{
			TechniqueObjectKind.Wire => [center, End],
			TechniqueObjectKind.Charge => ThrustOutline( center ),
			TechniqueObjectKind.GroundBind => GroundBindOutline( center ),
			TechniqueObjectKind.Wind => WindOutline( center ),
			TechniqueObjectKind.Sound => Circle( center, Radius * Progress, false ),
			TechniqueObjectKind.Water => Circle( center, Radius, true ),
			_ => Circle( center, Radius, false )
		};
	}

	private static List<Vector3> Circle( Vector3 center, float radius, bool sphere )
	{
		var points = new List<Vector3>();
		for ( var i = 0; i <= 24; i++ )
			points.Add( center + Rotation.FromYaw( i * 15f ).Forward * radius );
		if ( sphere )
		{
			for ( var i = 0; i <= 24; i++ )
				points.Add( center + Rotation.FromPitch( i * 15f ).Forward * radius );
		}
		return points;
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost || _profile is null )
			return;
		if ( !Source.IsValid() || _expires <= 0f )
		{
			GameObject.Destroy();
			return;
		}

		if ( _follow.IsValid() )
			WorldPosition = _follow.WorldPosition + _profile.FollowOffset;
		if ( Kind == TechniqueObjectKind.Decoy )
			MoveDecoy();
		else if ( Kind is TechniqueObjectKind.Wind or TechniqueObjectKind.Swarm or TechniqueObjectKind.GroundBind )
			MoveVolume();

		if ( Kind == TechniqueObjectKind.Swarm )
			TickSwarm();
		else if ( Kind == TechniqueObjectKind.Wire )
			TickWire();
		else if ( Kind == TechniqueObjectKind.GroundBind )
			TickGroundBind();
		else if ( Kind == TechniqueObjectKind.Sound )
			TickSound();
	}

	private void MoveVolume()
	{
		var step = _velocity * Time.Delta;
		if ( Kind == TechniqueObjectKind.Swarm )
		{
			var remaining = (_destination - WorldPosition).WithZ( 0f );
			if ( remaining.Length <= step.Length )
			{
				step = remaining;
				_velocity = Vector3.Zero;
			}
		}
		if ( step.LengthSquared <= 0.0001f )
			return;
		var destination = WorldPosition + step;
		var trace = Scene.Trace.Ray( WorldPosition, destination ).IgnoreGameObjectHierarchy( Source );
		foreach ( var player in Scene.GetAllComponents<PlayerController>() )
			trace = trace.IgnoreGameObjectHierarchy( player.GameObject );
		var hit = trace.Run();
		if ( hit.Hit )
		{
			if ( Kind == TechniqueObjectKind.Swarm )
				_velocity = Vector3.Zero;
			else
				GameObject.Destroy();
			return;
		}
		WorldPosition = destination;
	}

	private IEnumerable<PlayerController> Targets( float radius, float height ) =>
		Scene.GetAllComponents<PlayerController>().Where( player =>
			player.Components.Get<CombatHealth>()?.IsKnockedOut == false &&
			TechniqueArea.Intersects( player, WorldPosition, radius, height, false ) );

	internal static float DistanceToSegment( Vector3 start, Vector3 end, Vector3 point )
	{
		var direction = end - start;
		var along = Vector3.Dot( point - start, direction ) / MathF.Max( direction.LengthSquared, 0.001f );
		return (point - (start + direction * Math.Clamp( along, 0f, 1f ))).Length;
	}
}
