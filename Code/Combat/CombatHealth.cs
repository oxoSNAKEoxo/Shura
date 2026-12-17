using System;

namespace Shura;

internal enum DamageResult
{
	NoDamage,
	Damaged,
	Parried,
	Substituted
}

[Alias( "Shura.PracticeHealth" )]
public sealed class CombatHealth : Component
{
	public const int MaxHealth = 100;
	private const float RespawnDelay = 2f;

	[Sync( SyncFlags.FromHost )]
	public int CurrentHealth { get; private set; } = MaxHealth;

	public bool IsKnockedOut => CurrentHealth == 0;

	private TimeUntil _respawnIn;
	private bool _movementStopped;

	internal DamageResult TakeDamage( int amount, GameObject source = null, Vector3? origin = null )
	{
		if ( !Networking.IsHost || IsKnockedOut || amount <= 0 )
			return DamageResult.NoDamage;

		var effects = Components.Get<CombatStatusEffects>();
		var references = Components.Get<TechniqueActions>();
		if ( effects.IsValid() && origin.HasValue )
		{
			if ( effects.TryParry( source ) )
				return DamageResult.Parried;
			if ( references?.TrySubstitute( origin.Value ) == true )
				return DamageResult.Substituted;
			amount = references?.ReduceReactiveDamage( amount, origin.Value ) ?? amount;
			amount = effects.AbsorbDamage( amount, origin.Value );
		}

		if ( amount <= 0 )
			return DamageResult.NoDamage;

		var previous = CurrentHealth;
		CurrentHealth = Math.Max( 0, CurrentHealth - amount );
		references?.OnDamaged();
		var feedback = Components.Get<CombatFeedback>();
		feedback?.Report( $"−{previous - CurrentHealth} PV", CombatFeedbackKind.Damage );
		if ( IsKnockedOut )
		{
			_respawnIn = RespawnDelay;
			feedback?.Report( "KO", CombatFeedbackKind.Control );
			Scene.GetAllComponents<CaptureMatch>().FirstOrDefault()?.OnPlayerKnockedOut( GameObject );
		}

		return DamageResult.Damaged;
	}

	internal int Heal( int amount )
	{
		if ( !Networking.IsHost || IsKnockedOut || amount <= 0 )
			return 0;

		var previous = CurrentHealth;
		CurrentHealth = Math.Min( MaxHealth, CurrentHealth + amount );
		return CurrentHealth - previous;
	}

	protected override void OnUpdate()
	{
		if ( IsProxy || !IsKnockedOut || _movementStopped )
			return;

		var controller = Components.Get<PlayerController>();
		controller.UseInputControls = false;
		controller.WishVelocity = Vector3.Zero;
		controller.Body.Velocity = Vector3.Zero;
		_movementStopped = true;
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost || !IsKnockedOut || _respawnIn > 0f )
			return;

		var bot = Components.Get<PracticeTrainingBot>();
		if ( bot.IsValid() )
		{
			bot.ReturnHome();
			_movementStopped = false;
			CurrentHealth = MaxHealth;
		}
		else
		{
			var match = Scene.GetAllComponents<CaptureMatch>().FirstOrDefault();
			if ( match.IsValid() )
			{
				if ( match.Phase == MatchPhase.Waiting )
					match.Respawn( GameObject );
			}
			else
			{
				Scene.GetAllComponents<PracticeLobby>().FirstOrDefault()?.Respawn( GameObject );
			}
		}
	}
}
