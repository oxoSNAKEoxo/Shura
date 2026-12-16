namespace Shura;

/// <summary>Local marker above the currently active capture base.</summary>
public sealed class CaptureObjectiveMarker : Component
{
	private GameObject _marker;

	protected override void OnStart()
	{
		_marker = Scene.CreateObject( true );
		_marker.Name = "Objectif de capture";
		_marker.NetworkMode = NetworkMode.Never;
		_marker.LocalScale = new Vector3( 0.6f );
		var renderer = _marker.Components.Create<ModelRenderer>();
		renderer.Model = Model.Load( "models/dev/sphere.vmdl" );
		renderer.Tint = new Color( 1f, 0.68f, 0.15f );
		renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
	}

	protected override void OnUpdate()
	{
		var match = Scene.GetAllComponents<CaptureMatch>().FirstOrDefault();
		if ( !_marker.IsValid() ) return;
		_marker.Enabled = match.IsValid() && match.Objective.IsValid() && match.Phase == MatchPhase.Playing;
		if ( _marker.Enabled ) _marker.WorldPosition = match.Objective.WorldPosition + Vector3.Up * 130f;
	}

	protected override void OnDestroy() => _marker?.Destroy();
}
