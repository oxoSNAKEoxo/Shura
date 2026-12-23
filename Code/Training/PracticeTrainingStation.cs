namespace Shura;

public enum PracticeBotRole
{
	Stationary,
	Patrol,
	Attacker
}

public sealed class PracticeTrainingStation : Component
{
	[Property] public PracticeBotRole Role { get; set; }

	private GameObject _bot;

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost || _bot.IsValid() )
			return;

		var lobby = Scene.GetAllComponents<PracticeLobby>().FirstOrDefault();
		if ( !lobby.IsValid() || !lobby.PlayerPrefab.IsValid() )
			return;

		Scene.GetAllComponents<MapLoader>().FirstOrDefault()?.EnsureLoaded();
		var home = PracticeLobby.SnapToGround( Scene, WorldTransform.WithScale( 1 ) );
		_bot = lobby.PlayerPrefab.Clone( home, name: PracticeTrainingBot.LabelFor( Role ) );
		var controller = _bot.Components.Get<PlayerController>();
		controller.UseInputControls = false;
		controller.UseLookControls = false;
		controller.UseCameraControls = false;
		controller.EnablePressing = false;

		_bot.Components.Get<PlayerMovement>().Enabled = false;
		_bot.Components.Get<BasicMeleeAttack>().Enabled = false;
		_bot.Components.Get<BasicProjectileAttack>().Enabled = false;
		var bot = _bot.Components.Create<PracticeTrainingBot>();
		bot.Configure( Role, home );
		_bot.NetworkSpawn( true, null );
	}
}
