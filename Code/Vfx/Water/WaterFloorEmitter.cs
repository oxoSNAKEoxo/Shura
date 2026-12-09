using System;

namespace Shura;

[Title( "Water Aura Floor Emitter" ), Category( "Shura / VFX / Water" )]
public sealed class WaterFloorEmitter : NiagaraTimedEmitter
{
	/// <summary>Modèle sur lequel est rendu l’effet d’eau au sol.</summary>
	[Property] public Model FloorModel { get; set; }
	/// <summary>Échelle de référence du modèle sur chaque axe, avant la courbe d’expansion.</summary>
	[Property] public Vector3 FloorScale { get; set; } = new( 1.920214f, 1.920214f, 0.5f );
	/// <summary>Déplace le modèle du sol dans le repère importé, en cm. Z règle sa hauteur.</summary>
	[Property] public Vector3 OffsetCm { get; set; } = new( 0, 0, -3.27089f );
	/// <summary>Couleur HDR de référence utilisée par le matériau. La palette de l’élément fournit les teintes finales.</summary>
	[Property] public Vector3 SourceColor { get; set; } = new( 1.40539f, 2.92021f, 7.54327f );
	/// <summary>Durée de vie de la nappe au sol, en secondes, de l’apparition à la dissolution.</summary>
	[Property] public float Lifetime { get; set; } = 0.920214f;
	/// <summary>Multiplie l’opacité sur toute la courbe de vie. 0 rend la couche transparente.</summary>
	[Property, Group( "Appearance" )] public float OpacityScale { get; set; } = 1f;
	/// <summary>Multiplie la luminosité émise. 1 conserve la luminosité de référence.</summary>
	[Property, Group( "Appearance" )] public float Brightness { get; set; } = 1f;

	/// <summary>Multiplie le seuil de dissolution progressive de la nappe.</summary>
	[Property, Group( "Appearance" )] public float DissolveScale { get; set; } = 0.666667f;

	/// <summary>Échelle de la nappe au fil de sa vie. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" )] public Curve SizeOverLife { get; set; } = ImportedSizeOverLife.Value;
	/// <summary>Opacité de la nappe au fil de sa vie, avant Opacity Scale. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" )] public Curve OpacityOverLife { get; set; } = ImportedOpacityOverLife.Value;
	/// <summary>Seuil de dissolution de la nappe au fil de sa vie, avant Dissolve Scale. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" )] public Curve DissolveOverLife { get; set; } = ImportedDissolveOverLife.Value;

	protected override float TailDuration => Math.Max( StepDuration, Lifetime );
	private ModelRenderer _renderer;

	protected override bool CreateRenderer()
	{
		if ( FloorModel is null || Lifetime <= 0f )
			return false;

		_renderer = new GameObject( GameObject, false, "Water aura floor" ).Components.Create<ModelRenderer>();
		_renderer.Model = FloorModel;
		_renderer.GameObject.LocalPosition = FromUnreal( OffsetCm );
		return true;
	}

	protected override void ReleaseRenderer()
	{
		if ( _renderer.IsValid() )
			_renderer.GameObject.Destroy();
		_renderer = null;
	}

	protected override void ResetEmitter( Transform pose ) => UpdateMesh();
	protected override void AdvanceEmitter( Transform previous, Transform current, float previousTime ) => UpdateMesh();

	private void UpdateMesh()
	{
		var age = Elapsed / Lifetime;
		_renderer.GameObject.Enabled = age > 0f && age < 1f;
		if ( !_renderer.GameObject.Enabled )
			return;

		var scale = SizeOverLife.Evaluate( age );
		_renderer.GameObject.LocalScale = FloorScale * Math.Max( 0.001f, scale );
		var attributes = _renderer.SceneObject.Attributes;
		attributes.Set( "FloorTime", Elapsed );
		attributes.Set( "FloorColor", SourceColor * Math.Max( 0f, Brightness ) );
		attributes.Set( "FloorOpacity", OpacityOverLife.Evaluate( age ) * Math.Max( 0f, OpacityScale ) );
		attributes.Set( "FloorDissolve", DissolveOverLife.Evaluate( age ) * DissolveScale );
	}
	private static readonly Lazy<Curve> ImportedSizeOverLife = new( () => VfxCurves.FromSamples( WaterCurves.FloorSize ) );
	private static readonly Lazy<Curve> ImportedOpacityOverLife = new( () => VfxCurves.FromSamples( WaterCurves.Alpha ) );
	private static readonly Lazy<Curve> ImportedDissolveOverLife = new( () => VfxCurves.FromSamples( WaterCurves.FloorDissolve ) );

}
