using System;

namespace Shura;

internal sealed record SpellVfxSelection( Guid Root, Guid? Child = null );

internal static class SpellVfx
{
	private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Scene, SpellVfxSelection> Isolated = new();
	private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Scene, PreviewSource> Documents = new();
	private sealed record PreviewSource( TechniqueId Technique, GameObject Root );

	internal static void UseDocument( Scene scene, TechniqueId technique, GameObject root )
	{
		Documents.Remove( scene );
		if ( root.IsValid() )
			Documents.Add( scene, new PreviewSource( technique, root ) );
	}

	internal static void Isolate( Scene scene, SpellVfxSelection layer )
	{
		Isolated.Remove( scene );
		if ( layer is not null )
			Isolated.Add( scene, layer );
	}

	internal static bool Visible( Scene scene, GameObject template ) =>
		!Isolated.TryGetValue( scene, out var filter ) || template?.Id == filter.Root;

	internal static SpellVfxPart Part( TechniqueId id, SpellVfxPhase phase, Scene scene = null ) =>
		Parts( id, scene ).FirstOrDefault( part => part.Phase == phase );

	internal static SpellVfxPart[] Parts( TechniqueId id, Scene scene = null ) => Parts( Source( id, scene ) );

	internal static SpellVfxPart[] Parts( GameObject root )
	{
		return root.IsValid()
			? root.Children.Select( child => child.Components.Get<SpellVfxPart>( FindMode.EverythingInSelf ) )
				.Where( part => part.IsValid() ).ToArray()
			: [];
	}

	internal static GameObject Source( TechniqueId id, Scene scene )
	{
		if ( scene is not null && Documents.TryGetValue( scene, out var document ) && document.Technique == id )
			return document.Root;
		var path = TechniqueCatalog.VisualPrefab( id );
		if ( path is null || PrefabFile.Load( path ) is not { } prefab )
			return null;
		return SceneUtility.GetPrefabScene( prefab );
	}

	internal static PrefabFile ResolveEffect( this SpellVfxPart part, string fallback ) =>
		part is null ? PrefabFile.Load( fallback ) : part.Emitter( fallback );

	internal static PrefabFile ResolveLight( this SpellVfxPart part ) => part is null ? PrefabFile.Load( VfxLightEffect.PrefabPath ) : part.Light;

	// legacy ne configure que le chemin de repli. configure s'exécute avant le premier pas dans les deux chemins.
	internal static T SpawnLayer<T>( this SpellVfxPart part, Scene scene, string fallback, Transform pose,
		Action<T> legacy = null, int index = 0, bool applyLocalPose = true, Action<T> configure = null ) where T : VfxReviewEffect
	{
		using var scope = scene.Push();
		if ( part?.UsesLayers != true )
			return VfxReviewEffect.Spawn<T>( part.ResolveEffect( fallback ), pose, null, effect =>
			{
				legacy?.Invoke( effect );
				configure?.Invoke( effect );
			} );

		var layer = part.Layers<T>().ElementAtOrDefault( index );
		var template = layer?.GameObject;
		if ( !layer.IsValid() || !layer.Enabled || !template.Enabled || !Visible( scene, template ) )
			return null;
		var clone = template.Clone( global::Transform.Zero, scene, false );
		clone.NetworkMode = NetworkMode.Never;
		if ( Isolated.TryGetValue( scene, out var isolation ) && isolation.Child is { } childId )
		{
			var sourceIndex = template.Children.FindIndex( child => child.Id == childId );
			if ( sourceIndex >= 0 )
			{
				for ( var i = 0; i < clone.Children.Count; i++ )
					if ( i != sourceIndex )
						clone.Children[i].Enabled = false;
			}
		}
		var local = template.LocalTransform;
		clone.WorldTransform = applyLocalPose
			? new Transform( pose.PointToWorld( local.Position ), pose.Rotation * local.Rotation, pose.Scale * local.Scale )
			: pose;
		var effect = clone.Components.Get<T>( FindMode.EverythingInSelf );
		effect.ConfigurePlayback( false, null );
		configure?.Invoke( effect );
		clone.Enabled = true;
		return effect;
	}

	internal static GameObject CloneLight( this SpellVfxPart part, Scene scene, Transform pose, GameObject parent = null )
	{
		using var scope = scene.Push();
		var template = part?.Layers<VfxLightEffect>().FirstOrDefault()?.GameObject;
		GameObject obj;
		if ( part?.UsesLayers == true )
		{
			if ( !template.IsValid() || !template.Enabled || !Visible( scene, template ) )
				return null;
			obj = template.Clone( global::Transform.Zero, parent ?? scene, false );
			var local = template.LocalTransform;
			pose = new Transform( pose.PointToWorld( local.Position ), pose.Rotation * local.Rotation, pose.Scale * local.Scale );
		}
		else
		{
			if ( part.ResolveLight() is not { } prefab )
				return null;
			obj = GameObject.Clone( prefab, global::Transform.Zero, parent, false );
		}
		obj.NetworkMode = NetworkMode.Never;
		obj.WorldTransform = pose;
		return obj;
	}

	internal static List<VfxLightEffect> CloneLights( this SpellVfxPart part, Scene scene, Transform pose, GameObject parent = null, bool enable = true )
	{
		var lights = new List<VfxLightEffect>();
		if ( part is null || !part.UsesLayers )
			return lights;

		using var scope = scene.Push();
		foreach ( var layer in part.Layers<VfxLightEffect>() )
		{
			var template = layer?.GameObject;
			if ( !layer.IsValid() || !layer.Enabled || !template.Enabled || !Visible( scene, template ) )
				continue;

			var clone = template.Clone( global::Transform.Zero, parent ?? scene, false );
			clone.NetworkMode = NetworkMode.Never;
			var local = template.LocalTransform;
			clone.WorldTransform = new Transform( pose.PointToWorld( local.Position * part.AssemblyScale ),
				pose.Rotation * local.Rotation, pose.Scale * local.Scale );
			var light = clone.Components.Get<VfxLightEffect>( FindMode.EverythingInSelf );
			if ( !light.IsValid() )
			{
				clone.Destroy();
				continue;
			}
			if ( enable )
				clone.Enabled = true;
			lights.Add( light );
		}
		return lights;
	}

	internal static void PlayBurst<T>( this SpellVfxPart part, Scene scene, string fallback, Transform pose,
		Action<T> legacy = null ) where T : VfxReviewEffect
	{
		if ( part?.UsesLayers != true )
		{
			part.SpawnLayer( scene, fallback, pose, legacy );
			return;
		}

		var count = part.Layers<VfxReviewEffect>().Count();
		for ( var index = 0; index < count; index++ )
			part.SpawnLayer<VfxReviewEffect>( scene, null, pose, index: index );
	}

	internal static (Color Outer, Color Inner) Tint( this SpellVfxPart part, SpellElement element )
	{
		var palette = ElementalSpellVfx.Colors( element );
		return part is null || part.UsesLayers ? palette : part.Tint( palette );
	}
}
