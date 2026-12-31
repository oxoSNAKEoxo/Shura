// Arcane aura and contact wave. Translucent surface with no depth writes or scene capture.
// The pooled renderer supplies phase in tint G (R marks a runtime draw) and fade in tint A.
// Soft contours and UV filtering hold the shape of the veil; contrast is applied inside the pattern.
// The forward surface uses scene specular and a reflected highlight strip without scene capture.
import sbox.surface.v1;

[Features( FeatureSet.None ), Translucent, Blend( BlendMode.Alpha ), TwoSided]
public struct SpellVfxArcanePearl : ISurface
{
	[Group( "Pearl" ), Range( 0, 1 )] float PatchFade = 1;
	[Group( "Pearl" ), Range( 0, 1 )] float Opacity = 0.62;

	static float SharpenPattern( float signal )
	{
		// Keep the black, white and midpoint levels of the original mask.
		return signal + 0.90 * signal * (1.0 - signal) * (2.0 * signal - 1.0);
	}

	public void Evaluate( SurfaceInput i, inout SurfaceOutput o )
	{
		float phase = i.VertexTint.r < 0.75 ? i.VertexTint.g : frac( i.Time * 0.125 );
		float time = phase * 6.2831853;
		float2 uv = i.Uv;
		float foldPhase = uv.x * 8.0 + uv.y * 10.0 - time * 2.0;
		float fold = sin( foldPhase );
		float crossingPhase = uv.y * 15.0 - uv.x * 6.0 + time + fold * 0.9;
		float crossing = sin( crossingPhase );
		float center = fold * 0.22 + crossing * 0.09;
		float2 uvStep = abs( i.UvDdx ) + abs( i.UvDdy );
		float filament = 1.0 - smoothstep( 0.015, 0.18 + min( uvStep.x, 0.12 ), abs( uv.x - 0.5 - center ) );
		float folds = smoothstep( 0.32, 0.96, fold * 0.56 + crossing * 0.44 );

		float3 normal = normalize( i.Normal );
		float facing = saturate( abs( dot( normal, i.View ) ) );
		float rim = pow( 1.0 - facing, 1.7 );
		float interference = 0.5 + 0.5 * sin( facing * 10.0 + fold * 1.8 + crossing );
		float3 pearl = lerp( float3( 0.78, 0.85, 0.91 ), float3( 0.94, 0.87, 0.81 ), interference );
		pearl = lerp( pearl, float3( 0.94, 0.95, 0.96 ), filament * 0.7 );

		float2 edge = smoothstep( 0.0, float2( 0.24, 0.19 ), min( uv, 1.0 - uv ) );
		float patch = lerp( 1.0, edge.x * edge.y, PatchFade );
		float apparentFade = 1.0 - smoothstep( 0.16, 0.42, min( uvStep.x, uvStep.y ) );
		float nearFade = smoothstep( 9.0, 32.0, i.ViewDistance );
		float light = rim * 0.20 + filament * 0.47 + folds * 0.22;

		// Bend only the shading normal so the reflection slides across a fold under orbit.
		float normalFade = 1.0 - smoothstep( 0.05, 0.21, max( uvStep.x, uvStep.y ) );
		float3 glossyNormal = normalize( normal + normalFade *
			(i.TangentU * (0.29 * cos( foldPhase ) - 0.14 * cos( crossingPhase )) + i.TangentV * (0.42 * cos( crossingPhase ))) );
		float3 reflection = reflect( -i.View, glossyNormal );

		// A narrow overhead highlight gives the transparent film a readable reflection in dim scenes too.
		float stripDistance = abs( reflection.z - 0.51 - reflection.y * 0.16 );
		float strip = 1.0 - smoothstep( 0.045, 0.16, stripDistance );
		float stripLength = smoothstep( 0.10, 0.60, dot( reflection, float3( -0.67, -0.66, 0.34 ) ) );
		float reflectedLight = strip * stripLength * (0.23 + 0.77 * filament);

		o.Normal = glossyNormal;
		o.Roughness = lerp( 0.22, 0.085, filament );
		o.SpecularScale = 1.2 + 5.0 * filament;
		o.DiffuseScale = 0;
		o.ScreenReflections = false;
		o.Albedo = 0;
		o.Emission = pearl * (0.38 + rim * 0.42 + SharpenPattern( filament ) * 0.84 + SharpenPattern( folds ) * 0.42)
			+ float3( 0.91, 0.96, 1.0 ) * (reflectedLight * 6.0);
		o.Opacity = saturate( (0.06 + light) * patch * Opacity * i.VertexTint.a * nearFade * apparentFade );
	}
}
