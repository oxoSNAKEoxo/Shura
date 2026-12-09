using System;

namespace Shura;

internal sealed record TechniqueDefinition(
	string Name,
	string Effect,
	string Trigger,
	float Cooldown,
	Func<TechniqueCast, bool> Execute = null,
	string Shortcut = null,
	bool CanEquip = true,
	TechniqueRecast Recast = TechniqueRecast.None,
	ProjectileProfile Projectile = null )
{
	internal IReadOnlyList<TechniqueSound> Audio { get; init; } = [];

	internal bool CanCastFromSlot => Shortcut is null && (Execute is not null || Projectile is not null);
}
