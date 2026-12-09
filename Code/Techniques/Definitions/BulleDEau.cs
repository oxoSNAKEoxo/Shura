namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly ObjectProfile WaterObject = new( Kind: TechniqueObjectKind.Water, Lifetime: 2.35f, Radius: 44f )
	{
		Line = new( Tint: new Color( 0.23f, 0.72f, 1f ) )
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition BulleDEau = new(
		Name: "Bulle d’eau",
		Effect: "Retient une cible à portée de bras",
		Trigger: "Tant que le lanceur maintient la bulle",
		Cooldown: 5f,
		Execute: CastBulleDEau );

	private static bool CastBulleDEau( TechniqueCast cast ) =>
		cast.Actions?.StartPrison( cast.Origin, cast.Point, cast.Direction, range: 85f ) == true;
}

public sealed partial class TechniqueActions
{
	private TechniqueObject _water;
	private PlayerController _prisoner;

	internal bool StartPrison( Vector3 origin, Vector3 point, Vector3 direction, float range )
	{
		var aim = (point - origin).Normal;
		if ( Vector3.Dot( aim, direction ) < 0.1f )
			aim = direction;
		var trace = Scene.Trace.Sphere( 13f, origin, origin + aim * range ).IgnoreGameObjectHierarchy( GameObject ).Run();
		var target = trace.GameObject?.Components.GetInAncestorsOrSelf<PlayerController>();
		if ( !target.IsValid() || target.Components.Get<CombatHealth>()?.IsKnockedOut != false ||
			target.Components.Get<CombatStatusEffects>().ActiveStatuses.HasFlag( CombatStatus.Prison ) )
			return false;
		StopPrison();
		_channelOrigin = WorldPosition;
		_prisoner = target;
		target.Components.Get<CombatStatusEffects>().Grant( CombatStatus.Prison, TechniqueDefinitions.WaterObject.Lifetime );
		_water = TechniqueObject.Spawn( GameObject, target.WorldPosition + TechniqueDefinitions.WaterObject.FollowOffset, TechniqueDefinitions.WaterObject, follow: target );
		return true;
	}

	private void StopPrison()
	{
		if ( _prisoner.IsValid() )
			_prisoner.Components.Get<CombatStatusEffects>()?.Remove( CombatStatus.Prison );
		_prisoner = null;
		if ( _water.IsValid() )
			_water.GameObject.Destroy();
		_water = null;
	}

	private void TickPrison( bool moved )
	{
		if ( _prisoner.IsValid() && (moved || !_water.IsValid() ||
			_prisoner.Components.Get<CombatStatusEffects>()?.ActiveStatuses.HasFlag( CombatStatus.Prison ) != true ||
			_prisoner.Components.Get<CombatHealth>()?.IsKnockedOut != false) )
			StopPrison();
	}
}

