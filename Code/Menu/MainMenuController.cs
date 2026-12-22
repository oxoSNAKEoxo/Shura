using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Sandbox.Network;

namespace Shura;

/// <summary>Main menu state, lobby discovery/creation, and gentle background camera motion.</summary>
public sealed class MainMenuController : Component
{
	public const string MenuScene = "scenes/main-menu.scene";
	public const string MatchScene = "scenes/capture-match.scene";
	public const string PracticeScene = "scenes/multiplayer-practice.scene";

	public List<LobbyInformation> Lobbies { get; private set; } = new();
	public bool IsLoadingLobbies { get; private set; }
	public bool IsJoining { get; private set; }
	public string StatusMessage { get; private set; }
	public int Revision { get; private set; }

	private Vector3 _basePosition;
	private Rotation _baseRotation;
	private bool _hasCameraBase;

	protected override void OnStart()
	{
		if ( !Scene.IsEditor && Networking.IsActive )
			return;

		if ( Scene.Camera.IsValid() )
		{
			_basePosition = Scene.Camera.WorldPosition;
			_baseRotation = Scene.Camera.WorldRotation;
			_hasCameraBase = true;
		}

		_ = RefreshLobbiesAsync();
	}

	protected override void OnUpdate()
	{
		if ( !_hasCameraBase || !Scene.Camera.IsValid() )
			return;

		var t = Time.Now * 0.2f;
		Scene.Camera.WorldPosition = _basePosition + new Vector3( MathF.Sin( t ) * 16f, MathF.Cos( t * 0.8f ) * 22f, MathF.Sin( t * 0.5f ) * 6f );
		Scene.Camera.WorldRotation = _baseRotation * Rotation.FromYaw( MathF.Sin( t * 0.6f ) * 2.5f );
	}

	public async Task RefreshLobbiesAsync()
	{
		if ( IsLoadingLobbies )
			return;

		IsLoadingLobbies = true;
		Revision++;
		try
		{
			var results = await Networking.QueryLobbies();
			Lobbies = results
				.Where( l => !l.IsHidden && !l.IsOutdated )
				.OrderBy( l => l.IsFull )
				.ThenByDescending( l => l.Members )
				.ToList();
		}
		catch ( Exception ex )
		{
			Log.Warning( $"Failed to query lobbies: {ex.Message}" );
			Lobbies = new();
		}
		finally
		{
			IsLoadingLobbies = false;
			Revision++;
		}
	}

	public async Task QuickPlayAsync()
	{
		if ( IsJoining )
			return;

		IsJoining = true;
		StatusMessage = "Recherche d’un duel 1v1…";
		Revision++;

		try
		{
			var results = await Networking.QueryLobbies();
			var match = results.FirstOrDefault( l =>
				!l.IsFull && !l.IsHidden && !l.IsOutdated &&
				l.Members > 0 && l.MaxMembers <= CaptureMatch.MaxDuelPlayers );

			if ( match.LobbyId != 0 )
			{
				StatusMessage = $"Connexion à {match.Name}…";
				Revision++;
				Networking.Connect( match.LobbyId.ToString() );
				return;
			}
		}
		catch ( Exception ex )
		{
			Log.Warning( $"QuickPlay lobby query failed: {ex.Message}" );
		}

		IsJoining = false;
		CreateMatchLobby( LobbyPrivacy.Public, false );
	}

	public void CreateMatchLobby( LobbyPrivacy privacy, bool hidden )
	{
		if ( IsJoining )
			return;

		IsJoining = true;
		StatusMessage = "Création du duel…";
		Revision++;

		var hostName = Connection.Local?.DisplayName;
		var title = string.IsNullOrWhiteSpace( hostName ) ? "Shura · Duel 1v1" : $"Shura · {hostName}";
		Networking.CreateLobby( new LobbyConfig
		{
			Name = title,
			Privacy = privacy,
			Hidden = hidden,
			MaxPlayers = CaptureMatch.MaxDuelPlayers,
			DestroyWhenHostLeaves = true
		} );
		Scene.Load( MatchScene );
	}

	public void JoinLobby( LobbyInformation lobby )
	{
		if ( IsJoining || lobby.IsFull )
			return;

		IsJoining = true;
		StatusMessage = $"Connexion à {lobby.Name}…";
		Revision++;
		Networking.Connect( lobby.LobbyId.ToString() );
	}

	public void StartTraining()
	{
		if ( IsJoining )
			return;

		IsJoining = true;
		StatusMessage = "Chargement de l’entraînement…";
		Revision++;

		Networking.CreateLobby( new LobbyConfig
		{
			Name = "Shura · Entraînement",
			Privacy = LobbyPrivacy.Private,
			Hidden = true,
			MaxPlayers = 1,
			DestroyWhenHostLeaves = true
		} );
		Scene.Load( PracticeScene );
	}

	public void QuitGame() => Game.Close();

	internal static void ReturnToMenu( Scene scene )
	{
		Networking.Disconnect();
		scene.Load( MenuScene );
	}
}
