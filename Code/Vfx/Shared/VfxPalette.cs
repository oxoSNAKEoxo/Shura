using System.Text.Json.Serialization;

namespace Shura;

/// <summary>Couleurs partagées par les effets d’un élément.</summary>
[AssetType( Name = "Palette VFX", Extension = "vfxpal", Category = "Shura" )]
public sealed class VfxPalette : GameResource
{
	/// <summary>Teinte sous le premier seuil, notamment sur les bords fins des sprites Flame.</summary>
	[Title( "Teinte des zones peu intenses" ), ColorUsage( hasAlpha: false )]
	public Color LowColor { get; set; } = Color.White;

	/// <summary>Teinte au-delà du second seuil, notamment dans les zones denses des sprites Flame.</summary>
	[Title( "Teinte des zones intenses" ), ColorUsage( hasAlpha: false )]
	public Color CoreColor { get; set; } = Color.White;

	public const float DefaultBlendStart = 10f;
	public const float DefaultBlendEnd = 75f;

	/// <summary>Valeur du masque à partir de laquelle la teinte des zones intenses commence à se mélanger dans la zone rendue.</summary>
	[Title( "Début du mélange (%)" ), Range( 0, 100 )]
	public float BlendStart { get; set; } = DefaultBlendStart;

	/// <summary>Valeur du masque à partir de laquelle seule la teinte des zones intenses est utilisée dans la zone rendue.</summary>
	[Title( "Fin du mélange (%)" ), Range( 0, 100 )]
	public float BlendEnd { get; set; } = DefaultBlendEnd;

	/// <summary>Couleur de la surface éclairée vue de face.</summary>
	[ColorUsage( hasAlpha: false, isHDR: false ), ShowIf( nameof( HasWaterSurface ), true )]
	public Color SurfaceFaceColor { get; set; } = Color.White;

	/// <summary>Couleur de la surface éclairée en vue rasante.</summary>
	[ColorUsage( hasAlpha: false, isHDR: false ), ShowIf( nameof( HasWaterSurface ), true )]
	public Color SurfaceEdgeColor { get; set; } = Color.White;

	[Hide, JsonIgnore]
	public bool HasWaterSurface => ResourcePath == "vfx/water/water-palette.vfxpal";
}
