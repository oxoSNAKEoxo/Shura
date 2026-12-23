using System;

namespace Shura;

internal sealed record ThrustProfile( float Preparation, float Distance, float Speed, int Damage, ObjectProfile Marker )
{
	internal bool CheckBodyCollision { get; init; }
	internal TechniqueId? LightningImpact { get; init; }
}

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly ObjectProfile ThrustMarker = new( Kind: TechniqueObjectKind.Charge, Lifetime: 1.25f )
	{
		Line = new( Tint: new Color( 0.58f, 0.95f, 1f ) )
	};

	[SkipHotload]
	private static readonly ThrustProfile ChargedThrustProfile = new(
		Preparation: 0.45f, Distance: 365f, Speed: 1330f, Damage: 31, Marker: ThrustMarker );

	[SkipHotload]
	internal static readonly TechniqueDefinition ChargedThrust = new(
		Name: "Percée chargée",
		Effect: "Ruée suivie d’une frappe au contact",
		Trigger: "Après préparation",
		Cooldown: 4f,
		Execute: CastChargedThrust );

	private static bool CastChargedThrust( TechniqueCast cast ) =>
		cast.Actions?.PrepareThrust( cast.FlatForward, ChargedThrustProfile ) == true;
}

public sealed partial class TechniqueActions
{
	private TechniqueObject _charge;
	private ThrustProfile _thrust;
	private Vector3 _chargeDirection, _chargeStart;
	private TimeUntil _chargeWindup, _chargeTravel;
	private float _chargeScanned;
	private bool _charged;
	private bool _emberThrust;
	private LightningThrustVfx _lightningThrust;

	internal bool PrepareThrust( Vector3 forward, ThrustProfile profile )
	{
		if ( !Controller.IsOnGround || Effects.SpeedScale <= 0f )
			return false;
		_chargeDirection = forward;
		_thrust = profile;
		_chargeWindup = profile.Preparation;
		_charged = false;
		var marker = profile.Marker;
		_charge = TechniqueObject.Spawn( GameObject, WorldPosition + marker.FollowOffset, marker, end: forward, follow: Controller );
		_lightningThrust = _charge.Components.Get<LightningThrustVfx>();
		UpdateBusy();
		return true;
	}

	private void CancelCharge()
	{
		if ( _charged )
			Movement.StopTechniqueTravel();
		if ( _charge.IsValid() )
			_charge.GameObject.Destroy();
		_charge = null;
		_thrust = null;
		_charged = false;
		_emberThrust = false;
		_lightningThrust = null;
		UpdateBusy();
	}

	private void TickCharge()
	{
		if ( !_charge.IsValid() || _thrust is null )
		{
			if ( _charged )
				CancelCharge();
			return;
		}
		if ( Effects.SpeedScale <= 0f || (!_charged && Movement.BlocksAttacks) )
		{
			CancelCharge();
			return;
		}
		if ( !_charged )
		{
			if ( _chargeWindup > 0f )
				return;
			_charged = true;
			_emberThrust = Effects.HasEmberStrike;
			_chargeStart = WorldPosition + Vector3.Up * 2f;
			_chargeScanned = 0f;
			_chargeTravel = _thrust.Distance / _thrust.Speed;
			Movement.TravelForTechnique( _chargeStart, _chargeStart + _chargeDirection * _thrust.Distance, _thrust.Speed, Vector3.Zero );
			if ( _lightningThrust.IsValid() )
				_lightningThrust.Traveling = true;
		}
		var progress = _thrust.Distance * Math.Clamp( _chargeTravel.Fraction, 0f, 1f );
		var height = Vector3.Up * 37f;
		var from = _chargeStart + _chargeDirection * _chargeScanned + height;
		var to = _chargeStart + _chargeDirection * (progress + 20f) + height;
		var hit = Scene.Trace.Sphere( 18f, from, to ).IgnoreGameObjectHierarchy( GameObject ).Run();
		if ( _thrust.CheckBodyCollision )
		{
			var bodyLift = Vector3.Up * 1.5f;
			var bodyHit = Controller.TraceBody( from - height + bodyLift, to - height + bodyLift );
			if ( bodyHit.StartedSolid || (bodyHit.Hit && (!hit.Hit || bodyHit.Distance < hit.Distance)) )
			{
				hit = bodyHit;
				height = bodyLift;
			}
		}
		var decoyEnd = hit.EndPosition.WithZ( from.z );
		var decoy = TechniqueObject.FindDecoy( Scene, GameObject, from, decoyEnd, 12f );
		if ( hit.Hit || hit.StartedSolid || decoy.IsValid() )
		{
			var hitDecoy = decoy.IsValid();
			var stop = hitDecoy ? decoy.WorldPosition : hit.EndPosition - height;
			var profile = _thrust;
			var emberStrike = _emberThrust;
			var travel = Math.Clamp( Vector3.Dot( stop - _chargeStart, _chargeDirection ) - 12f, 0f, profile.Distance );
			_charge.GameObject.Destroy();
			_charge = null;
			_thrust = null;
			_charged = false;
			_emberThrust = false;
			MoveInstantly( _chargeStart + _chargeDirection * travel );
			if ( hitDecoy )
			{
				if ( emberStrike )
					Effects?.ConsumeEmberStrike();
				decoy.Dissolve();
			}
			else if ( hit.GameObject?.Components.GetInAncestorsOrSelf<CombatHealth>() is { } health && health.IsValid() )
			{
				var damage = profile.Damage + (emberStrike ? TechniqueDefinitions.EmberStrikeBonusDamage : 0);
				if ( health.TakeDamage( damage, GameObject, _chargeStart ) == DamageResult.Damaged && emberStrike )
				{
					Effects?.ConsumeEmberStrike();
					TechniqueDefinitions.ShowEmberStrikeImpact( Scene, hit.HitPosition, -_chargeDirection );
				}
			}
			if ( profile.LightningImpact is { } technique )
				ElementalSpellImpact.Emit( Scene, SpellElement.Lightning, SpellImpactKind.Contact,
					hitDecoy ? stop : hit.HitPosition, -_chargeDirection, spell: technique );
			_lightningThrust = null;
			return;
		}
		_chargeScanned = progress;
		if ( _chargeTravel <= 0f )
			CancelCharge();
	}
}

public sealed partial class TechniqueObject
{
	private List<Vector3> ThrustOutline( Vector3 center ) => [center, center + End * 78f];
}
