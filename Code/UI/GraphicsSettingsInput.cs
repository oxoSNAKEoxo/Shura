namespace Shura;

public sealed class GraphicsSettingsInput : GameObjectSystem<GraphicsSettingsInput>
{
	internal GraphicsSettingsHud Hud { get; set; }

	public GraphicsSettingsInput( Scene scene ) : base( scene )
	{
		Listen( Stage.StartUpdate, -1, UpdateInput, "Graphics settings input" );
		Listen( Stage.StartFixedUpdate, -1, SuppressGameplayInput, "Graphics settings gameplay input" );
	}

	private void UpdateInput()
	{
		if ( !Hud.IsValid() )
			return;

		Hud.HandleInput();
		SuppressGameplayInput();
	}

	private void SuppressGameplayInput()
	{
		// The engine resets suppression when it processes input for each tick.
		if ( Hud.IsValid() && Hud.IsOpen )
			Input.Suppressed = true;
	}
}
