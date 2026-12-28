using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Sandbox;

namespace SpellVfx;

public enum SpellVfxPhase
{
	Flight = 0,
	Explosion = 1,
	Zone = 2,
	Aura = 3,
	Contact = 4,
	Dash = 5,
	Trail = 6,
	Tether = 7
}

public enum SpellVfxLayerKind
{
	ProjectileHeadMesh = 0,
	ProjectileTrailMesh = 1,
	FlightFlames = 2,
	FlightSmoke = 3,
	ImpactSparks = 4,
	CoreBurst = 5,
	ExplosionFlames = 7,
	ExplosionSmoke = 8,
	PointLight = 9,
	ZoneDecal = 10,
	ZoneFlames = 11,
	ZoneEmbers = 12,
	ZoneSparks = 13,
	ZoneSmoke = 14,
	AuraEmbers = 15,
	AuraSparks = 16,
	AuraHalo = 18,
	FireHitFlash = 19,
	FireHitFlames = 20,
	FireHitSparks = 21,
	FireDashHalo = 22,
	FireDashRibbon = FireDashHalo,
	FireDashEmbers = 23,
	FireDashSparks = 24,
	FireTrailRibbon = 25,
	FireTrailFlames = 26,
	FireTrailEmbers = 27,
	FireTetherRibbon = 28,
	FireTetherFlames = 29,
	FireTetherEmbers = 30,
	ElementMain = 31,
	ElementDetail = 32,
	ElementParticles = 33,
	ElementMist = 34,
	ElementFlare = 35,
	ElementSplash = 36
}

public sealed class SpellVfxLayerDef
{
	public string Id { get; set; } = string.Empty;
	public string DisplayName { get; set; } = string.Empty;
	public SpellVfxPhase Phase { get; set; }
	public SpellVfxLayerKind Kind { get; set; }
	public bool Enabled { get; set; } = true;

	public string RenderMode { get; set; } = string.Empty;
	public string MaterialOrAsset { get; set; } = string.Empty;

	public float DelaySeconds { get; set; }
	public int BurstCount { get; set; }
	public float EmissionRate { get; set; }
	public float EmissionDuration { get; set; }
	public float RampFalloffStart01 { get; set; }
	public float DistancePerParticleCm { get; set; }
	public float TrailLifetimeSeconds { get; set; }

	public float LifetimeMin { get; set; }
	public float LifetimeMax { get; set; }

	public float SpeedMin { get; set; }
	public float SpeedMax { get; set; }
	public string DirectionSummary { get; set; } = string.Empty;

	public float DragMin { get; set; }
	public float DragMax { get; set; }
	public float BuoyancyUp { get; set; }
	public float GravityDown { get; set; }
	public float CurlStrength { get; set; }

	public float SizeMin { get; set; }
	public float SizeMax { get; set; }
	public float SpawnRadiusMin { get; set; }
	public float SpawnRadiusMax { get; set; }

	public float DistanceFadeStartCm { get; set; }
	public float DistanceFadeEndCm { get; set; }

	public float LightRadius { get; set; }
	public float LightIntensity { get; set; }
	public float DecalDepth { get; set; }

	public string Notes { get; set; } = string.Empty;
}

/// <summary>
/// Data-driven definition of a SpellVfx spell (.svfx).
/// Read automatically by SpellVfxFirePilotShowcase and SpellVfxStudioHud so every layer
/// composing a phase can be inspected, muted, or soloed without hardcoding studio modes.
/// </summary>
[AssetType( Name = "Spell VFX Definition", Extension = "svfx", Category = "Spell VFX" )]
public sealed class SpellVfxDefinition : GameResource
{
	public string DisplayName { get; set; } = "New Spell";
	public SpellElementId Element { get; set; } = SpellElementId.Fire;
	public float ProjectileSpeedUnits { get; set; } = 850f;
	public float FlightDistanceUnits { get; set; } = 280f;
	public float ImpactScale { get; set; } = 1.0f;
	public float ZoneRadiusUnits { get; set; } = 0f;
	public float DashDistanceUnits { get; set; } = 220f;
	public float DashDurationSeconds { get; set; } = 0.24f;
	public string Summary { get; set; } = string.Empty;
	public List<SpellVfxLayerDef> Layers { get; set; } = new();
	public bool IsGroundZone => Layers is { Count: > 0 } && Layers.TrueForAll( l => l is null || l.Phase == SpellVfxPhase.Zone );
	public bool IsAura => Layers is { Count: > 0 } && Layers.TrueForAll( l => l is null || l.Phase == SpellVfxPhase.Aura );
	public bool IsContactImpact => Layers is { Count: > 0 } && Layers.TrueForAll( l => l is null || l.Phase == SpellVfxPhase.Contact );
	public bool IsDash => Layers is { Count: > 0 } && Layers.TrueForAll( l => l is null || l.Phase == SpellVfxPhase.Dash );
	public bool IsTrail => Layers is { Count: > 0 } && Layers.TrueForAll( l => l is null || l.Phase == SpellVfxPhase.Trail );
	public bool IsTether => Layers is { Count: > 0 } && Layers.TrueForAll( l => l is null || l.Phase == SpellVfxPhase.Tether );

	private static readonly JsonSerializerOptions JsonOptions = new()
	{
		PropertyNameCaseInsensitive = true,
		Converters = { new JsonStringEnumConverter() }
	};

	public static SpellVfxDefinition LoadFromPath( string path )
	{
		SpellVfxDefinition definition = ResourceLibrary.Get<SpellVfxDefinition>( path ) ?? new();
		return definition.EnsureLoadedFromJson( path ) || definition.Layers is { Count: > 0 } ? definition : null;
	}

	/// <summary>
	/// Ensures the definition's layers are populated from the mounted .svfx JSON file
	/// if GameResource deserialization left them empty (e.g. nested class lists).
	/// </summary>
	public bool EnsureLoadedFromJson( string resourcePath )
	{
		string path = string.IsNullOrEmpty( resourcePath ) ? ResourcePath : resourcePath;
		if ( string.IsNullOrEmpty( path ) || FileSystem.Mounted is null || !FileSystem.Mounted.FileExists( path ) )
			return Layers is { Count: > 0 };

		try
		{
			string json = FileSystem.Mounted.ReadAllText( path );
			var data = JsonSerializer.Deserialize<SpellVfxFileDto>( json, JsonOptions );
			if ( data is null || data.Layers is null || data.Layers.Count == 0 )
				return false;

			DisplayName = string.IsNullOrEmpty( data.DisplayName ) ? DisplayName : data.DisplayName;
			Element = data.Element;
			ProjectileSpeedUnits = data.ProjectileSpeedUnits > 0f ? data.ProjectileSpeedUnits : ProjectileSpeedUnits;
			FlightDistanceUnits = data.FlightDistanceUnits > 0f ? data.FlightDistanceUnits : FlightDistanceUnits;
			ImpactScale = data.ImpactScale > 0f ? data.ImpactScale : ImpactScale;
			ZoneRadiusUnits = data.ZoneRadiusUnits > 0f ? data.ZoneRadiusUnits : ZoneRadiusUnits;
			DashDistanceUnits = data.DashDistanceUnits > 0f ? data.DashDistanceUnits : DashDistanceUnits;
			DashDurationSeconds = data.DashDurationSeconds > 0f ? data.DashDurationSeconds : DashDurationSeconds;
			Summary = data.Summary ?? string.Empty;
			Layers = data.Layers;
			return true;
		}
		catch ( Exception ex )
		{
			Log.Warning( $"[SpellVfxDefinition] Failed to parse '{path}': {ex.Message}" );
			return false;
		}
	}

	private sealed class SpellVfxFileDto
	{
		public string DisplayName { get; set; }
		public SpellElementId Element { get; set; }
		public float ProjectileSpeedUnits { get; set; }
		public float FlightDistanceUnits { get; set; }
		public float ImpactScale { get; set; }
		public float ZoneRadiusUnits { get; set; }
		public float DashDistanceUnits { get; set; }
		public float DashDurationSeconds { get; set; }
		public string Summary { get; set; }
		public List<SpellVfxLayerDef> Layers { get; set; }
	}

	public List<SpellVfxLayerDef> GetLayersForPhase( SpellVfxPhase phase )
	{
		var result = new List<SpellVfxLayerDef>();
		if ( Layers is null )
			return result;

		for ( int i = 0; i < Layers.Count; i++ )
		{
			SpellVfxLayerDef layer = Layers[i];
			if ( layer is not null && layer.Phase == phase )
			{
				result.Add( layer );
			}
		}
		return result;
	}

	public SpellVfxLayerDef FindLayer( string id )
	{
		if ( string.IsNullOrEmpty( id ) || Layers is null )
			return null;

		for ( int i = 0; i < Layers.Count; i++ )
		{
			SpellVfxLayerDef layer = Layers[i];
			if ( layer is not null && string.Equals( layer.Id, id, StringComparison.OrdinalIgnoreCase ) )
				return layer;
		}
		return null;
	}
}
