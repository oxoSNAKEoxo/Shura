using System;
using Sandbox;

namespace SpellVfx;

public enum SpellElementId : byte
{
	Arcane = 0,
	Fire = 1,
	Water = 2,
	Lightning = 3,
	Corruption = 4
}

public enum SpellPrimitiveId : ushort
{
	Projectile = 0,
	WaveStrike = 1,
	GroundZone = 2,
	DashImpulse = 3,
	AuraStance = 4,
	TetherLink = 5
}

public enum SpellVfxDistanceTier : byte
{
	NearFull = 0,
	MidReduced = 1,
	FarSilhouette = 2,
	Culled = 3
}

public readonly record struct SpellVfxEvent(
	ushort SpellVfxId,
	SpellElementId ElementId,
	Vector3 Position,
	Vector3 Direction );

public struct SpellVfxScalabilityOptions
{
	public const float InchesPerMeter = 39.3701f;

	public int PersistentAvatarVfxCap { get; set; }
	public float GlobalParticleDensity { get; set; }
	public float NearDistanceUnits { get; set; }
	public float MidDistanceUnits { get; set; }

	public static SpellVfxScalabilityOptions Default => new()
	{
		PersistentAvatarVfxCap = 16,
		GlobalParticleDensity = 1.0f,
		NearDistanceUnits = 15f * InchesPerMeter,
		MidDistanceUnits = 30f * InchesPerMeter
	};

	public void Clamp()
	{
		PersistentAvatarVfxCap = Math.Clamp( PersistentAvatarVfxCap, 0, 64 );
		GlobalParticleDensity = Math.Clamp( GlobalParticleDensity, 0.1f, 1.0f );
		NearDistanceUnits = Math.Max( 1f, NearDistanceUnits );
		MidDistanceUnits = Math.Max( NearDistanceUnits, MidDistanceUnits );
	}
}

public struct SpellVfxMetrics
{
	public int ActiveMeshes;
	public int ActiveLights;
	public int ActiveDecals;
	public int OpaqueParticles;
	public int AdditiveParticles;
	public int SparkParticles;
	public int FlameParticles;
	public int CoreParticles;
	public int SmokeParticles;
	public int InstancedTransformsSubmitted;
	public int LastFrameCulledEvents;
	public int WarmupFramesRemaining;
	public int ActiveElementalSlots;
	public int ElementalParticles;
	public int ActiveAudioVoices;
}

public static class SpellVfxBoneAnchor
{
	/// <summary>
	/// Reads a bone's world transform without allocating.
	/// Strictly uses BoneWorldTransforms (ReadOnlySpan) — GetBoneTransforms() is forbidden.
	/// </summary>
	public static bool TryGetBoneWorldTransform( SkinnedModelRenderer renderer, int boneIndex, out Transform worldTransform )
	{
		if ( !renderer.IsValid() || boneIndex < 0 )
		{
			worldTransform = Transform.Zero;
			return false;
		}

		ReadOnlySpan<Transform> bones = renderer.BoneWorldTransforms;
		if ( (uint)boneIndex >= (uint)bones.Length )
		{
			worldTransform = Transform.Zero;
			return false;
		}

		worldTransform = bones[boneIndex];
		return true;
	}
}
