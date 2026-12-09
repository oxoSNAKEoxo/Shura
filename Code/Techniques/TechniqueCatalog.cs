namespace Shura;

internal sealed record TechniqueApplication( string Name, TechniqueId[] Techniques );
internal sealed record TechniqueLoadoutPreset( string Name, string Description, TechniqueId[] Techniques );

internal static class TechniqueCatalog
{
	[SkipHotload]
	internal static readonly TechniqueLoadoutPreset[] BuildPresets =
	[
		new( "Courte portée", "Ruée pour entrer au contact, parade et balayage pour y rester.", [
			TechniqueId.Projectile, TechniqueId.Frontal, TechniqueId.Dash,
			TechniqueId.Parry, TechniqueId.Sweep
		] ),
		new( "Longue portée", "Entrave à distance, renforcement et explosion pour recréer de l’espace.", [
			TechniqueId.Projectile, TechniqueId.Frontal, TechniqueId.Snare,
			TechniqueId.Resistance, TechniqueId.PushExplosion
		] )
	];

	[SkipHotload]

	internal static readonly TechniqueApplication[] ApplicationGroups =
	[
		new( "Zone d’effet", [
			TechniqueId.Explosion, TechniqueId.GroundZone, TechniqueId.Wave,
			TechniqueId.PushExplosion, TechniqueId.DamagingPushExplosion,
			TechniqueId.Mist, TechniqueId.WindGust, TechniqueId.SoundWave, TechniqueId.GroundBind, TechniqueId.Swarm
		] ),
		new( "Projectile", [TechniqueId.Projectile, TechniqueId.Fireball, TechniqueId.LightningBolt, TechniqueId.WaterJet,
			TechniqueId.Lob, TechniqueId.QuickThrow, TechniqueId.ExplosiveSeal] ),
		new( "Mêlée", [TechniqueId.Frontal, TechniqueId.Sweep, TechniqueId.Combo, TechniqueId.LowSweep, TechniqueId.WaterPrison, TechniqueId.ChargedThrust] ),
		new( "Sur soi", [
			TechniqueId.Jump, TechniqueId.Dash, TechniqueId.Speed,
			TechniqueId.Guard, TechniqueId.Parry, TechniqueId.Shield,
			TechniqueId.Heal, TechniqueId.Resistance, TechniqueId.Cleanse,
			TechniqueId.Substitution, TechniqueId.Disguise, TechniqueId.WallRun, TechniqueId.ChannelHeal, TechniqueId.ReactiveDefense, TechniqueId.Deflect
		] ),
		new( "Rayon ciblé", [TechniqueId.Ray, TechniqueId.Force, TechniqueId.Snare, TechniqueId.Interrupt, TechniqueId.Swap] ),
		new( "Placement dans le décor", [TechniqueId.Wall, TechniqueId.Trap, TechniqueId.Emitter, TechniqueId.Decoy, TechniqueId.Tripwire, TechniqueId.Puppet, TechniqueId.RecallMark] )
	];

	[SkipHotload]

	private static readonly IReadOnlyDictionary<TechniqueId, TechniqueDefinition> Definitions =
		new Dictionary<TechniqueId, TechniqueDefinition>
		{
			[TechniqueId.Explosion] = TechniqueDefinitions.Explosion,
			[TechniqueId.GroundZone] = TechniqueDefinitions.ZonePosee,
			[TechniqueId.Wave] = TechniqueDefinitions.Onde,
			[TechniqueId.Ray] = TechniqueDefinitions.TirInstantane,
			[TechniqueId.Projectile] = TechniqueDefinitions.ProjectileDirect,
			[TechniqueId.Lob] = TechniqueDefinitions.ProjectileEnCloche,
			[TechniqueId.Frontal] = TechniqueDefinitions.CoupFrontal,
			[TechniqueId.Sweep] = TechniqueDefinitions.Balayage,
			[TechniqueId.Combo] = TechniqueDefinitions.Enchainement,
			[TechniqueId.Jump] = TechniqueDefinitions.SautCharge,
			[TechniqueId.Dash] = TechniqueDefinitions.Ruee,
			[TechniqueId.Speed] = TechniqueDefinitions.BoostDeVitesse,
			[TechniqueId.Guard] = TechniqueDefinitions.Garde,
			[TechniqueId.Parry] = TechniqueDefinitions.Parade,
			[TechniqueId.Shield] = TechniqueDefinitions.ProtectionAbsorbante,
			[TechniqueId.Force] = TechniqueDefinitions.DeplacementForce,
			[TechniqueId.Snare] = TechniqueDefinitions.Entrave,
			[TechniqueId.Interrupt] = TechniqueDefinitions.Interruption,
			[TechniqueId.Heal] = TechniqueDefinitions.Soin,
			[TechniqueId.Resistance] = TechniqueDefinitions.Renforcement,
			[TechniqueId.Cleanse] = TechniqueDefinitions.Dissipation,
			[TechniqueId.Wall] = TechniqueDefinitions.ObstacleTemporaire,
			[TechniqueId.Trap] = TechniqueDefinitions.Piege,
			[TechniqueId.Emitter] = TechniqueDefinitions.ObjetActif,
			[TechniqueId.PushExplosion] = TechniqueDefinitions.ExplosionDeRepoussement,
			[TechniqueId.DamagingPushExplosion] = TechniqueDefinitions.ExplosionRepoussementEtDegats,
			[TechniqueId.Decoy] = TechniqueDefinitions.LeurreIllusoire,
			[TechniqueId.Substitution] = TechniqueDefinitions.Substitution,
			[TechniqueId.Fireball] = TechniqueDefinitions.BouleDeFeu,
			[TechniqueId.Disguise] = TechniqueDefinitions.Camouflage,
			[TechniqueId.WallRun] = TechniqueDefinitions.CourseSurParoi,
			[TechniqueId.QuickThrow] = TechniqueDefinitions.LancerRapide,
			[TechniqueId.Tripwire] = TechniqueDefinitions.FilDEntrave,
			[TechniqueId.ExplosiveSeal] = TechniqueDefinitions.SceauExplosif,
			[TechniqueId.Mist] = TechniqueDefinitions.EcranDeBrume,
			[TechniqueId.WindGust] = TechniqueDefinitions.RafaleDeVent,
			[TechniqueId.LowSweep] = TechniqueDefinitions.BalayageBas,
			[TechniqueId.WaterPrison] = TechniqueDefinitions.BulleDEau,
			[TechniqueId.SoundWave] = TechniqueDefinitions.OndeSonore,
			[TechniqueId.ChannelHeal] = TechniqueDefinitions.SoinCanalise,
			[TechniqueId.Puppet] = TechniqueDefinitions.MarionnetteDeCombat,
			[TechniqueId.ChargedThrust] = TechniqueDefinitions.PerceeChargee,
			[TechniqueId.RecallMark] = TechniqueDefinitions.RetourABalise,
			[TechniqueId.GroundBind] = TechniqueDefinitions.EntraveAuSol,
			[TechniqueId.ReactiveDefense] = TechniqueDefinitions.DefenseReactive,
			[TechniqueId.Swarm] = TechniqueDefinitions.NueeDirigee,
			[TechniqueId.Swap] = TechniqueDefinitions.Permutation,
			[TechniqueId.Deflect] = TechniqueDefinitions.DeviationDeProjectile,
			[TechniqueId.LightningBolt] = TechniqueDefinitions.TraitDeFoudre,
			[TechniqueId.WaterJet] = TechniqueDefinitions.JetDEau,
		};

	internal static TechniqueDefinition Get( TechniqueId id ) => Definitions[id];

	internal static TechniqueDefinition Find( int id ) =>
		Definitions.TryGetValue( (TechniqueId)id, out var definition ) ? definition : null;
}
