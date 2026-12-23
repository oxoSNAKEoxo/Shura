using System;
using System.Linq;

namespace Shura;

/// <summary>Applies the owning player's s&amp;box avatar clothing and appearance to a spawned player body.</summary>
public sealed class PlayerAvatar : Component
{
	private Guid _appliedOwnerId;

	internal static void ApplyToPlayer( GameObject player )
	{
		if ( !player.IsValid() )
			return;

		player.Components.GetOrCreate<PlayerAvatar>();
	}

	protected override void OnStart() => TryApply();

	protected override void OnUpdate() => TryApply();

	private void TryApply()
	{
		if ( Scene.IsEditor )
			return;

		var owner = Network.Owner;
		if ( owner is null || owner.Id == _appliedOwnerId )
			return;

		var body = Components.Get<PlayerController>()?.Renderer
			?? GameObject.GetComponentsInChildren<SkinnedModelRenderer>().FirstOrDefault( renderer => renderer.BoneMergeTarget is null );
		if ( !body.IsValid() )
			return;

		_appliedOwnerId = owner.Id;

		var dresser = Components.Get<Dresser>( FindMode.EverythingInSelf ) ?? Components.Create<Dresser>( false );
		dresser.BodyTarget = body;
		dresser.Source = Dresser.ClothingSource.OwnerConnection;
		dresser.RemoveUnownedItems = true;
		dresser.Enabled = true;
		_ = dresser.Apply();
	}
}
