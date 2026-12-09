namespace Shura;

[Title( "Impact Flame Emitter" ), Category( "Shura / VFX / Fire" )]
public sealed class FireImpactFlameEmitter : FireImpactEffect
{
	protected override string DefaultEmitter => "Fire";
	protected override bool SupportsEmitter( string name ) => name == DefaultEmitter;
}

[Title( "Impact Flare Emitter" ), Category( "Shura / VFX / Fire" )]
public sealed class FireImpactFlareEmitter : FireImpactEffect
{
	protected override string DefaultEmitter => "Flare";
	protected override bool SupportsEmitter( string name ) => name == DefaultEmitter;
}

[Title( "Impact Spark Emitter" ), Category( "Shura / VFX / Fire" )]
public sealed class FireImpactSparkEmitter : FireImpactEffect
{
	protected override string DefaultEmitter => "Spark";
	protected override bool SupportsEmitter( string name ) => name == DefaultEmitter;
}

[Title( "Aura Flame Emitter" ), Category( "Shura / VFX / Fire" )]
public sealed class FireAuraFlameEmitter : FireAuraEffect
{
	protected override string DefaultEmitter => "Fire001_stv";
	protected override bool SupportsEmitter( string name ) => name == DefaultEmitter;
}

[Title( "Aura Ember Emitter" ), Category( "Shura / VFX / Fire" )]
public sealed class FireAuraEmberEmitter : FireAuraEffect
{
	protected override string DefaultEmitter => "ember_Black_stv";
	protected override bool SupportsEmitter( string name ) => name is "ember_Black_stv" or "ember_Black001_stv";
}

[Title( "Slash Ribbon Emitter" ), Category( "Shura / VFX / Fire" )]
public sealed class FireSlashRibbonEmitter : FireSlashTrailEffect
{
	protected override string DefaultEmitter => "Trail";
	protected override bool SupportsEmitter( string name ) => name == DefaultEmitter;
}

[Title( "Slash Flame Emitter" ), Category( "Shura / VFX / Fire" )]
public sealed class FireSlashFlameEmitter : FireSlashTrailEffect
{
	protected override string DefaultEmitter => "Fire";
	protected override bool SupportsEmitter( string name ) => name == DefaultEmitter;
}

[Title( "Slash Ember Emitter" ), Category( "Shura / VFX / Fire" )]
public sealed class FireSlashEmberEmitter : FireSlashTrailEffect
{
	protected override string DefaultEmitter => "Ember1";
	protected override bool SupportsEmitter( string name ) => name is "Ember1" or "Ember2";
}

[Title( "Sword Flame Emitter" ), Category( "Shura / VFX / Fire" )]
public sealed class FireSwordFlameEmitter : FireSlashTrailEffect
{
	public FireSwordFlameEmitter() => Variant = WeaponEffect.Sword;
	protected override string DefaultEmitter => "Fire";
	protected override bool SupportsEmitter( string name ) => name == DefaultEmitter;
}

[Title( "Sword Ember Emitter" ), Category( "Shura / VFX / Fire" )]
public sealed class FireSwordEmberEmitter : FireSlashTrailEffect
{
	public FireSwordEmberEmitter() => Variant = WeaponEffect.Sword;
	protected override string DefaultEmitter => "Ember2";
	protected override bool SupportsEmitter( string name ) => name is "Ember1" or "Ember2";
}
