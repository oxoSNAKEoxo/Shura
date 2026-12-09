using System;

namespace Shura;

internal sealed record MeleeAppearance( Color Windup, Color Hit, Color Parried, Color Missed, float WindupWidth = 2.5f, float StrikeWidth = 5f )
{
	[SkipHotload]
	internal static readonly MeleeAppearance Standard = new(
		new Color( 0.64f, 0.45f, 1f, 0.8f ),
		new Color( 1f, 0.25f, 0.58f ),
		new Color( 0.4f, 0.9f, 1f ),
		new Color( 0.85f, 0.74f, 1f ) );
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
	internal MeleeAppearance Appearance { get; init; } = MeleeAppearance.Standard;
}

public sealed class MeleeSwing : Component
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

	private PlayerController _attacker;
	private MeleeProfile _profile;
	private Curve _windupWidth;
	private Curve _strikeWidth;
	private TimeUntil _phaseEnds;
	private LineRenderer _arc;
	private Vector3[] _localArc;
	private SwingPhase? _renderedPhase;
	private FrontalGesture _gesture;

	internal static void StartSwing( PlayerController attacker, Rotation facing, MeleeProfile profile )
	{
		var obj = attacker.Scene.CreateObject( false );
		obj.Name = "Coup de mêlée d’essai";
		obj.WorldPosition = SweepOrigin( attacker, profile.OriginHeight );
		obj.WorldRotation = facing;

		var swing = obj.Components.Create<MeleeSwing>();
		swing._attacker = attacker;
		swing._profile = profile;
		swing.Reach = profile.Reach;
		swing.HalfAngle = profile.HalfAngle;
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
		obj.NetworkSpawn( true, null );
	}

	protected override void OnStart()
	{
		_arc = Components.Get<LineRenderer>();
		_localArc = MakeArc( Reach, HalfAngle );
		if ( !_arc.IsValid() )
			return;
		_windupWidth = CreateWidth( WindupWidth );
		_strikeWidth = CreateWidth( StrikeWidth );
		_arc.VectorPoints = _localArc.ToList();
		UpdateArcPoints();
		RefreshArc();
	}

	protected override void OnUpdate()
	{
		if ( !Application.IsDedicatedServer && GestureActor.IsValid() )
		{
			_gesture ??= new FrontalGesture( GestureActor, GestureWindup, GestureRecovery );
			_gesture.Update( Phase == SwingPhase.Windup );
		}
		if ( !_arc.IsValid() )
			return;
		UpdateArcPoints();
		if ( _renderedPhase != Phase )
			RefreshArc();
	}

	protected override void OnDisabled()
	{
		_gesture?.Stop();
		_gesture = null;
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

		var targets = Scene.GetAllComponents<PlayerController>().Where( CanHit )
			.OrderBy( player => player.WorldPosition.DistanceSquared( WorldPosition ) ).ToArray();
		var nearest = targets.FirstOrDefault();
		Phase = SwingPhase.Missed;
		_phaseEnds = _profile.FlashDuration;
		var decoy = FindDecoy();
		if ( decoy.IsValid() && (!nearest.IsValid() || decoy.WorldPosition.DistanceSquared( WorldPosition ) < nearest.WorldPosition.DistanceSquared( WorldPosition )) )
		{
			decoy.Dissolve();
			Phase = SwingPhase.Hit;
			if ( !_profile.HitsMultipleTargets )
				return;
		}

		foreach ( var target in targets )
		{
			var health = target.Components.Get<CombatHealth>();
			var result = health?.TakeDamage( _profile.Damage, _attacker.GameObject, WorldPosition );
			if ( result is DamageResult.Parried or DamageResult.Substituted )
			{
				if ( Phase != SwingPhase.Hit )
					Phase = SwingPhase.Parried;
			}
			else
			{
				Phase = SwingPhase.Hit;
				if ( _profile.RootDuration > 0f && result == DamageResult.Damaged && health.IsKnockedOut == false )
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

	private void RefreshArc()
	{
		var color = Phase switch
		{
			SwingPhase.Windup => WindupTint,
			SwingPhase.Hit => HitTint,
			SwingPhase.Parried => ParryTint,
			_ => MissTint
		};
		_arc.Color = new Gradient( new Gradient.ColorFrame( 0.5f, color ) );
		_arc.Width = Phase == SwingPhase.Windup ? _windupWidth : _strikeWidth;
		_renderedPhase = Phase;
	}

	private static Vector3 SweepOrigin( PlayerController player, float height ) => player.WorldPosition + Vector3.Up * height;

	private static Curve CreateWidth( float center ) =>
		new( new Curve.Frame( 0f, 0.5f ), new Curve.Frame( 0.5f, center ), new Curve.Frame( 1f, 0.5f ) );

	private void UpdateArcPoints()
	{
		var origin = WorldPosition;
		var rotation = WorldRotation;
		for ( var index = 0; index < _localArc.Length; index++ )
			_arc.VectorPoints[index] = origin + rotation * _localArc[index];
	}

	private static Vector3[] MakeArc( float reach, float halfAngle )
	{
		var segments = (int)MathF.Ceiling( 2f * halfAngle / 4f );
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
