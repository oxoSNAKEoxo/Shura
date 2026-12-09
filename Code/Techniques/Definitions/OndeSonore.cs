using System;

namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly ObjectProfile SoundFront = new( Kind: TechniqueObjectKind.Sound, Lifetime: 0.44f, Radius: 216f )
	{
		Line = new( Tint: new Color( 0.86f, 0.72f, 1f ) ),
		ContactHeight = 100f
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition OndeSonore = new(
		Name: "Onde sonore",
		Effect: "Interrompt les techniques préparées",
		Trigger: "Au passage de l’onde",
		Cooldown: 4f,
		Execute: CastOndeSonore );

	private static bool CastOndeSonore( TechniqueCast cast )
	{
		TechniqueObject.Spawn( cast.Source, cast.Position + Vector3.Up * 5f, SoundFront );
		return true;
	}
}

public sealed partial class TechniqueObject
{
	private void TickSound()
	{
		Progress = Math.Clamp( 1f - _expires.Relative / _profile.Lifetime, 0f, 1f );
		foreach ( var target in Targets( Radius * Progress, _profile.ContactHeight ) )
		{
			if ( target.GameObject != Source && _hit.Add( target.Id ) )
				target.Components.Get<TechniqueCaster>()?.InterruptPreparation();
		}
	}

}
