using System;
using System.Collections.Generic;

namespace Shura;

internal static class ShuraControls
{
	internal sealed record ControlEntry( string ActionLabel, string BindDisplay, string Category );

	private static readonly string[] TrackedActions =
	{
		"Forward", "Left", "Backward", "Right",
		"Jump", "Run", "Dash", "Duck",
		"Attack1", "Attack2",
		"Slot1", "Slot2", "Slot3", "Slot4", "Slot5",
		"TechniqueMenu"
	};

	internal static string FormatBind( string actionName )
	{
		var origin = Input.GetButtonOrigin( actionName );
		if ( string.IsNullOrWhiteSpace( origin ) )
			return "Unbound";

		return origin.Trim().ToUpperInvariant();
	}

	internal static string FormatMoveBinds() =>
		$"{FormatBind( "Forward" )} / {FormatBind( "Left" )} / {FormatBind( "Backward" )} / {FormatBind( "Right" )}";

	internal static string FormatSlotRange()
	{
		var s1 = FormatBind( "Slot1" );
		var s2 = FormatBind( "Slot2" );
		var s3 = FormatBind( "Slot3" );
		var s4 = FormatBind( "Slot4" );
		var s5 = FormatBind( "Slot5" );

		if ( s1 == "1" && s2 == "2" && s3 == "3" && s4 == "4" && s5 == "5" )
			return "1 – 5";

		return $"{s1} / {s2} / {s3} / {s4} / {s5}";
	}

	internal static IReadOnlyList<ControlEntry> GetEntries() => new ControlEntry[]
	{
		new( "Move", FormatMoveBinds(), "Movement" ),
		new( "Jump / Hold to Charge", FormatBind( "Jump" ), "Movement" ),
		new( "Sprint", FormatBind( "Run" ), "Movement" ),
		new( "Dash", FormatBind( "Dash" ), "Movement" ),
		new( "Crouch", FormatBind( "Duck" ), "Movement" ),
		new( "Melee Attack", FormatBind( "Attack1" ), "Combat" ),
		new( "Quick Throw / Secondary", FormatBind( "Attack2" ), "Combat" ),
		new( "Techniques 1–5", FormatSlotRange(), "Combat" ),
		new( "Technique Workshop (Training)", FormatBind( "TechniqueMenu" ), "Training" )
	};

	internal static int ComputeBindsHash()
	{
		var hash = new HashCode();
		for ( var i = 0; i < TrackedActions.Length; i++ )
			hash.Add( FormatBind( TrackedActions[i] ) );
		return hash.ToHashCode();
	}
}
