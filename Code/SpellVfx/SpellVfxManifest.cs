using System;
using Sandbox;

namespace SpellVfx;

/// <summary>
/// Self-contained preload manifest for the SpellVfx package.
/// Zero references to Shura's Assets/vfx/ or Assets/shaders/ folders.
/// </summary>
public sealed class SpellVfxManifest
{
	public const int ElementCount = 5;

	public const string MasterNoiseTexturePath = "spell_vfx/textures/t_spell_vfx_master_noise_rgba.png";
	public const string SparkPackedTexturePath = "spell_vfx/textures/t_spell_spark_packed_rgba.png";
	public const string FlameAtlasPath = "spell_vfx/textures/t_spell_flame_atlas.png";
	public const string CoreAtlasPath = "spell_vfx/textures/t_spell_core_atlas.png";
	public const string SmokeAtlasPath = "spell_vfx/textures/t_spell_smoke_atlas.png";
	public const string FireZoneAshDecalPath = "spell_vfx/textures/t_spell_fire_zone_ash.png";
	public const string FireZoneEmbersDecalPath = "spell_vfx/textures/t_spell_fire_zone_embers.png";
	public const string FireSlashRibbonTexturePath = "spell_vfx/textures/t_spell_fire_slash_ribbon_rgba.png";
	public const string FireSlashFlameTexturePath = "spell_vfx/textures/t_spell_fire_slash_flame_rgba.png";
	public const string SmokeFrameFormat = "spell_vfx/textures/smoke/t_spell_smoke_{0:D2}.png";
	public const int SmokeFrameCount = 16;

	public const string ArcaneMaterialPath = "spell_vfx/materials/m_spell_arcane.vmat";
	public const string FireMaterialPath = "spell_vfx/materials/m_spell_fire.vmat";
	public const string FireTrailMaterialPath = "spell_vfx/materials/m_spell_fire_trail.vmat";
	public const string FireSparkMaterialPath = "spell_vfx/materials/m_spell_fire_spark.vmat";
	public const string FireFlameMaterialPath = "spell_vfx/materials/m_spell_fire_flame.vmat";
	public const string FireZoneFlameMaterialPath = "spell_vfx/materials/m_spell_fire_zone_flame.vmat";
	public const string FireAuraHaloMaterialPath = "spell_vfx/materials/m_spell_fire_aura_halo.vmat";
	public const string FireSlashRibbonMaterialPath = "spell_vfx/materials/m_spell_fire_slash_ribbon.vmat";
	public const string FireSlashFlameMaterialPath = "spell_vfx/materials/m_spell_fire_slash_flame.vmat";
	public const string FireCoreMaterialPath = "spell_vfx/materials/m_spell_fire_core.vmat";
	public const string FireSmokeMaterialPath = "spell_vfx/materials/m_spell_fire_smoke.vmat";
	public const string WaterMaterialPath = "spell_vfx/materials/m_spell_water.vmat";
	public const string LightningMaterialPath = "spell_vfx/materials/m_spell_lightning.vmat";
	public const string CorruptionMaterialPath = "spell_vfx/materials/m_spell_corruption.vmat";

	private readonly Material[] _elementMaterials = new Material[ElementCount];
	private bool _preloaded;

	public Material FireTrailMaterial { get; private set; }
	public Material FireSparkMaterial { get; private set; }
	public Material FireFlameMaterial { get; private set; }
	public Material FireZoneFlameMaterial { get; private set; }
	public Material FireAuraHaloMaterial { get; private set; }
	public Material FireSlashRibbonMaterial { get; private set; }
	public Material FireSlashFlameMaterial { get; private set; }
	public Material FireCoreMaterial { get; private set; }
	public Material FireSmokeMaterial { get; private set; }

	public Texture MasterNoiseTexture { get; private set; }
	public Texture SparkPackedTexture { get; private set; }
	public Texture FlameAtlasTexture { get; private set; }
	public Texture CoreAtlasTexture { get; private set; }
	public Texture SmokeAtlasTexture { get; private set; }
	public Texture FireZoneAshTexture { get; private set; }
	public Texture FireZoneEmbersTexture { get; private set; }
	public Texture FireSlashRibbonTexture { get; private set; }
	public Texture FireSlashFlameTexture { get; private set; }
	public Texture[] SmokeFrames { get; private set; }
	public bool IsPreloaded => _preloaded;

	public void Preload()
	{
		_elementMaterials[(int)SpellElementId.Arcane] = Material.Load( ArcaneMaterialPath );
		_elementMaterials[(int)SpellElementId.Fire] = Material.Load( FireMaterialPath );
		_elementMaterials[(int)SpellElementId.Water] = Material.Load( WaterMaterialPath );
		_elementMaterials[(int)SpellElementId.Lightning] = Material.Load( LightningMaterialPath );
		_elementMaterials[(int)SpellElementId.Corruption] = Material.Load( CorruptionMaterialPath );

		FireTrailMaterial = Material.Load( FireTrailMaterialPath );
		FireSparkMaterial = Material.Load( FireSparkMaterialPath );
		FireFlameMaterial = Material.Load( FireFlameMaterialPath );
		FireZoneFlameMaterial = Material.Load( FireZoneFlameMaterialPath );
		FireAuraHaloMaterial = Material.Load( FireAuraHaloMaterialPath );
		FireSlashRibbonMaterial = Material.Load( FireSlashRibbonMaterialPath );
		FireSlashFlameMaterial = Material.Load( FireSlashFlameMaterialPath );
		FireCoreMaterial = Material.Load( FireCoreMaterialPath );
		FireSmokeMaterial = Material.Load( FireSmokeMaterialPath );

		MasterNoiseTexture = Texture.Load( MasterNoiseTexturePath );
		SparkPackedTexture = Texture.Load( SparkPackedTexturePath );
		FlameAtlasTexture = Texture.Load( FlameAtlasPath );
		CoreAtlasTexture = Texture.Load( CoreAtlasPath );
		SmokeAtlasTexture = Texture.Load( SmokeAtlasPath );
		FireZoneAshTexture = Texture.Load( FireZoneAshDecalPath );
		FireZoneEmbersTexture = Texture.Load( FireZoneEmbersDecalPath );
		FireSlashRibbonTexture = Texture.Load( FireSlashRibbonTexturePath );
		FireSlashFlameTexture = Texture.Load( FireSlashFlameTexturePath );
		SmokeFrames = LoadSequence( SmokeFrameFormat, SmokeFrameCount );

		if ( MasterNoiseTexture is not null )
		{
			for ( int i = 0; i < _elementMaterials.Length; i++ )
			{
				Material mat = _elementMaterials[i];
				if ( mat is not null && mat.GetTexture( "g_tNoiseMask" ) is null )
				{
					mat.Set( "NoiseMask", MasterNoiseTexture );
				}
			}

			if ( FireTrailMaterial is not null && FireTrailMaterial.GetTexture( "g_tNoiseMask" ) is null )
			{
				FireTrailMaterial.Set( "NoiseMask", MasterNoiseTexture );
			}
		}

		if ( FireSparkMaterial is not null && SparkPackedTexture is not null && FireSparkMaterial.GetTexture( "g_tSparkPacked" ) is null )
		{
			FireSparkMaterial.Set( "TextureSparkPacked", SparkPackedTexture );
		}
		if ( FireFlameMaterial is not null && FlameAtlasTexture is not null && FireFlameMaterial.GetTexture( "g_tAtlas" ) is null )
		{
			FireFlameMaterial.Set( "TextureAtlas", FlameAtlasTexture );
		}
		if ( FireCoreMaterial is not null && CoreAtlasTexture is not null && FireCoreMaterial.GetTexture( "g_tAtlas" ) is null )
		{
			FireCoreMaterial.Set( "TextureAtlas", CoreAtlasTexture );
		}
		if ( FireSmokeMaterial is not null && SmokeAtlasTexture is not null && FireSmokeMaterial.GetTexture( "g_tAtlas" ) is null )
		{
			FireSmokeMaterial.Set( "TextureAtlas", SmokeAtlasTexture );
		}
		if ( FireSlashRibbonMaterial is not null && FireSlashRibbonTexture is not null && FireSlashRibbonMaterial.GetTexture( "g_tPacked" ) is null )
		{
			FireSlashRibbonMaterial.Set( "TexturePacked", FireSlashRibbonTexture );
		}
		if ( FireSlashFlameMaterial is not null && FireSlashFlameTexture is not null && FireSlashFlameMaterial.GetTexture( "g_tPacked" ) is null )
		{
			FireSlashFlameMaterial.Set( "TexturePacked", FireSlashFlameTexture );
		}

		_preloaded = true;
	}

	private static Texture[] LoadSequence( string format, int count )
	{
		var frames = new Texture[count];
		int loaded = 0;
		for ( int i = 0; i < count; i++ )
		{
			Texture tex = Texture.Load( string.Format( format, i ) );
			if ( tex is not null )
			{
				frames[loaded++] = tex;
			}
		}
		return loaded == count ? frames : (loaded > 0 ? frames[..loaded] : Array.Empty<Texture>());
	}

	public Material GetElementMaterial( SpellElementId element )
	{
		int index = (int)element;
		if ( (uint)index >= (uint)_elementMaterials.Length )
			return null;

		Material mat = _elementMaterials[index];
		if ( mat is null && !_preloaded )
		{
			Preload();
			mat = _elementMaterials[index];
		}

		return mat;
	}
}
