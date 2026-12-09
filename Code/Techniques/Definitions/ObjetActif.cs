namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	private static readonly FieldProfile ObjetActifField = new( Kind: FieldKind.Emitter, Lifetime: 2.55f, Radius: 105f, Height: 95f, Damage: 10 )
	{
		Delay = 0.5f,
		Period = 0.65f,
		Appearance = new( Tint: new Color( 0.32f, 1f, 0.86f ), TriggeredTint: new Color( 1f, 0.31f, 0.5f ) )
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition ObjetActif = new(
		Name: "Objet actif",
		Effect: "Dégâts autour du point placé",
		Trigger: "À chaque impulsion",
		Cooldown: 5f,
		Execute: CastObjetActif );

	private static bool CastObjetActif( TechniqueCast cast )
	{
		if ( !cast.TryGround( range: 650f, out var position ) )
			return false;

		TechniqueField.Spawn( cast.Scene, cast.Source, position, ObjetActifField );
		return true;
	}
}

public sealed partial class TechniqueField
{
	private void CreateEmitterMarker()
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
