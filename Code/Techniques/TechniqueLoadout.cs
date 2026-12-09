using System;

namespace Shura;

public sealed class TechniqueLoadout : Component
{
	internal const int SlotCount = 5;
	internal const int EmptySlot = -1;
	internal const int MenuPageSize = 9;
	private static readonly int[] DefaultLoadout =
	[
		(int)TechniqueId.Projectile, (int)TechniqueId.Frontal, (int)TechniqueId.Dash,
		(int)TechniqueId.Parry, (int)TechniqueId.PushExplosion
	];

	[Sync( SyncFlags.FromHost )]
	private NetList<int> Equipped { get; set; } = new();

	internal bool MenuOpen { get; private set; }
	internal int MenuSlot { get; private set; } = -1;
	internal int MenuApplication { get; private set; } = -1;
	internal int MenuPage { get; private set; }
	internal int[] CopyLoadout() => Equipped.ToArray();

	internal void InitializeLoadout( int[] previous )
	{
		var techniques = previous ?? DefaultLoadout;
		for ( var slot = 0; slot < SlotCount; slot++ )
			Equipped.Add( slot < techniques.Length ? techniques[slot] : EmptySlot );
	}

	internal int TechniqueAt( int slot ) => slot < Equipped.Count ? Equipped[slot] : EmptySlot;

	internal bool HasEquipped( TechniqueId technique ) => Equipped.Contains( (int)technique );

	internal static bool SlotPressed( int slot ) => Input.Pressed( $"Slot{slot + 1}" );

	internal bool PressedSlotFor( TechniqueId technique )
	{
		var slot = Equipped.IndexOf( (int)technique );
		return !MenuOpen && slot >= 0 && SlotPressed( slot );
	}

	internal bool HandleMenuInput()
	{
		if ( Input.Pressed( "TechniqueMenu" ) )
		{
			ToggleMenu();
			return true;
		}

		if ( !MenuOpen )
			return false;

		UpdateSelection();
		return true;
	}

	internal void ToggleMenu()
	{
		MenuOpen = !MenuOpen;
		MenuSlot = -1;
		MenuApplication = -1;
		MenuPage = 0;
	}

	internal void ChooseMenuEntry( int index )
	{
		if ( MenuSlot < 0 )
		{
			SelectMenuSlot( index );
			return;
		}
		if ( MenuApplication < 0 )
		{
			MenuApplication = index;
			return;
		}

		var technique = TechniqueCatalog.ApplicationGroups[MenuApplication].Techniques[MenuPage * MenuPageSize + index];
		if ( !TechniqueCatalog.Get( technique ).CanEquip )
			return;

		RequestEquip( MenuSlot, (int)technique );
		MenuSlot = -1;
		MenuApplication = -1;
		MenuPage = 0;
	}

	internal void SelectMenuSlot( int slot )
	{
		MenuSlot = slot;
		MenuApplication = -1;
		MenuPage = 0;
	}

	internal void MenuBack()
	{
		if ( MenuApplication >= 0 )
			MenuApplication = -1;
		else
			MenuSlot = -1;
		MenuPage = 0;
	}

	internal int MenuPageCount => MenuApplication < 0 ? 1 :
		(TechniqueCatalog.ApplicationGroups[MenuApplication].Techniques.Length + MenuPageSize - 1) / MenuPageSize;

	internal void ChangeMenuPage( int delta ) => MenuPage = Math.Clamp( MenuPage + delta, 0, MenuPageCount - 1 );

	internal void ClearMenuSlot()
	{
		if ( MenuSlot < 0 )
			return;
		RequestEquip( MenuSlot, EmptySlot );
		MenuSlot = -1;
		MenuApplication = -1;
		MenuPage = 0;
	}

	private void UpdateSelection()
	{
		var applications = TechniqueCatalog.ApplicationGroups;
		if ( MenuPageCount > 1 && (Input.Pressed( "SlotNext" ) || Input.Pressed( "SlotPrev" )) )
		{
			ChangeMenuPage( Input.Pressed( "SlotNext" ) ? 1 : -1 );
			return;
		}
		if ( MenuSlot >= 0 && Input.Pressed( "Slot0" ) )
		{
			ClearMenuSlot();
			return;
		}

		var count = MenuSlot < 0 ? SlotCount + TechniqueCatalog.BuildPresets.Length :
			MenuApplication < 0 ? applications.Length :
			Math.Min( MenuPageSize, applications[MenuApplication].Techniques.Length - MenuPage * MenuPageSize );
		for ( var index = 0; index < count; index++ )
		{
			if ( !SlotPressed( index ) )
				continue;

			if ( MenuSlot < 0 && index >= SlotCount )
				ApplyPreset( index - SlotCount );
			else
				ChooseMenuEntry( index );
			break;
		}
	}

	internal void ApplyPreset( int index ) => RequestPreset( index );

	[Rpc.Host( NetFlags.OwnerOnly )]
	private void RequestPreset( int index )
	{
		if ( (uint)index >= (uint)TechniqueCatalog.BuildPresets.Length || Equipped.Count != SlotCount )
			return;

		var techniques = TechniqueCatalog.BuildPresets[index].Techniques;
		for ( var slot = 0; slot < Equipped.Count; slot++ )
			Equipped[slot] = slot < techniques.Length ? (int)techniques[slot] : EmptySlot;
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	private void RequestEquip( int slot, int technique )
	{
		if ( (uint)slot >= (uint)Equipped.Count || technique < EmptySlot ||
			(technique != EmptySlot && TechniqueCatalog.Find( technique )?.CanEquip != true) )
			return;

		var previous = technique == EmptySlot ? -1 : Equipped.IndexOf( technique );
		if ( previous >= 0 && previous != slot )
			Equipped[previous] = Equipped[slot];
		Equipped[slot] = technique;
	}
}
