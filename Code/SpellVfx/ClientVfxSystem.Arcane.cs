using System;
using Sandbox;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	private Material _arcanePearlMaterial;
	private Material _arcaneGlintMaterial;
	private static Model _arcaneBodyModel;
	private static Model _arcaneBladeModel;
	private static Model _arcaneContactModel;
	private static Model _arcaneFlightModel;
	private static Model _arcaneExplosionModel;

	private void PreloadArcane()
	{
		_arcaneGlintMaterial = Material.Load( "spell_vfx/materials/m_spell_arcane_glint.vmat" );
		_arcaneRibbonMaterial = Material.Load( "spell_vfx/materials/m_spell_arcane_ribbon.vmat" );
		_arcanePearlMaterial = Material.Load( "spell_vfx/materials/m_spell_arcane_pearl.vmat" );
		if ( _arcanePearlMaterial is null ) return;

		_arcaneBodyModel ??= CreateAuraModel( "spell_vfx_arcane_body", _arcanePearlMaterial,
		[
			new( 0.26f, 0.06f, 0.77f, 0.38f ),
			new( 1.65f, -0.02f, 0.68f, 0.42f ),
			new( 3.14f, 0.03f, 0.76f, 0.37f ),
			new( 4.65f, -0.05f, 0.70f, 0.38f ),
			new( 5.57f, 0.09f, 0.38f, 0.28f )
		] );
		_arcaneBladeModel ??= CreateAuraModel( "spell_vfx_arcane_blade", _arcanePearlMaterial,
		[
			new( 0.02f, 0.01f, 0.79f, 0.45f ),
			new( 2.10f, 0.05f, 0.72f, 0.39f ),
			new( 4.24f, -0.04f, 0.76f, 0.40f )
		] );
		_arcaneContactModel ??= CreateAuraModel( "spell_vfx_arcane_contact", _arcanePearlMaterial,
		[
			new( 0.22f, 0.06f, 0.69f, 0.25f, -33f ),
			new( 1.48f, -0.08f, 0.50f, 0.20f, 34f ),
			new( 2.69f, 0.08f, 0.67f, 0.29f, -24f ),
			new( 4.15f, -0.01f, 0.54f, 0.22f, 39f ),
			new( 5.38f, -0.12f, 0.64f, 0.25f, 18f )
		] );
		_arcaneFlightModel ??= CreateAuraModel( "spell_vfx_arcane_flight", _arcanePearlMaterial,
		[
			new( 0.1f, 0.06f, 0.95f, 0.39f, -9f ),
			new( 2.2f, 0.02f, 0.94f, 0.42f, 11f ),
			new( 4.3f, 0.00f, 0.95f, 0.39f, -9f )
		], 8, 4 );
		_arcaneExplosionModel ??= CreateAuraModel( "spell_vfx_arcane_explosion", _arcanePearlMaterial,
		[
			new( 0.13f, 0.02f, 0.75f, 0.32f, -29f ),
			new( 1.26f, -0.07f, 0.60f, 0.31f, 35f ),
			new( 2.61f, 0.08f, 0.69f, 0.38f, -28f ),
			new( 3.98f, -0.03f, 0.64f, 0.30f, 42f ),
			new( 5.19f, 0.00f, 0.71f, 0.34f, -22f )
		], 8, 3 );
	}

	private void UpdateArcaneSurface( ref ElementalSlot slot )
	{
		SpellVfxLayerDef layer = ElementLayer( in slot, SpellVfxLayerKind.ElementMain, slot.Phase );
		if ( layer is null || slot.Tier >= SpellVfxDistanceTier.FarSilhouette || slot.Opacity <= 0f
			|| slot.Phase is not (SpellVfxPhase.Aura or SpellVfxPhase.Flight or SpellVfxPhase.Contact or SpellVfxPhase.Explosion) )
		{
			ReleaseArcaneSurface( ref slot );
			return;
		}

		Model model;
		Vector3 center;
		Vector3 scale;
		Rotation rotation;
		float opacity;
		if ( slot.Phase == SpellVfxPhase.Aura )
		{
			bool character = slot.Direction == Vector3.Up;
			model = character ? _arcaneBodyModel : _arcaneBladeModel;
			Vector3 axis = slot.To - slot.From;
			if ( axis.LengthSquared < 1f )
			{
				ReleaseArcaneSurface( ref slot );
				return;
			}
			Vector3 up = axis.Normal;
			Vector3 facing = slot.Source.IsValid() ? slot.Source.WorldRotation.Forward : Vector3.Forward;
			facing -= up * Vector3.Dot( facing, up );
			if ( facing.LengthSquared < 0.01f )
				facing = Vector3.Cross( up, MathF.Abs( up.z ) > 0.9f ? Vector3.Forward : Vector3.Up );
			rotation = Rotation.LookAt( facing.Normal, up );
			center = (slot.From + slot.To) * 0.5f;
			scale = character ? new Vector3( 13f, 15.5f, axis.Length ) : new Vector3( 2.7f, 3.8f, axis.Length );
			opacity = slot.Opacity * Math.Clamp( slot.Age / 0.15f, 0f, 1f );
		}
		else if ( slot.Phase == SpellVfxPhase.Flight )
		{
			model = _arcaneFlightModel;
			float radius = Blend( layer.SizeMin, layer.SizeMax, Math.Clamp( slot.PhaseAge * 26f, 0f, 1f ) );
			center = slot.To - slot.Direction * (radius * 0.40f);
			rotation = ArcaneAxisRotation( slot.Direction );
			scale = new Vector3( radius, radius * 0.85f, radius * 3.0f );
			opacity = slot.Opacity;
		}
		else
		{
			float age = slot.PhaseAge - layer.DelaySeconds;
			float t = age / MathF.Max( 0.01f, layer.LifetimeMax );
			if ( t < 0f || t >= 1f )
			{
				ReleaseArcaneSurface( ref slot );
				return;
			}
			bool explosion = slot.Phase == SpellVfxPhase.Explosion;
			model = explosion ? _arcaneExplosionModel : _arcaneContactModel;
			float expansion = 1f - (1f - t) * (1f - t);
			float radius = Blend( layer.SizeMin, layer.SizeMax, expansion ) * MathF.Max( 0.1f, slot.Spell.ImpactScale );
			Vector3 normal = (slot.Direction + Vector3.Up * 0.42f).Normal;
			rotation = ArcaneAxisRotation( normal );
			center = slot.To + slot.Direction * (4f * expansion);
			scale = new Vector3( radius, radius * (explosion ? 0.92f : 0.78f), radius * (explosion ? 1.25f : 0.85f) );
			opacity = slot.Opacity * Math.Clamp( t * 20f, 0f, 1f ) * (1f - t) * (1f - t);
		}

		if ( model is null || _arcanePearlMaterial is null ) return;
		if ( slot.ArcaneMeshIndex >= 0 && _meshPool[slot.ArcaneMeshIndex].Renderer.Model != model )
			ReleaseArcaneSurface( ref slot );
		float phase = slot.Age * 0.125f;
		Color tint = new( 0.5f, phase - MathF.Floor( phase ), 1f, opacity );
		if ( slot.ArcaneMeshIndex < 0 )
		{
			slot.ArcaneMeshIndex = AcquireMesh( model, _arcanePearlMaterial, center, rotation,
				scale, scale, float.MaxValue, tint, false );
			if ( slot.ArcaneMeshIndex < 0 ) return;
		}

		ref MeshSlot pooled = ref _meshPool[slot.ArcaneMeshIndex];
		pooled.Object.WorldPosition = center;
		pooled.Object.WorldRotation = rotation;
		pooled.BaseScale = scale;
		pooled.EndScale = scale;
		pooled.Renderer.Tint = tint;

	}

	private static Rotation ArcaneAxisRotation( Vector3 normal )
		=> Rotation.LookAt( Vector3.Cross( normal, MathF.Abs( normal.y ) > 0.9f ? Vector3.Forward : Vector3.Left ).Normal, normal );

	private void ReleaseArcaneSurface( ref ElementalSlot slot )
	{
		if ( slot.ArcaneMeshIndex < 0 ) return;
		DeactivateMeshSlot( ref _meshPool[slot.ArcaneMeshIndex] );
		slot.ArcaneMeshIndex = -1;
	}

	private void EmitArcane( ref ElementalSlot slot, float dt )
	{
		SpellVfxLayerDef layer = ElementLayer( in slot, SpellVfxLayerKind.ElementParticles, slot.Phase );
		if ( layer is null || slot.PhaseAge < layer.DelaySeconds ) return;
		bool aura = slot.Phase == SpellVfxPhase.Aura;
		bool burst = slot.Phase is SpellVfxPhase.Contact or SpellVfxPhase.Explosion;
		bool moving = slot.Phase is SpellVfxPhase.Flight or SpellVfxPhase.Dash or SpellVfxPhase.Trail;
		int count;
		if ( !burst )
		{
			if ( slot.Phase is SpellVfxPhase.Zone or SpellVfxPhase.Dash
				&& layer.EmissionDuration > 0f && slot.PhaseAge >= layer.DelaySeconds + layer.EmissionDuration ) return;
			float distance = MathF.Max( (slot.To - slot.PreviousTo).Length, (slot.From - slot.PreviousFrom).Length );
			float amount = moving && layer.DistancePerParticleCm > 0f
				? MathF.Min( distance, 120f ) / MathF.Max( 1f, layer.DistancePerParticleCm * InchesPerCm )
				: MathF.Max( 0f, layer.EmissionRate ) * dt;
			if ( moving && layer.EmissionRate > 0f )
				amount = MathF.Min( amount, layer.EmissionRate * dt * 1.65f );
			slot.EmissionCredit += amount * (slot.Tier == SpellVfxDistanceTier.MidReduced ? 0.58f : 1f);
			count = Math.Min( 32, (int)slot.EmissionCredit );
			slot.EmissionCredit -= MathF.Floor( slot.EmissionCredit );
		}
		else
		{
			if ( slot.BurstEmitted ) return;
			slot.BurstEmitted = true;
			count = Math.Clamp( layer.BurstCount, 0, 64 );
		}

		Vector3 travel = slot.To - slot.PreviousTo;
		Vector3 axis = aura || slot.Phase == SpellVfxPhase.Tether ? (slot.To - slot.From).Normal
			: moving && travel.LengthSquared > 0.01f ? travel.Normal : slot.Direction;
		if ( axis.LengthSquared < 0.01f ) axis = Vector3.Forward;
		Vector3 side = Vector3.Cross( axis, MathF.Abs( axis.z ) > 0.9f ? Vector3.Forward : Vector3.Up ).Normal;
		Vector3 across = Vector3.Cross( axis, side );
		float auraRadius = slot.Direction == Vector3.Up ? 13f : 3.5f;
		for ( int i = 0; i < count; i++ )
		{
			float angle = SampleRange( 0f, MathF.Tau );
			Vector3 radial = side * MathF.Cos( angle ) + across * MathF.Sin( angle );
			float sample = SampleRange( 0.10f, 0.90f );
			Vector3 start;
			float axial;
			switch ( slot.Phase )
			{
				case SpellVfxPhase.Aura:
					start = Vector3.Lerp( slot.From, slot.To, sample ) + radial * auraRadius;
					axial = SampleRange( -0.08f, 0.26f );
					break;
				case SpellVfxPhase.Zone:
					radial = new( MathF.Cos( angle ), MathF.Sin( angle ), 0f );
					start = slot.Origin + radial * (slot.Spell.ZoneRadiusUnits * MathF.Sqrt( sample )) + Vector3.Up * 3f;
					axis = Vector3.Up;
					axial = SampleRange( 0.65f, 1.6f );
					break;
				case SpellVfxPhase.Tether:
					start = ElementTetherPoint( in slot, sample ) + radial * 2f;
					axial = SampleRange( 0.00f, 0.55f );
					break;
				case SpellVfxPhase.Trail:
					float alongBlade = SampleRange( 0.28f, 1f );
					start = Vector3.Lerp( Vector3.Lerp( slot.PreviousFrom, slot.PreviousTo, alongBlade ),
						Vector3.Lerp( slot.From, slot.To, alongBlade ), sample );
					axial = SampleRange( 0.35f, 1.4f );
					break;
				case SpellVfxPhase.Flight:
				case SpellVfxPhase.Dash:
					start = Vector3.Lerp( slot.PreviousTo, slot.To, sample ) + radial * (slot.Phase == SpellVfxPhase.Dash ? 9f : 4f);
					axial = SampleRange( -2.0f, -0.45f );
					break;
				default:
					start = slot.To + radial * SampleRange( 0.5f, slot.Phase == SpellVfxPhase.Explosion ? 5.2f : 2.8f );
					axial = SampleRange( 0.14f, 0.85f );
					break;
			}
			Vector3 direction = (radial + axis * axial).Normal;
			EmitElementParticle( SpellElementId.Arcane, start, direction * SampleRange( layer.SpeedMin, layer.SpeedMax ),
				SampleRange( layer.LifetimeMin, layer.LifetimeMax ), SampleRange( layer.SizeMin, layer.SizeMax ),
				SampleRange( layer.DragMin, layer.DragMax ), -layer.GravityDown, aura ? 0.75f : 1f, !aura && i % 3 != 0 );
		}
	}
}
