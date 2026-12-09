using System;

namespace Shura;

[Title( "Water Slash Ribbon Emitter" ), Category( "Shura / VFX / Water" )]
public sealed class WaterRibbonEmitter : NiagaraTimedEmitter
{
	/// <summary>Matériau appliqué à la bande du ruban.</summary>
	[Property] public Material RibbonMaterial { get; set; }
	/// <summary>Décalage local du point d’attache du ruban, en cm, dans le repère de la source importée.</summary>
	[Property] public Vector3 EndpointCm { get; set; }
	/// <summary>Largeur du ruban à la naissance de chaque point, en cm.</summary>
	[Property] public float WidthCm { get; set; } = 100f;
	/// <summary>Durée de vie d’un point du ruban, en secondes. Une valeur plus élevée prolonge sa trace.</summary>
	[Property] public float Lifetime { get; set; } = 0.322727f;
	/// <summary>Nombre de points ajoutés au ruban par seconde.</summary>
	[Property] public float SpawnRate { get; set; } = 46.5546f;
	/// <summary>Force qui dévie les points du ruban après leur naissance. 0 les laisse sur leur trajectoire d’origine.</summary>
	[Property, Group( "Motion" )] public float TurbulenceStrength { get; set; } = 780.284f;
	/// <summary>Règle la finesse des variations de la turbulence du ruban.</summary>
	[Property, Group( "Motion" )] public float TurbulenceFrequency { get; set; } = 16f;
	/// <summary>Multiplie l’opacité sur toute la courbe de vie. 0 rend la couche transparente.</summary>
	[Property, Group( "Appearance" )] public float OpacityScale { get; set; } = 1f;

	/// <summary>Vitesse de défilement du champ de turbulence sur chaque axe.</summary>
	[Property, Group( "Motion" )] public Vector3 TurbulenceScroll { get; set; } = Vector3.Forward;

	/// <summary>Opacité du point de ruban d’eau au cours de sa vie, avant Opacity Scale. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" )] public Curve OpacityOverLife { get; set; } = ImportedOpacityOverLife.Value;

	protected override float TailDuration => Math.Max( StepDuration, Lifetime );
	private FireSlashRibbon _ribbon;
	private readonly List<RibbonPoint> _points = [];
	private Vector3 _noiseSeed;
	private int _emitted;

	protected override bool CreateRenderer()
	{
		if ( RibbonMaterial is null || SpawnRate <= 0f || Lifetime <= 0f )
			return false;
		_ribbon = new FireSlashRibbon( Scene, RibbonMaterial, 1f, OpacityOverLife, opacityScale: Math.Max( 0f, OpacityScale ) );
		return true;
	}

	protected override void ReleaseRenderer()
	{
		_ribbon?.Delete();
		_ribbon = null;
		_points.Clear();
	}

	protected override void ResetEmitter( Transform pose )
	{
		_emitted = 0;
		_noiseSeed = new Vector3( 0.65f, 0.125f, 0.37f ) * Sample( 0, 4096 );
		_points.Clear();
		_ribbon.Clear();
	}

	protected override void AdvanceEmitter( Transform previous, Transform current, float previousTime )
	{
		_points.RemoveAll( p => Elapsed - p.Birth >= Lifetime );
		for ( var i = 0; i < _points.Count; i++ )
		{
			var point = _points[i];
			var local = point.Position - point.Origin;
			var fieldPosition = new Vector3( local.x, -local.y, local.z ) / InchesPerCentimeter;
			var curl = FireImpactCurlField.Sample( fieldPosition, _noiseSeed, TurbulenceFrequency, TurbulenceScroll, Elapsed );
			var velocity = point.Velocity + FromUnreal( curl ) * (TurbulenceStrength * StepDuration);
			_points[i] = point with { Position = point.Position + velocity * StepDuration, Velocity = velocity };
		}

		var count = (int)(Math.Min( EmissionEnd, Elapsed ) * SpawnRate);
		while ( _emitted < count )
		{
			var birth = ++_emitted / SpawnRate;
			var pose = BirthPose( previous, current, birth, previousTime );
			var halfWidth = pose.Rotation * Vector3.Up * (WidthCm * InchesPerCentimeter * 0.5f);
			_points.Add( new RibbonPoint( pose.PointToWorld( FromUnreal( EndpointCm ) ), pose.Position, halfWidth, Vector3.Zero, birth ) );
		}

		_ribbon.Clear();
		foreach ( var point in _points )
			_ribbon.Add( point.Position, point.HalfWidth, point.Birth );
		_ribbon.Advance( Elapsed, Lifetime );
	}

	private readonly record struct RibbonPoint( Vector3 Position, Vector3 Origin, Vector3 HalfWidth, Vector3 Velocity, float Birth );
	private static readonly Lazy<Curve> ImportedOpacityOverLife = new( () => VfxCurves.FromSamples( WaterCurves.RibbonAlpha, start: 0.5f ) );

}
