namespace Shura;

public sealed class FireWallVfx : Component
{
	private readonly List<CascadeFireballEmitter> _columns = [];
	private List<VfxLightEffect> _lights = [];

	internal static void Attach( GameObject wall, SpellVfxPart part )
	{
		if ( !part.IsValid() )
			return;

		using var scope = wall.Scene.Push();
		var obj = ElementalSpellVfx.Local( wall.Scene, "Assemblage visuel du mur", wall );
		var controller = obj.Components.Create<FireWallVfx>();
		controller.StartLayers( part );
		obj.Enabled = true;
	}

	private void StartLayers( SpellVfxPart part )
	{
		_lights = part.CloneLights( Scene, WorldTransform );
		var columns = part.Layers<CascadeFireballEmitter>().ToArray();
		for ( var i = 0; i < columns.Length; i++ )
		{
			var local = columns[i].LocalTransform;
			var pose = new Transform( WorldTransform.PointToWorld( local.Position * part.AssemblyScale ),
				WorldRotation * local.Rotation, local.Scale * part.AssemblyScale );
			_columns.Add( part.SpawnLayer<CascadeFireballEmitter>( Scene, null, pose, index: i, applyLocalPose: false ) );
		}

		foreach ( var trim in part.Layers<FireWallGroundLayer>() )
		{
			if ( !trim.Enabled || !trim.GameObject.Enabled || !SpellVfx.Visible( Scene, trim.GameObject ) )
				continue;
			var edge = trim.GameObject.Clone( global::Transform.Zero, GameObject, false );
			edge.NetworkMode = NetworkMode.Never;
			edge.LocalTransform = trim.LocalTransform;
			edge.LocalPosition *= part.AssemblyScale;
			edge.LocalScale *= part.AssemblyScale;
			edge.Enabled = true;
		}
	}

	protected override void OnDisabled()
	{
		foreach ( var light in _lights )
			if ( light.IsValid() )
				light.Stop();
		_lights.Clear();
		foreach ( var emitter in _columns )
			ElementalSpellVfx.Stop( emitter );
		_columns.Clear();
	}
}
