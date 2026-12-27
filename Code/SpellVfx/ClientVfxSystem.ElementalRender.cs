using System;
using Sandbox;
using Sandbox.Rendering;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	private readonly Vertex[] _elementEnergyVertices = new Vertex[32_768];
	private readonly Vertex[] _elementMistVertices = new Vertex[3_456];
	private readonly Vertex[] _waterBodyVertices = new Vertex[16_384];
	private Material _lightningEnergyMaterial;
	private Material _lightningMistMaterial;
	private Material _waterBodyMaterial;
	private Material _waterDetailMaterial;
	private int _elementMistCount;
	private int _waterBodyCount;

	private void PreloadElementalMaterials()
	{
		_lightningEnergyMaterial = Material.Load( "spell_vfx/materials/m_spell_lightning_energy.vmat" );
		_lightningMistMaterial = Material.Load( "spell_vfx/materials/m_spell_lightning_mist.vmat" );
		_waterBodyMaterial = Material.Load( "spell_vfx/materials/m_spell_water_body.vmat" );
		_waterDetailMaterial = Material.Load( "spell_vfx/materials/m_spell_water_detail.vmat" );
		PreloadWaterVolume();
	}

	private void DrawElementalVfx()
	{
		Vector3 camera = Graphics.CameraPosition;
		Vector3 forward = Graphics.CameraRotation.Forward;
		int count = 0;
		_elementMistCount = 0;
		for ( int i = 0; i < _elementalSlots.Length; i++ )
		{
			ref readonly ElementalSlot slot = ref _elementalSlots[i];
			if ( slot.Spell?.Element != SpellElementId.Lightning || slot.Tier == SpellVfxDistanceTier.Culled ) continue;
			DrawLightning( in slot, camera, forward, ref count );
		}
		AppendElementParticles( SpellElementId.Lightning, camera, forward, ref count );
		if ( _warmupFramesRemaining > 0 )
		{
			Vector3 sample = camera + forward * 120f;
			AppendElementBillboard( sample, 3f, 0.02f, 0.8f, camera, forward, ref count );
			AppendElementMist( sample, 6f, 5f, 0.02f, 1f, 0f, camera, forward );
		}
		if ( _elementMistCount > 0 && _lightningMistMaterial is not null )
			Graphics.Draw( _elementMistVertices.AsSpan( 0, _elementMistCount ), _elementMistCount, _lightningMistMaterial, null, Graphics.PrimitiveType.Triangles );
		if ( count > 0 && _lightningEnergyMaterial is not null )
			Graphics.Draw( _elementEnergyVertices.AsSpan( 0, count ), count, _lightningEnergyMaterial, null, Graphics.PrimitiveType.Triangles );

		count = 0;
		_waterBodyCount = 0;
		for ( int i = 0; i < _elementalSlots.Length; i++ )
		{
			ref readonly ElementalSlot slot = ref _elementalSlots[i];
			if ( slot.Spell?.Element != SpellElementId.Water || slot.Tier == SpellVfxDistanceTier.Culled ) continue;
			DrawWater( in slot, camera, forward, ref count );
		}
		AppendElementParticles( SpellElementId.Water, camera, forward, ref count );
		if ( _warmupFramesRemaining > 0 )
		{
			Vector3 sample = camera + forward * 120f;
			AppendWaterBand( sample - Vector3.Up, sample + Vector3.Up, 1f, 0.02f, camera, forward );
			AppendElementBillboard( sample, 3f, 0.02f, 0f, camera, forward, ref count );
		}
		if ( _waterBodyCount > 0 && _waterBodyMaterial is not null )
			Graphics.Draw( _waterBodyVertices.AsSpan( 0, _waterBodyCount ), _waterBodyCount, _waterBodyMaterial, null, Graphics.PrimitiveType.Triangles );
		if ( count > 0 && _waterDetailMaterial is not null )
			Graphics.Draw( _elementEnergyVertices.AsSpan( 0, count ), count, _waterDetailMaterial, null, Graphics.PrimitiveType.Triangles );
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
					ref count, frame: element == SpellElementId.Water ? 12f : 0f );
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
		float? endAlpha = null, float? endHeat = null )
	{
		if ( count + 6 > buffer.Length || alpha <= 0f ) return;
		float depthA = Vector3.Dot( (a + b) * 0.5f - camera, forward );
		float depthB = Vector3.Dot( (c + d) * 0.5f - camera, forward );
		if ( MathF.Max( depthA, depthB ) <= 1f ) return;
		Vector4 channelA = new( 1f, heat, (b - a).Length / MathF.Max( 1f, depthA ), depthA );
		Vector4 channelB = new( 1f, endHeat ?? heat, (d - c).Length / MathF.Max( 1f, depthB ), depthB );
		Vertex first = new( a ) { TexCoord0 = new Vector4( 0f, uvA, alpha, 0f ), TexCoord1 = channelA };
		Vertex second = new( b ) { TexCoord0 = new Vector4( 1f, uvA, alpha, 0f ), TexCoord1 = channelA };
		Vertex third = new( c ) { TexCoord0 = new Vector4( 0f, uvB, endAlpha ?? alpha, 0f ), TexCoord1 = channelB };
		Vertex fourth = new( d ) { TexCoord0 = new Vector4( 1f, uvB, endAlpha ?? alpha, 0f ), TexCoord1 = channelB };
		buffer[count++] = first;
		buffer[count++] = second;
		buffer[count++] = third;
		buffer[count++] = third;
		buffer[count++] = second;
		buffer[count++] = fourth;
	}

	private void AppendWaterBand( Vector3 a, Vector3 b, float width, float alpha, Vector3 camera, Vector3 forward )
	{
		Vector3 axis = (b - a).Normal;
		if ( axis.LengthSquared < 0.001f || width <= 0f || alpha <= 0f ) return;
		Vector3 side = Vector3.Cross( (camera - (a + b) * 0.5f).Normal, axis ).Normal;
		if ( side.LengthSquared < 0.01f ) side = Vector3.Cross( forward, Vector3.Up ).Normal;
		side *= width * 0.5f;
		AppendWaterSheet( a - side, a + side, b - side, b + side, alpha, camera, forward );
	}

	private void AppendWaterSheet( Vector3 a, Vector3 b, Vector3 c, Vector3 d, float alpha, Vector3 camera, Vector3 forward )
	{
		float phaseA = Vector3.Dot( (a + b) * 0.5f, new Vector3( 0.027f, 0.038f, 0.021f ) ) - _fireVfxSimTime * 2.4f;
		float phaseB = Vector3.Dot( (c + d) * 0.5f, new Vector3( 0.027f, 0.038f, 0.021f ) ) - _fireVfxSimTime * 2.4f;
		AppendElementMembraneTo( _waterBodyVertices, ref _waterBodyCount, a, b, c, d,
			alpha, 0f, 0.5f + MathF.Sin( phaseA ) * 0.39f, 0.5f + MathF.Sin( phaseB ) * 0.39f, camera, forward );
	}

	private void AppendWaterPuddle( Vector3 position, float radius, float phase, float alpha, Vector3 camera, Vector3 forward )
	{
		position += Vector3.Up * 2.8f;
		for ( int ring = 0; ring < 3; ring++ )
		{
			float age = (phase * 0.68f + ring / 3f) % 1f;
			float ringRadius = radius * Blend( 0.18f, 0.96f, age );
			float width = Blend( 2.8f, 1.1f, age );
			float fade = alpha * MathF.Sin( age * MathF.PI ) * 0.72f;
			Vector3 previous = position + Vector3.Forward * ringRadius;
			Vector3 previousRadial = Vector3.Forward;
			for ( int i = 1; i <= 23; i++ )
			{
				float angle = i * (MathF.Tau / 23f);
				Vector3 radial = new( MathF.Cos( angle ), MathF.Sin( angle ), 0f );
				Vector3 edge = position + radial * (ringRadius * (1f + 0.035f * MathF.Sin( angle * 3f + phase * 4f )));
				AppendWaterSheet( previous - previousRadial * width, previous + previousRadial * width,
					edge - radial * width, edge + radial * width, fade, camera, forward );
				previous = edge;
				previousRadial = radial;
			}
		}
	}

	private void AppendElementBillboard( Vector3 pos, float size, float alpha, float heat,
		Vector3 camera, Vector3 forward, ref int count, float frame = 12f )
		=> AppendElementOctagon( _elementEnergyVertices, ref count, pos, size, size, alpha, heat, frame, camera, forward );

	private void AppendElementMist( Vector3 pos, float width, float height, float alpha, float intensity, float frame,
		Vector3 camera, Vector3 forward )
		=> AppendElementOctagon( _elementMistVertices, ref _elementMistCount, pos, width, height, alpha,
			0f, frame, camera, forward, intensity: intensity );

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
