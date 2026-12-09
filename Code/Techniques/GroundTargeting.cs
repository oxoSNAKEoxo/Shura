namespace Shura;

internal sealed record GroundTargeting( float ProbeAbove, float ProbeBelow, float MinimumNormalZ = 0.65f,
	float SightClearance = 3f, float PlacementOffset = 0f )
{
	[SkipHotload]
	internal static readonly GroundTargeting Standard = new( 8f, 120f );
	[SkipHotload]
	internal static readonly GroundTargeting FromEyes = new( 34f, 106f, SightClearance: 2f, PlacementOffset: 2f );
}
