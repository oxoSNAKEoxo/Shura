namespace Shura;

internal readonly record struct TechniqueCast( TechniqueCaster Caster, Vector3 Point, Vector3 Direction, bool Alternate )
{
	internal Scene Scene => Caster.Scene;
	internal GameObject Source => Caster.GameObject;
	internal Vector3 Position => Caster.WorldPosition;
	internal PlayerController Controller => Caster.Components.Get<PlayerController>();
	internal CombatHealth Health => Caster.Components.Get<CombatHealth>();
	internal CombatStatusEffects Effects => Caster.Components.Get<CombatStatusEffects>();
	internal TechniqueActions Actions => Caster.Components.Get<TechniqueActions>();
	internal Vector3 Origin => Controller.EyeTransform.Position - Vector3.Up * 12f;
	internal Rotation Facing => Rotation.FromYaw( Controller.EyeAngles.yaw );

	internal Vector3 FlatForward
	{
		get
		{
			var forward = Direction.WithZ( 0 ).Normal;
			return forward.LengthSquared < 0.1f ? Facing.Forward : forward;
		}
	}

	internal Rotation AimFacing => Rotation.LookAt( FlatForward, Vector3.Up );

	internal SceneTraceResult Aim( float range, float traceRadius = 0f )
	{
		var origin = Origin;
		var aim = Point - origin;
		var direction = Vector3.Dot( aim, Direction ) > 0.001f ? aim.Normal : Direction;
		var end = origin + direction * range;
		var trace = traceRadius > 0f ? Scene.Trace.Sphere( traceRadius, origin, end ) : Scene.Trace.Ray( origin, end );
		return trace.IgnoreGameObjectHierarchy( Source ).Run();
	}

	internal static PlayerController FindPlayer( SceneTraceResult trace ) =>
		trace.GameObject?.Components.GetInAncestorsOrSelf<PlayerController>();

	internal void DrawLink( Vector3 start, Vector3 end, float duration = 0.26f, FieldAppearance appearance = null ) =>
		TechniqueField.SpawnMarker( Scene, Source, start, end, duration, appearance );

	internal bool TryGround( float range, out Vector3 position, bool requireLineOfSight = true, GroundTargeting targeting = null ) =>
		Caster.TryGround( Point, range, Origin, out position, requireLineOfSight, targeting ?? GroundTargeting.Standard );

	internal bool LaunchProjectile( TechniqueId technique )
	{
		CombatProjectile.StartCast( Controller, Point, Direction, technique );
		return true;
	}

	internal bool Grant( StatusApplication application )
	{
		Effects.Grant( application );
		return true;
	}
}
