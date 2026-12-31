using System;
using Sandbox;

namespace SpellVfx;

public readonly record struct SpellVfxHandle(
	SpellElementId Element,
	SpellVfxPhase Phase,
	int ElementalHandle,
	GameObject Source,
	GameObject Target )
{
	public bool IsValid => ElementalHandle > 0 || Source.IsValid();
}

public sealed partial class ClientVfxSystem
{
	/// <summary>
	/// Unified entry point for launching a supported SpellVfx preset.
	/// Preserves all existing element-specific methods for backwards compatibility.
	/// </summary>
	public SpellVfxHandle BeginSpell(
		SpellVfxDefinition spell,
		Vector3 origin,
		Vector3 direction,
		GameObject source = null,
		GameObject target = null,
		Vector3? localAnchorA = null,
		Vector3? localAnchorB = null,
		float radius = 16f,
		bool heavyImpact = false,
		bool humanoidHalo = true,
		Func<string, bool> isLayerEnabled = null )
	{
		if ( Application.IsHeadless || !_poolsInitialized || spell?.Layers is not { Count: > 0 } )
			return default;

		SpellVfxPhase phase = ResolvePrimaryPhase( spell, isLayerEnabled );

		if ( spell.Element is SpellElementId.Lightning or SpellElementId.Water or SpellElementId.Arcane or SpellElementId.Corruption )
		{
			int handle = BeginElementalVfx( spell, origin, direction, source, target, isLayerEnabled );
			return handle > 0 ? new SpellVfxHandle( spell.Element, phase, handle, source, target ) : default;
		}

		if ( spell.Element == SpellElementId.Fire )
		{
			switch ( phase )
			{
				case SpellVfxPhase.Flight:
					SpawnProjectile( SpellElementId.Fire, origin, direction, heavyImpact );
					return new SpellVfxHandle( SpellElementId.Fire, phase, 0, null, null );

				case SpellVfxPhase.Explosion:
					TriggerExplosionFromDefinition( spell, origin, isLayerEnabled );
					return new SpellVfxHandle( SpellElementId.Fire, phase, 0, null, null );

				case SpellVfxPhase.Contact:
					TriggerContactImpactFromDefinition( spell, origin, isLayerEnabled );
					return new SpellVfxHandle( SpellElementId.Fire, phase, 0, null, null );

				case SpellVfxPhase.Zone:
					TriggerGroundZoneFromDefinition( spell, origin, isLayerEnabled );
					return new SpellVfxHandle( SpellElementId.Fire, phase, 0, null, null );

				case SpellVfxPhase.Aura:
					if ( !source.IsValid() ) return default;
					bool auraOk = AttachFireAura( source, spell, localAnchorA ?? new Vector3( 0f, 0f, 6f ),
						localAnchorB ?? new Vector3( 0f, 0f, 64f ), radius,
						isLayerEnabled: isLayerEnabled, humanoidHalo: humanoidHalo );
					return auraOk ? new SpellVfxHandle( SpellElementId.Fire, phase, 0, source, null ) : default;

				case SpellVfxPhase.Dash:
					if ( !source.IsValid() ) return default;
					BeginFireDash( source, spell, localAnchorA ?? Vector3.Up * 36f, isLayerEnabled );
					return new SpellVfxHandle( SpellElementId.Fire, phase, 0, source, null );

				case SpellVfxPhase.Trail:
					if ( !source.IsValid() ) return default;
					BeginFireTrail( source, spell, localAnchorA ?? Vector3.Zero, localAnchorB ?? Vector3.Up * 44f,
						isLayerEnabled: isLayerEnabled );
					return new SpellVfxHandle( SpellElementId.Fire, phase, 0, source, null );

				case SpellVfxPhase.Tether:
					if ( !source.IsValid() || !target.IsValid() || source == target ) return default;
					bool tetherOk = AttachFireTether( source, localAnchorA ?? Vector3.Up * 44f,
						target, localAnchorB ?? Vector3.Up * 44f, spell, isLayerEnabled );
					return tetherOk ? new SpellVfxHandle( SpellElementId.Fire, phase, 0, source, target ) : default;
			}
		}

		return default;
	}

	/// <summary>Stops a persistent spell started via <see cref="BeginSpell"/>.</summary>
	public void EndSpell( in SpellVfxHandle handle )
	{
		if ( !handle.IsValid ) return;

		if ( handle.ElementalHandle > 0 )
		{
			EndElementalVfx( handle.ElementalHandle );
			return;
		}

		if ( handle.Element != SpellElementId.Fire ) return;

		switch ( handle.Phase )
		{
			case SpellVfxPhase.Aura:
				if ( handle.Source.IsValid() ) DetachFireAura( handle.Source );
				break;
			case SpellVfxPhase.Dash:
				if ( handle.Source.IsValid() ) EndFireDash( handle.Source );
				break;
			case SpellVfxPhase.Trail:
				if ( handle.Source.IsValid() ) EndFireTrail( handle.Source );
				break;
			case SpellVfxPhase.Tether:
				if ( handle.Source.IsValid() && handle.Target.IsValid() )
					DetachFireTether( handle.Source, handle.Target );
				break;
		}
	}

	private static SpellVfxPhase ResolvePrimaryPhase( SpellVfxDefinition spell, Func<string, bool> isLayerEnabled )
	{
		SpellVfxPhase phase = SpellVfxPhase.Explosion;
		bool first = true;
		int count = Math.Min( 64, spell.Layers.Count );
		for ( int i = 0; i < count; i++ )
		{
			SpellVfxLayerDef layer = spell.Layers[i];
			if ( layer is null || !layer.Enabled || (isLayerEnabled is not null && !isLayerEnabled( layer.Id )) )
				continue;
			if ( first || layer.Phase == SpellVfxPhase.Flight )
				phase = layer.Phase;
			first = false;
		}
		return phase;
	}
}
