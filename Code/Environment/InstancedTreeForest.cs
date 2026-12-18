using System;
using System.Collections.Generic;
using System.IO;

namespace Shura;

/// <summary>
/// World-space transform data for a single instanced tree.
/// </summary>
public sealed class TreeInstance
{
	[Property] public Vector3 Position { get; set; }
	[Property] public Rotation Rotation { get; set; } = Rotation.Identity;
	[Property] public float Scale { get; set; } = 1f;
}

/// <summary>
/// Group of tree instances sharing the same <see cref="Model"/> for GPU instancing.
/// </summary>
public sealed class TreeModelGroup
{
	[Property] public Model Model { get; set; }
	[Property] public Model ImpostorModel { get; set; }
	[Property] public List<TreeInstance> Instances { get; set; } = new();
}

/// <summary>
/// Renders trees via GPU-driven <see cref="SceneModelInstances"/> batches while creating reliable static
/// capsule <see cref="PhysicsBody"/> colliders directly in the scene's <see cref="PhysicsWorld"/>.
/// </summary>
[Title( "Instanced Tree Forest" )]
[Category( "Environment" )]
public sealed class InstancedTreeForest : Component, Component.ExecuteInEditor
{
	private const string NoDdgiTag = "no-ddgi";
	private const string ShadowFadeStartAttr = "ShuraShadowFadeStart";
	private const string ShadowFadeEndAttr = "ShuraShadowFadeEnd";
	private const string ShadowUnshadowedDiffuseAttr = "ShuraShadowUnshadowedDiffuse";
	private const string ImpostorDiffuseScaleAttr = "ShuraImpostorDiffuseScale";
	private const string ImpostorSpecularScaleAttr = "ShuraImpostorSpecularScale";
	private const string GlobalSpecFillAttr = "ShuraGlobalSpecFillEnabled";
	private const float PartitionUpdateStep = 200f;

	[Property] public List<TreeModelGroup> Groups { get; set; } = new();

	[Property, Group( "Rendering" )] public bool CastShadows { get; set; } = true;
	[Property, Group( "Rendering" ), Range( 512f, 8192f )] public float ChunkSize { get; set; } = 2048f;
	[Property, Group( "Rendering" ), Range( 0f, 20000f )] public float ShadowFadeStart { get; set; } = 4000f;
	[Property, Group( "Rendering" ), Range( 0f, 20000f )] public float ShadowDistance { get; set; } = 5500f;
	[Property, Group( "Rendering" ), Range( 0.2f, 1f )] public float UnshadowedDiffuseScale { get; set; } = 0.55f;
	[Property, Group( "Rendering" )] public bool ExcludeFromDdgi { get; set; } = true;
	[Property, Group( "Rendering" )] public bool EnableDistanceFade { get; set; } = false;
	[Property, Group( "Rendering" ), Range( 0f, 20000f )] public float FadeStartDistance { get; set; } = 8000f;
	[Property, Group( "Rendering" ), Range( 0f, 25000f )] public float FadeEndDistance { get; set; } = 12000f;

	[Property, Group( "Impostors" )] public bool EnableImpostors { get; set; } = true;
	[Property, Group( "Impostors" ), Range( 500f, 30000f )] public float ImpostorStartDistance { get; set; } = 8000f;
	[Property, Group( "Impostors" ), Range( 500f, 35000f )] public float ImpostorEndDistance { get; set; } = 9500f;
	[Property, Group( "Impostors" ), Range( 0.2f, 1.5f )] public float ImpostorDiffuseScale { get; set; } = 0.85f;
	[Property, Group( "Impostors" ), Range( 0f, 1f )] public float ImpostorSpecularScale { get; set; } = 0.25f;

	[Property, Group( "Collisions" )] public bool EnableCollisions { get; set; } = true;
	[Property, Group( "Collisions" )] public Vector3 CapsuleStart { get; set; } = Vector3.Zero;
	[Property, Group( "Collisions" )] public Vector3 CapsuleEnd { get; set; } = new Vector3( 0f, 0f, 260f );
	[Property, Group( "Collisions" )] public float CapsuleRadius { get; set; } = 24f;

	private sealed class ForestChunk
	{
		public Model DetailModel;
		public Transform[] Transforms;
		public SceneModelInstances DetailBatch;
		public BBox Bounds;
		public bool HasImpostor;
		public bool IsPartial;
	}

	private sealed class ImpostorGroupBatch
	{
		public Model ImpostorModel;
		public Transform[] AllTransforms;
		public SceneModelInstances Batch;
	}

	private readonly List<ForestChunk> _chunks = new();
	private readonly List<ImpostorGroupBatch> _impostorGroups = new();
	private readonly List<Transform> _filteredScratch = new();
	private readonly List<PhysicsBody> _bodies = new();
	private Vector3 _lastPartitionCamPos = new( float.NaN, float.NaN, float.NaN );
	private float _lastChunkSize = -1f;
	private bool _lastEnableDistanceFade;
	private float _lastFadeStartDistance;
	private float _lastFadeEndDistance;
	private bool _lastCastShadows;
	private float _lastShadowFadeStart;
	private float _lastShadowDistance;
	private float _lastUnshadowedDiffuseScale;
	private bool _lastEnableImpostors;
	private float _lastImpostorStartDistance;
	private float _lastImpostorEndDistance;
	private float _lastImpostorDiffuseScale;
	private float _lastImpostorSpecularScale;
	private int _lastImpostorModelHash;

	protected override void OnEnabled()
	{
		Rebuild();
	}

	protected override void OnDisabled()
	{
		Cleanup();
	}

	protected override void OnDestroy()
	{
		Cleanup();
	}

	protected override void OnUpdate()
	{
		if ( _chunks.Count == 0 )
			return;

		int impostorModelHash = ComputeImpostorModelHash();
		if ( MathF.Abs( _lastChunkSize - ChunkSize ) > 0.5f
			|| _lastEnableImpostors != EnableImpostors
			|| _lastImpostorModelHash != impostorModelHash )
		{
			Rebuild();
			return;
		}

		bool attrsChanged = _lastEnableDistanceFade != EnableDistanceFade
			|| MathF.Abs( _lastFadeStartDistance - FadeStartDistance ) > 0.01f
			|| MathF.Abs( _lastFadeEndDistance - FadeEndDistance ) > 0.01f
			|| _lastCastShadows != CastShadows
			|| MathF.Abs( _lastShadowFadeStart - ShadowFadeStart ) > 0.01f
			|| MathF.Abs( _lastShadowDistance - ShadowDistance ) > 0.01f
			|| MathF.Abs( _lastUnshadowedDiffuseScale - UnshadowedDiffuseScale ) > 0.005f
			|| MathF.Abs( _lastImpostorStartDistance - ImpostorStartDistance ) > 0.01f
			|| MathF.Abs( _lastImpostorEndDistance - ImpostorEndDistance ) > 0.01f
			|| MathF.Abs( _lastImpostorDiffuseScale - ImpostorDiffuseScale ) > 0.005f
			|| MathF.Abs( _lastImpostorSpecularScale - ImpostorSpecularScale ) > 0.005f;

		if ( attrsChanged )
		{
			SyncCachedProperties();
			ApplyBatchAttributes();
			_lastPartitionCamPos = new Vector3( float.NaN, float.NaN, float.NaN );
		}

		UpdateChunkVisibility();
	}

	/// <summary>Deletes all active render batches and static physics bodies created by this component.</summary>
	public void Cleanup()
	{
		foreach ( var chunk in _chunks )
		{
			if ( chunk.DetailBatch.IsValid() )
				chunk.DetailBatch.Delete();
			chunk.DetailBatch = null;
		}
		_chunks.Clear();

		foreach ( var group in _impostorGroups )
		{
			if ( group.Batch.IsValid() )
				group.Batch.Delete();
			group.Batch = null;
		}
		_impostorGroups.Clear();
		_lastPartitionCamPos = new Vector3( float.NaN, float.NaN, float.NaN );

		foreach ( var body in _bodies )
		{
			if ( body.IsValid() )
				body.Remove();
		}
		_bodies.Clear();
	}

	/// <summary>Rebuilds all <see cref="SceneModelInstances"/> render batches and static capsule physics bodies.</summary>
	[Button( "Rebuild Forest" )]
	public void Rebuild()
	{
		Cleanup();
		SyncCachedProperties();

		if ( Scene?.SceneWorld is null || Groups is null )
			return;

		var physicsWorld = EnableCollisions ? Scene.PhysicsWorld : null;
		bool useChunks = ChunkSize > 0f;

		foreach ( var group in Groups )
		{
			if ( group?.Model is null || group.Instances is null || group.Instances.Count == 0 )
				continue;

			var chunks = new Dictionary<(int x, int y), List<Transform>>();
			foreach ( var inst in group.Instances )
			{
				var key = useChunks
					? ((int)MathF.Floor( inst.Position.x / ChunkSize ), (int)MathF.Floor( inst.Position.y / ChunkSize ))
					: (0, 0);

				if ( !chunks.TryGetValue( key, out var list ) )
				{
					list = new List<Transform>();
					chunks[key] = list;
				}

				list.Add( new Transform( inst.Position, inst.Rotation, inst.Scale ) );
			}

			BBox modelBounds = group.Model.Bounds;
			float baseRadius = MathF.Max(
				MathF.Max( MathF.Abs( modelBounds.Mins.x ), MathF.Abs( modelBounds.Maxs.x ) ),
				MathF.Max( MathF.Abs( modelBounds.Mins.y ), MathF.Abs( modelBounds.Maxs.y ) ) );

			var allGroupTransforms = EnableImpostors && group.ImpostorModel is not null
				? new List<Transform>( group.Instances.Count )
				: null;

			foreach ( var chunkTransforms in chunks.Values )
			{
				var transformArray = chunkTransforms.ToArray();
				allGroupTransforms?.AddRange( transformArray );

				BBox chunkBounds = default;
				bool hasBounds = false;
				foreach ( var t in transformArray )
				{
					float s = t.Scale.x;
					float r = baseRadius * s;
					var instBox = new BBox(
						t.Position + new Vector3( -r, -r, modelBounds.Mins.z * s ),
						t.Position + new Vector3( r, r, modelBounds.Maxs.z * s ) );
					chunkBounds = hasBounds ? chunkBounds.AddBBox( instBox ) : instBox;
					hasBounds = true;
				}

				_chunks.Add( new ForestChunk
				{
					DetailModel = group.Model,
					Transforms = transformArray,
					DetailBatch = null,
					Bounds = chunkBounds,
					HasImpostor = allGroupTransforms is not null
				} );
			}

			if ( allGroupTransforms is not null && allGroupTransforms.Count > 0 )
			{
				_impostorGroups.Add( new ImpostorGroupBatch
				{
					ImpostorModel = group.ImpostorModel,
					AllTransforms = allGroupTransforms.ToArray(),
					Batch = null
				} );
			}

			if ( physicsWorld is null )
				continue;

			foreach ( var inst in group.Instances )
			{
				float s = MathF.Max( inst.Scale, 0.01f );
				var body = new PhysicsBody( physicsWorld );
				body.BodyType = PhysicsBodyType.Static;
				body.Transform = new Transform( inst.Position, inst.Rotation, 1f );
				var shape = body.AddCapsuleShape( CapsuleStart * s, CapsuleEnd * s, CapsuleRadius * s, false );
				shape.Tags.Add( "solid" );
				_bodies.Add( body );
			}
		}

		ApplyBatchAttributes();
		UpdateChunkVisibility();
	}

	/// <summary>Auto-links generated impostor models from <c>models/vegetation/impostors/</c> to each tree group and rebuilds.</summary>
	[Button( "Auto-Link Impostor Models" )]
	public void AutoLinkImpostorModels()
	{
		if ( Groups is null )
			return;

		foreach ( var group in Groups )
		{
			var path = group?.Model?.ResourcePath;
			if ( string.IsNullOrEmpty( path ) )
				continue;

			string stem = Path.GetFileNameWithoutExtension( path );
			string impostorPath = $"models/vegetation/impostors/{stem}_impostor.vmdl";
			var impostor = Model.Load( impostorPath );
			if ( impostor is not null )
				group.ImpostorModel = impostor;
		}

		Rebuild();
	}

	private int ComputeImpostorModelHash()
	{
		if ( Groups is null )
			return 0;

		var hash = new HashCode();
		foreach ( var group in Groups )
			hash.Add( group?.ImpostorModel?.ResourcePath ?? string.Empty );
		return hash.ToHashCode();
	}

	private void SyncCachedProperties()
	{
		_lastChunkSize = ChunkSize;
		_lastEnableDistanceFade = EnableDistanceFade;
		_lastFadeStartDistance = FadeStartDistance;
		_lastFadeEndDistance = FadeEndDistance;
		_lastCastShadows = CastShadows;
		_lastShadowFadeStart = ShadowFadeStart;
		_lastShadowDistance = ShadowDistance;
		_lastUnshadowedDiffuseScale = UnshadowedDiffuseScale;
		_lastEnableImpostors = EnableImpostors;
		_lastImpostorStartDistance = ImpostorStartDistance;
		_lastImpostorEndDistance = ImpostorEndDistance;
		_lastImpostorDiffuseScale = ImpostorDiffuseScale;
		_lastImpostorSpecularScale = ImpostorSpecularScale;
		_lastImpostorModelHash = ComputeImpostorModelHash();
	}

	private void ApplyBatchAttributes()
	{
		bool useShadowFade = CastShadows && ShadowDistance > 0f && ShadowDistance > ShadowFadeStart;
		float shadowStart = useShadowFade ? ShadowFadeStart : 0f;
		float shadowEnd = useShadowFade ? ShadowDistance : 0f;

		// SceneModelInstances does not forward per-object Attributes to Borealis, so publish forest shader settings on Scene.RenderAttributes.
		if ( Scene?.RenderAttributes is { } attrs )
		{
			attrs.Set( ShadowFadeStartAttr, shadowStart );
			attrs.Set( ShadowFadeEndAttr, shadowEnd );
			attrs.Set( ShadowUnshadowedDiffuseAttr, UnshadowedDiffuseScale );
			attrs.Set( ImpostorDiffuseScaleAttr, ImpostorDiffuseScale );
			attrs.Set( ImpostorSpecularScaleAttr, ImpostorSpecularScale );
			attrs.Set( GlobalSpecFillAttr, 1.0f );
		}
	}

	private void EnsureDetailBatch( ForestChunk chunk, Transform[] instances, bool isPartial )
	{
		bool created = !chunk.DetailBatch.IsValid();
		if ( created )
		{
			var batch = new SceneModelInstances( Scene.SceneWorld, chunk.DetailModel );
			batch.Transform = global::Transform.Zero;
			batch.Flags.IsStatic = true;
			if ( ExcludeFromDdgi )
				batch.Tags.Add( NoDdgiTag );
			chunk.DetailBatch = batch;
		}

		if ( created || isPartial || chunk.IsPartial )
		{
			chunk.DetailBatch.SetInstances( instances );
			chunk.IsPartial = isPartial;
		}
		chunk.DetailBatch.RenderingEnabled = true;
	}

	private static void DeleteDetailBatch( ForestChunk chunk )
	{
		if ( chunk.DetailBatch.IsValid() )
			chunk.DetailBatch.Delete();
		chunk.DetailBatch = null;
		chunk.IsPartial = false;
	}

	private void UpdateChunkVisibility()
	{
		if ( _chunks.Count == 0 )
			return;

		var camera = Scene?.Camera;
		if ( !camera.IsValid() )
		{
			foreach ( var chunk in _chunks )
			{
				EnsureDetailBatch( chunk, chunk.Transforms, isPartial: false );
				if ( chunk.DetailBatch.IsValid() )
					chunk.DetailBatch.Flags.CastShadows = CastShadows;
			}
			foreach ( var group in _impostorGroups )
			{
				if ( group.Batch.IsValid() )
					group.Batch.Delete();
				group.Batch = null;
			}
			return;
		}

		Vector3 camPos = camera.WorldPosition;
		UpdatePartition( camPos, force: float.IsNaN( _lastPartitionCamPos.x ) );

		bool limitShadows = CastShadows && ShadowDistance > 0f;
		float shadowDistSq = ShadowDistance * ShadowDistance;
		foreach ( var chunk in _chunks )
		{
			if ( !chunk.DetailBatch.IsValid() )
				continue;

			Vector3 closest = chunk.Bounds.ClosestPoint( camPos );
			float dx = camPos.x - closest.x;
			float dy = camPos.y - closest.y;
			float minDistSq = dx * dx + dy * dy;
			chunk.DetailBatch.Flags.CastShadows = CastShadows && (!limitShadows || minDistSq <= shadowDistSq);
		}
	}

	private void UpdatePartition( Vector3 camPos, bool force )
	{
		if ( !force )
		{
			float dxCam = camPos.x - _lastPartitionCamPos.x;
			float dyCam = camPos.y - _lastPartitionCamPos.y;
			if ( dxCam * dxCam + dyCam * dyCam < PartitionUpdateStep * PartitionUpdateStep )
				return;
		}

		_lastPartitionCamPos = camPos;

		bool cullDistance = EnableDistanceFade && FadeEndDistance > 0f;
		float fadeEndSq = FadeEndDistance * FadeEndDistance;
		bool useImpostors = EnableImpostors && ImpostorStartDistance > 0f;
		float switchDistSq = ImpostorStartDistance * ImpostorStartDistance;

		foreach ( var chunk in _chunks )
		{
			Vector3 closest = chunk.Bounds.ClosestPoint( camPos );
			float dx = camPos.x - closest.x;
			float dy = camPos.y - closest.y;
			float minDistSq = dx * dx + dy * dy;
			float maxDistSq = MaxHorizontalCornerDistSq( chunk.Bounds, camPos );

			if ( cullDistance && minDistSq > fadeEndSq )
			{
				DeleteDetailBatch( chunk );
				continue;
			}

			if ( chunk.HasImpostor && useImpostors )
			{
				if ( minDistSq >= switchDistSq )
				{
					DeleteDetailBatch( chunk );
				}
				else if ( maxDistSq < switchDistSq && (!cullDistance || maxDistSq <= fadeEndSq) )
				{
					EnsureDetailBatch( chunk, chunk.Transforms, isPartial: false );
				}
				else
				{
					_filteredScratch.Clear();
					foreach ( var t in chunk.Transforms )
					{
						float tdx = camPos.x - t.Position.x;
						float tdy = camPos.y - t.Position.y;
						float dSq = tdx * tdx + tdy * tdy;
						if ( dSq < switchDistSq && (!cullDistance || dSq <= fadeEndSq) )
							_filteredScratch.Add( t );
					}

					if ( _filteredScratch.Count == 0 )
						DeleteDetailBatch( chunk );
					else
						EnsureDetailBatch( chunk, _filteredScratch.ToArray(), isPartial: true );
				}
			}
			else
			{
				if ( !cullDistance || maxDistSq <= fadeEndSq )
				{
					EnsureDetailBatch( chunk, chunk.Transforms, isPartial: false );
				}
				else
				{
					_filteredScratch.Clear();
					foreach ( var t in chunk.Transforms )
					{
						float tdx = camPos.x - t.Position.x;
						float tdy = camPos.y - t.Position.y;
						if ( tdx * tdx + tdy * tdy <= fadeEndSq )
							_filteredScratch.Add( t );
					}

					if ( _filteredScratch.Count == 0 )
						DeleteDetailBatch( chunk );
					else
						EnsureDetailBatch( chunk, _filteredScratch.ToArray(), isPartial: true );
				}
			}
		}

		foreach ( var group in _impostorGroups )
		{
			if ( !useImpostors )
			{
				if ( group.Batch.IsValid() )
					group.Batch.Delete();
				group.Batch = null;
				continue;
			}

			_filteredScratch.Clear();
			foreach ( var t in group.AllTransforms )
			{
				float dx = camPos.x - t.Position.x;
				float dy = camPos.y - t.Position.y;
				float distSq = dx * dx + dy * dy;
				if ( distSq >= switchDistSq && (!cullDistance || distSq <= fadeEndSq) )
					_filteredScratch.Add( t );
			}

			if ( _filteredScratch.Count == 0 )
			{
				if ( group.Batch.IsValid() )
					group.Batch.Delete();
				group.Batch = null;
				continue;
			}

			if ( !group.Batch.IsValid() )
			{
				var batch = new SceneModelInstances( Scene.SceneWorld, group.ImpostorModel );
				batch.Transform = global::Transform.Zero;
				batch.Flags.CastShadows = false;
				batch.Flags.IsStatic = true;
				if ( ExcludeFromDdgi )
					batch.Tags.Add( NoDdgiTag );
				group.Batch = batch;
			}

			group.Batch.SetInstances( _filteredScratch.ToArray() );
		}
	}

	private static float MaxHorizontalCornerDistSq( BBox bounds, Vector3 camPos )
	{
		float dx0 = camPos.x - bounds.Mins.x;
		float dx1 = camPos.x - bounds.Maxs.x;
		float dy0 = camPos.y - bounds.Mins.y;
		float dy1 = camPos.y - bounds.Maxs.y;
		return MathF.Max( dx0 * dx0, dx1 * dx1 ) + MathF.Max( dy0 * dy0, dy1 * dy1 );
	}

	/// <summary>Collects child GameObjects with a <see cref="ModelRenderer"/>, appends them to <see cref="Groups"/>, destroys the children, and rebuilds.</summary>
	[Button( "Bake Child Tree Prefabs" )]
	public void BakeChildTreePrefabs()
	{
		if ( GameObject is null )
			return;

		Groups ??= new List<TreeModelGroup>();
		var groupsByPath = new Dictionary<string, TreeModelGroup>( StringComparer.OrdinalIgnoreCase );
		foreach ( var existing in Groups )
		{
			var path = existing?.Model?.ResourcePath;
			if ( !string.IsNullOrEmpty( path ) && !groupsByPath.ContainsKey( path ) )
				groupsByPath[path] = existing;
		}

		var children = new List<GameObject>( GameObject.Children );
		foreach ( var child in children )
		{
			if ( !child.IsValid() )
				continue;

			var renderer = child.Components.Get<ModelRenderer>( FindMode.EverythingInSelf );
			var model = renderer?.Model;
			if ( model is null || string.IsNullOrEmpty( model.ResourcePath ) )
				continue;

			if ( !groupsByPath.TryGetValue( model.ResourcePath, out var group ) )
			{
				group = new TreeModelGroup { Model = model };
				groupsByPath[model.ResourcePath] = group;
				Groups.Add( group );
			}

			group.Instances.Add( new TreeInstance
			{
				Position = child.WorldPosition,
				Rotation = child.WorldRotation,
				Scale = child.WorldScale.x
			} );

			child.Destroy();
		}

		Rebuild();
	}
}
