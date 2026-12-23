using System;

namespace Shura;

[Flags]
internal enum CombatStatus
{
	None = 0, Speed = 1, Guard = 2, Parry = 4, Shield = 8,
	Resistance = 16, Slow = 32, Root = 64, Prison = 128, Stun = 256, EmberStrike = 512
}

internal sealed record StatusApplication( CombatStatus Status, float Duration )
{
	internal float? Multiplier { get; init; }
	internal float? GuardFacingDot { get; init; }
	internal int ShieldPoints { get; init; } = 35;
	internal string Feedback { get; init; }
}

internal readonly record struct Knockback( float Horizontal, float Lift )
{
	internal static readonly Knockback Standard = new( 390f, 85f );
}

[Alias( "Shura.PracticeCombatEffects" )]
public sealed class CombatStatusEffects : Component
{
	[Sync( SyncFlags.FromHost )] internal CombatStatus ActiveStatuses { get; private set; }
	[Sync( SyncFlags.FromHost )] internal int ShieldPoints { get; private set; }

	[Sync( SyncFlags.FromHost )] private float SlowScale { get; set; }
	[Sync( SyncFlags.FromHost )] private float BoostScale { get; set; }

	private readonly Dictionary<CombatStatus, float> _expires = new();
	private float _guardScale;
	private float _guardFacingDot;
	private float _resistanceScale;
	private static readonly (CombatStatus Status, string Label)[] StatusLabels =
	[
		( CombatStatus.Speed, "Speed +" ), ( CombatStatus.Guard, "Guard" ),
		( CombatStatus.Parry, "Parry Active" ), ( CombatStatus.Resistance, "Resistance" ),
		( CombatStatus.Slow, "Slowed" ), ( CombatStatus.Root, "Rooted" ),
		( CombatStatus.Prison, "Trapped in Bubble" ), ( CombatStatus.Stun, "Stunned" ),
		( CombatStatus.EmberStrike, "Ember Strike Ready" )
	];

	private CombatFeedback Feedback => Components.Get<CombatFeedback>();
	private CombatStatus _describedStatuses;
	private int _describedShield;
	private string _description;

	internal bool IsStunned => ActiveStatuses.HasFlag( CombatStatus.Stun );
	internal float SpeedScale => (ActiveStatuses & (CombatStatus.Root | CombatStatus.Prison | CombatStatus.Stun)) != 0 ? 0f :
		(ActiveStatuses.HasFlag( CombatStatus.Slow ) ? SlowScale : 1f) * (ActiveStatuses.HasFlag( CombatStatus.Speed ) ? BoostScale : 1f);

	internal string Describe()
	{
		if ( _describedStatuses == ActiveStatuses && _describedShield == ShieldPoints )
			return _description;

		_describedStatuses = ActiveStatuses;
		_describedShield = ShieldPoints;
		var labels = StatusLabels.Where( entry => ActiveStatuses.HasFlag( entry.Status ) )
			.Select( entry => entry.Label ).ToList();
		if ( ShieldPoints > 0 )
			labels.Add( $"Shield {ShieldPoints}" );
		_description = string.Join( " · ", labels );
		return _description;
	}

	private bool IsBlockedByMatchPhase =>
		Scene?.GetAllComponents<CaptureMatch>().FirstOrDefault() is { IsValid: true } match &&
		match.Phase != MatchPhase.Playing;

	internal void Grant( CombatStatus status, float duration ) =>
		Grant( new StatusApplication( status, duration ) );

	internal void Grant( StatusApplication application, bool report = true )
	{
		if ( IsBlockedByMatchPhase )
			return;

		var status = application.Status;
		var newExpiry = Time.Now + application.Duration;
		var alreadyActive = _expires.TryGetValue( status, out var current ) && current > Time.Now;
		_expires[status] = alreadyActive ? MathF.Max( current, newExpiry ) : newExpiry;

		switch ( status )
		{
			case CombatStatus.Slow:
				var slowScale = application.Multiplier ?? 0.55f;
				SlowScale = alreadyActive ? MathF.Min( SlowScale, slowScale ) : slowScale;
				break;
			case CombatStatus.Speed:
				var boostScale = application.Multiplier ?? 1.3f;
				BoostScale = alreadyActive ? MathF.Max( BoostScale, boostScale ) : boostScale;
				break;
			case CombatStatus.Guard:
				var guardScale = application.Multiplier ?? 0.45f;
				var guardFacingDot = application.GuardFacingDot ?? 0.5f;
				_guardScale = alreadyActive ? MathF.Min( _guardScale, guardScale ) : guardScale;
				_guardFacingDot = alreadyActive ? MathF.Min( _guardFacingDot, guardFacingDot ) : guardFacingDot;
				break;
			case CombatStatus.Resistance:
				var resistanceScale = application.Multiplier ?? 0.65f;
				_resistanceScale = alreadyActive ? MathF.Min( _resistanceScale, resistanceScale ) : resistanceScale;
				break;
			case CombatStatus.Shield:
				ShieldPoints = Math.Max( ShieldPoints, application.ShieldPoints );
				break;
		}
		ActiveStatuses |= status;
		if ( status == CombatStatus.Stun )
			Components.Get<TechniqueCaster>()?.InterruptPreparation();
		if ( !report )
			return;

		var label = application.Feedback ?? (status == CombatStatus.Shield ? $"Shield +{ShieldPoints}" :
			StatusLabels.FirstOrDefault( entry => entry.Status == status ).Label);
		var kind = status switch
		{
			CombatStatus.Slow or CombatStatus.Root or CombatStatus.Prison or CombatStatus.Stun => CombatFeedbackKind.Control,
			CombatStatus.Speed => CombatFeedbackKind.Boost,
			_ => CombatFeedbackKind.Defense
		};
		Feedback?.Report( label, kind );
	}

	internal bool Cleanse( CombatStatus removes, string feedback )
	{
		if ( (ActiveStatuses & removes) == CombatStatus.None )
			return false;

		foreach ( var status in _expires.Keys.Where( status => (status & removes) != 0 ).ToArray() )
			Remove( status );
		Feedback?.Report( feedback, CombatFeedbackKind.Boost );
		return true;
	}

	internal void Clear()
	{
		_expires.Clear();
		ActiveStatuses = CombatStatus.None;
		ShieldPoints = 0;
	}

	internal void Remove( CombatStatus status )
	{
		ActiveStatuses &= ~status;
		_expires.Remove( status );
		if ( status == CombatStatus.Shield )
			ShieldPoints = 0;
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost || _expires.Count == 0 )
			return;

		foreach ( var status in _expires.Where( entry => entry.Value <= Time.Now ).Select( entry => entry.Key ).ToArray() )
		{
			Remove( status );
			if ( status == CombatStatus.Parry )
				Feedback?.Report( "Parry expired", CombatFeedbackKind.Defense );
		}
	}

	internal bool TryParry( GameObject source )
	{
		if ( !_expires.TryGetValue( CombatStatus.Parry, out var expires ) || expires <= Time.Now )
			return false;

		Remove( CombatStatus.Parry );
		Feedback?.Report( "Parried", CombatFeedbackKind.Defense );
		if ( source.IsValid() && source != GameObject )
			source.Components.Get<TechniqueCaster>()?.InterruptPreparation();
		return true;
	}

	internal bool HasEmberStrike => _expires.TryGetValue( CombatStatus.EmberStrike, out var expires ) && expires > Time.Now;

	internal bool ConsumeEmberStrike()
	{
		if ( !_expires.TryGetValue( CombatStatus.EmberStrike, out var expires ) || expires <= Time.Now )
			return false;

		Remove( CombatStatus.EmberStrike );
		return true;
	}

	internal int AbsorbDamage( int amount, Vector3? origin )
	{
		var controller = Components.Get<PlayerController>();
		if ( origin.HasValue && controller.IsValid() )
		{
			var facing = new Angles( 0, controller.EyeAngles.yaw, 0 ).Forward;
			var direction = (origin.Value - WorldPosition).WithZ( 0 ).Normal;
			if ( ActiveStatuses.HasFlag( CombatStatus.Guard ) && Vector3.Dot( facing, direction ) >= _guardFacingDot )
			{
				amount = (int)MathF.Ceiling( amount * _guardScale );
				Feedback?.Report( "Guard · damage reduced", CombatFeedbackKind.Defense );
			}
		}
		if ( ActiveStatuses.HasFlag( CombatStatus.Resistance ) )
		{
			amount = (int)MathF.Ceiling( amount * _resistanceScale );
			Feedback?.Report( "Resistance · damage reduced", CombatFeedbackKind.Defense );
		}
		if ( origin.HasValue )
			amount = Components.Get<TechniqueActions>()?.AbsorbWithElementalDefense( amount, origin.Value ) ?? amount;
		if ( amount > 0 && ShieldPoints > 0 )
		{
			var absorbed = Math.Min( amount, ShieldPoints );
			amount -= absorbed;
			ShieldPoints -= absorbed;
			Feedback?.Report( $"Shield · {absorbed} absorbed", CombatFeedbackKind.Defense );
			if ( ShieldPoints == 0 )
				Remove( CombatStatus.Shield );
		}
		return amount;
	}

	internal void ApplyDisplacement( Vector3 offset, bool pull = false, Knockback? knockback = null )
	{
		if ( IsBlockedByMatchPhase || Components.Get<CombatHealth>()?.IsKnockedOut == true )
			return;

		var direction = offset.WithZ( 0f ).Normal;
		var impulse = knockback ?? Knockback.Standard;
		Push( (pull ? -direction : direction) * impulse.Horizontal + Vector3.Up * impulse.Lift );
		Feedback?.Report( pull ? "Pulled" : "Pushed", CombatFeedbackKind.Control );
	}

	[Rpc.Owner( NetFlags.HostOnly )]
	private void Push( Vector3 velocity )
	{
		if ( Components.Get<CombatHealth>()?.IsKnockedOut == true )
			return;

		Components.Get<PlayerMovement>()?.CancelDash();
		Components.Get<PlayerController>()?.Jump( velocity );
	}
}
