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

/// <summary>Host-authoritative, eight-round attack and defence match.</summary>
public sealed class CaptureMatch : Component, Component.INetworkListener
{
	public const int TotalRounds = 8;

	[Property] public GameObject PlayerPrefab { get; set; }
	[Property] public GameObject WestSpawn { get; set; }
	[Property] public GameObject EastSpawn { get; set; }
	[Property] public float RoundDurationSeconds { get; set; } = 180f;
	[Property] public float CaptureDurationSeconds { get; set; } = 10f;
	[Property] public float CaptureRadius { get; set; } = 160f;
	[Property] public float IntermissionSeconds { get; set; } = 5f;

	[Sync( SyncFlags.FromHost )] public MatchPhase Phase { get; private set; } = MatchPhase.Waiting;
	[Sync( SyncFlags.FromHost )] public int RoundNumber { get; private set; } = 1;
	[Sync( SyncFlags.FromHost )] public int TeamAScore { get; private set; }
	[Sync( SyncFlags.FromHost )] public int TeamBScore { get; private set; }
	[Sync( SyncFlags.FromHost )] public int AttackingTeam { get; private set; }
	[Sync( SyncFlags.FromHost )] public int SecondsRemaining { get; private set; }
	[Sync( SyncFlags.FromHost )] public int CapturePercent { get; private set; }
	[Sync( SyncFlags.FromHost )] public int WinningTeam { get; private set; } = -1;

	private readonly Dictionary<Connection, int> _teams = new();
	private float _timeRemaining;
	private float _captureTime;

	public GameObject Objective => AttackingTeam == 0 ? EastSpawn : WestSpawn;

	protected override Task OnLoad()
	{
		if ( !Scene.IsEditor && !Networking.IsActive )
			Networking.CreateLobby( new LobbyConfig
			{
				Name = "Shura - Attaque et défense",
				Privacy = LobbyPrivacy.Private,
				Hidden = true,
				MaxPlayers = 8,
				DestroyWhenHostLeaves = true
			} );
		return Task.CompletedTask;
	}

	void Component.INetworkListener.OnActive( Connection connection )
	{
		if ( !Networking.IsHost || Phase == MatchPhase.Finished || _teams.ContainsKey( connection ) ) return;
		RemoveDisconnected();
		var a = _teams.Values.Count( team => team == 0 );
		var b = _teams.Values.Count( team => team == 1 );
		_teams[connection] = a <= b ? 0 : 1;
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
		if ( !_teams.TryGetValue( connection, out var team ) || !PlayerPrefab.IsValid() ) return;
		var spawn = team == 0 ? WestSpawn : EastSpawn;
		if ( !spawn.IsValid() ) return;
		var player = PlayerPrefab.Clone( spawn.WorldTransform.WithScale( 1 ), name: $"Player - {connection.Name}" );
		var slot = _teams.Where( entry => entry.Value == team ).Select( entry => entry.Key ).ToList().IndexOf( connection );
		player.WorldPosition += Vector3.Left * (slot * 70f);
		player.Components.Create<TechniqueActions>();
		player.Components.Create<TechniqueLoadout>().InitializeLoadout( loadout );
		player.Components.Create<MatchTeam>().Assign( team );
		player.NetworkSpawn( connection );
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost ) return;
		RemoveDisconnected();
		if ( Phase == MatchPhase.Finished ) return;

		if ( !_teams.Values.Contains( 0 ) || !_teams.Values.Contains( 1 ) )
		{
			if ( Phase != MatchPhase.Waiting )
			{
				// The previous round was already scored before the break began.
				if ( Phase == MatchPhase.Intermission ) RoundNumber++;
				Phase = MatchPhase.Waiting;
				_captureTime = 0;
				CapturePercent = 0;
				SecondsRemaining = 0;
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

		var objective = Objective;
		if ( objective.IsValid() )
		{
			var attackers = 0;
			var defenders = 0;
			foreach ( var member in Scene.GetAllComponents<MatchTeam>() )
			{
				if ( member.Components.Get<CombatHealth>()?.IsKnockedOut == true ) continue;
				var offset = member.WorldPosition - objective.WorldPosition;
				if ( offset.WithZ( 0 ).LengthSquared > CaptureRadius * CaptureRadius || Math.Abs( offset.z ) > 160f ) continue;
				if ( member.Team == AttackingTeam ) attackers++; else defenders++;
			}
			if ( attackers > 0 && defenders == 0 )
				_captureTime += Time.Delta;
			CapturePercent = Math.Clamp( (int)(100f * _captureTime / Math.Max( 0.1f, CaptureDurationSeconds )), 0, 100 );
			if ( CapturePercent >= 100 )
			{
				EndRound( AttackingTeam );
				return;
			}
		}
		if ( _timeRemaining <= 0f ) EndRound( 1 - AttackingTeam );
	}

	private void StartRound()
	{
		AttackingTeam = (RoundNumber - 1) % 2;
		_captureTime = 0;
		CapturePercent = 0;
		_timeRemaining = Math.Max( 1f, RoundDurationSeconds );
		SecondsRemaining = (int)Math.Ceiling( _timeRemaining );
		Phase = MatchPhase.Playing;
		// Recreate players to reset health, status effects and position between rounds.
		foreach ( var member in Scene.GetAllComponents<MatchTeam>().ToArray() )
			Respawn( member.GameObject );
	}

	private void EndRound( int winner )
	{
		if ( winner == 0 ) TeamAScore++; else TeamBScore++;
		if ( RoundNumber >= TotalRounds )
		{
			WinningTeam = TeamAScore == TeamBScore ? -1 : TeamAScore > TeamBScore ? 0 : 1;
			Phase = MatchPhase.Finished;
			SecondsRemaining = 0;
			return;
		}
		Phase = MatchPhase.Intermission;
		_timeRemaining = Math.Max( 0f, IntermissionSeconds );
		SecondsRemaining = (int)Math.Ceiling( _timeRemaining );
	}

	private void RemoveDisconnected()
	{
		foreach ( var connection in _teams.Keys.Where( connection => !connection.IsActive ).ToArray() )
			_teams.Remove( connection );
	}
}

/// <summary>Persistent team assignment replicated with the player's network object.</summary>
public sealed class MatchTeam : Component
{
	[Sync( SyncFlags.FromHost )] public int Team { get; private set; }
	internal void Assign( int team ) => Team = team;
}

