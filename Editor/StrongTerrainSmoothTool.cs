using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using Editor.TerrainEditor;

namespace Shura.EditorTools;

/// <summary>
/// Replaces the stock Terrain Smooth subtool with a multi-pass version so smoothing
/// has a strong, responsive effect without needing to spam clicks.
/// </summary>
public sealed class StrongTerrainSmoothTool : SmoothTool
{
	private const string CookieKey = "Shura.StrongSmooth.Passes";

	private static readonly ConditionalWeakTable<TerrainEditorTool, StrongTerrainSmoothTool> Instances = new();
	private static readonly FieldInfo ManagerField = typeof( EditorTool ).GetField( "<Manager>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic );

	private readonly TerrainEditorTool _terrainTool;

	[Title( "Passes Smooth" ), Range( 1, 30 ), Step( 1 )]
	public int Passes
	{
		get => Math.Clamp( EditorCookie.Get( CookieKey, 8 ), 1, 30 );
		set => EditorCookie.Set( CookieKey, Math.Clamp( value, 1, 30 ) );
	}

	public StrongTerrainSmoothTool( TerrainEditorTool parent ) : base( parent )
	{
		_terrainTool = parent;
	}

	public override Widget CreateToolSidebar()
	{
		var terrainTool = _terrainTool ?? SceneViewWidget.Current?.Tools?.CurrentTool as TerrainEditorTool;
		var sidebar = terrainTool?.CreateToolSidebar() ?? new Widget { Layout = Layout.Column() };
		sidebar.Layout ??= Layout.Column();
		var sheet = new ControlSheet();
		sheet.AddRow( this.GetSerialized().GetProperty( nameof( Passes ) ) );
		sidebar.Layout.Add( sheet );
		return sidebar;
	}

	[EditorEvent.Frame]
	private static void UseStrongSmooth()
	{
		if ( SceneViewWidget.Current?.Tools?.CurrentTool is TerrainEditorTool terrainTool
			&& terrainTool.CurrentTool is SmoothTool currentSmooth )
		{
			if ( currentSmooth is not StrongTerrainSmoothTool )
			{
				var strong = Instances.GetValue( terrainTool, static t => new StrongTerrainSmoothTool( t ) );
				ManagerField?.SetValue( strong, terrainTool.Manager );
				terrainTool.CurrentTool = strong;
			}
			else if ( currentSmooth.Manager is null && terrainTool.Manager is not null )
			{
				ManagerField?.SetValue( currentSmooth, terrainTool.Manager );
			}
		}
	}

	protected override void OnPaint( Terrain terrain, TerrainPaintParameters paint )
	{
		int passes = Passes;
		for ( int i = 0; i < passes; i++ )
		{
			base.OnPaint( terrain, paint );
		}
	}
}
