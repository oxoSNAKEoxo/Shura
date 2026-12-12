namespace Shura;

internal static partial class TechniqueDefinitions
{
	internal const int ComboStrikeCount = 3;
	internal const float ComboStrikeInterval = 0.24f;
	internal const int ComboFinalDamage = 16;

	[SkipHotload]
	internal static readonly MeleeProfile ComboSwing = new( Windup: 0.14f, Reach: 87f, HalfAngle: 46f, Damage: 11 )
	{
		Appearance = MeleeAppearance.Standard
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition Combo = new(
		Name: "Enchaînement",
		Effect: "Dégâts au contact",
		Trigger: "À chacune des trois frappes",
		Cooldown: 2f,
		Execute: CastCombo );

	private static bool CastCombo( TechniqueCast cast )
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
		_comboLeft = TechniqueDefinitions.ComboStrikeCount;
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
		_comboNext = TechniqueDefinitions.ComboStrikeInterval;
		MeleeSwing.StartSwing( Components.Get<PlayerController>(), _comboFacing, TechniqueDefinitions.ComboSwing with
		{
			Damage = _comboLeft == 0 ? TechniqueDefinitions.ComboFinalDamage : TechniqueDefinitions.ComboSwing.Damage
		} );
	}
}
