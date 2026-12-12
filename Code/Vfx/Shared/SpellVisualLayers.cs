namespace Shura;

[Title( "Trait VFX" ), Category( "Shura / VFX / Spells" )]
public sealed class SpellStrokeLayer : Component
{
	/// <summary>Multiplie l’épaisseur du trait pour cette instance.</summary>
	[Property] public float WidthScale { get; set; } = 1f;
	/// <summary>Multiplie la couleur issue de la palette de l’élément.</summary>
	[Property] public Color Tint { get; set; } = Color.White;
	/// <summary>Durée visuelle en secondes pour les traits qui possèdent leur propre durée.</summary>
	[Property] public float Duration { get; set; } = 0.31f;

	[Property, Group( "Arc" )] public float ArcWidth { get; set; } = 1.3f;
	[Property, Group( "Arc" )] public float ArcAmplitude { get; set; } = 10f;
	[Property, Group( "Arc" )] public float ArcOpacity { get; set; } = 1f;
	[Property, Group( "Arc" )] public bool ArcHalo { get; set; }
	/// <summary>Écart latéral de la branche du Trait de foudre. Zéro dessine le trait principal.</summary>
	[Property, Group( "Arc" )] public float ArcBranch { get; set; }

	protected override void OnStart()
	{
		var line = Components.Get<LineRenderer>();
		if ( line.IsValid() && line.VectorPoints.Count == 0 )
		{
			line.Color = new Gradient( new Gradient.ColorFrame( 0.5f, Tint ) );
			line.Width = new Curve( new Curve.Frame( 0.5f, WidthScale ) );
			line.VectorPoints = [WorldPosition + WorldRotation * new Vector3( -24f, 0f, 10f ),
				WorldPosition + Vector3.Up * 16f, WorldPosition + WorldRotation * new Vector3( 24f, 0f, 10f )];
		}
	}
}

[Title( "Surface VFX" ), Category( "Shura / VFX / Spells" )]
public sealed class SpellSurfaceLayer : Component
{
	/// <summary>Multiplie les dimensions du volume visible.</summary>
	[Property] public float Scale { get; set; } = 1f;
	/// <summary>Opacité transmise au matériau d’eau.</summary>
	[Property, ShowIf( nameof( Water ), true )] public float Opacity { get; set; } = 1f;
	/// <summary>Indice de réfraction transmis au matériau d’eau.</summary>
	[Property, ShowIf( nameof( Water ), true )] public float Refraction { get; set; } = 1.13f;
	/// <summary>Intensité des normales animées transmises au matériau d’eau.</summary>
	[Property, ShowIf( nameof( Water ), true )] public float NormalStrength { get; set; } = 0.49f;
	[Property, Hide] public bool Water { get; set; }
}
