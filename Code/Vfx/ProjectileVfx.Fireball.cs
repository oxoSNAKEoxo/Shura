namespace Shura;

internal sealed partial class ProjectileVfx
{
	internal void BeginFireballFlight( Transform pose, string referenceModel, float meshScale )
	{
		var model = Model.Load( referenceModel );
		var scale = _visuals.Diameter / (model.Bounds.Size.x * meshScale) * (_part?.VisualScale ?? 1f);
		if ( _part?.UsesLayers == true )
			BeginTravelLayers( pose, scale );
		else
			_travel = Spawn( "vfx/fire/cascade-fireball-shura.prefab", pose.WithScale( scale ) );
		_travelLight = Light( pose, true );
	}

	internal void ShowFireballImpact( Transform pose, float radius, float scale )
	{
		var position = pose.Position;
		_part.PlayBurst<VfxReviewEffect>( _scene, "vfx/fire/ky-hit-fire-shura.prefab",
			new Transform( position ).WithScale( scale * (_part?.VisualScale ?? 1f) ) );
		CreateStroke( "Bord de l’explosion", 2f, debugOnly: true ).VectorPoints = Enumerable.Range( 0, 65 )
			.Select( i => position + Rotation.FromYaw( i * 360f / 64f ).Forward * radius ).ToList();
		Light( new Transform( position ), false, scale );
	}
}
