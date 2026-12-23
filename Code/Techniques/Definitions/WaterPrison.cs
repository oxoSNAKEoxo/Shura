namespace Shura;

internal static partial class TechniqueDefinitions
{
	internal const float WaterPrisonRiseDuration = 0.32f;

	[SkipHotload]
	internal static readonly ObjectProfile WaterObject = new( Kind: TechniqueObjectKind.Water, Lifetime: 2.35f, Radius: 110f / 2.54f )
	{
		FollowOffset = Vector3.Up * (110f / 2.54f),
		AttachVisuals = ( bubble, _, _ ) => CreateWaterPrisonVisual( bubble.GameObject, bubble.Radius )
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition WaterPrison = new(
		Name: "Bulle d’eau",
		Effect: "Retient une cible à portée de bras",
		Trigger: "À la capture, même si le lanceur se déplace",
		Cooldown: 5f,
		Execute: CastWaterPrison )
	{
		VisualPrefab = "vfx/water/spells/water-prison.prefab",
		Audio =
		[
			new( Sound: "audio/techniques/water/cast.sound",
				StartOn: TechniqueAudioEvent.Launch,
				StopOn: TechniqueAudioEvent.End,
				FollowUntil: TechniqueAudioEvent.End,
				FadeOut: 0.15f,
				Volume: 0.8f,
				Pitch: 0.82f ),
			new( Sound: "audio/techniques/water/impact.sound",
				StartOn: TechniqueAudioEvent.End,
				MaxDuration: 1.1f,
				FadeOut: 0.2f,
				Volume: 0.85f,
				Pitch: 1f )
		]
	};

	internal static WaterPrisonVfx CreateWaterPrisonVisual( GameObject gameObject, float radius )
	{
		var visual = gameObject.Components.Create<WaterPrisonVfx>();
		visual.Diameter = radius * 2f;
		return visual;
	}

	private static bool CastWaterPrison( TechniqueCast cast ) =>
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
		_prisoner = target;
		target.Components.Get<CombatStatusEffects>().Grant( CombatStatus.Prison, TechniqueDefinitions.WaterObject.Lifetime );
		_water = TechniqueObject.Spawn( GameObject, target.WorldPosition + TechniqueDefinitions.WaterObject.FollowOffset, TechniqueDefinitions.WaterObject, follow: target );
		return true;
	}

	private void StopPrison( bool showRelease = true )
	{
		if ( _prisoner.IsValid() )
		{
			_prisoner.Components.Get<CombatStatusEffects>()?.Remove( CombatStatus.Prison );
			if ( showRelease )
				ElementalSpellImpact.Emit( Scene, SpellElement.Water, SpellImpactKind.Burst,
					_prisoner.WorldPosition + Vector3.Up * 4f, Vector3.Up, spell: TechniqueId.WaterPrison );
		}
		_prisoner = null;
		if ( _water.IsValid() )
			_water.GameObject.Destroy();
		_water = null;
	}

	private void TickPrison()
	{
		if ( _prisoner is not null && (!_prisoner.IsValid() || !_water.IsValid() ||
			_prisoner.Components.Get<CombatStatusEffects>()?.ActiveStatuses.HasFlag( CombatStatus.Prison ) != true ||
			_prisoner.Components.Get<CombatHealth>()?.IsKnockedOut != false) )
			StopPrison();
	}
}

