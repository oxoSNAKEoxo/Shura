namespace Shura;

[Title( "Surface Wetness" )]
[Category( "Environment" )]
public sealed class SurfaceWetness : Component, Component.ExecuteInEditor
{
	private const string AttributeName = "ShuraSurfaceWetness";
	private const string FoliageOverrideAttribute = "ShuraFoliageWetnessOverride";
	private const string FoliageResponseAttribute = "ShuraFoliageWetnessResponse";
	private const string FoliageRoughnessAttribute = "ShuraFoliageWetRoughness";
	private const string FoliageDarkeningAttribute = "ShuraFoliageWetDarkening";
	private const string FoliageNormalSmoothingAttribute = "ShuraFoliageWetNormalSmoothing";
	private const string GroundScaleAttribute = "ShuraGroundWetScale";
	private const string GroundIrregularityAttribute = "ShuraGroundWetIrregularity";
	private const string GroundContrastAttribute = "ShuraGroundWetContrast";
	private const string GroundCreviceBiasAttribute = "ShuraGroundWetCreviceBias";
	private const string GroundSeedAttribute = "ShuraGroundWetSeed";
	private const string GroundDampCoverageAttribute = "ShuraGroundWetDampCoverage";
	private const string GroundPuddleCoverageAttribute = "ShuraGroundWetPuddleCoverage";

	[Property, Range( 0.0f, 1.0f )]
	[Description( "Niveau global d'humidité de la scène (0 = sec, 1 = détrempé). Affecte le terrain, les plantes et les surfaces compatibles." )]
	public float Wetness { get; set; }

	[Property, Group( "Foliage Wetness" )]
	[Description( "Active la surcharge globale des réglages d'humidité sur toutes les plantes. Décocher pour utiliser les valeurs propres de chaque matériau (.vmat)." )]
	public bool OverrideFoliageWetness { get; set; } = true;

	[Property, Group( "Foliage Wetness" ), Range( 0.0f, 1.0f )]
	[Description( "Sensibilité des plantes à l'humidité globale de la scène (0 = restent sèches, 1 = réagissent pleinement)." )]
	public float FoliageWetnessResponse { get; set; } = 1.0f;

	[Property, Group( "Foliage Wetness" ), Range( 0.02f, 1.0f )]
	[Description( "Rugosité cible du film d'eau sur les plantes mouillées. Plus la valeur est basse, plus les feuilles brillent et reflètent la lumière." )]
	public float FoliageWetRoughness { get; set; } = 0.12f;

	[Property, Group( "Foliage Wetness" ), Range( 0.0f, 1.0f )]
	[Description( "Assombrissement de la couleur (albédo) des plantes lorsqu'elles sont mouillées." )]
	public float FoliageWetDarkening { get; set; } = 0.20f;

	[Property, Group( "Foliage Wetness" ), Range( 0.0f, 1.0f )]
	[Description( "Lissage du relief (normal map) par la pellicule d'eau sur les plantes (0 = relief intact, 1 = surface très lisse)." )]
	public float FoliageWetNormalSmoothing { get; set; } = 0.35f;

	[Property, Group( "Ground Wetness" ), Range( 0.5f, 15.0f )]
	[Description( "Échelle moyenne des flaques au sol en mètres. Plus la valeur est grande, plus les zones humides sont larges." )]
	public float GroundWetScale { get; set; } = 3.2f;

	[Property, Group( "Ground Wetness" ), Range( 0.0f, 1.5f )]
	[Description( "Déformation (domain warping) des flaques. Augmentez pour casser les formes rondes et obtenir des contours organiques." )]
	public float GroundWetIrregularity { get; set; } = 0.65f;

	[Property, Group( "Ground Wetness" ), Range( 0.0f, 1.0f )]
	[Description( "Netteté des bords entre zones sèches et mouillées (0 = transition douce, 1 = flaques très découpées)." )]
	public float GroundWetContrast { get; set; } = 0.55f;

	[Property, Group( "Ground Wetness" ), Range( 0.0f, 1.0f )]
	[Description( "Tendance de l'eau à s'accumuler d'abord dans les creux et joints entre les pavés plutôt que sur les bosses." )]
	public float GroundWetCreviceBias { get; set; } = 0.35f;

	[Property, Group( "Ground Wetness" ), Range( 0.0f, 100.0f )]
	[Description( "Graine de variation aléatoire : décale le motif des flaques sur toute la map." )]
	public float GroundWetSeed { get; set; } = 0.0f;

	[Property, Group( "Ground Wetness" ), Range( 0.0f, 1.0f )]
	[Description( "Proportion du sol légèrement humide (assombri mais sans reflet miroir). Plus c'est haut, plus les zones sèches deviennent rares." )]
	public float GroundWetDampCoverage { get; set; } = 0.85f;

	[Property, Group( "Ground Wetness" ), Range( 0.0f, 1.0f )]
	[Description( "Proportion des vraies flaques d'eau brillantes où la lumière se reflète." )]
	public float GroundWetPuddleCoverage { get; set; } = 0.28f;

	protected override void OnEnabled() => Publish();
	protected override void OnUpdate() => Publish();

	protected override void OnDisabled()
	{
		Scene.RenderAttributes.Set( AttributeName, 0.0f );
		Scene.RenderAttributes.Set( FoliageOverrideAttribute, 0.0f );
	}

	private void Publish()
	{
		Scene.RenderAttributes.Set( AttributeName, System.Math.Clamp( Wetness, 0.0f, 1.0f ) );
		Scene.RenderAttributes.Set( FoliageOverrideAttribute, OverrideFoliageWetness ? 1.0f : 0.0f );
		Scene.RenderAttributes.Set( FoliageResponseAttribute, System.Math.Clamp( FoliageWetnessResponse, 0.0f, 1.0f ) );
		Scene.RenderAttributes.Set( FoliageRoughnessAttribute, System.Math.Clamp( FoliageWetRoughness, 0.02f, 1.0f ) );
		Scene.RenderAttributes.Set( FoliageDarkeningAttribute, System.Math.Clamp( FoliageWetDarkening, 0.0f, 1.0f ) );
		Scene.RenderAttributes.Set( FoliageNormalSmoothingAttribute, System.Math.Clamp( FoliageWetNormalSmoothing, 0.0f, 1.0f ) );
		Scene.RenderAttributes.Set( GroundScaleAttribute, System.Math.Clamp( GroundWetScale, 0.5f, 15.0f ) );
		Scene.RenderAttributes.Set( GroundIrregularityAttribute, System.Math.Clamp( GroundWetIrregularity, 0.0f, 1.5f ) );
		Scene.RenderAttributes.Set( GroundContrastAttribute, System.Math.Clamp( GroundWetContrast, 0.0f, 1.0f ) );
		Scene.RenderAttributes.Set( GroundCreviceBiasAttribute, System.Math.Clamp( GroundWetCreviceBias, 0.0f, 1.0f ) );
		Scene.RenderAttributes.Set( GroundSeedAttribute, GroundWetSeed );
		Scene.RenderAttributes.Set( GroundDampCoverageAttribute, System.Math.Clamp( GroundWetDampCoverage, 0.0f, 1.0f ) );
		Scene.RenderAttributes.Set( GroundPuddleCoverageAttribute, System.Math.Clamp( GroundWetPuddleCoverage, 0.0f, 1.0f ) );
	}
}
