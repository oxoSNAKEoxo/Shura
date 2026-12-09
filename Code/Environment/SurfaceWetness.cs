namespace Shura;

[Title( "Surface Wetness" )]
[Category( "Environment" )]
public sealed class SurfaceWetness : Component, Component.ExecuteInEditor
{
	private const string AttributeName = "ShuraSurfaceWetness";

	[Property, Range( 0.0f, 1.0f )]
	public float Wetness { get; set; }

	protected override void OnEnabled() => Publish();
	protected override void OnUpdate() => Publish();
	protected override void OnDisabled() => Scene.RenderAttributes.Set( AttributeName, 0.0f );

	private void Publish()
	{
		Scene.RenderAttributes.Set( AttributeName, System.Math.Clamp( Wetness, 0.0f, 1.0f ) );
	}
}
