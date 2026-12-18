using System;
using System.Collections.Generic;
using Sandbox.Clutter;

namespace Shura;

/// <summary>
/// Reapplies per-entry <see cref="ClutterEntry.CastShadows"/> and tags clutter batches with <c>no-ddgi</c>
/// when <see cref="ClutterComponent"/> rebuilds its instanced render batches.
/// </summary>
[Title( "Clutter Render Settings" )]
[Category( "Environment" )]
public sealed class ClutterRenderSettings : Component, Component.ExecuteInEditor
{
	private const string NoDdgiTag = "no-ddgi";

	private ClutterComponent _clutterComponent;
	private ClutterDefinition _cachedClutter;
	private readonly Dictionary<string, bool> _castShadowsByModel = new( StringComparer.OrdinalIgnoreCase );
	private int _lastSceneObjectCount = -1;
	private bool _pendingApply = true;

	protected override void OnEnabled()
	{
		_pendingApply = true;
		ApplyNow();
	}

	protected override void OnStart()
	{
		_pendingApply = true;
		ApplyNow();
	}

	protected override void OnUpdate()
	{
		var sceneObjects = Scene?.SceneWorld?.SceneObjects;
		if ( sceneObjects is null )
			return;

		int count = sceneObjects.Count;
		var clutter = GetClutterComponent()?.Clutter;
		if ( _pendingApply || count != _lastSceneObjectCount || !ReferenceEquals( _cachedClutter, clutter ) )
		{
			ApplyNow();
		}
	}

	/// <summary>Applies <c>CastShadows</c> from the clutter definition and tags matching batches with <c>no-ddgi</c>.</summary>
	public void ApplyNow()
	{
		_pendingApply = false;

		var clutterComponent = GetClutterComponent();
		var clutter = clutterComponent?.Clutter;
		if ( !ReferenceEquals( _cachedClutter, clutter ) )
		{
			RefreshMap( clutter );
		}

		var sceneObjects = Scene?.SceneWorld?.SceneObjects;
		if ( sceneObjects is null )
			return;

		_lastSceneObjectCount = sceneObjects.Count;
		if ( _castShadowsByModel.Count == 0 )
			return;

		foreach ( var sceneObject in sceneObjects )
		{
			if ( sceneObject is not SceneModelInstances batch )
				continue;

			var modelPath = batch.Model?.ResourcePath;
			if ( string.IsNullOrEmpty( modelPath ) )
				continue;

			if ( !_castShadowsByModel.TryGetValue( modelPath, out bool castShadows ) )
				continue;

			batch.Flags.CastShadows = castShadows;
			batch.Tags.Add( NoDdgiTag );
		}
	}

	private ClutterComponent GetClutterComponent()
	{
		if ( !_clutterComponent.IsValid() )
			_clutterComponent = Components.Get<ClutterComponent>( FindMode.EverythingInSelf );
		return _clutterComponent;
	}

	private void RefreshMap( ClutterDefinition clutter )
	{
		_cachedClutter = clutter;
		_castShadowsByModel.Clear();
		if ( clutter?.Entries is null )
			return;

		foreach ( var entry in clutter.Entries )
		{
			var path = entry.Model?.ResourcePath;
			if ( !string.IsNullOrEmpty( path ) )
				_castShadowsByModel[path] = entry.CastShadows;
		}
	}
}
