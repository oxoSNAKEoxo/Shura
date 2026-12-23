using System;

namespace Shura;

public sealed class TechniqueLoadout : Component
{
	internal const int SlotCount = 5;
	internal const int EmptySlot = -1;
	internal const int MenuPageSize = 9;
	[Sync( SyncFlags.FromHost )]
	private NetList<int> Equipped { get; set; } = new();
	[Sync( SyncFlags.FromHost )]
	public bool AllowInGameEditing { get; private set; } = true;

	private bool _submittedInitialBuild;

	internal bool AllowCustomEditing => AllowInGameEditing && Application.IsEditor;
	internal bool MenuOpen { get; private set; }
	internal int MenuSlot { get; private set; } = -1;
	internal int MenuApplication { get; private set; } = -1;
	internal int MenuPage { get; private set; }
	internal int[] CopyLoadout() => Equipped.ToArray();

	internal void SetInGameEditing( bool allowed ) => AllowInGameEditing = allowed;

	internal void InitializeLoadout( int[] previous )
	{
		if ( previous is not null )
			_submittedInitialBuild = true;

		for ( var slot = 0; slot < SlotCount; slot++ )
			Equipped.Add( previous is null ? (int)TechniqueCatalog.BuildPresets[0].Techniques[slot] :
				slot < previous.Length ? previous[slot] : EmptySlot );
	}

	protected override void OnStart()
	{
		if ( !IsProxy && !Components.Get<PracticeTrainingBot>().IsValid() )
			SubmitInitialBuild( PlayerBuildStorage.Load() );
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	private void SubmitInitialBuild( int[] slots )
	{
		if ( _submittedInitialBuild || Equipped.Count != SlotCount || slots is null )
			return;

		_submittedInitialBuild = true;
		var normalized = PlayerBuildStorage.Normalize( slots );
		for ( var slot = 0; slot < Equipped.Count; slot++ )
			Equipped[slot] = normalized[slot];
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
		if ( !AllowInGameEditing )
		{
			MenuOpen = false;
			return false;
		}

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
		if ( !AllowInGameEditing )
		{
			MenuOpen = false;
			return;
		}

		MenuOpen = !MenuOpen;
		MenuSlot = -1;
		MenuApplication = -1;
		MenuPage = 0;
	}

	internal void ChooseMenuEntry( int index )
	{
		if ( !AllowCustomEditing )
			return;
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

		if ( !IsProxy )
			PlayerBuildStorage.Equip( CopyLoadout(), MenuSlot, (int)technique );
		RequestEquip( MenuSlot, (int)technique );
		MenuSlot = -1;
		MenuApplication = -1;
		MenuPage = 0;
	}

	internal void SelectMenuSlot( int slot )
	{
		if ( !AllowCustomEditing )
			return;
		MenuSlot = slot;
		MenuApplication = -1;
		MenuPage = 0;
	}

	internal void MenuBack()
	{
		if ( !AllowCustomEditing )
			return;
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
		if ( !AllowCustomEditing || MenuSlot < 0 )
			return;
		if ( !IsProxy )
			PlayerBuildStorage.Equip( CopyLoadout(), MenuSlot, EmptySlot );
		RequestEquip( MenuSlot, EmptySlot );
		MenuSlot = -1;
		MenuApplication = -1;
		MenuPage = 0;
	}

	private void UpdateSelection()
	{
		if ( !AllowCustomEditing )
		{
			for ( var index = 0; index < TechniqueCatalog.BuildPresets.Length; index++ )
			{
				if ( SlotPressed( index ) )
				{
					ApplyPreset( index );
					break;
				}
			}
			return;
		}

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

	internal void ApplyPreset( int index )
	{
		if ( !AllowInGameEditing )
			return;
		if ( !IsProxy )
			PlayerBuildStorage.ApplyPreset( index );
		RequestPreset( index );
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	private void RequestPreset( int index )
	{
		if ( !AllowInGameEditing || (uint)index >= (uint)TechniqueCatalog.BuildPresets.Length || Equipped.Count != SlotCount )
			return;

		var techniques = TechniqueCatalog.BuildPresets[index].Techniques;
		for ( var slot = 0; slot < Equipped.Count; slot++ )
			Equipped[slot] = slot < techniques.Length ? (int)techniques[slot] : EmptySlot;
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	private void RequestEquip( int slot, int technique )
	{
		if ( !AllowCustomEditing || (uint)slot >= (uint)Equipped.Count || technique < EmptySlot ||
			(technique != EmptySlot && TechniqueCatalog.Find( technique )?.CanEquip != true) )
			return;

		var previous = technique == EmptySlot ? -1 : Equipped.IndexOf( technique );
		if ( previous >= 0 && previous != slot )
			Equipped[previous] = Equipped[slot];
		Equipped[slot] = technique;
	}
}
