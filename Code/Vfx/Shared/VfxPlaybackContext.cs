using System;

namespace Shura;

/// <summary>Données observables qu'une technique fournit à une composition visuelle.</summary>
public sealed record VfxPlaybackContext
{
	public Scene Scene { get; init; }
	public GameObject Caster { get; init; }
	public GameObject Target { get; init; }
	public Vector3 Origin { get; init; }
	public Vector3 Direction { get; init; } = Vector3.Forward;
	public Vector3 ContactPoint { get; init; }
	public Vector3 ContactNormal { get; init; } = Vector3.Up;
	public float Charge01 { get; init; } = 1f;
	public Vector3 ZoneSizeCm { get; init; }
	public float ActorSpeed { get; init; }
	public int Seed { get; init; }
	public double Timestamp { get; init; }
	public Dictionary<string, Transform> Attachments { get; init; } = new( StringComparer.OrdinalIgnoreCase );

	public VfxPlaybackContext WithAttachment( string name, Transform pose )
	{
		Attachments[name] = pose;
		return this;
	}

	internal Transform Resolve( VfxAttachmentMode attachment, string attachmentName )
	{
		var pose = attachment switch
		{
			VfxAttachmentMode.Caster when Caster.IsValid() => Caster.WorldTransform,
			VfxAttachmentMode.Target when Target.IsValid() => Target.WorldTransform,
			VfxAttachmentMode.ContactPoint => new Transform( ContactPoint, Facing( Direction, ContactNormal ) ),
			VfxAttachmentMode.NamedAttachment when Attachments.TryGetValue( attachmentName ?? string.Empty, out var named ) => named,
			_ => new Transform( Origin, Facing( Direction, ContactNormal ) )
		};
		return pose;
	}

	internal float Scalar( VfxScalarSource source ) => source switch
	{
		VfxScalarSource.Charge01 => Charge01,
		VfxScalarSource.ZoneSizeXCm => ZoneSizeCm.x,
		VfxScalarSource.ZoneSizeYCm => ZoneSizeCm.y,
		VfxScalarSource.ZoneSizeZCm => ZoneSizeCm.z,
		VfxScalarSource.ActorSpeed => ActorSpeed,
		_ => 1f
	};

	private static Rotation Facing( Vector3 direction, Vector3 normal )
	{
		var forward = direction.LengthSquared > 0.0001f ? direction.Normal
			: normal.LengthSquared > 0.0001f ? normal.Normal : Vector3.Forward;
		var up = normal.LengthSquared > 0.0001f ? normal.Normal : Vector3.Up;
		if ( MathF.Abs( Vector3.Dot( forward, up ) ) > 0.98f )
			up = MathF.Abs( forward.z ) > 0.98f ? Vector3.Left : Vector3.Up;
		return Rotation.LookAt( forward, up );
	}
}

public enum VfxAttachmentMode
{
	Origin,
	Caster,
	Target,
	ContactPoint,
	NamedAttachment
}

public enum VfxScalarSource
{
	One,
	Charge01,
	ZoneSizeXCm,
	ZoneSizeYCm,
	ZoneSizeZCm,
	ActorSpeed
}

public static class VfxEvents
{
	public const string Activate = "activate";
	public const string ChargeStarted = "charge-started";
	public const string ChargeStopped = "charge-stopped";
	public const string Flight = "flight";
	public const string Released = "released";
	public const string Contact = "contact";
	public const string Crossing = "crossing";
	public const string Broken = "broken";
	public const string Cancelled = "cancelled";
}
