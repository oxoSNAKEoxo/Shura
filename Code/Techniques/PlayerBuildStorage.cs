using System;
using System.Collections.Generic;

namespace Shura;

/// <summary>Client-side persistence for the player's 5-slot technique build.</summary>
public static class PlayerBuildStorage
{
	private const string FilePath = "shura-build.json";

	internal static bool AllowCustomBuilds => Application.IsEditor;

	public static int[] Load()
	{
		try
		{
			if ( FileSystem.Data.FileExists( FilePath ) )
			{
				var saved = FileSystem.Data.ReadJson<int[]>( FilePath );
				var normalized = Normalize( saved );
				if ( HasAnyTechnique( normalized ) )
					return normalized;
			}
		}
		catch
		{
			// Fall back to the default preset if local build data is missing or unreadable.
		}

		return DefaultBuild();
	}

	public static int[] Save( int[] slots )
	{
		var normalized = Normalize( slots );
		try
		{
			FileSystem.Data.WriteJson( FilePath, normalized );
		}
		catch
		{
			// Ignore write errors in restricted contexts; the in-memory array remains valid.
		}
		return normalized;
	}

	public static int[] ApplyPreset( int presetIndex )
	{
		if ( (uint)presetIndex >= (uint)TechniqueCatalog.BuildPresets.Length )
			return Load();

		return Save( PresetSlots( presetIndex ) );
	}

	internal static int[] PresetSlots( int presetIndex )
	{
		var preset = TechniqueCatalog.BuildPresets[presetIndex].Techniques;
		var slots = new int[TechniqueLoadout.SlotCount];
		for ( var i = 0; i < slots.Length; i++ )
			slots[i] = i < preset.Length ? (int)preset[i] : TechniqueLoadout.EmptySlot;
		return slots;
	}

	public static int[] Equip( int[] current, int slot, int technique )
	{
		var slots = Normalize( current );
		if ( !AllowCustomBuilds || (uint)slot >= (uint)slots.Length )
			return slots;

		if ( technique != TechniqueLoadout.EmptySlot && TechniqueCatalog.Find( technique )?.CanEquip != true )
			return slots;

		var previous = technique == TechniqueLoadout.EmptySlot ? -1 : Array.IndexOf( slots, technique );
		if ( previous >= 0 && previous != slot )
			slots[previous] = slots[slot];
		slots[slot] = technique;
		return Save( slots );
	}

	internal static int[] Normalize( int[] slots )
	{
		if ( !AllowCustomBuilds )
		{
			if ( slots is null )
				return DefaultBuild();

			for ( var presetIndex = 0; presetIndex < TechniqueCatalog.BuildPresets.Length; presetIndex++ )
			{
				var preset = TechniqueCatalog.BuildPresets[presetIndex].Techniques;
				if ( slots.Length >= TechniqueLoadout.SlotCount && Enumerable.Range( 0, TechniqueLoadout.SlotCount ).All( i => slots[i] == (int)preset[i] ) )
					return PresetSlots( presetIndex );
			}

			return PresetSlots( TechniqueCatalog.FindPresetIndexForBuild( slots ) );
		}

		var result = new int[TechniqueLoadout.SlotCount];
		Array.Fill( result, TechniqueLoadout.EmptySlot );
		if ( slots is null )
			return result;

		var seen = new HashSet<int>();
		var count = Math.Min( slots.Length, result.Length );
		for ( var i = 0; i < count; i++ )
		{
			var id = slots[i];
			if ( id != TechniqueLoadout.EmptySlot && TechniqueCatalog.Find( id )?.CanEquip == true && seen.Add( id ) )
				result[i] = id;
		}
		return result;
	}

	private static bool HasAnyTechnique( int[] slots )
	{
		for ( var i = 0; i < slots.Length; i++ )
		{
			if ( slots[i] != TechniqueLoadout.EmptySlot )
				return true;
		}
		return false;
	}

	private static int[] DefaultBuild()
	{
		var preset = TechniqueCatalog.BuildPresets[0].Techniques;
		var slots = new int[TechniqueLoadout.SlotCount];
		for ( var i = 0; i < slots.Length; i++ )
			slots[i] = i < preset.Length ? (int)preset[i] : TechniqueLoadout.EmptySlot;
		return slots;
	}
}
