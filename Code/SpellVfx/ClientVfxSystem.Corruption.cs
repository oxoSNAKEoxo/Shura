using System;
using System.Collections.Generic;
using Sandbox;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	public const string CorruptionSurfacePreviewPath = "vfx/corruption/materials/film-preview.vmat";
	private Material _corruptionShellMaterial;
	private Material _corruptionZoneMaterial;
	private Material _corruptionFlakeMaterial;
	private Material _corruptionRibbonMaterial;
	private static Model _corruptionBodyModel;
	private static Model _corruptionBladeModel;
	private static Model _corruptionContactModel;
	private static Model _corruptionFlightModel;

	public static void BindCorruptionFlow( Material material )
	{
		if ( material is null ) return;
		// The ISurface mask is a linear packed texture, bound like the other cutout materials.
		Texture flow = Texture.Load( "spell_vfx/textures/t_spell_corruption_flow.vtex" );
		if ( flow is not null && material.GetTexture( "NoiseMask" ) != flow )
			material.Set( "NoiseMask", flow );
	}

	private void PreloadCorruption()
	{
		_corruptionShellMaterial = Material.Load( "spell_vfx/materials/m_spell_corruption_shell.vmat" );
		_corruptionFlakeMaterial = Material.Load( "spell_vfx/materials/m_spell_corruption_flake.vmat" );
		_corruptionRibbonMaterial = Material.Load( "spell_vfx/materials/m_spell_corruption_ribbon.vmat" );
		if ( _corruptionShellMaterial is null ) return;
		BindCorruptionFlow( _corruptionShellMaterial );
		_corruptionZoneMaterial = _corruptionShellMaterial.CreateCopy( "spell_vfx_corruption_puddle" );
		// Keep the overhead sun glint from washing out the wet colors on the horizontal surface.
		_corruptionZoneMaterial.Set( "g_flUnlitMix", 1f );
		_corruptionZoneMaterial.Set( "g_flBodyMetalness", 1f );
		_corruptionZoneMaterial.Set( "g_flBodyRoughness", 0.65f );
		_corruptionZoneMaterial.Set( "g_flEdgeRoughness", 0.65f );
		_corruptionZoneMaterial.Set( "g_flErosion", 0.23f );
		_corruptionBodyModel ??= CreateAuraModel( "spell_vfx_corruption_body", _corruptionShellMaterial,
		[
			new( 0.27f, 0.12f, 0.85f, 0.20f, -14f ),
			new( 1.60f, -0.10f, 0.83f, 0.22f, 12f ),
			new( 2.89f, 0.06f, 0.87f, 0.21f, -12f ),
			new( 4.12f, -0.15f, 0.85f, 0.18f, 11f ),
			new( 5.49f, 0.04f, 0.81f, 0.25f, -9f )
		], 8, 3, 0.31f );
		_corruptionBladeModel ??= CreateAuraModel( "spell_vfx_corruption_blade", _corruptionShellMaterial,
		[
			new( 0.09f, 0.04f, 0.82f, 0.40f ),
			new( 1.88f, -0.09f, 0.78f, 0.32f ),
			new( 3.56f, 0.13f, 0.85f, 0.31f ),
			new( 5.06f, -0.06f, 0.77f, 0.34f )
		], 8, 3, 0.27f );
		_corruptionFlightModel ??= CreateAuraModel( "spell_vfx_corruption_flight", _corruptionShellMaterial,
		[
			new( 0.11f, 0.04f, 1.03f, 0.44f ),
			new( 2.21f, 0.03f, 1.04f, 0.41f ),
			new( 4.30f, 0.08f, 1.04f, 0.39f )
		], 8, 4, 0.29f );
		_corruptionContactModel ??= CreateCorruptionContactModel( _corruptionShellMaterial );
	}

	private static Model CreateCorruptionContactModel( Material material )
	{
		const int sides = 28;
		Vector4 tangent = new( 1f, 0f, 0f, 1f );
		var vertices = new List<Vertex>( 1 + sides * 2 )
		{
			new( Vector3.Zero, Vector3.Up, tangent, new Vector2( 0.5f, 0.5f ) )
		};
		var indices = new List<int>( sides * 9 );
		for ( int ring = 0; ring < 2; ring++ )
		{
			for ( int i = 0; i < sides; i++ )
			{
				float angle = i * MathF.Tau / sides;
				float wave = MathF.Sin( 3f * angle + 0.6f ) * 0.18f + MathF.Sin( 5f * angle + 1.3f ) * 0.09f;
				float radius = (ring == 0 ? 0.55f : 1f) * (0.86f + wave);
				Vector3 radial = new( MathF.Cos( angle ), MathF.Sin( angle ), 0f );
				Vector3 point = radial * radius;
				point.z = ring == 0 ? 0.04f + wave * 0.24f : 0.11f + wave * 0.62f;
				Vector3 normal = (Vector3.Up - radial * (ring == 0 ? 0.10f : 0.46f + wave )).Normal;
				vertices.Add( new Vertex( point, normal, tangent, new Vector2( 0.5f + point.x * 0.54f, 0.5f + point.y * 0.54f ) ) );
			}
		}
		for ( int i = 0; i < sides; i++ )
		{
			int inner = i + 1;
			int next = (i + 1) % sides + 1;
			indices.AddRange( [0, inner, next, inner, inner + sides, next + sides, inner, next + sides, next] );
		}

		var mesh = new Mesh( material );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( indices.Count, indices );
		mesh.Bounds = new BBox( new Vector3( -1.16f, -1.16f, -0.12f ), new Vector3( 1.16f, 1.16f, 0.30f ) );
		return new ModelBuilder().WithName( "spell_vfx_corruption_contact" ).AddMesh( mesh, 0 ).Create();
	}

	private void UpdateCorruptionSurface( ref ElementalSlot slot )
	{
		SpellVfxLayerDef main = ElementLayer( in slot, SpellVfxLayerKind.ElementMain, slot.Phase );
		if ( main is null || slot.PhaseAge < main.DelaySeconds || slot.Tier >= SpellVfxDistanceTier.FarSilhouette || slot.Opacity <= 0f || _corruptionShellMaterial is null
			|| slot.Phase is not (SpellVfxPhase.Aura or SpellVfxPhase.Contact or SpellVfxPhase.Flight or SpellVfxPhase.Explosion or SpellVfxPhase.Zone) )
		{
			ReleaseCorruptionSurface( ref slot );
			return;
		}

		Model model;
		Rotation rotation;
		Vector3 center;
		Vector3 scale;
		float coverage;
		if ( slot.Phase == SpellVfxPhase.Aura )
		{
			Vector3 axis = slot.To - slot.From;
			if ( axis.LengthSquared < 1f )
			{
				ReleaseCorruptionSurface( ref slot );
				return;
			}
			bool character = slot.Direction == Vector3.Up;
			model = character ? _corruptionBodyModel : _corruptionBladeModel;
			Vector3 up = axis.Normal;
			Vector3 facing = slot.Source.IsValid() ? slot.Source.WorldRotation.Forward : Vector3.Forward;
			facing -= up * Vector3.Dot( facing, up );
			if ( facing.LengthSquared < 0.01f )
				facing = Vector3.Cross( up, MathF.Abs( up.z ) > 0.9f ? Vector3.Forward : Vector3.Up );
			rotation = Rotation.LookAt( facing.Normal, up );
			center = (slot.From + slot.To) * 0.5f;
			scale = character ? new Vector3( 11.6f, 14f, axis.Length ) : new Vector3( 2.4f, 3.3f, axis.Length );
			float growth = Math.Clamp( slot.Age / 0.39f, 0f, 1f );
			coverage = slot.Opacity * Blend( 0.47f, 0.94f + 0.018f * MathF.Sin( slot.Age * 3.2f ), growth );
		}
		else if ( slot.Phase == SpellVfxPhase.Flight )
		{
			model = _corruptionFlightModel;
			float radius = Blend( main.SizeMin, main.SizeMax, Math.Clamp( slot.PhaseAge * 16f, 0f, 1f ) );
			rotation = CorruptionAxisRotation( slot.Direction );
			center = slot.To - slot.Direction * (radius * 0.30f);
			scale = new Vector3( radius, radius * 0.88f, radius * 2.95f );
			coverage = slot.Opacity;
		}
		else if ( slot.Phase == SpellVfxPhase.Zone )
		{
			model = _corruptionContactModel;
			float age = slot.PhaseAge - main.DelaySeconds;
			float growth = Math.Clamp( age * 1.7f, 0f, 1f );
			float radius = MathF.Max( 8f, slot.Spell.ZoneRadiusUnits ) * Blend( 0.08f, 1f, 1f - (1f - growth) * (1f - growth) );
			rotation = Rotation.Identity;
			center = slot.Origin + Vector3.Up * 2.6f;
			scale = new Vector3( radius, radius, 10f );
			coverage = slot.Opacity * Blend( 0.25f, 0.89f, growth );
		}
		else
		{
			float t = (slot.PhaseAge - main.DelaySeconds) / MathF.Max( 0.01f, main.LifetimeMax );
			if ( t < 0f || t >= 1f )
			{
				ReleaseCorruptionSurface( ref slot );
				return;
			}
			model = _corruptionContactModel;
			float growth = 1f - (1f - t) * (1f - t);
			float radius = Blend( main.SizeMin, main.SizeMax, growth ) * slot.Spell.ImpactScale;
			Vector3 normal = (slot.Direction + Vector3.Up * 0.28f).Normal;
			rotation = CorruptionAxisRotation( normal );
			center = slot.To + normal * 1.5f;
			scale = new Vector3( radius, radius * 0.87f, radius * (slot.Phase == SpellVfxPhase.Explosion ? 0.83f : 0.41f) );
			float decay = Math.Clamp( (t - 0.41f) / 0.59f, 0f, 1f );
			coverage = slot.Opacity * Blend( 0.97f, 0.39f, decay * decay );
		}

		if ( model is null ) return;
		if ( slot.CorruptionMeshIndex >= 0 && _meshPool[slot.CorruptionMeshIndex].Renderer.Model != model )
			ReleaseCorruptionSurface( ref slot );
		Color tint = Color.White.WithAlpha( coverage );
		if ( slot.CorruptionMeshIndex < 0 )
		{
			Material material = slot.Phase == SpellVfxPhase.Zone ? _corruptionZoneMaterial : _corruptionShellMaterial;
			slot.CorruptionMeshIndex = AcquireMesh( model, material, center, rotation,
				scale, scale, float.MaxValue, tint, false );
			if ( slot.CorruptionMeshIndex < 0 ) return;
		}
		ref MeshSlot pooled = ref _meshPool[slot.CorruptionMeshIndex];
		pooled.Object.WorldPosition = center;
		pooled.Object.WorldRotation = rotation;
		pooled.BaseScale = scale;
		pooled.EndScale = scale;
		pooled.Renderer.Tint = tint;
	}

	private static Rotation CorruptionAxisRotation( Vector3 normal )
		=> Rotation.LookAt( Vector3.Cross( normal, MathF.Abs( normal.y ) > 0.9f ? Vector3.Forward : Vector3.Left ).Normal, normal );

	private void ReleaseCorruptionSurface( ref ElementalSlot slot )
	{
		if ( slot.CorruptionMeshIndex < 0 ) return;
		DeactivateMeshSlot( ref _meshPool[slot.CorruptionMeshIndex] );
		slot.CorruptionMeshIndex = -1;
	}

	private void DrawCorruptionSplashes( Vector3 camera, Vector3 forward )
	{
		if ( _corruptionFlakeMaterial is null ) return;
		// The Water body batch has already been submitted, so reuse its splash staging buffer.
		_waterBodyCount = 0;
		for ( int i = 0; i < _activeElementalCount; i++ )
		{
			ref readonly ElementalSlot slot = ref _elementalSlots[_activeElementalIndices[i]];
			if ( slot.Spell.Element != SpellElementId.Corruption || slot.Tier >= SpellVfxDistanceTier.FarSilhouette ) continue;
			SpellVfxLayerDef splash = ElementLayer( in slot, SpellVfxLayerKind.ElementSplash, slot.Phase );
			if ( splash is null ) continue;
			switch ( slot.Phase )
			{
				case SpellVfxPhase.Contact:
				case SpellVfxPhase.Explosion:
					DrawWaterImpactSplash( in slot, splash, null, camera, forward );
					break;
				case SpellVfxPhase.Dash:
					DrawWaterDashSplashes( in slot, splash, camera, forward );
					break;
				case SpellVfxPhase.Trail:
					DrawWaterSlashSplashes( in slot, splash, camera, forward );
					break;
			}
		}
		DrawElementBatch( _waterBodyVertices, _waterBodyCount, _corruptionFlakeMaterial );
	}

	private void EmitCorruption( ref ElementalSlot slot, float dt )
	{
		SpellVfxLayerDef particles = ElementLayer( in slot, SpellVfxLayerKind.ElementParticles, slot.Phase );
		if ( particles is null || slot.PhaseAge < particles.DelaySeconds ) return;
		bool aura = slot.Phase == SpellVfxPhase.Aura;
		bool burst = slot.Phase is SpellVfxPhase.Contact or SpellVfxPhase.Explosion;
		bool moving = slot.Phase is SpellVfxPhase.Flight or SpellVfxPhase.Dash or SpellVfxPhase.Trail;
		int count;
		if ( !burst )
		{
			if ( particles.EmissionDuration > 0f && slot.PhaseAge - particles.DelaySeconds >= particles.EmissionDuration ) return;
			float rate = MathF.Max( 0f, particles.EmissionRate );
			float amount = rate * dt;
			if ( moving && particles.DistancePerParticleCm > 0f )
			{
				float travel = MathF.Max( (slot.To - slot.PreviousTo).Length, (slot.From - slot.PreviousFrom).Length );
				amount = MathF.Min( amount * 1.65f, MathF.Min( travel, 120f ) / MathF.Max( 1f, particles.DistancePerParticleCm * InchesPerCm ) );
			}
			slot.EmissionCredit += amount * (slot.Tier == SpellVfxDistanceTier.MidReduced ? 0.6f : 1f);
			count = Math.Min( 16, (int)slot.EmissionCredit );
			slot.EmissionCredit -= MathF.Floor( slot.EmissionCredit );
		}
		else
		{
			if ( slot.BurstEmitted ) return;
			slot.BurstEmitted = true;
			count = Math.Clamp( particles.BurstCount, 0, 48 );
		}
		if ( count == 0 ) return;

		Vector3 movement = slot.To - slot.PreviousTo;
		Vector3 axis = aura || slot.Phase == SpellVfxPhase.Tether ? (slot.To - slot.From).Normal
			: moving && movement.LengthSquared > 0.01f ? movement.Normal : slot.Direction;
		if ( axis.LengthSquared < 0.01f ) axis = Vector3.Forward;
		Vector3 side = Vector3.Cross( axis, MathF.Abs( axis.z ) > 0.9f ? Vector3.Forward : Vector3.Up ).Normal;
		Vector3 across = Vector3.Cross( axis, side );
		float auraRadius = slot.Direction == Vector3.Up ? 12f : 2.7f;
		for ( int i = 0; i < count; i++ )
		{
			float angle = SampleRange( 0f, MathF.Tau );
			Vector3 radial = side * MathF.Cos( angle ) + across * MathF.Sin( angle );
			float sample = SampleRange( 0.12f, 0.90f );
			Vector3 position;
			Vector3 velocity;
			switch ( slot.Phase )
			{
				case SpellVfxPhase.Aura:
					position = Vector3.Lerp( slot.From, slot.To, sample ) + radial * auraRadius;
					velocity = radial * 0.55f + Vector3.Up * SampleRange( -0.85f, -0.25f );
					break;
				case SpellVfxPhase.Flight:
				case SpellVfxPhase.Dash:
					position = Vector3.Lerp( slot.PreviousTo, slot.To, sample ) + radial * (slot.Phase == SpellVfxPhase.Dash ? 8f : 4f);
					velocity = radial + Vector3.Up * SampleRange( -0.29f, 0.18f ) - axis * SampleRange( 0.8f, 1.6f );
					break;
				case SpellVfxPhase.Trail:
					float blade = SampleRange( 0.25f, 1f );
					Vector3 before = Vector3.Lerp( slot.PreviousFrom, slot.PreviousTo, blade );
					Vector3 after = Vector3.Lerp( slot.From, slot.To, blade );
					position = Vector3.Lerp( before, after, sample );
					velocity = radial * 0.55f + (after - before).Normal * SampleRange( 0.45f, 1f );
					break;
				case SpellVfxPhase.Tether:
					position = ElementTetherPoint( in slot, sample ) + radial;
					velocity = radial * 0.39f - Vector3.Up * SampleRange( 0.28f, 0.72f );
					break;
				case SpellVfxPhase.Zone:
					radial = new( MathF.Cos( angle ), MathF.Sin( angle ), 0f );
					position = slot.Origin + radial * (slot.Spell.ZoneRadiusUnits * 0.84f * MathF.Sqrt( sample )) + Vector3.Up * 4f;
					velocity = Vector3.Up * SampleRange( 0.55f, 1.20f ) + radial * 0.44f;
					break;
				default:
					position = slot.To + radial * SampleRange( particles.SpawnRadiusMin, particles.SpawnRadiusMax );
					velocity = radial + Vector3.Up * SampleRange( 0.08f, 0.45f ) + axis * 0.40f;
					break;
			}
			EmitElementParticle( SpellElementId.Corruption, position, velocity * SampleRange( particles.SpeedMin, particles.SpeedMax ),
				SampleRange( particles.LifetimeMin, particles.LifetimeMax ), SampleRange( particles.SizeMin, particles.SizeMax ),
				SampleRange( particles.DragMin, particles.DragMax ), -particles.GravityDown, 0.96f, false );
		}
	}
}
