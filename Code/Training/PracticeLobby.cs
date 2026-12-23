using System.Threading.Tasks;
using Sandbox.Network;

namespace Shura;

/// <summary>
/// Hosts the private training session and spawns or respawns its players.
/// </summary>
public sealed class PracticeLobby : Component, Component.INetworkListener
{
	[Property] public GameObject PlayerPrefab { get; set; }
	[Property] public GameObject WestSpawn { get; set; }
	[Property] public GameObject EastSpawn { get; set; }

	protected override Task OnLoad()
	{
		if ( !Scene.IsEditor && !Networking.IsActive )
		{
			Networking.CreateLobby( new LobbyConfig
			{
				Name = "Shura - Practice",
				Privacy = LobbyPrivacy.Private,
				Hidden = true,
				MaxPlayers = 2,
				DestroyWhenHostLeaves = true
			} );
		}

		return Task.CompletedTask;
	}

	void Component.INetworkListener.OnActive( Connection connection ) => Spawn( connection );

	internal void Respawn( GameObject previousPlayer )
	{
		var connection = previousPlayer.Network.Owner;
		var loadout = previousPlayer.Components.Get<TechniqueLoadout>()?.CopyLoadout();
		previousPlayer.Destroy();
		if ( connection?.IsActive == true )
			Spawn( connection, previousPlayer, loadout );
	}

	private void Spawn( Connection connection, GameObject previousPlayer = null, int[] loadout = null )
	{
		Scene.GetAllComponents<MapLoader>().FirstOrDefault()?.EnsureLoaded();
		var existingPlayer = Scene.GetAllComponents<PlayerController>().FirstOrDefault( x =>
			x.GameObject != previousPlayer && !x.Components.Get<PracticeTrainingBot>().IsValid() );
		var spawn = WestSpawn;

		if ( existingPlayer.IsValid() &&
			existingPlayer.WorldPosition.DistanceSquared( EastSpawn.WorldPosition ) >
			existingPlayer.WorldPosition.DistanceSquared( WestSpawn.WorldPosition ) )
		{
			spawn = EastSpawn;
		}

		var spawnTransform = SnapToGround( Scene, spawn.WorldTransform.WithScale( 1 ) );
		var player = PlayerPrefab.Clone( spawnTransform, name: $"Player - {connection.Name}" );
		player.Components.Create<TechniqueActions>();
		var loadoutComponent = player.Components.Create<TechniqueLoadout>();
		loadoutComponent.SetInGameEditing( true );
		loadoutComponent.InitializeLoadout( loadout );
		PlayerAvatar.ApplyToPlayer( player );
		player.NetworkSpawn( connection );
	}

	internal static Transform SnapToGround( Scene scene, Transform transform )
	{
		if ( !scene.IsValid() )
			return transform;

		var trace = scene.Trace.Ray( transform.Position + Vector3.Up * 1000f, transform.Position - Vector3.Up * 1000f )
			.WithoutTags( MapBoundaries.BoundaryTag );
		foreach ( var player in scene.GetAllComponents<PlayerController>() )
			trace = trace.IgnoreGameObjectHierarchy( player.GameObject );

		var result = trace.Run();
		if ( !result.Hit )
			return transform;

		return transform.WithPosition( new Vector3( transform.Position.x, transform.Position.y, result.EndPosition.z + 4f ) );
	}
}
