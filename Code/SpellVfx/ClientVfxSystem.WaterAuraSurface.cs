using System;
using System.Collections.Generic;
using Sandbox;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	private static Model _waterAuraBodyModel;
	private static Model _waterAuraWeaponModel;

	// Each patch is an open part of the same thin shell. Spaces between the
	// patches let the actor or weapon remain visible from every direction.
	private readonly record struct AuraPatch( float Angle, float Height, float Arc, float Length, float Tilt = 0f );

	private void PreloadWaterAuraSurface()
	{
		if ( _waterAuraMaterial is null ) return;
		_waterAuraBodyModel ??= CreateAuraModel( "spell_vfx_water_aura_body", _waterAuraMaterial,
		[
			new( 0.19f, 0.11f, 0.72f, 0.13f ),
			new( 1.24f, -0.01f, 0.76f, 0.16f ),
			new( 2.33f, 0.14f, 0.67f, 0.12f ),
			new( 3.31f, -0.10f, 0.81f, 0.14f ),
			new( 4.43f, 0.17f, 0.74f, 0.13f ),
			new( 5.42f, -0.12f, 0.77f, 0.12f ),
			new( 0.83f, -0.15f, 0.50f, 0.085f ),
			new( 4.94f, 0.055f, 0.53f, 0.085f ),
			new( 0.62f, -0.29f, 0.54f, 0.065f ),
			new( 2.71f, -0.33f, 0.55f, 0.075f ),
			new( 4.74f, -0.30f, 0.53f, 0.070f )
		] );
		_waterAuraWeaponModel ??= CreateAuraModel( "spell_vfx_water_aura_blade", _waterAuraMaterial,
		[
			new( 0.00f, 0.14f, 0.64f, 0.30f ),
			new( 1.62f, -0.10f, 0.60f, 0.29f ),
			new( 3.16f, 0.12f, 0.61f, 0.32f ),
			new( 4.73f, -0.09f, 0.61f, 0.31f )
		] );
	}

	private static Model CreateAuraModel( string name, Material material, ReadOnlySpan<AuraPatch> patches, int along = 12, int across = 6, float uvStep = 0f )
	{
		var vertices = new List<Vertex>( patches.Length * (along + 1) * (across + 1) );
		var indices = new List<int>( patches.Length * along * across * 6 );
		Vector3 minimum = new( -1.08f, -1.08f, -0.55f );
		Vector3 maximum = -minimum;

		for ( int patch = 0; patch < patches.Length; patch++ )
		{
			AuraPatch shape = patches[patch];
			Vector3 tiltAxis = new( -MathF.Sin( shape.Angle ), MathF.Cos( shape.Angle ), 0f );
			Rotation tilt = Rotation.FromAxis( tiltAxis, shape.Tilt );
			int start = vertices.Count;
			for ( int row = 0; row <= along; row++ )
			{
				float v = row / (float)along;
				float vertical = 2f * v - 1f;
				float envelope = MathF.Sqrt( MathF.Max( 0f, 1f - vertical * vertical ) );
				for ( int column = 0; column <= across; column++ )
				{
					float u = column / (float)across;
					float lateral = 2f * u - 1f;
					float ripple = 0.08f * MathF.Sin( v * MathF.Tau * 2f + patch * 1.7f );
					float angle = shape.Angle + lateral * shape.Arc * envelope + ripple * envelope;
					float radius = 1f + 0.024f * MathF.Sin( angle * 5f + v * 8f + patch );
					Vector3 radial = new( MathF.Cos( angle ), MathF.Sin( angle ), 0f );
					Vector3 tangent = new( -radial.y, radial.x, 0f );
					float drift = 0.062f * lateral * envelope * MathF.Sin( shape.Angle + 0.5f )
						+ 0.025f * MathF.Sin( angle * 5f + patch );
					Vector3 point = tilt * (radial * radius + Vector3.Up * (shape.Height + vertical * shape.Length + drift));
					radial = tilt * radial;
					tangent = tilt * tangent;
					minimum = Vector3.Min( minimum, point );
					maximum = Vector3.Max( maximum, point );
					vertices.Add( new Vertex( point, radial, new Vector4( tangent.x, tangent.y, tangent.z, 1f ),
						new Vector2( u + patch * uvStep, v ) ) );
				}
			}
			for ( int row = 0; row < along; row++ )
			{
				for ( int column = 0; column < across; column++ )
				{
					int a = start + row * (across + 1) + column;
					int b = a + 1;
					int c = a + across + 1;
					int d = c + 1;
					indices.Add( a );
					indices.Add( b );
					indices.Add( c );
					indices.Add( c );
					indices.Add( b );
					indices.Add( d );
				}
			}
		}

		var mesh = new Mesh( material );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( indices.Count, indices );
		mesh.Bounds = new BBox( minimum, maximum );
		return new ModelBuilder().WithName( name ).AddMesh( mesh, 0 ).Create();
	}

	private void UpdateWaterAuraSurface( ref ElementalSlot slot )
	{
		if ( slot.Spell?.Element != SpellElementId.Water ) return;
		SpellVfxLayerDef main = slot.Phase == SpellVfxPhase.Aura
			? ElementLayer( in slot, SpellVfxLayerKind.ElementMain, slot.Phase ) : null;
		bool character = slot.Direction == Vector3.Up;
		Model model = character ? _waterAuraBodyModel : _waterAuraWeaponModel;
		if ( main is null || slot.Tier >= SpellVfxDistanceTier.FarSilhouette || slot.Opacity < 0.03f
			|| model is null || _waterAuraMaterial is null )
		{
			ReleaseWaterAuraSurface( ref slot );
			return;
		}

		Vector3 axis = slot.To - slot.From;
		float length = axis.Length;
		if ( length < 1f )
		{
			ReleaseWaterAuraSurface( ref slot );
			return;
		}
		Vector3 up = axis / length;
		Vector3 facing = slot.Source.IsValid() ? slot.Source.WorldRotation.Forward : Vector3.Forward;
		facing -= up * Vector3.Dot( facing, up );
		if ( facing.LengthSquared < 0.01f )
			facing = Vector3.Cross( up, Vector3.Right );
		Rotation rotation = Rotation.LookAt( facing.Normal, up );
		Vector3 scale = character ? new Vector3( 12f, 15.5f, length ) : new Vector3( 3.5f, 3.1f, length );
		Vector3 position = (slot.From + slot.To) * 0.5f;
		if ( slot.WaterAuraMeshIndex < 0 )
		{
			slot.WaterAuraMeshIndex = AcquireMesh( model, _waterAuraMaterial, position, rotation,
				scale, scale, float.MaxValue, Color.White, false );
			if ( slot.WaterAuraMeshIndex < 0 ) return;
		}

		ref MeshSlot pooled = ref _meshPool[slot.WaterAuraMeshIndex];
		pooled.Object.WorldPosition = position;
		pooled.Object.WorldRotation = rotation;
		pooled.BaseScale = scale;
		pooled.EndScale = scale;
		pooled.Renderer.Tint = Color.White.WithAlpha( slot.Opacity );
	}

	private void ReleaseWaterAuraSurface( ref ElementalSlot slot )
	{
		if ( slot.Spell?.Element != SpellElementId.Water || slot.WaterAuraMeshIndex < 0 ) return;
		DeactivateMeshSlot( ref _meshPool[slot.WaterAuraMeshIndex] );
		slot.WaterAuraMeshIndex = -1;
	}
}
