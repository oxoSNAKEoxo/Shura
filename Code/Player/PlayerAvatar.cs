using System.Linq;

namespace Shura;

/// <summary>Applies the owning player's s&amp;box avatar clothing and appearance to a spawned player body.</summary>
internal static class PlayerAvatar
{
	internal static void ApplyToPlayer( GameObject player )
	{
		if ( !player.IsValid() )
			return;

		var body = player.GetComponentsInChildren<SkinnedModelRenderer>()
			.FirstOrDefault( renderer => renderer.BoneMergeTarget is null );
		if ( !body.IsValid() )
			return;

		var dresser = player.Components.GetOrCreate<Dresser>();
		dresser.BodyTarget = body;
		dresser.Source = Dresser.ClothingSource.OwnerConnection;
		dresser.RemoveUnownedItems = true;
	}
}
