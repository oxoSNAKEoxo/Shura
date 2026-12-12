namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly ObjectProfile DisguiseObject = new( Kind: TechniqueObjectKind.Disguise, Lifetime: 5f )
	{
		AttachVisuals = ( instance, _, _ ) => instance.CreateDisguiseVisual()
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition Disguise = new(
		Name: "Camouflage",
		Effect: "Prend l’apparence d’une caisse",
		Trigger: "Jusqu’au déplacement ou à l’attaque",
		Cooldown: 5f,
		Execute: CastDisguise );

	private static bool CastDisguise( TechniqueCast cast ) =>
		cast.Actions?.StartDisguise() == true;
}

public sealed partial class TechniqueActions
{
	[Sync( SyncFlags.FromHost )] internal bool Camouflaged { get; private set; }

	private TechniqueObject _disguise;
	private bool _modelHidden;
	private ModelRenderer.ShadowRenderType _previousRenderType;

	internal bool StartDisguise()
	{
		_disguise = TechniqueObject.Spawn( GameObject, WorldPosition, TechniqueDefinitions.DisguiseObject );
		Camouflaged = true;
		return true;
	}

	internal void BreakDisguise()
	{
		Camouflaged = false;
		if ( _disguise.IsValid() )
			_disguise.GameObject.Destroy();
		_disguise = null;
	}

	protected override void OnUpdate()
	{
		if ( Camouflaged == _modelHidden || !Controller.IsValid() || !Controller.Renderer.IsValid() )
			return;
		_modelHidden = Camouflaged;
		var renderer = Controller.Renderer;
		if ( Camouflaged )
		{
			_previousRenderType = renderer.RenderType;
			renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
		}
		else
			renderer.RenderType = _previousRenderType;
	}

	private void TickDisguise()
	{
		if ( Camouflaged && (!_disguise.IsValid() || _disguise.WorldPosition.DistanceSquared( WorldPosition ) > 10f * 10f) )
			BreakDisguise();
	}
}

public sealed partial class TechniqueObject
{
	internal void CreateDisguiseVisual()
	{
		AddModel( "models/dev/box.vmdl", Vector3.Up * 22f, new Vector3( 0.72f ), new Color( 0.62f, 0.67f, 0.71f ) );
	}
}
