namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	private static readonly FieldProfile EmitterField = new( Kind: FieldKind.Emitter, Lifetime: 2.55f, Radius: 105f, Height: 95f, Damage: 10 )
	{
		Delay = 0.5f,
		Period = 0.65f,
		Appearance = new( Tint: new Color( 0.32f, 1f, 0.86f ), TriggeredTint: new Color( 1f, 0.31f, 0.5f ) )
		{
			AttachVisuals = ( field, _ ) => field.CreateEmitterMarker()
		}
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition Emitter = new(
		Name: "Objet actif",
		Effect: "Dégâts autour du point placé",
		Trigger: "À chaque impulsion",
		Cooldown: 5f,
		Execute: CastEmitter );

	private static bool CastEmitter( TechniqueCast cast )
	{
		if ( !cast.TryGround( range: 650f, out var position ) )
			return false;

		TechniqueField.Spawn( cast.Scene, cast.Source, position, EmitterField );
		return true;
	}
}

public sealed partial class TechniqueField
{
	internal void CreateEmitterMarker()
	{
		var marker = Scene.CreateObject( true );
		marker.Parent = GameObject;
		marker.LocalPosition = Vector3.Up * 14f;
		marker.LocalScale = new Vector3( 0.35f );
		var renderer = marker.Components.Create<ModelRenderer>();
		renderer.Model = Model.Load( "models/dev/sphere.vmdl" );
		renderer.Tint = Tint;
	}
}
