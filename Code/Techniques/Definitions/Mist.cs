using System;

namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly ObjectProfile MistCloud = new( Kind: TechniqueObjectKind.Mist, Lifetime: 5f, Radius: 125f )
	{
		DrawOutline = false
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition Mist = new(
		Name: "Écran de brume",
		Effect: "Coupe la visibilité dans un volume",
		Trigger: "À la pose au sol",
		Cooldown: 6f,
		Execute: CastMist );

	private static bool CastMist( TechniqueCast cast )
	{
		if ( cast.Actions?.GroundAt( cast.Point, range: 600f, out var cloud ) != true )
			return false;

		TechniqueObject.Spawn( cast.Source, cloud, MistCloud );
		return true;
	}
}

public sealed partial class TechniqueObject
{
	private static Sprite _mistSprite;
	private readonly List<(GameObject Puff, Vector3 Offset)> _mistPuffs = new();
	private TimeSince _mistAge;

	private void CreateMist()
	{
		_mistSprite ??= CreateMistSprite();
		_mistAge = 0f;
		for ( var i = 0; i < 24; i++ )
		{
			var direction = Rotation.FromYaw( i * 137.5f ).Forward;
			var offset = direction * Radius * ((i % 6) * 0.105f) + Vector3.Up * (18f + i * 19 % 75);
			var obj = Scene.CreateObject( true );
			obj.NetworkMode = NetworkMode.Never;
			obj.SetParent( GameObject, false );
			obj.LocalPosition = offset;
			var puff = obj.Components.Create<SpriteRenderer>();
			puff.Sprite = _mistSprite;
			puff.Billboard = SpriteRenderer.BillboardMode.Always;
			puff.Size = new Vector2( Radius * (1.25f + i % 4 * 0.16f), 92f + i % 4 * 13f );
			puff.Color = new Color( 0.59f + i % 3 * 0.08f, 0.70f + i % 3 * 0.055f, 0.77f + i % 3 * 0.05f, 0.87f );
			puff.DepthFeather = 12f;
			_mistPuffs.Add( (obj, offset) );
		}
	}

	private static Sprite CreateMistSprite()
	{
		const int size = 96;
		var pixels = new byte[size * size * 4];
		for ( var y = 0; y < size; y++ )
		for ( var x = 0; x < size; x++ )
		{
			var point = new Vector2( 2f * x / (size - 1) - 1f, 2f * y / (size - 1) - 1f );
			var distance = point.Length;
			var angle = MathF.Atan2( point.y, point.x );
			var edge = 0.86f + 0.075f * MathF.Cos( 5f * angle ) + 0.04f * MathF.Sin( 9f * angle );
			var density = Math.Clamp( (edge - distance) * 1.85f, 0f, 1f );
			var channel = (y * size + x) * 4;
			pixels[channel] = pixels[channel + 1] = pixels[channel + 2] = 255;
			pixels[channel + 3] = (byte)(255f * density * density * (3f - 2f * density));
		}
		return Sprite.FromTexture( Texture.Create( size, size, ImageFormat.RGBA8888 ).WithData( pixels ).Finish() );
	}

	private void UpdateMist()
	{
		for ( var i = 0; i < _mistPuffs.Count; i++ )
		{
			var (puff, offset) = _mistPuffs[i];
			var phase = _mistAge.Relative * (0.85f + i % 4 * 0.13f) + i * 0.78f;
			puff.LocalPosition = offset + new Vector3( MathF.Cos( phase ) * 11f, MathF.Sin( phase ) * 11f, MathF.Sin( phase * 0.84f ) * 7f );
		}
	}

	internal static bool Obscures( Scene scene, Vector3 start, Vector3 end ) =>
		scene.GetAllComponents<TechniqueObject>().Any( cloud => cloud.Kind == TechniqueObjectKind.Mist &&
			DistanceToSegment( start, end, cloud.WorldPosition + Vector3.Up * 51f ) < cloud.Radius * 0.78f );
}
