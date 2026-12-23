using System;

namespace Shura;

public sealed class LightningStrikeVfx : Component
{
	/// <summary>Extrémité exacte du rayon de combat, en coordonnées monde.</summary>
	[Property] public Vector3 Endpoint { get; set; }
	/// <summary>Durée d’affichage de l’arc complet, en secondes.</summary>
	[Property] public float Duration { get; set; } = 0.31f;

	private TimeSince _age;
	private readonly List<(LineRenderer Line, float Amplitude, float Opacity, bool Halo, float Duration, float Branch)> _arcs = [];
	private (Color Outer, Color Inner) _colors;
	private bool _preview;

	internal static void Show( Scene scene, Vector3 start, Vector3 end, bool preview = false )
	{
		if ( start.DistanceSquared( end ) < 0.25f )
			return;
		var obj = scene.CreateObject( false );
		obj.Name = "Trait de foudre";
		obj.WorldPosition = start;
		var effect = obj.Components.Create<LightningStrikeVfx>();
		effect.Endpoint = end;
		effect.Duration = SpellVfx.Part( TechniqueId.LightningBolt, SpellVfxPhase.Main, scene )?.StrokeDuration ?? effect.Duration;
		effect._preview = preview;
		ElementalSpellVfx.Activate( obj, preview );
	}

	protected override void OnStart()
	{
		_age = 0f;
		if ( Application.IsDedicatedServer )
			return;
		var part = SpellVfx.Part( TechniqueId.LightningBolt, SpellVfxPhase.Main, Scene );
		part.CloneLights( Scene, new Transform( (WorldPosition + Endpoint) * 0.5f ) );
		_colors = part.Tint( SpellElement.Lightning );
		var width = part?.StrokeWidth ?? 1f;
		if ( width <= 0f )
			return;
		if ( part?.UsesLayers == true )
		{
			var layers = part.Layers<SpellStrokeLayer>().ToArray();
			for ( var i = 0; i < layers.Length; i++ )
			{
				var layer = layers[i];
				var line = ElementalSpellVfx.Stroke( Scene, GameObject, layer.GameObject.Name, layer.ArcWidth, part, i );
				_arcs.Add( (line, layer.ArcAmplitude, layer.ArcOpacity, layer.ArcHalo, layer.Duration, layer.ArcBranch) );
			}
			return;
		}
		_arcs.Add( (ElementalSpellVfx.Stroke( Scene, GameObject, "Halo du trait", 2.7f * width, part, 0 ), 10f, 0.34f, true, Duration, 0f) );
		_arcs.Add( (ElementalSpellVfx.Stroke( Scene, GameObject, "Filament du trait", 1.3f * width, part, 1 ), 10f, 1f, false, Duration, 0f) );
	}

	protected override void OnUpdate()
	{
		if ( _arcs.Count == 0 )
			return;

		var age = (float)_age;
		var start = WorldPosition;
		var segment = Endpoint - start;
		var length = segment.Length;
		var direction = segment.Normal;
		var up = MathF.Abs( direction.z ) > 0.95f ? Vector3.Left : Vector3.Up;
		var side = Vector3.Cross( direction, up ).Normal;
		var jitter = (side * 0.55f + up).Normal;
		var primaryIndex = _arcs.FindIndex( arc => arc.Branch == 0f );
		var primaryAmplitude = primaryIndex >= 0
			? Math.Clamp( _arcs[primaryIndex].Amplitude, 0f, length * 0.13f )
			: 0f;
		var primaryPath = ElementalSpellVfx.LightningArc( start, segment, side, up, primaryAmplitude, age, primaryIndex * 17 );
		for ( var index = 0; index < _arcs.Count; index++ )
		{
			var arc = _arcs[index];
			if ( !arc.Line.IsValid() || !arc.Line.Enabled )
				continue;

			var fade = Math.Clamp( 1f - (age - 0.03f) / MathF.Max( arc.Duration - 0.03f, 0.01f ), 0f, 1f );
			if ( arc.Branch == 0f )
			{
				var amplitude = Math.Clamp( arc.Amplitude, 0f, length * 0.13f );
				arc.Line.VectorPoints = index == primaryIndex ? primaryPath
					: ElementalSpellVfx.LightningArc( start, segment, side, up, amplitude, age, index * 17 );
			}
			else
			{
				var upper = arc.Branch > 0f;
				var from = primaryPath[upper ? 2 : 4];
				var spread = MathF.Min( length * 0.24f, 54f ) * arc.Branch;
				var to = start + segment * (upper ? 0.62f : 0.89f) + (up + side * 0.5f) * spread;
				arc.Line.VectorPoints = ElementalSpellVfx.Arc( from, to, jitter,
					Math.Clamp( arc.Amplitude, 0f, length * 0.045f ), age, upper ? 24 : 38 );
			}
			var colors = arc.Halo ? (_colors.Outer, _colors.Outer)
				: (_colors.Inner, Color.Lerp( _colors.Inner, Color.White, 0.48f ));
			ElementalSpellVfx.SetColor( arc.Line, colors, fade * arc.Opacity );
		}
	}

	protected override void OnFixedUpdate()
	{
		if ( (_preview || Networking.IsHost) && _age >= Duration )
			GameObject.Destroy();
	}
}
