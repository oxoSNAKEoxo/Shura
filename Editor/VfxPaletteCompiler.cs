using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace Shura.EditorTools;

internal static class VfxPaletteCompiler
{
	private const string BeginValues = "// BEGIN PALETTE VALUES";
	private const string EndValues = "// END PALETTE VALUES";
	private static readonly string[] Elements = [ "fire", "lightning", "water" ];
	private static readonly Dictionary<string, DateTime> LastResourceEdit = new();
	private static readonly Dictionary<string, DateTime> LastSeen = new();
	private static readonly Queue<string> Pending = new();
	private static string _projectRoot;
	private static double _nextScan;

	[EditorEvent.Frame]
	private static void Update()
	{
		var root = Project.Current?.RootDirectory.FullName;
		if ( string.IsNullOrEmpty( root ) )
			return;

		var now = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
		if ( now < _nextScan )
			return;
		_nextScan = now + 1;

		if ( _projectRoot != root )
		{
			_projectRoot = root;
			LastResourceEdit.Clear();
			LastSeen.Clear();
			Pending.Clear();
		}

		var assets = Path.Combine( root, "Assets" );
		var shaders = Path.Combine( assets, "shaders" );
		try
		{
			UpdateIncludes( assets, shaders );
			QueueConsumers( assets, shaders );
		}
		catch ( Exception error ) when ( error is IOException or JsonException )
		{
			// A save can briefly replace an include or shader. Read it again on the next scan.
		}

		if ( Pending.TryPeek( out var path ) && AssetSystem.FindByPath( path ) is { } shader )
		{
			Pending.Dequeue();
			shader.Compile( true );
		}
	}

	private static void UpdateIncludes( string assets, string shaders )
	{
		foreach ( var element in Elements )
		{
			var source = Path.Combine( assets, "vfx", element, $"{element}-palette.vfxpal" );
			if ( !File.Exists( source ) )
				continue;

			var stamp = File.GetLastWriteTimeUtc( source );
			if ( LastResourceEdit.TryGetValue( element, out var previous ) && previous == stamp )
				continue;

			var include = Path.Combine( shaders, $"{element}_palette.hlsl" );
			using var json = JsonDocument.Parse( File.ReadAllText( source ) );
			UpdateInclude( include, element, json.RootElement );
			LastResourceEdit[element] = stamp;
		}
	}

	private static void UpdateInclude( string path, string element, JsonElement palette )
	{
		var source = File.ReadAllText( path );
		var start = source.IndexOf( BeginValues, StringComparison.Ordinal );
		var end = source.IndexOf( EndValues, StringComparison.Ordinal );
		if ( start < 0 || end <= start )
		{
			Log.Warning( $"Palette VFX · Bloc généré introuvable dans {path}" );
			return;
		}

		var prefix = element.ToUpperInvariant();
		var startPercent = Math.Clamp( ReadNumber( palette, nameof( VfxPalette.BlendStart ), VfxPalette.DefaultBlendStart ), 0, 100 );
		var endPercent = Math.Clamp( ReadNumber( palette, nameof( VfxPalette.BlendEnd ), VfxPalette.DefaultBlendEnd ), 0, 100 );
		var minimum = Math.Min( startPercent, endPercent ) / 100f;
		var maximum = Math.Max( startPercent, endPercent ) / 100f;
		var lines = new List<string>
		{
			BeginValues,
			$"#define {prefix}_LOW_COLOR {ReadColor( palette, nameof( VfxPalette.LowColor ) )}",
			$"#define {prefix}_CORE_COLOR {ReadColor( palette, nameof( VfxPalette.CoreColor ) )}",
			$"#define {prefix}_CORE_START {Number( minimum )}",
			$"#define {prefix}_CORE_END {Number( maximum )}"
		};
		if ( element == "water" )
		{
			lines.Add( $"#define WATER_SURFACE_FACE_COLOR {ReadColor( palette, nameof( VfxPalette.SurfaceFaceColor ) )}" );
			lines.Add( $"#define WATER_SURFACE_EDGE_COLOR {ReadColor( palette, nameof( VfxPalette.SurfaceEdgeColor ) )}" );
		}

		lines.Add( "" );
		var newline = source.Contains( "\r\n" ) ? "\r\n" : "\n";
		var output = source[..start] + string.Join( newline, lines ) + source[end..];
		if ( output != source )
			File.WriteAllText( path, output );
	}

	private static string ReadColor( JsonElement palette, string property )
	{
		var color = Color.White;
		if ( palette.TryGetProperty( property, out var value ) &&
			(value.ValueKind != JsonValueKind.String || !Color.TryParse( value.GetString(), out color )) )
			throw new JsonException( $"Invalid palette color: {property}" );

		return $"float3( {Number( color.r )}, {Number( color.g )}, {Number( color.b )} )";
	}

	private static float ReadNumber( JsonElement palette, string property, float fallback ) =>
		palette.TryGetProperty( property, out var value ) && value.ValueKind == JsonValueKind.Number &&
		value.TryGetSingle( out var number ) && float.IsFinite( number ) ? number : fallback;

	private static string Number( float value ) => value.ToString( "R", CultureInfo.InvariantCulture );

	private static void QueueConsumers( string assets, string shaders )
	{
		if ( !Directory.Exists( shaders ) )
			return;

		var changed = new Dictionary<string, DateTime>();
		const string sharedPalette = "vfx_palette.hlsl";
		var sharedStamp = File.GetLastWriteTimeUtc( Path.Combine( shaders, sharedPalette ) );
		var sharedChanged = !LastSeen.TryGetValue( sharedPalette, out var previousShared ) || sharedStamp != previousShared;
		foreach ( var element in Elements )
		{
			var palette = $"{element}_palette.hlsl";
			var stamp = File.GetLastWriteTimeUtc( Path.Combine( shaders, palette ) );
			if ( sharedChanged || !LastSeen.TryGetValue( palette, out var previous ) || previous != stamp )
				changed.Add( palette, stamp );
		}
		if ( changed.Count == 0 )
			return;

		foreach ( var source in Directory.EnumerateFiles( shaders, "*.shader", SearchOption.AllDirectories ) )
		{
			var contents = File.ReadAllText( source );
			var compiled = File.GetLastWriteTimeUtc( source + "_c" );
			if ( !changed.Any( palette => (palette.Value > compiled || sharedStamp > compiled) &&
				contents.Contains( $"#include \"{palette.Key}\"", StringComparison.Ordinal ) ) )
				continue;

			var assetPath = Path.GetRelativePath( assets, source ).Replace( '\\', '/' );
			if ( !Pending.Contains( assetPath ) )
				Pending.Enqueue( assetPath );
		}

		foreach ( var (palette, stamp) in changed )
			LastSeen[palette] = stamp;
		LastSeen[sharedPalette] = sharedStamp;
	}
}
