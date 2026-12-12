namespace Shura;

public abstract class VfxReviewEffect : Component
{
	private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Scene, System.Random> PreviewRandom = new();

	internal static void SeedPreview( Scene scene )
	{
		PreviewRandom.Remove( scene );
		PreviewRandom.Add( scene, new System.Random( 417 ) );
	}

	protected int NextPlaybackSeed() => PreviewRandom.TryGetValue( Scene, out var random )
		? random.Next() : Game.Random.Next();
	/// <summary>Laisse VFX Review piloter l’horloge de l’effet. Désactiver pour laisser l’effet jouer automatiquement dans la scène.</summary>
	[Property] public bool ManualPreview { get; set; }
	/// <summary>Identifiant de la couche utilisée par la composition. Les émetteurs dédiés ont un identifiant par défaut.</summary>
	[Property] public string Emitter { get; set; }

	/// <summary>Fondu supplémentaire appliqué à la fin de vie. L’axe horizontal va de 0 à la naissance à 1 à la disparition.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( UsesEndOfLifeCurve ), true )]
	public Curve EndOfLifeCurve { get; set; } = VfxCurves.EndOfLife;

	public virtual bool UsesEndOfLifeCurve => false;

	protected virtual string DefaultEmitter => null;
	internal string EmitterId => string.IsNullOrEmpty( Emitter ) ? DefaultEmitter : Emitter;
	protected virtual bool SupportsEmitter( string name ) => true;
	protected bool IncludesEmitter( string name ) =>
		SupportsEmitter( name ) && (string.IsNullOrEmpty( EmitterId ) || EmitterId == name);

	public virtual void StopEmission() { }

	internal static VfxReviewEffect Spawn( PrefabFile prefab, Transform pose, GameObject parent,
		bool preview, int? childIndex = null, string name = null )
	{
		if ( preview && !string.IsNullOrEmpty( prefab?.ResourcePath ) )
			prefab = PrefabFile.Load( prefab.ResourcePath );
		return Spawn<VfxReviewEffect>( prefab, pose, parent, name: name, preview: preview, childIndex: childIndex );
	}

	internal static T Spawn<T>( PrefabFile prefab, Transform pose, GameObject parent,
		System.Action<T> configure = null, string name = null, bool preview = false, int? childIndex = null ) where T : VfxReviewEffect
	{
		if ( prefab is null )
			return null;

		var clone = GameObject.Clone( prefab, global::Transform.Zero, parent, false );
		var effect = clone.Components.Get<T>( FindMode.EverythingInSelf );
		if ( !effect.IsValid() )
		{
			clone.Destroy();
			return null;
		}

		if ( !string.IsNullOrWhiteSpace( name ) )
			clone.Name = name;
		clone.NetworkMode = NetworkMode.Never;
		clone.WorldTransform = pose;
		effect.ConfigurePlayback( preview, childIndex );
		configure?.Invoke( effect );
		clone.Enabled = true;
		if ( effect.Enabled )
			return effect;

		clone.Destroy();
		return null;
	}

	internal const int PreviewFramesPerSecond = 60;

	internal virtual void ConfigurePlayback( bool preview, int? childIndex ) => ManualPreview = preview;

	internal abstract bool IsPreviewReady { get; }
	internal abstract int PreviewFrame { get; }
	internal abstract int PreviewEndFrame { get; }
	internal abstract void SeekPreview( int frame );
	internal abstract void RestartPreview();
	internal virtual void BeginNextPreviewCycle() => SeekPreview( 0 );
}
