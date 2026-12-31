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

	internal static LobbyPrivacy PendingLobbyPrivacy { get; set; } = LobbyPrivacy.Public;
	internal static bool PendingLobbyIsPublic { get; set; } = true;
	internal static string PendingLobbyCode { get; set; }

	private const string RoomCodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

	public static string GenerateRoomCode()
	{
		Span<char> chars = stackalloc char[6];
		for ( var i = 0; i < chars.Length; i++ )
			chars[i] = RoomCodeAlphabet[Random.Shared.Next( RoomCodeAlphabet.Length )];
		return new string( chars );
	}

	public static string NormalizeRoomCode( string raw )
	{
		if ( string.IsNullOrWhiteSpace( raw ) )
			return string.Empty;

		return new string( raw.Where( c => !char.IsWhiteSpace( c ) && c != '-' ).Select( char.ToUpperInvariant ).ToArray() );
	}

	public LobbyPrivacy LaunchPrivacyRestriction => ResolveEffectivePrivacy( LobbyPrivacy.Public );

	public static LobbyPrivacy ResolveEffectivePrivacy( LobbyPrivacy requested )
	{
		var launchPrivacy = LaunchArguments.Privacy;
		if ( requested == LobbyPrivacy.Private || launchPrivacy == LobbyPrivacy.Private )
			return LobbyPrivacy.Private;
		if ( requested == LobbyPrivacy.FriendsOnly || launchPrivacy == LobbyPrivacy.FriendsOnly )
			return LobbyPrivacy.FriendsOnly;
		return LobbyPrivacy.Public;
	}

	public List<LobbyInformation> Lobbies { get; private set; } = new();
	public bool IsLoadingLobbies { get; private set; }
	public bool IsJoining { get; private set; }
	public string StatusMessage { get; private set; }
	public int Revision { get; private set; }

	private const float JoinTimeoutSeconds = 8f;

	private Vector3 _basePosition;
	private Rotation _baseRotation;
	private bool _hasCameraBase;
	private bool _connectingToLobby;
	private TimeUntil _joinTimeout;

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
		if ( _connectingToLobby && IsJoining && _joinTimeout <= 0f )
		{
			_connectingToLobby = false;
			IsJoining = false;
			StatusMessage = "Connection timed out. Please try again.";
			Revision++;
		}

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
			var filters = new Dictionary<string, string>
			{
				[CaptureMatch.LobbyDataModeKey] = CaptureMatch.LobbyModeDuel,
				[CaptureMatch.LobbyDataJoinableKey] = "1"
			};
			var results = await Networking.QueryLobbies( filters );
			Lobbies = results
				.Where( l => !l.IsOutdated && (!l.IsHidden || (l.OwnerId != 0 && new Friend( l.OwnerId ).IsFriend)) )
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
		StatusMessage = "Searching for a 1v1 duel…";
		Revision++;

		try
		{
			var filters = new Dictionary<string, string>
			{
				[CaptureMatch.LobbyDataModeKey] = CaptureMatch.LobbyModeDuel,
				[CaptureMatch.LobbyDataJoinableKey] = "1",
				[CaptureMatch.LobbyDataPublicKey] = "1"
			};
			var results = await Networking.QueryLobbies( filters );
			var match = results.FirstOrDefault( l =>
				!l.IsFull && !l.IsHidden && !l.IsOutdated &&
				l.Members > 0 && l.MaxMembers <= CaptureMatch.MaxDuelPlayers );

			if ( match.LobbyId != 0 )
			{
				StatusMessage = $"Connecting to {match.Name}…";
				_connectingToLobby = true;
				_joinTimeout = JoinTimeoutSeconds;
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

	public void CreatePrivateDuel() =>
		CreateMatchLobby( LobbyPrivacy.Public, hidden: true, isPublicDuel: false, roomCode: GenerateRoomCode() );

	public void CreateMatchLobby( LobbyPrivacy privacy, bool hidden, bool isPublicDuel = true, string roomCode = null )
	{
		if ( IsJoining )
			return;

		var effectivePrivacy = ResolveEffectivePrivacy( privacy );
		PendingLobbyPrivacy = effectivePrivacy;
		PendingLobbyIsPublic = isPublicDuel && effectivePrivacy == LobbyPrivacy.Public;
		PendingLobbyCode = roomCode;

		_connectingToLobby = false;
		IsJoining = true;
		if ( isPublicDuel && effectivePrivacy != LobbyPrivacy.Public )
			StatusMessage = "Creating duel (restricted by s&box privacy)…";
		else if ( !string.IsNullOrEmpty( roomCode ) )
			StatusMessage = $"Creating private duel ({roomCode})…";
		else
			StatusMessage = "Creating duel…";
		Revision++;

		var hostName = Connection.Local?.DisplayName;
		var title = string.IsNullOrWhiteSpace( hostName ) ? "Shura · 1v1 Duel" : $"Shura · {hostName}";
		Networking.CreateLobby( new LobbyConfig
		{
			Name = title,
			Privacy = effectivePrivacy,
			Hidden = hidden,
			MaxPlayers = CaptureMatch.MaxDuelPlayers,
			DestroyWhenHostLeaves = true
		} );
		CaptureMatch.PublishLobbyData( PendingLobbyIsPublic, true, roomCode );
		Scene.Load( MatchScene );
	}

	public async Task JoinByCodeAsync( string rawCode )
	{
		if ( IsJoining )
			return;

		var code = NormalizeRoomCode( rawCode );
		if ( string.IsNullOrEmpty( code ) || code.Length < 4 )
		{
			StatusMessage = "Enter a valid duel code.";
			Revision++;
			return;
		}

		IsJoining = true;
		StatusMessage = $"Searching for duel {code}…";
		Revision++;

		try
		{
			var filters = new Dictionary<string, string>
			{
				[CaptureMatch.LobbyDataModeKey] = CaptureMatch.LobbyModeDuel,
				[CaptureMatch.LobbyDataJoinableKey] = "1",
				[CaptureMatch.LobbyDataCodeKey] = code
			};
			var results = await Networking.QueryLobbies( filters );
			var match = results.FirstOrDefault( l =>
				!l.IsOutdated && l.Members > 0 && l.MaxMembers <= CaptureMatch.MaxDuelPlayers );

			if ( match.LobbyId == 0 )
			{
				IsJoining = false;
				StatusMessage = $"No open duel found for code {code}.";
				Revision++;
				return;
			}

			if ( match.IsFull )
			{
				IsJoining = false;
				StatusMessage = $"Duel {code} is already full.";
				Revision++;
				return;
			}

			StatusMessage = $"Connecting to duel {code}…";
			_connectingToLobby = true;
			_joinTimeout = JoinTimeoutSeconds;
			Revision++;
			Networking.Connect( match.LobbyId.ToString() );
		}
		catch ( Exception ex )
		{
			Log.Warning( $"JoinByCode failed for {code}: {ex.Message}" );
			IsJoining = false;
			StatusMessage = "Failed to search for duel code.";
			Revision++;
		}
	}

	public void JoinLobby( LobbyInformation lobby )
	{
		if ( IsJoining || lobby.IsFull )
			return;

		IsJoining = true;
		_connectingToLobby = true;
		_joinTimeout = JoinTimeoutSeconds;
		StatusMessage = $"Connecting to {lobby.Name}…";
		Revision++;
		Networking.Connect( lobby.LobbyId.ToString() );
	}

	public void StartTraining()
	{
		if ( IsJoining )
			return;

		_connectingToLobby = false;
		IsJoining = true;
		StatusMessage = "Loading training…";
		Revision++;

		Networking.CreateLobby( new LobbyConfig
		{
			Name = "Shura · Training",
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
