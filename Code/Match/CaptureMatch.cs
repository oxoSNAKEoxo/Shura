using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Sandbox.Network;

namespace Shura;

public enum MatchPhase
{
	Waiting,
	Playing,
	Intermission,
	Finished
}

public enum RoundEndReason
{
	None,
	Knockout,
	Capture,
	TimeExpired
}

/// <summary>Host-authoritative, best-of-nine (first to 5) 1v1 attack and defence duel.</summary>
public sealed class CaptureMatch : Component, Component.INetworkListener
{
	public const int RoundsToWin = 5;
	public const int MaxDuelPlayers = 2;
	public const string LobbyDataModeKey = "sh_mode";
	public const string LobbyModeDuel = "duel";
	public const string LobbyDataJoinableKey = "sh_join";
	public const string LobbyDataPublicKey = "sh_pub";
	public const string LobbyDataCodeKey = "sh_code";

	[Property] public GameObject PlayerPrefab { get; set; }
	[Property, Title( "Départ attaquant" )] public GameObject AttackerSpawn { get; set; }
	[Property, Title( "Départ défenseur" )] public GameObject DefenderSpawn { get; set; }
	[Property, Title( "Point de capture" )] public GameObject CapturePoint { get; set; }
	[Property] public float RoundDurationSeconds { get; set; } = 75f;
	[Property] public float CaptureDurationSeconds { get; set; } = 10f;
	[Property, Title( "Rayon de capture" ), Range( 40f, 1000f )] public float CaptureRadius { get; set; } = 160f;
	[Property, Title( "Hauteur de capture" ), Range( 40f, 600f )] public float CaptureHeight { get; set; } = 160f;
	[Property] public float IntermissionSeconds { get; set; } = 5f;
	[Property, Title( "Test solo (Éditeur)" )] public bool AllowSoloTestInEditor { get; set; } = false;

	[Sync( SyncFlags.FromHost )] public MatchPhase Phase { get; private set; } = MatchPhase.Waiting;
	[Sync( SyncFlags.FromHost )] public int RoundNumber { get; private set; } = 1;
	[Sync( SyncFlags.FromHost )] public int TeamAScore { get; private set; }
	[Sync( SyncFlags.FromHost )] public int TeamBScore { get; private set; }
	[Sync( SyncFlags.FromHost )] public int AttackingTeam { get; private set; }
	[Sync( SyncFlags.FromHost )] public int SecondsRemaining { get; private set; }
	[Sync( SyncFlags.FromHost )] public int CapturePercent { get; private set; }
	[Sync( SyncFlags.FromHost )] public int WinningTeam { get; private set; } = -1;
	[Sync( SyncFlags.FromHost )] public int PlayerCount { get; private set; }
	[Sync( SyncFlags.FromHost )] public RoundEndReason LastRoundReason { get; private set; }
	[Sync( SyncFlags.FromHost )] public int LastRoundWinner { get; private set; } = -1;
	[Sync( SyncFlags.FromHost )] public bool IsOvertime { get; private set; }
	[Sync( SyncFlags.FromHost )] public bool IsContested { get; private set; }
	[Sync( SyncFlags.FromHost )] public LobbyPrivacy ActiveLobbyPrivacy { get; private set; } = LobbyPrivacy.Public;
	[Sync( SyncFlags.FromHost )] public bool IsPublicLobby { get; private set; } = true;
	[Sync( SyncFlags.FromHost )] public string LobbyCode { get; private set; }

	private readonly Dictionary<Connection, int> _teams = new();
	private float _timeRemaining;
	private float _captureTime;

	public GameObject Objective => CapturePoint.IsValid() ? CapturePoint : DefenderSpawn;

	protected override void DrawGizmos()
	{
		var target = Objective;
		if ( !target.IsValid() ) return;

		var pos = target.WorldPosition;
		var radius = MathF.Max( 20f, CaptureRadius );
		var height = MathF.Max( 20f, CaptureHeight );

		Gizmo.Draw.Color = new Color( 0.95f, 0.68f, 0.25f, 0.85f );
		var bottom = pos + Vector3.Up * 6f;
		var top = pos + Vector3.Up * height;
		Gizmo.Draw.LineCircle( in bottom, radius, 0f, 360f, 48 );
		Gizmo.Draw.LineCircle( in top, radius, 0f, 360f, 48 );

		Gizmo.Draw.Line( bottom + Vector3.Forward * radius, top + Vector3.Forward * radius );
		Gizmo.Draw.Line( bottom - Vector3.Forward * radius, top - Vector3.Forward * radius );
		Gizmo.Draw.Line( bottom + Vector3.Left * radius, top + Vector3.Left * radius );
		Gizmo.Draw.Line( bottom - Vector3.Left * radius, top - Vector3.Left * radius );
	}

	internal static void PublishLobbyData( bool isPublic, bool joinable, string roomCode = null )
	{
		if ( !Networking.IsActive || !Networking.IsHost )
			return;

		Networking.SetData( LobbyDataModeKey, LobbyModeDuel );
		Networking.SetData( LobbyDataPublicKey, isPublic ? "1" : "0" );
		Networking.SetData( LobbyDataJoinableKey, joinable ? "1" : "0" );
		Networking.SetData( LobbyDataCodeKey, roomCode ?? string.Empty );
	}

	protected override Task OnLoad()
	{
		if ( !Scene.IsEditor && !Networking.IsActive )
		{
			MainMenuController.PendingLobbyPrivacy = MainMenuController.ResolveEffectivePrivacy( LobbyPrivacy.Public );
			MainMenuController.PendingLobbyIsPublic = true;
			MainMenuController.PendingLobbyCode = null;
			Networking.CreateLobby( new LobbyConfig
			{
				Name = "Shura · 1v1 Duel",
				Privacy = LobbyPrivacy.Public,
				Hidden = false,
				MaxPlayers = MaxDuelPlayers,
				DestroyWhenHostLeaves = true
			} );
		}

		if ( Networking.IsHost )
		{
			ActiveLobbyPrivacy = MainMenuController.PendingLobbyPrivacy;
			IsPublicLobby = MainMenuController.PendingLobbyIsPublic;
			LobbyCode = MainMenuController.PendingLobbyCode;
			PublishLobbyData( IsPublicLobby, Phase != MatchPhase.Finished, LobbyCode );
		}

		return Task.CompletedTask;
	}

	void Component.INetworkListener.OnActive( Connection connection )
	{
		if ( !Networking.IsHost || _teams.ContainsKey( connection ) ) return;
		if ( _teams.Count == 0 )
		{
			ActiveLobbyPrivacy = MainMenuController.PendingLobbyPrivacy;
			IsPublicLobby = MainMenuController.PendingLobbyIsPublic;
			LobbyCode = MainMenuController.PendingLobbyCode;
		}
		PublishLobbyData( IsPublicLobby, Phase != MatchPhase.Finished, LobbyCode );
		RemoveDisconnected();
		if ( _teams.Count >= MaxDuelPlayers || Phase == MatchPhase.Finished ) return;
		_teams[connection] = _teams.Values.Contains( 0 ) ? 1 : 0;
		PlayerCount = _teams.Count;
		Spawn( connection );
	}

	internal void Respawn( GameObject previousPlayer )
	{
		if ( !Networking.IsHost || !previousPlayer.IsValid() ) return;
		var connection = previousPlayer.Network.Owner;
		var loadout = previousPlayer.Components.Get<TechniqueLoadout>()?.CopyLoadout();
		previousPlayer.Destroy();
		if ( connection?.IsActive == true && _teams.ContainsKey( connection ) )
			Spawn( connection, loadout );
	}

	private void Spawn( Connection connection, int[] loadout = null )
	{
		Scene.GetAllComponents<MapLoader>().FirstOrDefault()?.EnsureLoaded();
		if ( !_teams.TryGetValue( connection, out var team ) || !PlayerPrefab.IsValid() ) return;
		var spawn = team == AttackingTeam ? AttackerSpawn : DefenderSpawn;
		if ( !spawn.IsValid() ) return;
		var player = PlayerPrefab.Clone( spawn.WorldTransform.WithScale( 1 ), name: $"Player - {connection.Name}" );
		var slot = _teams.Where( entry => entry.Value == team ).Select( entry => entry.Key ).ToList().IndexOf( connection );
		player.WorldPosition += Vector3.Left * (slot * 70f);
		player.Components.Create<TechniqueActions>();
		var loadoutComponent = player.Components.Create<TechniqueLoadout>();
		loadoutComponent.SetInGameEditing( false );
		loadoutComponent.InitializeLoadout( loadout );
		player.Components.Create<MatchTeam>().Assign( team );
		PlayerAvatar.ApplyToPlayer( player );
		player.NetworkSpawn( connection );
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost ) return;
		RemoveDisconnected();
		if ( Phase == MatchPhase.Finished ) return;

		var soloEditorTest = Application.IsEditor && AllowSoloTestInEditor && _teams.Count >= 1;
		if ( !soloEditorTest && (!_teams.Values.Contains( 0 ) || !_teams.Values.Contains( 1 )) )
		{
			if ( Phase != MatchPhase.Waiting )
			{
				ClearRoundEntities();
				RoundNumber = 1;
				TeamAScore = 0;
				TeamBScore = 0;
				WinningTeam = -1;
				Phase = MatchPhase.Waiting;
				_captureTime = 0;
				CapturePercent = 0;
				SecondsRemaining = 0;
				IsOvertime = false;
				IsContested = false;
				LastRoundReason = RoundEndReason.None;
				LastRoundWinner = -1;
			}
			return;
		}

		if ( Phase == MatchPhase.Waiting )
		{
			StartRound();
			return;
		}

		_timeRemaining = Math.Max( 0f, _timeRemaining - Time.Delta );
		SecondsRemaining = (int)Math.Ceiling( _timeRemaining );
		if ( Phase == MatchPhase.Intermission )
		{
			if ( _timeRemaining <= 0f )
			{
				RoundNumber++;
				StartRound();
			}
			return;
		}

		var members = Scene.GetAllComponents<MatchTeam>().ToArray();
		var knockedOutTeams = members
			.Where( m => m.Components.Get<CombatHealth>()?.IsKnockedOut == true )
			.Select( m => m.Team )
			.Distinct()
			.ToArray();
		if ( knockedOutTeams.Length > 0 )
		{
			var winner = knockedOutTeams.Length == 1 ? 1 - knockedOutTeams[0] : 1 - AttackingTeam;
			EndRound( winner, RoundEndReason.Knockout );
			return;
		}

		var objective = Objective;
		var attackers = 0;
		var defenders = 0;
		if ( objective.IsValid() )
		{
			foreach ( var member in members )
			{
				var offset = member.WorldPosition - objective.WorldPosition;
				if ( offset.WithZ( 0 ).LengthSquared > CaptureRadius * CaptureRadius || offset.z < -16f || offset.z > CaptureHeight ) continue;
				if ( member.Team == AttackingTeam ) attackers++; else defenders++;
			}
			IsContested = attackers > 0 && defenders > 0;
			if ( attackers > 0 && defenders == 0 )
				_captureTime += Time.Delta;
			else if ( attackers == 0 )
				_captureTime = Math.Max( 0f, _captureTime - Time.Delta );

			CapturePercent = Math.Clamp( (int)(100f * _captureTime / Math.Max( 0.1f, CaptureDurationSeconds )), 0, 100 );
			if ( CapturePercent >= 100 )
			{
				EndRound( AttackingTeam, RoundEndReason.Capture );
				return;
			}
		}
		else
		{
			IsContested = false;
		}

		if ( _timeRemaining <= 0f )
		{
			if ( attackers > 0 )
			{
				IsOvertime = true;
				return;
			}
			IsOvertime = false;
			EndRound( 1 - AttackingTeam, RoundEndReason.TimeExpired );
		}
		else
		{
			IsOvertime = false;
		}
	}

	internal void OnPlayerKnockedOut( GameObject player )
	{
		// Resolved in OnFixedUpdate so simultaneous knockouts use the defender tie-break.
	}

	private void StartRound()
	{
		ClearRoundEntities();
		AttackingTeam = (RoundNumber - 1) % 2;
		_captureTime = 0;
		CapturePercent = 0;
		IsOvertime = false;
		IsContested = false;
		LastRoundReason = RoundEndReason.None;
		LastRoundWinner = -1;
		_timeRemaining = Math.Max( 1f, RoundDurationSeconds );
		SecondsRemaining = (int)Math.Ceiling( _timeRemaining );
		Phase = MatchPhase.Playing;
		// Recreate players to reset health, status effects and position between rounds.
		var loadouts = new Dictionary<Connection, int[]>();
		foreach ( var member in Scene.GetAllComponents<MatchTeam>().ToArray() )
		{
			if ( !member.IsValid() ) continue;
			var connection = member.GameObject.Network.Owner;
			if ( connection is not null && member.Components.Get<TechniqueLoadout>() is { } loadout )
				loadouts[connection] = loadout.CopyLoadout();
			member.GameObject.Destroy();
		}
		foreach ( var connection in _teams.Keys.Where( c => c.IsActive ).ToArray() )
			Spawn( connection, loadouts.GetValueOrDefault( connection ) );
	}

	private void ClearRoundEntities()
	{
		foreach ( var item in Scene.GetAllComponents<CombatProjectile>().ToArray() )
			if ( item.IsValid() ) item.GameObject.Destroy();
		foreach ( var item in Scene.GetAllComponents<LobbedProjectile>().ToArray() )
			if ( item.IsValid() ) item.GameObject.Destroy();
		foreach ( var item in Scene.GetAllComponents<MeleeSwing>().ToArray() )
			if ( item.IsValid() ) item.GameObject.Destroy();
		foreach ( var item in Scene.GetAllComponents<TechniqueField>().ToArray() )
			if ( item.IsValid() ) item.GameObject.Destroy();
		foreach ( var item in Scene.GetAllComponents<TechniqueObject>().ToArray() )
			if ( item.IsValid() ) item.GameObject.Destroy();
		foreach ( var item in Scene.GetAllComponents<ElementalZone>().ToArray() )
			if ( item.IsValid() ) item.GameObject.Destroy();
		foreach ( var item in Scene.GetAllComponents<ElementalDefense>().ToArray() )
			if ( item.IsValid() ) item.GameObject.Destroy();
		foreach ( var item in Scene.GetAllComponents<DragonBreath>().ToArray() )
			if ( item.IsValid() ) item.GameObject.Destroy();
	}

	private void EndRound( int winner, RoundEndReason reason )
	{
		if ( winner == 0 ) TeamAScore++; else TeamBScore++;
		LastRoundWinner = winner;
		LastRoundReason = reason;
		IsOvertime = false;
		IsContested = false;
		if ( TeamAScore >= RoundsToWin || TeamBScore >= RoundsToWin )
		{
			WinningTeam = TeamAScore >= RoundsToWin ? 0 : 1;
			Phase = MatchPhase.Finished;
			SecondsRemaining = 0;
			PublishLobbyData( IsPublicLobby, false, LobbyCode );
			return;
		}
		Phase = MatchPhase.Intermission;
		_timeRemaining = Math.Max( 0f, IntermissionSeconds );
		SecondsRemaining = (int)Math.Ceiling( _timeRemaining );
	}

	[Rpc.Host]
	public void RequestRematch()
	{
		if ( Phase != MatchPhase.Finished ) return;
		ClearRoundEntities();
		RoundNumber = 1;
		TeamAScore = 0;
		TeamBScore = 0;
		WinningTeam = -1;
		_captureTime = 0f;
		CapturePercent = 0;
		SecondsRemaining = 0;
		IsOvertime = false;
		IsContested = false;
		LastRoundReason = RoundEndReason.None;
		LastRoundWinner = -1;
		Phase = MatchPhase.Waiting;
		PublishLobbyData( IsPublicLobby, true, LobbyCode );
		RemoveDisconnected();
		foreach ( var connection in Connection.All.Where( c => c.IsActive && !_teams.ContainsKey( c ) ).ToArray() )
		{
			if ( _teams.Count >= MaxDuelPlayers ) break;
			_teams[connection] = _teams.Values.Contains( 0 ) ? 1 : 0;
			Spawn( connection );
		}
		PlayerCount = _teams.Count;
	}

	public void ReturnToMenu() => MainMenuController.ReturnToMenu( Scene );

	private void RemoveDisconnected()
	{
		foreach ( var connection in _teams.Keys.Where( connection => !connection.IsActive ).ToArray() )
			_teams.Remove( connection );
		PlayerCount = _teams.Count;
	}
}

/// <summary>Persistent team assignment replicated with the player's network object.</summary>
public sealed class MatchTeam : Component
{
	[Sync( SyncFlags.FromHost )] public int Team { get; private set; }
	internal void Assign( int team ) => Team = team;
}

