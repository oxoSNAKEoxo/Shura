using System;

namespace Shura;

[Title( "Lightning Slash Ribbon Emitter" ), Category( "Shura / VFX / Lightning" )]
public sealed class LightningRibbonEmitter : LightningEmitter
{
	/// <summary>Matériau appliqué à la bande du ruban.</summary>
	[Property] public Material RibbonMaterial { get; set; }
	/// <summary>Couleur HDR de référence utilisée par le matériau. La palette de l’élément fournit les teintes finales.</summary>
	[Property] public Vector3 SourceColor { get; set; } = new( 25f, 5f, 0.3f );
	/// <summary>Décalage local du point d’attache du ruban, en cm, dans le repère de la source importée.</summary>
	[Property] public Vector3 EndpointCm { get; set; } = new( 0f, 0f, 75f );
	/// <summary>Largeur du ruban à la naissance de chaque point, en cm.</summary>
	[Property] public float WidthCm { get; set; } = 97.713631f;
	/// <summary>Durée de vie d’un point du ruban, en secondes. Une valeur plus élevée prolonge sa trace.</summary>
	[Property] public float Lifetime { get; set; } = 0.159091f;
	/// <summary>Nombre de points ajoutés au ruban par seconde.</summary>
	[Property] public float SpawnRate { get; set; } = 50f;
	/// <summary>Multiplie la luminosité émise. 1 conserve la luminosité de référence.</summary>
	[Property] public float Brightness { get; set; } = 1f;

	/// <summary>Multiplie le point d’attache par axe avant de convertir son repère. 1 conserve l’axe à sa valeur saisie.</summary>
	[Property, Group( "Motion" )] public Vector3 EndpointAxisScale { get; set; } = new( 1f, 1f, 0.7f );

	/// <summary>Intensité du point de ruban au cours de sa vie, avant le clignotement. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" )] public Curve EmissionOverLife { get; set; } = ImportedEmissionOverLife.Value;
	/// <summary>Force de réfraction du point de ruban au cours de sa vie. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" )] public Curve RefractionOverLife { get; set; } = ImportedRefractionOverLife.Value;
	/// <summary>Opacité de chaque point du ruban au cours de sa vie. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" )] public Curve OpacityOverLife { get; set; } = VfxCurves.EndOfLife;

	protected override float TailDuration => Math.Max( 0.01f, Lifetime );
	protected override float ConfiguredEmissionDuration => _emissionModules.Length > 0 && EmissionDuration <= 0f
		? _emissionModules.Max( module => module.EndTime )
		: EmissionDuration;
	protected override bool IsContinuous => Continuous ||
		(EmissionDuration <= 0f && _emissionModules.Any( module => module.IsIndefinite ));
	private FireSlashRibbon _ribbon;
	private VfxEmissionModule[] _emissionModules = [];
	private int _emitted;

	protected override bool CreateRenderer()
	{
		_emissionModules = VfxEmissionModule.Resolve( GameObject );
		if ( RibbonMaterial is null || (SpawnRate <= 0f && _emissionModules.Length == 0) )
			return false;
		_ribbon = new FireSlashRibbon( Scene, RibbonMaterial, SourceColor.x * Brightness, OpacityOverLife, SourceColor * Brightness,
			EmissionOverLife, RefractionOverLife );
		return true;
	}

	protected override void ReleaseRenderer()
	{
		_ribbon?.Delete();
		_ribbon = null;
	}

	protected override void ResetEmitter( Transform pose )
	{
		_emitted = 0;
		_ribbon.Clear();
		if ( _emissionModules.Length > 0 )
		{
			foreach ( var module in _emissionModules )
				module.ResetEmission();
			AdvanceModules( pose, pose, 0f, 0f );
		}
	}

	protected override void AdvanceEmitter( Transform previous, Transform current, float previousTime )
	{
		var until = Math.Min( EmissionEnd, Elapsed );
		if ( _emissionModules.Length > 0 )
			AdvanceModules( previous, current, Math.Min( previousTime, until ), until );
		else
		{
			var expected = (int)(until * SpawnRate);
			var offset = FromUnreal( EndpointCm * EndpointAxisScale );
			while ( _emitted < expected )
				AddPoint( previous, current, previousTime, ++_emitted / SpawnRate, offset );
		}
		_ribbon.Advance( Elapsed, TailDuration );
	}

	private void AdvanceModules( Transform previous, Transform current, float previousTime, float currentTime )
	{
		var offset = FromUnreal( EndpointCm * EndpointAxisScale );
		foreach ( var module in _emissionModules )
		{
			module.Advance( previousTime, currentTime,
				time => AddPoint( previous, current, previousTime, time, offset ) );
			module.AdvanceMotion( previous, current, previousTime, currentTime,
				( pose, time ) =>
				{
					var halfWidth = pose.Rotation * Vector3.Up * (WidthCm * InchesPerCentimeter * 0.5f);
					_ribbon.Add( pose.PointToWorld( offset ), halfWidth, time, SampleFlicker() );
				} );
		}
	}

	private void AddPoint( Transform previous, Transform current, float previousTime, float birth, Vector3 offset )
	{
		var pose = BirthPose( previous, current, birth, previousTime );
		var halfWidth = pose.Rotation * Vector3.Up * (WidthCm * InchesPerCentimeter * 0.5f);
		_ribbon.Add( pose.PointToWorld( offset ), halfWidth, birth, SampleFlicker() );
	}
	private static readonly Lazy<Curve> ImportedEmissionOverLife = new( () => VfxCurves.FromSamples( LightningCurves.TrailEmission, start: 0.1f ) );
	private static readonly Lazy<Curve> ImportedRefractionOverLife = new( () => VfxCurves.FromSamples( LightningCurves.TrailRefraction, start: 0.7f ) );

}
