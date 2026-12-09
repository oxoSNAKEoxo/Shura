namespace Shura;

[Title( "VFX Composition" ), Category( "Shura / VFX" )]
public sealed class VfxCompositeEffect : VfxReviewEffect
{
	private VfxReviewEffect[] _effects = [];
	private int _frame;

	internal IEnumerable<VfxReviewEffect> ChildEffects => GameObject.Children
		.Where( child => child.Enabled )
		.Select( child => child.Components.Get<VfxReviewEffect>( FindMode.EverythingInSelf ) )
		.Where( effect => effect.IsValid() && effect.Enabled );

	internal override void ConfigurePlayback( bool preview, int? childIndex )
	{
		base.ConfigurePlayback( preview, childIndex );
		var children = ChildEffects.ToArray();
		for ( var i = 0; i < children.Length; i++ )
		{
			var child = children[i];
			if ( !childIndex.HasValue || i == childIndex.Value )
				child.ConfigurePlayback( preview, null );
			else
				child.GameObject.Enabled = false;
		}
	}

	protected override void OnEnabled()
	{
		_frame = 0;
		_effects = ChildEffects.ToArray();
		if ( _effects.Length == 0 )
			Enabled = false;
	}

	protected override void OnUpdate()
	{
		// Each child owns its own emission lifetime. Remove the empty composition after the last child expires.
		if ( !ManualPreview && _effects.Length > 0 && !_effects.Any( effect => effect.IsValid() && effect.Enabled ) )
			GameObject.Destroy();
	}

	internal override bool IsPreviewReady => ManualPreview && _effects.Any( effect => effect.IsValid() && effect.IsPreviewReady );
	internal override int PreviewFrame => _frame;
	internal override int PreviewEndFrame => _effects.Where( effect => effect.IsValid() && effect.IsPreviewReady )
		.Select( effect => effect.PreviewEndFrame ).DefaultIfEmpty().Max();

	internal override void SeekPreview( int frame )
	{
		_frame = System.Math.Clamp( frame, 0, PreviewEndFrame );
		foreach ( var effect in _effects )
			if ( effect.IsValid() && effect.IsPreviewReady )
				effect.SeekPreview( _frame );
	}

	internal override void RestartPreview()
	{
		_frame = 0;
		foreach ( var effect in _effects )
			if ( effect.IsValid() && effect.IsPreviewReady )
				effect.RestartPreview();
	}

	internal override void BeginNextPreviewCycle()
	{
		_frame = 0;
		foreach ( var effect in _effects )
			if ( effect.IsValid() && effect.IsPreviewReady )
				effect.BeginNextPreviewCycle();
	}

	public override void StopEmission()
	{
		foreach ( var effect in _effects )
			if ( effect.IsValid() )
				effect.StopEmission();
	}
}
