using System;

namespace Shura;

internal sealed record MeleeAppearance( Color Windup, Color Hit, Color Parried, Color Missed, float WindupWidth = 2.5f, float StrikeWidth = 5f )
{
	[SkipHotload]
	internal static readonly MeleeAppearance Standard = new(
		Windup: new Color( 0.85f, 0.9f, 0.96f, 0f ),
		Hit: new Color( 1f, 0.84f, 0.52f, 0.95f ),
		Parried: new Color( 0.65f, 0.92f, 1f, 0.95f ),
		Missed: new Color( 0.9f, 0.94f, 1f, 0.82f ),
		WindupWidth: 1.5f,
		StrikeWidth: 7.5f );
}

internal sealed record MeleeProfile( float Windup, float Reach, float HalfAngle, int Damage )
{
	internal float OriginHeight { get; init; } = 42f;
	internal float TargetHeightTolerance { get; init; } = 42f;
	internal float VerticalTraceLimit { get; init; } = 42f;
	internal float FlashDuration { get; init; } = 0.28f;
	internal bool HitsMultipleTargets { get; init; }
	internal float RootDuration { get; init; }
	internal bool PlayFrontalGesture { get; init; }
	internal TechniqueId? LightningVisualTechnique { get; init; }
	internal TechniqueId? AudioTechnique { get; init; }
	internal MeleeAppearance Appearance { get; init; } = MeleeAppearance.Standard;
}

public sealed partial class MeleeSwing : Component
{
	private enum SwingPhase
	{
		Windup,
		Missed,
		Hit,
		Parried
	}

	[Sync] private SwingPhase Phase { get; set; }
	[Property] private float Reach { get; set; }
	[Property] private float HalfAngle { get; set; }
	[Property] private float WindupWidth { get; set; }
	[Property] private float StrikeWidth { get; set; }
	[Property] private Color WindupTint { get; set; }
	[Property] private Color HitTint { get; set; }
	[Property] private Color ParryTint { get; set; }
	[Property] private Color MissTint { get; set; }
	[Property] private GameObject GestureActor { get; set; }
	[Property] private float GestureWindup { get; set; }
	[Property] private float GestureRecovery { get; set; }
	[Property] private TechniqueId? LightningVisualTechnique { get; set; }
	[Property] private TechniqueId? AudioTechnique { get; set; }

	private PlayerController _attacker;
	private MeleeProfile _profile;
	private Curve _windupWidth;
	private Curve _strikeWidth;
	private TimeUntil _phaseEnds;
	private LineRenderer _arc;
	private Vector3[] _localArc;
	private SwingPhase? _renderedPhase;
	private FrontalGesture _gesture;
	private TimeSince _visualPhaseAge;
	private (Color Outer, Color Inner) _lightningColors;
	private bool _preview;
	private TechniqueAudioPlayback _audio;
	private bool _audioLaunched;

	internal static void StartSwing( PlayerController attacker, Rotation facing, MeleeProfile profile )
	{
		var swing = Create( attacker, facing, profile );
		swing._profile = profile;
		swing.GameObject.NetworkSpawn( true, null );
	}

	internal static void Preview( PlayerController attacker, Rotation facing, MeleeProfile profile, bool striking )
	{
		var swing = Create( attacker, facing, profile );
		swing._preview = true;
		if ( striking )
			swing.Phase = SwingPhase.Missed;
		ElementalSpellVfx.Activate( swing.GameObject, preview: true );
	}

	private static MeleeSwing Create( PlayerController attacker, Rotation facing, MeleeProfile profile )
	{
		var obj = attacker.Scene.CreateObject( false );
		obj.Name = "Coup de mêlée d’essai";
		obj.WorldPosition = SweepOrigin( attacker, profile.OriginHeight );
		obj.WorldRotation = facing;

		var swing = obj.Components.Create<MeleeSwing>();
		swing._attacker = attacker;
		swing.Reach = profile.Reach;
		swing.HalfAngle = profile.HalfAngle;
		swing.LightningVisualTechnique = profile.LightningVisualTechnique;
		swing.AudioTechnique = profile.AudioTechnique ?? profile.LightningVisualTechnique;
		swing._phaseEnds = profile.Windup;
		var appearance = profile.Appearance;
		swing.WindupWidth = appearance.WindupWidth;
		swing.StrikeWidth = appearance.StrikeWidth;
		swing.WindupTint = appearance.Windup;
		swing.HitTint = appearance.Hit;
		swing.ParryTint = appearance.Parried;
		swing.MissTint = appearance.Missed;
		if ( profile.PlayFrontalGesture )
		{
			swing.GestureActor = attacker.GameObject;
			swing.GestureWindup = profile.Windup;
			swing.GestureRecovery = profile.FlashDuration;
		}

		var arc = obj.Components.Create<LineRenderer>();
		arc.UseVectorPoints = true;
		arc.CastShadows = false;
		return swing;
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost || _profile is null )
			return;

		if ( Phase != SwingPhase.Windup )
		{
			if ( _phaseEnds <= 0f )
				GameObject.Destroy();

			return;
		}

		if ( !_attacker.IsValid() || _attacker.Components.Get<CombatHealth>()?.IsKnockedOut == true ||
			_attacker.Components.Get<PlayerMovement>()?.BlocksAttacks == true )
		{
			GameObject.Destroy();
			return;
		}

		WorldPosition = SweepOrigin( _attacker, _profile.OriginHeight );
		if ( _phaseEnds > 0f )
			return;

		var attackerEffects = _attacker.Components.Get<CombatStatusEffects>();
		var emberStrike = attackerEffects?.HasEmberStrike == true;
		var targets = Scene.GetAllComponents<PlayerController>().Where( CanHit )
			.OrderBy( player => player.WorldPosition.DistanceSquared( WorldPosition ) ).ToArray();
		var nearest = targets.FirstOrDefault();
		Phase = SwingPhase.Missed;
		_phaseEnds = _profile.FlashDuration;
		var decoy = FindDecoy();
		if ( decoy.IsValid() && (!nearest.IsValid() || decoy.WorldPosition.DistanceSquared( WorldPosition ) < nearest.WorldPosition.DistanceSquared( WorldPosition )) )
		{
			decoy.Dissolve();
			attackerEffects?.ConsumeEmberStrike();
			emberStrike = false;
			Phase = SwingPhase.Hit;
			if ( !_profile.HitsMultipleTargets )
				return;
		}

		foreach ( var target in targets )
		{
			var health = target.Components.Get<CombatHealth>();
			var damage = _profile.Damage + (emberStrike ? TechniqueDefinitions.EmberStrikeBonusDamage : 0);
			var result = health?.TakeDamage( damage, _attacker.GameObject, WorldPosition );
			if ( emberStrike && result == DamageResult.Damaged )
			{
				attackerEffects?.ConsumeEmberStrike();
				emberStrike = false;
				var center = SweepOrigin( target, _profile.OriginHeight );
				var normal = (WorldPosition - center).WithZ( 0f ).Normal;
				TechniqueDefinitions.ShowEmberStrikeImpact( Scene, center + normal * 12f, normal );
			}
			if ( result is DamageResult.Parried or DamageResult.Substituted )
			{
				if ( Phase != SwingPhase.Hit )
					Phase = SwingPhase.Parried;
			}
			else if ( result == DamageResult.Damaged )
			{
				Phase = SwingPhase.Hit;
				if ( _profile.LightningVisualTechnique is { } technique )
					ElementalSpellImpact.Emit( Scene, SpellElement.Lightning, SpellImpactKind.Contact,
						SweepOrigin( target, _profile.OriginHeight ), -WorldRotation.Forward, spell: technique );
				if ( _profile.RootDuration > 0f && health.IsKnockedOut == false )
					target.Components.Get<CombatStatusEffects>()?.Grant( CombatStatus.Root, _profile.RootDuration );
			}
			if ( !_profile.HitsMultipleTargets )
				break;
		}
	}

	private TechniqueObject FindDecoy()
	{
		if ( !Scene.GetAllComponents<TechniqueObject>().Any( effect => effect.Kind == TechniqueObjectKind.Decoy ) )
			return null;
		foreach ( var point in _localArc )
		{
			var end = WorldPosition + WorldRotation * point;
			var trace = Scene.Trace.Ray( WorldPosition, end ).IgnoreGameObjectHierarchy( _attacker.GameObject ).Run();
			var decoy = TechniqueObject.FindDecoy( Scene, _attacker.GameObject, WorldPosition, trace.EndPosition, 0f );
			if ( decoy.IsValid() )
				return decoy;
		}
		return null;
	}

	private bool CanHit( PlayerController target )
	{
		if ( target == _attacker || !target.Enabled || target.Components.Get<CombatHealth>()?.IsKnockedOut == true )
			return false;

		var targetPosition = SweepOrigin( target, _profile.OriginHeight );
		var offset = targetPosition - WorldPosition;
		if ( MathF.Abs( offset.z ) > _profile.TargetHeightTolerance )
			return false;

		var horizontal = new Vector3( offset.x, offset.y, 0f );
		var targetAngle = MathF.Atan2( Vector3.Dot( horizontal, WorldRotation.Left ),
			Vector3.Dot( horizontal, WorldRotation.Forward ) ) * 180f / MathF.PI;
		var nearestAngle = Math.Clamp( targetAngle, -HalfAngle, HalfAngle );
		var verticalTravel = Math.Clamp( offset.z * Reach / MathF.Max( horizontal.Length, 1f ),
			-_profile.VerticalTraceLimit, _profile.VerticalTraceLimit );

		if ( TraceReachesTarget( ArcPoint( Reach, nearestAngle ), verticalTravel, target ) )
			return true;

		// The nearest ray can be blocked while another part of the collider is exposed.
		return _localArc.Any( point => TraceReachesTarget( point, verticalTravel, target ) );
	}

	private bool TraceReachesTarget( Vector3 localEnd, float verticalTravel, PlayerController target )
	{
		var end = WorldPosition + WorldRotation * localEnd + Vector3.Up * verticalTravel;
		var trace = Scene.Trace.Ray( WorldPosition, end )
			.IgnoreGameObjectHierarchy( _attacker.GameObject )
			.Run();
		return trace.Hit && trace.GameObject?.Components.GetInAncestorsOrSelf<PlayerController>() == target;
	}

	private static Vector3 SweepOrigin( PlayerController player, float height ) => player.WorldPosition + Vector3.Up * height;

	private static Vector3[] MakeArc( float reach, float halfAngle )
	{
		var segments = Math.Max( 1, (int)MathF.Ceiling( 2f * halfAngle / 4f ) );
		var points = new Vector3[segments + 1];
		for ( var index = 0; index <= segments; index++ )
		{
			var angle = -halfAngle + 2f * halfAngle * index / segments;
			points[index] = ArcPoint( reach, angle );
		}

		return points;
	}

	private static Vector3 ArcPoint( float reach, float angle ) => new Angles( 0, angle, 0 ).Forward * reach;

	internal bool IsPreparingFor( GameObject player ) => Phase == SwingPhase.Windup && _attacker?.GameObject == player;
}
