namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly MeleeProfile EnchainementSwing = new( Windup: 0.14f, Reach: 87f, HalfAngle: 46f, Damage: 11 );

	[SkipHotload]
	internal static readonly TechniqueDefinition Enchainement = new(
		Name: "Enchaînement",
		Effect: "Dégâts au contact",
		Trigger: "À chacune des trois frappes",
		Cooldown: 2f,
		Execute: CastEnchainement );

	private static bool CastEnchainement( TechniqueCast cast )
	{
		cast.Caster.StartCombo( cast.Facing );
		return true;
	}
}

public sealed partial class TechniqueCaster
{
	private TimeUntil _comboNext;
	private int _comboLeft;
	private Rotation _comboFacing;

	internal void StartCombo( Rotation facing )
	{
		_comboFacing = facing;
		_comboLeft = 3;
		_comboNext = 0f;
	}

	private bool InterruptCombo()
	{
		var interrupted = _comboLeft > 0;
		_comboLeft = 0;
		return interrupted;
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost || _comboLeft == 0 )
			return;
		if ( ActionLocked )
		{
			_comboLeft = 0;
			return;
		}
		if ( _comboNext > 0f )
			return;

		_comboLeft--;
		_comboNext = 0.24f;
		MeleeSwing.StartSwing( Components.Get<PlayerController>(), _comboFacing, TechniqueDefinitions.EnchainementSwing with
		{
			Damage = _comboLeft == 0 ? 16 : TechniqueDefinitions.EnchainementSwing.Damage
		} );
	}
}
