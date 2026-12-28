using System;
using System.Runtime.InteropServices;
using Sandbox;
using Sandbox.Rendering;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	private const int MaxUnifiedGpuVertices = 262_144;
	private const int MaxGpuOctagonInstances = 4096;
	private const int OctagonBucketCount = 4; // 0 = Smoke, 1 = Flame, 2 = ZoneFlame, 3 = Core

	[StructLayout( LayoutKind.Sequential )]
	private struct GpuOctagonInstance
	{
		public Vector4 CenterAndAlpha; // xyz = worldPos, w = particleAlpha
		public Vector4 RightAndFrame;  // xyz = halfRight, w = frameCursor
		public Vector4 UpAndUnused;    // xyz = halfUp, w = 0
		public Vector4 ParticleData;   // x = intensityScale, y = heatBias, z = apparentFraction, w = viewDepth
	}

	private GpuBuffer<Vertex> _gpuUnifiedVertices;
	private GpuBuffer<GpuOctagonInstance> _gpuOctagonInstances;
	private GpuBuffer<GpuBuffer.IndirectDrawArguments> _gpuOctagonIndirectArgs;
	private readonly GpuOctagonInstance[] _octagonStaging = new GpuOctagonInstance[MaxGpuOctagonInstances];
	private readonly GpuBuffer.IndirectDrawArguments[] _octagonIndirectStaging = new GpuBuffer.IndirectDrawArguments[OctagonBucketCount];
	private readonly RenderAttributes[] _octagonBucketAttrs =
	{
		new(), new(), new(), new()
	};

	private int _gpuUnifiedVertexCursor;
	private int _gpuOctagonCursor;
	private CommandList _activeDrawCmd;
	private bool _overrideCamera;
	private Vector3 _overrideCamPos;
	private Rotation _overrideCamRot;
	private Vector3 _overrideCamFwd;

	private void InitializeGpuGeometry()
	{
		if ( Application.IsHeadless || _gpuUnifiedVertices is not null )
			return;
		_gpuUnifiedVertices = new GpuBuffer<Vertex>( MaxUnifiedGpuVertices, GpuBuffer.UsageFlags.Vertex, "SpellVfx_UnifiedVertices" );
		_gpuOctagonInstances = new GpuBuffer<GpuOctagonInstance>( MaxGpuOctagonInstances, GpuBuffer.UsageFlags.Structured, "SpellVfx_OctagonInstances" );
		_gpuOctagonIndirectArgs = new GpuBuffer<GpuBuffer.IndirectDrawArguments>( OctagonBucketCount,
			GpuBuffer.UsageFlags.Structured | GpuBuffer.UsageFlags.IndirectDrawArguments, "SpellVfx_OctagonIndirectArgs" );
		for ( int i = 0; i < OctagonBucketCount; i++ )
		{
			_octagonBucketAttrs[i].Set( "OctagonInstances", _gpuOctagonInstances );
		}
	}

	private void DisposeGpuGeometry()
	{
		_gpuUnifiedVertices?.Dispose();
		_gpuOctagonInstances?.Dispose();
		_gpuOctagonIndirectArgs?.Dispose();
		_gpuUnifiedVertices = null;
		_gpuOctagonInstances = null;
		_gpuOctagonIndirectArgs = null;
		_gpuUnifiedVertexCursor = 0;
		_gpuOctagonCursor = 0;
		_activeDrawCmd = null;
		_overrideCamera = false;
	}

	private void GetDrawCamera( out Vector3 pos, out Rotation rot, out Vector3 fwd )
	{
		if ( _overrideCamera )
		{
			pos = _overrideCamPos;
			rot = _overrideCamRot;
			fwd = _overrideCamFwd;
			return;
		}
		pos = Graphics.CameraPosition;
		rot = Graphics.CameraRotation;
		fwd = rot.Forward;
	}

	private void SubmitVertices( Vertex[] vertices, int count, Material material )
	{
		if ( count <= 0 || material is null )
			return;

		if ( _activeDrawCmd is null || _gpuUnifiedVertices is null )
		{
			Graphics.Draw( vertices.AsSpan( 0, count ), count, material, null, Graphics.PrimitiveType.Triangles );
			return;
		}

		if ( _gpuUnifiedVertexCursor + count > MaxUnifiedGpuVertices )
			return;

		int start = _gpuUnifiedVertexCursor;
		_gpuUnifiedVertices.SetData( vertices.AsSpan( 0, count ), start );
		_gpuUnifiedVertexCursor += count;
		_activeDrawCmd.Draw( _gpuUnifiedVertices, material, start, count, null, Graphics.PrimitiveType.Triangles );
	}

	private Material GetGpuOctagonMaterial( SpritePoolMode mode ) => mode switch
	{
		SpritePoolMode.Smoke => Manifest.FireSmokeGpuMaterial,
		SpritePoolMode.Flame => Manifest.FireFlameGpuMaterial,
		SpritePoolMode.ZoneFlame => Manifest.FireZoneFlameGpuMaterial,
		SpritePoolMode.Core => Manifest.FireCoreGpuMaterial,
		_ => null
	};

	private static int GetOctagonBucketIndex( SpritePoolMode mode ) => mode switch
	{
		SpritePoolMode.Smoke => 0,
		SpritePoolMode.Flame => 1,
		SpritePoolMode.ZoneFlame => 2,
		SpritePoolMode.Core => 3,
		_ => 0
	};

	/// <summary>
	/// Records the exact original translucency stack inside a single CommandList,
	/// eliminating SceneCustomObject ("Borealis custom object extract") while preserving
	/// Smoke -> Halos/Ribbons -> Flames -> ZoneFlame -> Core -> Sparks (GPU Indirect) -> Lightning -> Water.
	/// Octagon sprite pools use 1 instance (64 B) instead of 18 vertices (1368 B) = 21x less CPU/upload.
	/// </summary>
	private void RecordUnifiedTranslucentPass( ref SparkCameraEntry entry )
	{
		if ( _gpuUnifiedVertices is null )
			InitializeGpuGeometry();

		CommandList cmd = entry.CommandList;
		CameraComponent camera = entry.Camera;
		_activeDrawCmd = cmd;
		_overrideCamera = true;
		_overrideCamPos = camera.WorldPosition;
		_overrideCamRot = camera.WorldRotation;
		_overrideCamFwd = _overrideCamRot.Forward;
		_gpuOctagonCursor = 0;

		try
		{
			DrawOctagonAtlasPool( _smokeParticlePool, _smokeVertices, _smokeMaterial, SpritePoolMode.Smoke );
			DrawFireAuraHalos();
			DrawFireTrailRibbons();
			DrawFireTrailFlames();
			DrawOctagonAtlasPool( _flameParticlePool, _flameVertices, _flameMaterial, SpritePoolMode.Flame );
			DrawOctagonAtlasPool( _flameParticlePool, _flameVertices, _zoneFlameMaterial, SpritePoolMode.ZoneFlame );
			DrawOctagonAtlasPool( _coreParticlePool, _coreVertices, _coreMaterial, SpritePoolMode.Core );

			if ( _gpuOctagonCursor > 0 && _gpuOctagonInstances is not null )
			{
				_gpuOctagonInstances.SetData( _octagonStaging.AsSpan( 0, _gpuOctagonCursor ), 0 );
			}
			if ( _gpuOctagonIndirectArgs is not null )
			{
				_gpuOctagonIndirectArgs.SetData( _octagonIndirectStaging.AsSpan( 0, OctagonBucketCount ), 0 );
			}

			// Draw GPU Compute Sparks in their exact original layer position (after Core, before Lightning/Water).
			cmd.DrawInstancedIndirect( _sparkGpuMaterial, _gpuSparkIndirectArgs, 0, entry.Attributes, Graphics.PrimitiveType.Triangles );

			DrawElementalVfx();
		}
		finally
		{
			_activeDrawCmd = null;
			_overrideCamera = false;
		}
	}

	private void RecordOctagonBucketDraw( SpritePoolMode mode, int startInstance, int instanceCount )
	{
		Material gpuMat = GetGpuOctagonMaterial( mode );
		int bucket = GetOctagonBucketIndex( mode );
		if ( gpuMat is null || _activeDrawCmd is null || _gpuOctagonIndirectArgs is null || instanceCount <= 0 )
		{
			_octagonIndirectStaging[bucket] = default;
			return;
		}

		_octagonIndirectStaging[bucket] = new GpuBuffer.IndirectDrawArguments
		{
			VertexCount = OctagonVerticesPerParticle,
			InstanceCount = (uint)instanceCount,
			FirstVertex = 0,
			FirstInstance = 0
		};
		_octagonBucketAttrs[bucket].Set( "InstanceOffset", startInstance );
		_activeDrawCmd.DrawInstancedIndirect( gpuMat, _gpuOctagonIndirectArgs, (uint)bucket, _octagonBucketAttrs[bucket], Graphics.PrimitiveType.Triangles );
	}
}
