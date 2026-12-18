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

	[Property] public bool EnableDistanceFade { get; set; } = false;
	[Property, Range( 0f, 15000f )] public float FadeStartDistance { get; set; } = 1500f;
	[Property, Range( 0f, 20000f )] public float FadeEndDistance { get; set; } = 2500f;

	private ClutterComponent _clutterComponent;
	private ClutterDefinition _cachedClutter;
	private readonly Dictionary<string, bool> _castShadowsByModel = new( StringComparer.OrdinalIgnoreCase );
	private readonly List<SceneModelInstances> _trackedBatches = new();
	private int _lastSceneObjectCount = -1;
	private bool _lastEnableDistanceFade;
	private float _lastFadeStartDistance;
	private float _lastFadeEndDistance;
	private bool _pendingApply = true;

	protected override void OnEnabled()
	{
		_pendingApply = true;
		ApplyNow();
	}

	protected override void OnDisabled()
	{
		foreach ( var batch in _trackedBatches )
		{
			if ( !batch.IsValid() )
				continue;

			batch.RenderingEnabled = true;
		}

		_trackedBatches.Clear();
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
		bool fadeChanged = _lastEnableDistanceFade != EnableDistanceFade
			|| MathF.Abs( _lastFadeStartDistance - FadeStartDistance ) > 0.01f
			|| MathF.Abs( _lastFadeEndDistance - FadeEndDistance ) > 0.01f;

		if ( _pendingApply || count != _lastSceneObjectCount || !ReferenceEquals( _cachedClutter, clutter ) || fadeChanged )
		{
			ApplyNow();
			return;
		}

		if ( EnableDistanceFade )
		{
			UpdateDistanceCulling();
		}
	}

	/// <summary>Applies <c>CastShadows</c>, <c>no-ddgi</c>, and distance fade/culling to matching clutter batches.</summary>
	public void ApplyNow()
	{
		_pendingApply = false;
		_lastEnableDistanceFade = EnableDistanceFade;
		_lastFadeStartDistance = FadeStartDistance;
		_lastFadeEndDistance = FadeEndDistance;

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
		_trackedBatches.Clear();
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
			batch.Flags.IsStatic = true;
			batch.Tags.Add( NoDdgiTag );
			if ( !EnableDistanceFade )
				batch.RenderingEnabled = true;

			_trackedBatches.Add( batch );
		}

		UpdateDistanceCulling();
	}

	private void UpdateDistanceCulling()
	{
		if ( _trackedBatches.Count == 0 )
			return;

		if ( !EnableDistanceFade || FadeEndDistance <= 0f || !TryGetCameraPosition( out Vector3 camPos ) )
		{
			foreach ( var batch in _trackedBatches )
			{
				if ( batch.IsValid() )
					batch.RenderingEnabled = true;
			}
			return;
		}

		float endSq = FadeEndDistance * FadeEndDistance;

		foreach ( var batch in _trackedBatches )
		{
			if ( !batch.IsValid() )
				continue;

			Vector3 closest = batch.Bounds.ClosestPoint( camPos );
			batch.RenderingEnabled = (camPos - closest).LengthSquared <= endSq;
		}
	}

	private bool TryGetCameraPosition( out Vector3 camPos )
	{
		var camera = Scene?.Camera;
		if ( camera.IsValid() )
		{
			camPos = camera.WorldPosition;
			return true;
		}

		if ( Scene?.IsEditor == true )
		{
			camPos = Gizmo.CameraTransform.Position;
			return true;
		}

		camPos = default;
		return false;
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
