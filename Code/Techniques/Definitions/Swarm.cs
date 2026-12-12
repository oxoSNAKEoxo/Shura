namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly ObjectProfile SwarmObject = new( Kind: TechniqueObjectKind.Swarm, Lifetime: 2.8f, Radius: 78f )
	{
		PulseDamage = 9,
		PulsePeriod = 0.38f,
		ContactHeight = 88f,
		RedirectSpeed = 190f,
		AttachVisuals = ( swarm, _, _ ) => swarm.CreateSwarmVisual()
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition Swarm = new(
		Name: "Nuée dirigée",
		Effect: "Dégâts par impulsions dans une zone mobile",
		Trigger: "Pendant la progression",
		Cooldown: 6f,
		Execute: CastSwarm, Recast: TechniqueRecast.Swarm );

	private static bool CastSwarm( TechniqueCast cast ) =>
		cast.Actions?.DirectSwarm( cast.Point, cast.FlatForward, range: 750f ) == true;
}

public sealed partial class TechniqueActions
{
	private TechniqueObject _swarm;

	internal bool DirectSwarm( Vector3 point, Vector3 forward, float range )
	{
		if ( !GroundAt( point, range, out var swarmEnd ) )
			return false;
		if ( _swarm.IsValid() )
		{
			_swarm.DirectToward( swarmEnd );
			Recast &= ~TechniqueRecast.Swarm;
			return true;
		}
		var start = WorldPosition + forward * 35f + Vector3.Up * 15f;
		_swarm = TechniqueObject.Spawn( GameObject, start, TechniqueDefinitions.SwarmObject );
		_swarm.DirectToward( swarmEnd );
		Recast |= TechniqueRecast.Swarm;
		return true;
	}
}

public sealed partial class TechniqueObject
{
	internal void CreateSwarmVisual()
	{
		for ( var i = 0; i < 10; i++ )
		{
			var direction = Rotation.FromYaw( i * 137.5f ).Forward;
			var offset = direction * (20f + i % 4 * 15f) + Vector3.Up * (18f + i % 5 * 13f);
			AddModel( "models/dev/box.vmdl", offset, new Vector3( 0.08f, 0.058f, 0.34f ), new Color( 0.3f, 0.85f, 0.78f ) );
		}
		CreateLine();
	}

	internal void DirectToward( Vector3 destination )
	{
		_destination = destination;
		_velocity = (destination - WorldPosition).WithZ( 0f ).Normal * _profile.RedirectSpeed;
	}

	private void TickSwarm()
	{
		if ( _nextPulse <= 0f )
		{
			_nextPulse = _profile.PulsePeriod;
			foreach ( var player in Targets( Radius, _profile.ContactHeight ) )
				player.Components.Get<CombatHealth>().TakeDamage( _profile.PulseDamage, Source, WorldPosition );
		}
	}
}
