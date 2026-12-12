namespace Shura;

internal static partial class TechniqueDefinitions
{
	private static Vector3 WallSize => new( 60f, 450f, 220f );

	private static bool CastElementalWall( TechniqueCast cast, ElementalZoneProfile profile )
	{
		if ( !cast.TryGround( 550f, out var ground ) )
			return false;

		ElementalZone.Place( cast.Caster, ground, cast.AimFacing, profile );
		return true;
	}
}
