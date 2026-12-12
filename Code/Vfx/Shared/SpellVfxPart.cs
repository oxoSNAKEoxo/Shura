using System;

namespace Shura;

public enum SpellVfxPhase { Charge, Flight, Main, Contact, Release }

[Flags]
public enum SpellVfxControls { Effect = 1, Surface = 2, Stroke = 4, Light = 8, Particles = 16, Shape = 32, Duration = 64, Speed = 128, WaterSurface = 256 }

[Title( "Étape visuelle du sort" ), Category( "Shura / VFX / Spells" )]
public sealed class SpellVfxPart : Component
{
	/// <summary>Événement du sort auquel cette étape est associée. Le nom de l’objet peut être changé librement.</summary>
	[Property] public SpellVfxPhase Phase { get; set; }
	/// <summary>Indique ce qui est produit par cette étape et où retrouver ses ressources.</summary>
	[Property, ReadOnly] public string Composition { get; set; }
	/// <summary>Multiplie l’échelle de l’assemblage de cette étape.</summary>
	[Property] public float AssemblyScale { get; set; } = 1f;
	[Property, Hide] public bool UsesLayers { get; set; }
	[Property, Hide] public SpellVfxControls Controls { get; set; }

	/// <summary>Prefab instancié à cette étape. Pour le remplacer, utilise un prefab du même type. Vider le champ pour retirer cette couche.</summary>
	[Property, Group( "Effet" ), ShowIf( nameof( HasEffect ), true )] public PrefabFile Effect { get; set; }
	/// <summary>Le volume visible seulement. 1 garde les dimensions d’origine.</summary>
	[Property, Group( "Effet" ), ShowIf( nameof( HasShape ), true )] public float Scale { get; set; } = 1f;
	/// <summary>Temps d’affichage de l’arc lumineux, en secondes.</summary>
	[Property, Group( "Effet" ), ShowIf( nameof( HasDuration ), true )] public float Duration { get; set; } = 0.31f;

	/// <summary>Matériau utilisé sur le volume visible.</summary>
	[Property, Group( "Surface" ), ShowIf( nameof( HasSurface ), true )] public Material Surface { get; set; }
	/// <summary>Opacité de la surface. Les matériaux de projectile gardent leur réglage propre.</summary>
	[Property, Group( "Surface" ), ShowIf( nameof( HasWaterSurface ), true )] public float Opacity { get; set; } = 1f;
	/// <summary>Indice de réfraction transmis au matériau de surface.</summary>
	[Property, Group( "Surface" ), ShowIf( nameof( HasWaterSurface ), true )] public float Refraction { get; set; } = 1.13f;
	/// <summary>Intensité des normales animées transmises au matériau de surface.</summary>
	[Property, Group( "Surface" ), ShowIf( nameof( HasWaterSurface ), true )] public float NormalStrength { get; set; } = 0.49f;

	/// <summary>Multiplie l’épaisseur des traits, contours, courants ou arcs de cette étape.</summary>
	[Property, Group( "Traits" ), ShowIf( nameof( HasStroke ), true )] public float StrokeWidth { get; set; } = 1f;
	/// <summary>Teinte qui se multiplie aux couleurs de la palette de l’élément. Le blanc garde la palette.</summary>
	[Property, Group( "Traits" ), ShowIf( nameof( HasStroke ), true )] public Color StrokeTint { get; set; } = Color.White;

	/// <summary>Prefab de lumière. Vider le champ pour désactiver la lumière de cette étape.</summary>
	[Property, Group( "Lumière" ), ShowIf( nameof( HasLight ), true )] public PrefabFile Light { get; set; }
	/// <summary>Multiplicateur du rayon d’éclairage.</summary>
	[Property, Group( "Lumière" ), ShowIf( nameof( HasLight ), true )] public float LightRadius { get; set; } = 1f;
	/// <summary>Multiplicateur de l’intensité d’éclairage.</summary>
	[Property, Group( "Lumière" ), ShowIf( nameof( HasLight ), true )] public float LightIntensity { get; set; } = 1f;

	/// <summary>Multiplie le débit ou le nombre de particules par salve.</summary>
	[Property, Group( "Particules" ), ShowIf( nameof( HasParticles ), true )] public float ParticleCount { get; set; } = 1f;
	/// <summary>Multiplie les dimensions des particules.</summary>
	[Property, Group( "Particules" ), ShowIf( nameof( HasParticles ), true )] public float ParticleSize { get; set; } = 1f;
	/// <summary>Multiplie la durée de vie des particules.</summary>
	[Property, Group( "Particules" ), ShowIf( nameof( HasParticles ), true )] public float ParticleLifetime { get; set; } = 1f;
	/// <summary>Multiplie la vitesse des particules.</summary>
	[Property, Group( "Particules" ), ShowIf( nameof( HasWaterOrFireParticles ), true )] public float ParticleSpeed { get; set; } = 1f;

	public bool HasEffect => !UsesLayers && Controls.HasFlag( SpellVfxControls.Effect );
	public bool HasShape => !UsesLayers && Controls.HasFlag( SpellVfxControls.Shape );
	public bool HasSurface => !UsesLayers && Controls.HasFlag( SpellVfxControls.Surface );
	public bool HasWaterSurface => !UsesLayers && Controls.HasFlag( SpellVfxControls.WaterSurface );
	public bool HasStroke => !UsesLayers && Controls.HasFlag( SpellVfxControls.Stroke );
	public bool HasLight => !UsesLayers && Controls.HasFlag( SpellVfxControls.Light );
	public bool HasParticles => !UsesLayers && Controls.HasFlag( SpellVfxControls.Particles );
	public bool HasDuration => !UsesLayers && Controls.HasFlag( SpellVfxControls.Duration );
	public bool HasWaterOrFireParticles => !UsesLayers && Controls.HasFlag( SpellVfxControls.Speed );

	internal IEnumerable<T> Layers<T>() where T : Component => GameObject.Children
		.Select( child => child.Components.Get<T>( FindMode.EverythingInSelf ) )
		.Where( layer => layer.IsValid() );

	internal float VisualScale => UsesLayers ? AssemblyScale * (Layers<SpellSurfaceLayer>().FirstOrDefault()?.Scale ?? 1f) : Scale;
	internal float StrokeDuration => UsesLayers
		? Layers<SpellStrokeLayer>().Where( layer => layer.Enabled && layer.GameObject.Enabled )
			.Select( layer => layer.Duration ).DefaultIfEmpty( 0.31f ).Max()
		: Duration;

	internal (Color Outer, Color Inner) Tint( (Color Outer, Color Inner) palette ) =>
		(palette.Outer * StrokeTint, palette.Inner * StrokeTint);

	internal void Apply( CascadeFireballEmitter fire )
	{
		fire.SpawnRateScale *= ParticleCount;
		fire.SizeScale *= ParticleSize;
		fire.LifetimeScale *= ParticleLifetime;
		fire.SpeedScale *= ParticleSpeed;
	}

	internal void Apply( WaterSpriteEmitter water )
	{
		water.BurstCount = Math.Max( 0, (int)MathF.Round( water.BurstCount * ParticleCount ) );
		water.SpawnRate *= ParticleCount;
		if ( water.SpawnSpacingCm > 0f )
		{
			if ( ParticleCount > 0f )
				water.SpawnSpacingCm /= ParticleCount;
			else
				water.SpawnSpacingCm = 0f;
		}
		water.SizeMinCm *= ParticleSize;
		water.SizeMaxCm *= ParticleSize;
		water.Lifetime *= ParticleLifetime;
		water.SpeedRangeCm *= ParticleSpeed;
	}

	internal void Apply( LightningRibbonEmitter ribbon )
	{
		ribbon.SpawnRate *= ParticleCount;
		ribbon.WidthCm *= ParticleSize;
		ribbon.Lifetime *= ParticleLifetime;
	}

	internal void Apply( LightningSparkEmitter spark )
	{
		spark.BurstCount = Math.Max( 0, (int)MathF.Round( spark.BurstCount * ParticleCount ) );
		spark.SizeMinCm *= ParticleSize;
		spark.SizeMaxCm *= ParticleSize;
		spark.Lifetime *= ParticleLifetime;
	}

	internal PrefabFile Emitter( string fallback ) => HasEffect ? Effect : PrefabFile.Load( fallback );
}
