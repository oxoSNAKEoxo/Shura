using System;

namespace Shura;

internal sealed record LobProfile( float Range, float Gravity, float ExtraHeight, float CollisionRadius, FieldProfile Impact )
{
	internal float FlightGrace { get; init; } = 0.2f;
	internal required string Model { get; init; }
	internal required float ModelScale { get; init; }
	internal required Color Tint { get; init; }
	internal required float TrailDuration { get; init; }
	internal required float TrailSpacing { get; init; }
}

public sealed class LobbedProjectile : Component
{
	private LobProfile _profile;
	private GameObject _source;
	private Vector3 _velocity;
	private TimeUntil _flightEnds;

	internal static void Launch( GameObject source, Vector3 start, Vector3 target, LobProfile profile )
	{
		var obj = source.Scene.CreateObject( false );
		obj.Name = "Projectile en cloche";
		obj.WorldPosition = start;
		obj.WorldScale = new Vector3( profile.ModelScale );
		var renderer = obj.Components.Create<ModelRenderer>();
		renderer.Model = Model.Load( profile.Model );
		renderer.Tint = profile.Tint;
		var trail = obj.Components.Create<TrailRenderer>();
		trail.LifeTime = profile.TrailDuration;
		trail.PointDistance = profile.TrailSpacing;
		trail.CastShadows = false;
		trail.Color = new Gradient( new Gradient.ColorFrame( 0.5f, renderer.Tint ) );

		var projectile = obj.Components.Create<LobbedProjectile>();
		var apex = MathF.Max( start.z, target.z ) + profile.ExtraHeight;
		var rise = MathF.Sqrt( 2f * (apex - start.z) / profile.Gravity );
		var fall = MathF.Sqrt( 2f * (apex - target.z) / profile.Gravity );
		var duration = rise + fall;
		projectile._source = source;
		projectile._profile = profile;
		projectile._velocity = (target - start).WithZ( 0 ) / duration + Vector3.Up * (profile.Gravity * rise);
		projectile._flightEnds = duration + profile.FlightGrace;
		obj.NetworkSpawn( true, null );
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost || _profile is null )
			return;

		var delta = Time.Delta;
		var gravity = Vector3.Down * _profile.Gravity;
		var end = WorldPosition + _velocity * delta + gravity * (0.5f * delta * delta);
		var trace = Scene.Trace.Sphere( _profile.CollisionRadius, WorldPosition, end );
		if ( _source.IsValid() )
			trace = trace.IgnoreGameObjectHierarchy( _source );
		var hit = trace.Run();
		if ( hit.Hit || hit.StartedSolid || _flightEnds <= 0f )
		{
			TechniqueField.Spawn( Scene, _source, hit.Hit ? hit.EndPosition : WorldPosition, _profile.Impact );
			GameObject.Destroy();
			return;
		}
		WorldPosition = end;
		_velocity += gravity * delta;
	}
}
