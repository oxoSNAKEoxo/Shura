namespace Shura;

internal sealed record TechniqueApplication( string Name, TechniqueId[] Techniques );
internal sealed record TechniqueLoadoutPreset( string Name, string Folder, string Description, TechniqueId[] Techniques );

internal static class TechniqueCatalog
{
	[SkipHotload]
	internal static readonly TechniqueLoadoutPreset[] BuildPresets =
	[
		new( "Fire", "fire", "Fireball, Ember Strike, Explosive Seal, Dragon Breath, Fire Wall", [
			TechniqueId.Fireball, TechniqueId.EmberStrike, TechniqueId.ExplosiveSeal, TechniqueId.DragonBreath, TechniqueId.FireWall
		] ),
		new( "Lightning", "lightning", "Lightning Bolt, Spark Guard, Lightning Thrust, Lightning Sweep, Lightning Wall", [
			TechniqueId.LightningBolt, TechniqueId.LightningGuard, TechniqueId.LightningThrust, TechniqueId.LightningSweep, TechniqueId.LightningWall
		] ),
		new( "Water", "water", "Water Jet, Water Veil, Water Prison, Tidal Surge, Water Wall", [
			TechniqueId.WaterJet, TechniqueId.WaterVeil, TechniqueId.WaterPrison, TechniqueId.WaterSurge, TechniqueId.WaterWall
		] )
	];

	[SkipHotload]

	internal static readonly TechniqueApplication[] ApplicationGroups =
		BuildPresets.Select( preset => new TechniqueApplication( preset.Name, preset.Techniques ) )
			.Append( new TechniqueApplication( "Legacy Techniques",
				System.Enum.GetValues<TechniqueId>().Except( BuildPresets.SelectMany( preset => preset.Techniques ) ).ToArray() ) )
			.ToArray();

	[SkipHotload]

	private static readonly IReadOnlyDictionary<TechniqueId, TechniqueDefinition> Definitions =
		new Dictionary<TechniqueId, TechniqueDefinition>
		{
			[TechniqueId.Explosion] = TechniqueDefinitions.Explosion,
			[TechniqueId.GroundZone] = TechniqueDefinitions.GroundZone,
			[TechniqueId.Wave] = TechniqueDefinitions.Wave,
			[TechniqueId.Ray] = TechniqueDefinitions.Ray,
			[TechniqueId.Projectile] = TechniqueDefinitions.Projectile,
			[TechniqueId.Lob] = TechniqueDefinitions.Lob,
			[TechniqueId.Frontal] = TechniqueDefinitions.Frontal,
			[TechniqueId.Sweep] = TechniqueDefinitions.Sweep,
			[TechniqueId.Combo] = TechniqueDefinitions.Combo,
			[TechniqueId.Jump] = TechniqueDefinitions.Jump,
			[TechniqueId.Dash] = TechniqueDefinitions.Dash,
			[TechniqueId.Speed] = TechniqueDefinitions.Speed,
			[TechniqueId.Guard] = TechniqueDefinitions.Guard,
			[TechniqueId.Parry] = TechniqueDefinitions.Parry,
			[TechniqueId.Shield] = TechniqueDefinitions.Shield,
			[TechniqueId.Force] = TechniqueDefinitions.Force,
			[TechniqueId.Snare] = TechniqueDefinitions.Snare,
			[TechniqueId.Interrupt] = TechniqueDefinitions.Interrupt,
			[TechniqueId.Heal] = TechniqueDefinitions.Heal,
			[TechniqueId.Resistance] = TechniqueDefinitions.Resistance,
			[TechniqueId.Cleanse] = TechniqueDefinitions.Cleanse,
			[TechniqueId.Wall] = TechniqueDefinitions.Wall,
			[TechniqueId.Trap] = TechniqueDefinitions.Trap,
			[TechniqueId.Emitter] = TechniqueDefinitions.Emitter,
			[TechniqueId.PushExplosion] = TechniqueDefinitions.PushExplosion,
			[TechniqueId.DamagingPushExplosion] = TechniqueDefinitions.DamagingPushExplosion,
			[TechniqueId.Decoy] = TechniqueDefinitions.Decoy,
			[TechniqueId.Substitution] = TechniqueDefinitions.Substitution,
			[TechniqueId.Fireball] = TechniqueDefinitions.Fireball,
			[TechniqueId.Disguise] = TechniqueDefinitions.Disguise,
			[TechniqueId.WallRun] = TechniqueDefinitions.WallRun,
			[TechniqueId.QuickThrow] = TechniqueDefinitions.QuickThrow,
			[TechniqueId.Tripwire] = TechniqueDefinitions.Tripwire,
			[TechniqueId.ExplosiveSeal] = TechniqueDefinitions.ExplosiveSeal,
			[TechniqueId.Mist] = TechniqueDefinitions.Mist,
			[TechniqueId.WindGust] = TechniqueDefinitions.WindGust,
			[TechniqueId.LowSweep] = TechniqueDefinitions.LowSweep,
			[TechniqueId.WaterPrison] = TechniqueDefinitions.WaterPrison,
			[TechniqueId.SoundWave] = TechniqueDefinitions.SoundWave,
			[TechniqueId.ChannelHeal] = TechniqueDefinitions.ChannelHeal,
			[TechniqueId.Puppet] = TechniqueDefinitions.Puppet,
			[TechniqueId.ChargedThrust] = TechniqueDefinitions.ChargedThrust,
			[TechniqueId.RecallMark] = TechniqueDefinitions.RecallMark,
			[TechniqueId.GroundBind] = TechniqueDefinitions.GroundBind,
			[TechniqueId.ReactiveDefense] = TechniqueDefinitions.ReactiveDefense,
			[TechniqueId.Swarm] = TechniqueDefinitions.Swarm,
			[TechniqueId.Swap] = TechniqueDefinitions.Swap,
			[TechniqueId.Deflect] = TechniqueDefinitions.Deflect,
			[TechniqueId.LightningBolt] = TechniqueDefinitions.LightningBolt,
			[TechniqueId.WaterJet] = TechniqueDefinitions.WaterJet,
			[TechniqueId.EmberStrike] = TechniqueDefinitions.EmberStrike,
			[TechniqueId.DragonBreath] = TechniqueDefinitions.DragonBreath,
			[TechniqueId.FireWall] = TechniqueDefinitions.FireWall,
			[TechniqueId.LightningGuard] = TechniqueDefinitions.LightningGuard,
			[TechniqueId.LightningThrust] = TechniqueDefinitions.LightningThrust,
			[TechniqueId.LightningSweep] = TechniqueDefinitions.LightningSweep,
			[TechniqueId.LightningWall] = TechniqueDefinitions.LightningWall,
			[TechniqueId.WaterVeil] = TechniqueDefinitions.WaterVeil,
			[TechniqueId.WaterSurge] = TechniqueDefinitions.WaterSurge,
			[TechniqueId.WaterWall] = TechniqueDefinitions.WaterWall,
		};

	internal static TechniqueDefinition Get( TechniqueId id ) => Definitions[id];

	internal static string VisualPrefab( TechniqueId id ) => Definitions.GetValueOrDefault( id )?.VisualPrefab;

	internal static TechniqueId? FindByVisualPrefab( string path )
	{
		if ( string.IsNullOrEmpty( path ) )
			return null;
		foreach ( var (id, definition) in Definitions )
			if ( string.Equals( definition.VisualPrefab, path, System.StringComparison.OrdinalIgnoreCase ) )
				return id;
		return null;
	}

	internal static TechniqueDefinition Find( int id ) =>
		Definitions.TryGetValue( (TechniqueId)id, out var definition ) ? definition : null;

	internal static int FindPresetIndexForBuild( int[] slots )
	{
		if ( slots is null || slots.Length == 0 )
			return 0;

		for ( var i = 0; i < BuildPresets.Length; i++ )
		{
			var preset = BuildPresets[i].Techniques;
			var matched = 0;
			for ( var s = 0; s < slots.Length; s++ )
			{
				if ( slots[s] == TechniqueLoadout.EmptySlot )
					continue;
				if ( System.Array.IndexOf( preset, (TechniqueId)slots[s] ) >= 0 )
					matched++;
			}
			if ( matched > 0 )
				return i;
		}
		return 0;
	}

	internal static string ElementKeyForTechnique( int techniqueId )
	{
		var id = (TechniqueId)techniqueId;
		for ( var i = 0; i < BuildPresets.Length; i++ )
		{
			if ( System.Array.IndexOf( BuildPresets[i].Techniques, id ) >= 0 )
				return BuildPresets[i].Folder;
		}
		return "neutral";
	}

	internal static string ElementEmblemPath( string folder ) => folder switch
	{
		"fire" => "ui/emblem-fire.png",
		"lightning" => "ui/emblem-lightning.png",
		"water" => "ui/emblem-water.png",
		_ => null
	};
}
