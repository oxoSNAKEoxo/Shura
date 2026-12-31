using System;
using Sandbox;
using Sandbox.Rendering;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	private readonly Vertex[] _elementEnergyVertices = new Vertex[32_768];
	private readonly Vertex[] _elementMistVertices = new Vertex[3_456];
	private readonly Vertex[] _elementMistFrontVertices = new Vertex[3_456];
	private readonly Vertex[] _waterBodyVertices = new Vertex[16_384];
	private Material _lightningEnergyMaterial;
	private Material _lightningMistMaterial;
	private Material _waterBodyMaterial;
	private Material _waterDetailMaterial;
	private int _elementMistCount;
	private int _elementMistFrontCount;
	private int _waterBodyCount;
	private int _waterDetailCount;

	private enum WaterSurfaceTexture { Film, Foam, Splash }

	private void PreloadElementalMaterials()
	{
		if ( !Manifest.IsPreloaded ) Manifest.Preload();
		_lightningEnergyMaterial = Manifest.LightningEnergyMaterial;
		_lightningMistMaterial = Manifest.LightningMistMaterial;
		_waterBodyMaterial = Manifest.WaterBodyMaterial;
		_waterDetailMaterial = Manifest.WaterDetailMaterial;
		PreloadWaterVolume();
		PreloadWaterAuraSurface();
		PreloadArcane();
		PreloadCorruption();
		PreloadAlteration();
		PreloadLightningTrail();
		PreloadWaterTrail();
	}

	private void DrawElementalVfx()
	{
		GetDrawCamera( out Vector3 camera, out _, out Vector3 forward );
		int count = 0;
		_elementMistCount = 0;
		_elementMistFrontCount = 0;
		for ( int a = 0; a < _activeElementalCount; a++ )
		{
			ref readonly ElementalSlot slot = ref _elementalSlots[_activeElementalIndices[a]];
			if ( slot.Spell?.Element != SpellElementId.Lightning || slot.Phase != SpellVfxPhase.Zone
				|| slot.Tier >= SpellVfxDistanceTier.FarSilhouette ) continue;
			DrawLightning( in slot, camera, forward, ref count );
		}
		// In-cloud discharges are blended between the rear and front banks of mist.
		DrawElementBatch( _elementMistVertices, _elementMistCount, _lightningMistMaterial );
		DrawElementBatch( _elementEnergyVertices, count, _lightningEnergyMaterial );
		DrawElementBatch( _elementMistFrontVertices, _elementMistFrontCount, _lightningMistMaterial );

		count = 0;
		_elementMistCount = 0;
		for ( int a = 0; a < _activeElementalCount; a++ )
		{
			ref readonly ElementalSlot slot = ref _elementalSlots[_activeElementalIndices[a]];
			if ( slot.Spell?.Element != SpellElementId.Lightning || slot.Tier == SpellVfxDistanceTier.Culled ) continue;
			if ( slot.Phase == SpellVfxPhase.Zone && slot.Tier < SpellVfxDistanceTier.FarSilhouette ) continue;
			DrawLightning( in slot, camera, forward, ref count );
		}
		AppendElementParticles( SpellElementId.Lightning, camera, forward, ref count );
		if ( _warmupFramesRemaining > 0 )
		{
			Vector3 sample = camera + forward * 120f;
			AppendElementBillboard( sample, 3f, 0.02f, 0.8f, camera, forward, ref count );
			AppendElementMist( sample, 6f, 5f, 0.02f, 1f, 0f, camera, forward );
		}
		DrawElementBatch( _elementMistVertices, _elementMistCount, _lightningMistMaterial );
		DrawElementBatch( _elementEnergyVertices, count, _lightningEnergyMaterial );
		DrawLightningTrailRibbons();

		_waterBodyCount = 0;
		_waterDetailCount = 0;
		for ( int a = 0; a < _activeElementalCount; a++ )
		{
			ref readonly ElementalSlot slot = ref _elementalSlots[_activeElementalIndices[a]];
			if ( slot.Spell?.Element != SpellElementId.Water || slot.Tier == SpellVfxDistanceTier.Culled ) continue;
			DrawWater( in slot, camera, forward );
		}
		AppendElementParticles( SpellElementId.Water, camera, forward, ref _waterDetailCount );
		if ( _warmupFramesRemaining > 0 )
		{
			Vector3 sample = camera + forward * 120f;
			AppendWaterBand( sample - Vector3.Up, sample + Vector3.Up, 1f, 0.02f, camera, forward );
			AppendElementBillboard( sample, 3f, 0.02f, 0f, camera, forward, ref _waterDetailCount );
		}
		if ( _waterBodyCount > 0 && _waterBodyMaterial is not null )
			SubmitVertices( _waterBodyVertices, _waterBodyCount, _waterBodyMaterial );
		if ( _waterDetailCount > 0 && _waterDetailMaterial is not null )
			SubmitVertices( _elementEnergyVertices, _waterDetailCount, _waterDetailMaterial );
		DrawWaterTrailRibbons();
		DrawElementalRibbons( SpellElementId.Arcane, _arcaneRibbonMaterial, camera, forward );
		DrawElementalRibbons( SpellElementId.Corruption, _corruptionRibbonMaterial, camera, forward );
		DrawCorruptionSplashes( camera, forward );

		count = 0;
		AppendElementParticles( SpellElementId.Arcane, camera, forward, ref count );
		if ( _warmupFramesRemaining > 0 )
			AppendElementBillboard( camera + forward * 120f, 3f, 0.02f, 0.65f, camera, forward, ref count );
		DrawElementBatch( _elementEnergyVertices, count, _arcaneGlintMaterial );

		count = 0;
		AppendElementParticles( SpellElementId.Corruption, camera, forward, ref count );
		if ( _warmupFramesRemaining > 0 )
			AppendElementBillboard( camera + forward * 120f, 3f, 0.02f, 0f, camera, forward, ref count );
		DrawElementBatch( _elementEnergyVertices, count, _corruptionFlakeMaterial );
		DrawAlteration( camera, forward );
	}

	private void DrawElementBatch( Vertex[] vertices, int count, Material material )
	{
		if ( count > 0 && material is not null )
			SubmitVertices( vertices, count, material );
	}

	private void AppendElementParticles( SpellElementId element, Vector3 camera, Vector3 forward, ref int count )
	{
		for ( int i = 0; i < _elementalParticleCount; i++ )
		{
			ref readonly ElementalParticle p = ref _elementalParticles[i];
			if ( p.Element != element ) continue;
			float age = p.Age / p.Lifetime;
			float alpha = p.Alpha * Math.Clamp( age * 10f, 0f, 1f ) * Math.Clamp( (1f - age) * 2.8f, 0f, 1f );
			if ( p.Streak )
			{
				Vector3 tail = p.Position - p.Velocity.Normal * p.Size * Blend( 5.2f, 1.8f, age );
				AppendElementStrip( tail, p.Position, p.Size, alpha, 0.95f, camera, forward, ref count );
			}
			else
			{
				AppendElementBillboard( p.Position, p.Size * Blend( 1f, 0.52f, age ), alpha, 0.65f, camera, forward,
					ref count, frame: element is SpellElementId.Water or SpellElementId.Corruption ? 12f : 0f );
			}
		}
	}

	private void AppendElementStrip( Vector3 a, Vector3 b, float width, float alpha, float heat,
		Vector3 camera, Vector3 forward, ref int count )
	{
		if ( count + 6 > _elementEnergyVertices.Length || alpha <= 0f || width <= 0f ) return;
		Vector3 tangent = b - a;
		if ( tangent.LengthSquared < 0.0001f ) return;
		Vector3 side = Vector3.Cross( (camera - (a + b) * 0.5f).Normal, tangent.Normal ).Normal;
		if ( side.LengthSquared < 0.01f )
		{
			side = Vector3.Cross( Vector3.Up, tangent.Normal ).Normal;
			if ( side.LengthSquared < 0.01f ) side = Vector3.Right;
		}
		side *= width * 0.50f;
		AppendElementMembrane( a - side, a + side, b - side, b + side, alpha, heat, camera, forward, ref count );
	}

	private void AppendElementMembrane( Vector3 a, Vector3 b, Vector3 c, Vector3 d, float alpha, float heat,
		Vector3 camera, Vector3 forward, ref int count )
		=> AppendElementMembraneTo( _elementEnergyVertices, ref count, a, b, c, d, alpha, heat, 0.5f, 0.5f, camera, forward );

	private static void AppendElementMembraneTo( Vertex[] buffer, ref int count, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
		float alpha, float heat, float uvA, float uvB, Vector3 camera, Vector3 forward,
		float? endAlpha = null, float? endHeat = null, float frame = 0f )
	{
		if ( count + 6 > buffer.Length || (alpha <= 0f && endAlpha.GetValueOrDefault() <= 0f) ) return;
		float depthA = Vector3.Dot( (a + b) * 0.5f - camera, forward );
		float depthB = Vector3.Dot( (c + d) * 0.5f - camera, forward );
		if ( MathF.Max( depthA, depthB ) <= 1f ) return;
		Vector4 channelA = new( 1f, heat, (b - a).Length / MathF.Max( 1f, depthA ), depthA );
		Vector4 channelB = new( 1f, endHeat ?? heat, (d - c).Length / MathF.Max( 1f, depthB ), depthB );
		Vertex first = new( a ) { TexCoord0 = new Vector4( 0f, uvA, alpha, frame ), TexCoord1 = channelA };
		Vertex second = new( b ) { TexCoord0 = new Vector4( 1f, uvA, alpha, frame ), TexCoord1 = channelA };
		Vertex third = new( c ) { TexCoord0 = new Vector4( 0f, uvB, endAlpha ?? alpha, frame ), TexCoord1 = channelB };
		Vertex fourth = new( d ) { TexCoord0 = new Vector4( 1f, uvB, endAlpha ?? alpha, frame ), TexCoord1 = channelB };
		buffer[count++] = first;
		buffer[count++] = second;
		buffer[count++] = third;
		buffer[count++] = third;
		buffer[count++] = second;
		buffer[count++] = fourth;
	}

	private void AppendWaterBand( Vector3 a, Vector3 b, float width, float alpha, Vector3 camera, Vector3 forward,
		WaterSurfaceTexture texture = WaterSurfaceTexture.Film, float uvA = 0.12f, float uvB = 0.88f )
	{
		Vector3 axis = (b - a).Normal;
		if ( axis.LengthSquared < 0.001f || width <= 0f || alpha <= 0f ) return;
		Vector3 side = Vector3.Cross( (camera - (a + b) * 0.5f).Normal, axis ).Normal;
		if ( side.LengthSquared < 0.01f ) side = Vector3.Cross( forward, Vector3.Up ).Normal;
		side *= width * 0.5f;
		AppendWaterSheet( a - side, a + side, b - side, b + side, alpha, camera, forward, uvA, uvB, texture );
	}

	private void AppendWaterSheet( Vector3 a, Vector3 b, Vector3 c, Vector3 d, float alpha, Vector3 camera, Vector3 forward,
		float uvA, float uvB, WaterSurfaceTexture texture = WaterSurfaceTexture.Film, float? endAlpha = null )
	{
		bool foam = texture == WaterSurfaceTexture.Foam;
		ref int count = ref (foam ? ref _waterDetailCount : ref _waterBodyCount);
		AppendElementMembraneTo( foam ? _elementEnergyVertices : _waterBodyVertices, ref count, a, b, c, d,
			alpha, 0f, uvA, uvB, camera, forward, endAlpha, frame: (float)texture );
	}

	private static float WaterFlowUv( float distance, float time )
		=> 0.5f + 0.39f * MathF.Sin( distance * 0.052f - time * 3.8f );

	private void AppendElementBillboard( Vector3 pos, float size, float alpha, float heat,
		Vector3 camera, Vector3 forward, ref int count, float frame = 12f )
		=> AppendElementOctagon( _elementEnergyVertices, ref count, pos, size, size, alpha, heat, frame, camera, forward );

	private void AppendElementMist( Vector3 pos, float width, float height, float alpha, float intensity, float frame,
		Vector3 camera, Vector3 forward, bool front = false )
	{
		ref int count = ref (front ? ref _elementMistFrontCount : ref _elementMistCount);
		AppendElementOctagon( front ? _elementMistFrontVertices : _elementMistVertices, ref count, pos,
			width, height, alpha, 0f, frame, camera, forward, intensity: intensity );
	}

	private static void AppendElementOctagon( Vertex[] buffer, ref int count, Vector3 pos,
		float width, float height, float alpha, float heat, float frame, Vector3 camera, Vector3 forward,
		float rotation = 0f, float intensity = 1f )
	{
		float depth = Vector3.Dot( pos - camera, forward );
		if ( count + OctagonVerticesPerParticle > buffer.Length || alpha <= 0f || depth <= 1f ) return;
		Vector3 toCamera = (camera - pos).Normal;
		Vector3 right = Vector3.Cross( Vector3.Up, toCamera ).Normal;
		if ( right.LengthSquared < 0.01f ) right = Vector3.Right;
		Vector3 up = Vector3.Cross( toCamera, right ).Normal;
		if ( rotation != 0f )
		{
			var (sin, cos) = MathF.SinCos( rotation );
			Vector3 rotatedRight = right * cos + up * sin;
			up = up * cos - right * sin;
			right = rotatedRight;
		}
		up *= height * 0.5f;
		right *= width * 0.5f;
		Vector4 channels = new( intensity, heat, MathF.Max( width, height ) / depth, depth );
		Vertex first = MakeElementOctagonVertex( 0, pos, right, up, alpha, frame, channels );
		for ( int i = 1; i < 7; i++ )
		{
			buffer[count++] = first;
			buffer[count++] = MakeElementOctagonVertex( i, pos, right, up, alpha, frame, channels );
			buffer[count++] = MakeElementOctagonVertex( i + 1, pos, right, up, alpha, frame, channels );
		}
	}

	private static Vertex MakeElementOctagonVertex( int i, Vector3 pos, Vector3 right, Vector3 up,
		float alpha, float frame, Vector4 channels )
		=> new( pos + right * OctagonOffsets[i].x + up * OctagonOffsets[i].y )
		{
			TexCoord0 = new( OctagonUvs[i].x, OctagonUvs[i].y, alpha, frame ),
			TexCoord1 = channels
		};
}
