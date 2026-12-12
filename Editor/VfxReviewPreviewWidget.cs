using System;

namespace Shura.EditorTools;

internal sealed class VfxReviewPreviewWidget : Widget
{
	private const double Step = 1d / 60d;
	private readonly SceneRenderingWidget _view;
	private readonly ComboBox _scenarios;
	private readonly Label _status;
	private SceneEditorSession _document;
	private GameObject _root;
	private VfxReviewPreview _preview;
	private VfxReviewStage[] _stages = [];
	private int _stage;
	private int _frame;
	private bool _playing;
	private bool _isolate;
	private double _nextFrame;
	private string _snapshot;
	private double _nextSnapshot;
	private Guid _selected;
	private TechniqueId? _technique;
	private readonly ComboBox _distance;
	private float _previewDistance;

	internal VfxReviewPreviewWidget( Widget parent, SceneEditorSession document ) : base( parent )
	{
		Layout = Layout.Column();
		var actions = Layout.AddRow();
		_scenarios = actions.Add( new ComboBox( this ), 1 );
		actions.Add( new Button( "Lecture / pause" ) { Clicked = () => _playing = !_playing } );
		actions.Add( new Button( "Retour" ) { Clicked = () => StepBy( -1 ) } );
		actions.Add( new Button( "Avancer" ) { Clicked = () => StepBy( 1 ) } );
		actions.Add( new Button( "Rejouer" ) { Clicked = () => Rebuild( 0 ) } );
		actions.Add( new Button( "Isoler / tout" ) { Clicked = ToggleIsolation } );
		_distance = Layout.Add( new ComboBox( this ) );
		_view = Layout.Add( new SceneRenderingWidget( this ), 1 );
		_status = Layout.Add( new Label( "" ) );
		SelectDocument( document, document.Scene );
	}

	internal static bool Supports( SceneEditorSession document )
	{
		return document?.IsPrefabSession == true && !document.IsPlaying && document.Scene.IsValid()
			&& document.Scene.Source is PrefabFile prefab
			&& (FindTechnique( prefab ).HasValue || VfxReviewCatalog.HasStandaloneEffect( document.Scene ));
	}

	private static TechniqueId? FindTechnique( PrefabFile prefab )
	{
		return TechniqueCatalog.FindByVisualPrefab( prefab.ResourcePath )
			?? (ProjectileVfxComposition.IsDeclaredBy( prefab ) ? TechniqueId.WaterJet : null);
	}

	internal void TickPreview()
	{
		if ( _preview is null )
			return;

		var selection = SelectedObject();
		var now = RealTime.Now;
		if ( now >= _nextSnapshot )
		{
			_nextSnapshot = now + 0.15;
			if ( _snapshot != Snapshot() || (_isolate && _selected != (selection?.Id ?? Guid.Empty)) )
				Rebuild( _frame );
		}
		if ( _playing && now >= _nextFrame )
		{
			_nextFrame = now + Step;
			if ( _frame >= _preview.EndFrame )
				Rebuild( 0 );
			else
				StepBy( 1, pause: false );
		}
		var source = selection?.PrefabInstanceSource;
		_status.Text = $"{_frame * Step:0.00} s / {_preview.EndFrame * Step:0.00} s"
			+ (selection.IsValid() ? $"   ·   {selection.Name}   ·   {source ?? "Document courant"}" : "");
		if ( _technique == TechniqueId.DragonBreath )
		{
			var flame = _preview.Scene.GetAllComponents<CascadeFireballEmitter>().FirstOrDefault();
			if ( flame.IsValid() )
				_status.Text += $"   ·   Jet central {flame.ForwardSpeedRangeCm.y:0} cm/s";
		}
	}

	private void SelectDocument( SceneEditorSession session, GameObject root )
	{
		_document = session;
		_root = root;
		_stage = 0;
		_stages = [];
		_scenarios.Clear();
		_distance.Clear();
		_distance.Visible = false;
		_technique = null;
		if ( root.IsValid() && session.Scene.Source is PrefabFile prefab )
		{
			var id = FindTechnique( prefab );
			if ( id is { } technique )
			{
				_technique = technique;
				if ( technique == TechniqueId.LightningBolt )
					SetDistances( ("Cible proche", 32f), ("Cible standard", 106f), ("Cible éloignée", 210f) );
				if ( technique == TechniqueId.DragonBreath )
					SetDistances( ("Dégagé", 0f), ("Obstacle proche", 68f), ("Obstacle éloigné", 155f) );
				_stages = VfxReviewCatalog.Stages( technique );
				if ( TechniqueCatalog.Get( technique ).Projectile is { Visuals: not null } projectile )
					_stages = [VfxReviewCatalog.ProjectileSequence( projectile ), .. _stages];
			}
			else
				_stages = VfxReviewCatalog.Standalone( root, Guid.Empty );
			for ( var index = 0; index < _stages.Length; index++ )
			{
				var choice = index;
				_scenarios.AddItem( _stages[index].Name, null, () =>
				{
					_stage = choice;
					Rebuild( 0 );
				}, null, index == 0 );
			}
		}
		Rebuild( 0 );
	}

	private void SetDistances( params (string Name, float Distance)[] options )
	{
		_distance.Visible = true;
		_previewDistance = options[0].Distance;
		foreach ( var option in options )
			_distance.AddItem( option.Name, null, () =>
			{
				_previewDistance = option.Distance;
				Rebuild( _frame );
			}, null, option == options[0] );
	}

	private GameObject SelectedObject() => _document?.Selection.OfType<GameObject>().FirstOrDefault();

	private string Snapshot() => _root.Serialize( new GameObject.SerializeOptions() ).ToJsonString();

	private void ToggleIsolation()
	{
		_isolate = !_isolate;
		Rebuild( _frame );
	}

	private void Rebuild( int frame )
	{
		DisposePreview();
		if ( _stages.Length == 0 )
		{
			_status.Text = "Ouvrir un prefab de sort ou d’effet VFX.";
			return;
		}
		_snapshot = Snapshot();
		var selected = SelectedObject();
		_selected = selected?.Id ?? Guid.Empty;
		using var scope = _document.Scene.Push();
		var camera = _document.Scene.GetAllComponents<CameraComponent>().FirstOrDefault();
		_preview = new VfxReviewPreview( _document.Scene, camera, Vector3.Up * 100f );
		if ( _technique == TechniqueId.LightningBolt )
			_preview.TargetDistance = _previewDistance;
		if ( _technique == TechniqueId.DragonBreath )
			_preview.ObstacleDistance = _previewDistance;
		if ( _technique is { } technique )
			SpellVfx.UseDocument( _preview.Scene, technique, _root );
		SpellVfxSelection isolation = null;
		if ( _isolate && selected.IsValid() )
		{
			for ( var node = selected; node.Parent.IsValid(); node = node.Parent )
				if ( node.Parent.Components.Get<SpellVfxPart>( FindMode.EverythingInSelf ).IsValid() )
				{
					isolation = new SpellVfxSelection( node.Id, selected == node ? null : selected.Id );
					break;
				}
		}
		var stage = _technique is null && _isolate && selected.IsValid()
			? VfxReviewCatalog.Standalone( _root, selected.Id ).FirstOrDefault() ?? _stages[_stage]
			: _stages[_stage];
		_preview.Select( stage, isolation );
		StepBy( frame - _preview.Frame, pause: false );
		_view.Scene = _preview.Scene;
		_view.Camera = _preview.Camera;
	}

	private void StepBy( int frames, bool pause = true )
	{
		if ( pause )
			_playing = false;
		if ( _preview is null )
			return;
		_preview.Seek( (pause ? _frame : _preview.Frame) + frames );
		_frame = _preview.Frame;
		_view.Update();
	}

	private void DisposePreview()
	{
		_view.Scene = null;
		_preview?.Dispose();
		_preview = null;
	}

	public override void OnDestroyed()
	{
		DisposePreview();
		base.OnDestroyed();
	}
}
