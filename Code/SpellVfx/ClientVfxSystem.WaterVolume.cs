using System;
using System.Collections.Generic;
using Sandbox;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	private static Model _waterPuddleModel;
	private static Material _waterVolumeMaterial;
	private static Material _waterPuddleMaterial;
	private static Material _waterAuraMaterial;

	private void PreloadWaterVolume()
	{
		if ( _waterVolumeMaterial is not null && _waterPuddleMaterial is not null
			&& _waterAuraMaterial is not null && _waterPuddleModel is not null ) return;
		Material source = Material.Load( SpellVfxManifest.WaterMaterialPath );
		if ( source is null ) return;
		_waterVolumeMaterial = source.CreateCopy( "spell_vfx_water_pilot_volume" );
		_waterVolumeMaterial.Set( "g_flErosion", 0.15f );
		_waterVolumeMaterial.Set( "g_flVertexOffsetAmplitude", 0f );
		_waterVolumeMaterial.Set( "g_flTailErosionBias", 0f );
		_waterVolumeMaterial.Set( "g_flEdgeEmissionStrength", 0.08f );
		_waterVolumeMaterial.Set( "g_flEdgeWidth", 0.04f );
		// Water Veil and Water Prison use two layers of the same Water normal in opposite directions.
		_waterVolumeMaterial.Set( "g_vPrimaryUvScale", Vector2.One );
		_waterVolumeMaterial.Set( "g_vSecondaryUvScale", Vector2.One * 0.70f );
		_waterVolumeMaterial.Set( "g_vPrimaryScrollSpeed", new Vector2( 0.05f, 0f ) );
		_waterVolumeMaterial.Set( "g_vSecondaryScrollSpeed", new Vector2( -0.05f, 0f ) );
		_waterVolumeMaterial.Set( "g_vDistortionScrollSpeed", Vector2.Zero );
		_waterVolumeMaterial.Set( "g_flDistortionStrength", 0.02f );
		_waterVolumeMaterial.Set( "g_flBodyRoughness", 0.10f );
		_waterVolumeMaterial.Set( "g_flNormalPerturbStrength", 0.42f );
		var waterMask = Texture.Load( "spell_vfx/textures/t_spell_water_wave_height.png" )
			?? Texture.Load( "spell_vfx/textures/t_spell_water_surface_mask.png" );
		if ( waterMask is not null ) _waterVolumeMaterial.Set( "NoiseMask", waterMask );
		_waterVolumeMaterial.Set( "g_vBodyColor", new Vector3( 0.037f, 0.058f, 0.126f ) );
		_waterVolumeMaterial.Set( "g_vMidColor", new Vector3( 0.13f, 0.21f, 0.40f ) );
		_waterVolumeMaterial.Set( "g_vCoreColor", new Vector3( 0.427f, 0.553f, 1f ) );
		_waterVolumeMaterial.Set( "g_vEdgeColor", new Vector3( 0.53f, 0.65f, 0.91f ) );
		_waterVolumeMaterial.Set( "g_flBlendStart", 0.31f );
		_waterVolumeMaterial.Set( "g_flBlendEnd", 0.84f );
		_waterPuddleMaterial = _waterVolumeMaterial.CreateCopy( "spell_vfx_water_puddle_surface" );
		// Different wave sizes keep the larger moving shapes legible between the finer ripples.
		_waterPuddleMaterial.Set( "g_vPrimaryUvScale", Vector2.One * 1.35f );
		_waterPuddleMaterial.Set( "g_vSecondaryUvScale", Vector2.One * 2.25f );
		_waterPuddleMaterial.Set( "g_flSecondaryBlend", 0.38f );
		_waterPuddleMaterial.Set( "g_flNormalPerturbStrength", 0.18f );
		_waterPuddleMaterial.Set( "g_flBodyRoughness", 0.17f );
		_waterPuddleMaterial.Set( "g_flErosion", 0.10f );
		_waterPuddleMaterial.Set( "g_flFresnelPower", 1.5f );
		if ( waterMask is not null ) _waterPuddleMaterial.Set( "NoiseMask", waterMask );

		_waterAuraMaterial = _waterVolumeMaterial.CreateCopy( "spell_vfx_water_aura_surface" );
		_waterAuraMaterial.Set( "g_flErosion", 0.49f );
		_waterAuraMaterial.Set( "g_flNormalPerturbStrength", 0.48f );
		_waterAuraMaterial.Set( "g_flEdgeEmissionStrength", 0.07f );
		_waterAuraMaterial.Set( "g_flEdgeWidth", 0.018f );
		_waterAuraMaterial.Set( "g_vEdgeColor", new Vector3( 0.30f, 0.38f, 0.59f ) );
		_waterAuraMaterial.Set( "g_flFresnelPower", 1.30f );
		_waterAuraMaterial.Set( "g_flFresnelCoreBoost", -0.28f );
		if ( waterMask is not null ) _waterAuraMaterial.Set( "NoiseMask", waterMask );

		const int sides = 72;
		var vertices = new List<Vertex>( 1 + sides * 2 );
		var indices = new List<int>( sides * 9 );
		Vector4 tangent = new( 1f, 0f, 0f, 1f );
		vertices.Add( new Vertex( Vector3.Zero, Vector3.Up, tangent, new Vector2( 0.5f, 0.5f ) ) );
		for ( int ring = 0; ring < 2; ring++ )
		{
			for ( int i = 0; i < sides; i++ )
			{
				float angle = i * (MathF.Tau / sides);
				float radius = (ring == 0 ? 0.58f : 1f)
					* (1f + 0.07f * MathF.Sin( angle * 3f + 0.53f ) + 0.048f * MathF.Sin( angle * 7f ) + 0.018f * MathF.Sin( angle * 11f ));
				Vector3 point = new( MathF.Cos( angle ) * radius, MathF.Sin( angle ) * radius, ring == 0 ? 0.3f : -0.20f );
				Vector3 normal = (Vector3.Up + point.WithZ( 0f ) * (ring == 0 ? 0.018f : 0.13f)).Normal;
				vertices.Add( new Vertex( point, normal, tangent, new Vector2( 0.5f + point.x * 0.46f, 0.5f + point.y * 0.46f ) ) );
			}
		}
		for ( int i = 0; i < sides; i++ )
		{
			int next = (i + 1) % sides;
			indices.Add( 0 );
			indices.Add( i + 1 );
			indices.Add( next + 1 );
			indices.Add( i + 1 );
			indices.Add( i + 1 + sides );
			indices.Add( next + 1 );
			indices.Add( next + 1 );
			indices.Add( i + 1 + sides );
			indices.Add( next + 1 + sides );
		}
		var mesh = new Mesh( source );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( indices.Count, indices );
		mesh.Bounds = new BBox( new Vector3( -1.15f, -1.15f, -0.22f ), new Vector3( 1.15f, 1.15f, 0.32f ) );
		_waterPuddleModel = new ModelBuilder().WithName( "spell_vfx_water_puddle" ).AddMesh( mesh, 0 ).Create();
	}

	private void UpdateWaterVolume( ref ElementalSlot slot )
	{
		SpellVfxPhase phase = slot.Phase;
		SpellVfxLayerDef main = ElementLayer( in slot, SpellVfxLayerKind.ElementMain, phase );
		if ( main is null || slot.Tier >= SpellVfxDistanceTier.FarSilhouette || slot.Opacity < 0.03f
			|| phase is not (SpellVfxPhase.Flight or SpellVfxPhase.Zone) )
		{
			ReleaseWaterVolume( ref slot );
			return;
		}

		bool puddle = phase == SpellVfxPhase.Zone;
		Model model = puddle ? _waterPuddleModel : SpellVfxMeshLibrary.ProjectileCoreLod0;
		Vector3 position = puddle ? slot.Origin + Vector3.Up * 0.65f : slot.To - slot.Direction * 10f;
		Vector3 scale;
		Rotation rotation;
		if ( puddle )
		{
			float radius = Math.Clamp( slot.Spell.ZoneRadiusUnits, 20f, 180f )
				* Blend( 0.62f, 1f, Math.Clamp( slot.PhaseAge * 4f, 0f, 1f ) ) * MathF.Sqrt( slot.Opacity );
			scale = new Vector3( radius, radius, 1f );
			rotation = Rotation.Identity;
		}
		else
		{
			float width = Math.Clamp( main.SizeMax / 24f, 0.15f, 0.85f );
			scale = new Vector3( 0.70f, width * 0.86f, width * 0.86f );
			rotation = Rotation.LookAt( slot.Direction );
		}
		if ( slot.WaterMeshIndex < 0 )
		{
			slot.WaterMeshIndex = AcquireMesh( model, puddle ? _waterPuddleMaterial : _waterVolumeMaterial, position, rotation, scale, scale,
				float.MaxValue, Color.White, false );
			return;
		}
		ref MeshSlot mesh = ref _meshPool[slot.WaterMeshIndex];
		mesh.Object.WorldPosition = position;
		mesh.Object.WorldRotation = rotation;
		mesh.BaseScale = scale;
		mesh.EndScale = scale;
	}

	private void ReleaseWaterVolume( ref ElementalSlot slot )
	{
		if ( slot.Spell?.Element != SpellElementId.Water || slot.WaterMeshIndex < 0 ) return;
		DeactivateMeshSlot( ref _meshPool[slot.WaterMeshIndex] );
		slot.WaterMeshIndex = -1;
	}
}
