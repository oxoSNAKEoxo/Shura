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

	[ConVar( "shura_clutter_material_culling", Help = "Use horizontal distance and material fade bounds for clutter batches." )]
	public static bool UseMaterialCulling { get; set; } = true;

	[Property] public bool EnableDistanceFade { get; set; } = false;
	[Property, Range( 0f, 15000f )] public float FadeStartDistance { get; set; } = 1500f;
	[Property, Range( 0f, 20000f )] public float FadeEndDistance { get; set; } = 2500f;

	private ClutterComponent _clutterComponent;
	private ClutterDefinition _cachedClutter;
	private readonly Dictionary<string, bool> _castShadowsByModel = new( StringComparer.OrdinalIgnoreCase );
	private readonly List<SceneModelInstances> _trackedBatches = new();
	private Dictionary<Model, float> _cullDistances;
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

		if ( _pendingApply || _cullDistances is null || count != _lastSceneObjectCount || !ReferenceEquals( _cachedClutter, clutter ) || fadeChanged )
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
		_cullDistances ??= new();
		_trackedBatches.Clear();
		_cullDistances.Clear();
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

	// A volume batch has no per-instance material overrides. The material owns
	// the visible fade. A shorter CPU range must never truncate it, even when
	// an entry has several materials or the layer settings are out of date.
	private float CullDistanceSquared( Model model )
	{
		float end = FadeEndDistance;
		if ( model.Materials.IsDefaultOrEmpty )
			return float.PositiveInfinity;

		foreach ( var material in model.Materials )
		{
			if ( material is null || material.IsError )
				return float.PositiveInfinity;

			float start = material.GetVector4( "g_flClutterFadeStart" ).x;
			float materialEnd = material.GetVector4( "g_flClutterFadeEnd" ).x;
			if ( materialEnd <= start )
				return float.PositiveInfinity;
			end = MathF.Max( end, materialEnd );
		}

		return end * end;
	}

	private void UpdateDistanceCulling()
	{
		if ( _trackedBatches.Count == 0 )
			return;

		var camera = Scene?.Camera;
		if ( !EnableDistanceFade || FadeEndDistance <= 0f || !camera.IsValid() )
		{
			foreach ( var batch in _trackedBatches )
			{
				if ( batch.IsValid() )
					batch.RenderingEnabled = true;
			}
			return;
		}

		Vector3 camPos = camera.WorldPosition;
		float layerEndSq = FadeEndDistance * FadeEndDistance;
		// In the editor a material can reload without rebuilding the batches.
		if ( Scene.IsEditor )
			_cullDistances.Clear();

		foreach ( var batch in _trackedBatches )
		{
			if ( !batch.IsValid() )
			{
				_pendingApply = true;
				continue;
			}

			// Match the shader's horizontal distance, including on steep slopes.
			Vector3 delta = camPos - batch.Bounds.ClosestPoint( camPos );
			if ( !UseMaterialCulling )
			{
				batch.RenderingEnabled = delta.LengthSquared <= layerEndSq;
				continue;
			}

			var model = batch.Model;
			if ( !_cullDistances.TryGetValue( model, out var endSq ) )
			{
				endSq = CullDistanceSquared( model );
				_cullDistances.Add( model, endSq );
			}
			batch.RenderingEnabled = delta.x * delta.x + delta.y * delta.y <= endSq;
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
