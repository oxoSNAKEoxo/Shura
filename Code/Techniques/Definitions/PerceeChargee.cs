using System;

namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly ObjectProfile ThrustMarker = new( Kind: TechniqueObjectKind.Charge, Lifetime: 1.25f )
	{
		Line = new( Tint: new Color( 0.58f, 0.95f, 1f ) )
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition PerceeChargee = new(
		Name: "Percée chargée",
		Effect: "Ruée suivie d’une frappe au contact",
		Trigger: "Après préparation",
		Cooldown: 4f,
		Execute: CastPerceeChargee );

	private static bool CastPerceeChargee( TechniqueCast cast ) =>
		cast.Actions?.PrepareThrust( cast.FlatForward ) == true;
}

public sealed partial class TechniqueActions
{
	private const float ThrustSpeed = 1330f;
	private const float ThrustDistance = 365f;
	private const float ThrustPreparation = 0.45f;

	private TechniqueObject _charge;
	private Vector3 _chargeDirection, _chargeStart;
	private TimeUntil _chargeWindup, _chargeTravel;
	private float _chargeScanned;
	private bool _charged;

	internal bool PrepareThrust( Vector3 forward )
	{
		if ( !Controller.IsOnGround || Effects.SpeedScale <= 0f )
			return false;
		_chargeDirection = forward;
		_chargeWindup = ThrustPreparation;
		_charged = false;
		_charge = TechniqueObject.Spawn( GameObject, WorldPosition + TechniqueDefinitions.ThrustMarker.FollowOffset, TechniqueDefinitions.ThrustMarker, end: forward, follow: Controller );
		return true;
	}

	private void CancelCharge()
	{
		if ( !_charge.IsValid() )
			return;
		if ( _charged )
			Movement.StopTechniqueTravel();
		_charge.GameObject.Destroy();
		_charge = null;
		_charged = false;
	}

	private void TickCharge()
	{
		if ( !_charge.IsValid() )
			return;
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
			_chargeStart = WorldPosition + Vector3.Up * 2f;
			_chargeScanned = 0f;
			_chargeTravel = ThrustDistance / ThrustSpeed;
			Movement.TravelForTechnique( _chargeStart, _chargeStart + _chargeDirection * ThrustDistance, ThrustSpeed, Vector3.Zero );
		}
		var progress = ThrustDistance * Math.Clamp( _chargeTravel.Fraction, 0f, 1f );
		var height = Vector3.Up * 37f;
		var from = _chargeStart + _chargeDirection * _chargeScanned + height;
		var to = _chargeStart + _chargeDirection * (progress + 20f) + height;
		var hit = Scene.Trace.Sphere( 18f, from, to ).IgnoreGameObjectHierarchy( GameObject ).Run();
		var decoy = TechniqueObject.FindDecoy( Scene, GameObject, from, hit.EndPosition, 12f );
		if ( hit.Hit || hit.StartedSolid || decoy.IsValid() )
		{
			var stop = decoy.IsValid() ? decoy.WorldPosition : hit.EndPosition - height;
			var travel = Math.Clamp( Vector3.Dot( stop - _chargeStart, _chargeDirection ) - 12f, 0f, ThrustDistance );
			_charge.GameObject.Destroy();
			_charge = null;
			_charged = false;
			MoveInstantly( _chargeStart + _chargeDirection * travel );
			if ( decoy.IsValid() )
				decoy.Dissolve();
			else
				hit.GameObject?.Components.GetInAncestorsOrSelf<CombatHealth>()?.TakeDamage( amount: 31, GameObject, _chargeStart );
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
