using System;
using Sandbox;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	private const int BodyHaloSegments = 12;

	private readonly record struct BodyHaloPart( string From, string To, float StartRadius, float EndRadius,
		float Extension, float Opacity );

	private static readonly BodyHaloPart[] BodyHaloParts =
	[
		new( "pelvis", "neck_0", 8.5f, 9.5f, 3f, 0.84f ),
		new( "neck_0", "head", 2.4f, 4.0f, 4f, 0.68f ),
		new( "arm_upper_L", "arm_lower_L", 4.0f, 3.2f, 0f, 0.75f ),
		new( "arm_lower_L", "hand_L", 3.0f, 2.3f, 2f, 0.68f ),
		new( "arm_upper_R", "arm_lower_R", 4.0f, 3.2f, 0f, 0.75f ),
		new( "arm_lower_R", "hand_R", 3.0f, 2.3f, 2f, 0.68f ),
		new( "leg_upper_L", "leg_lower_L", 4.7f, 3.9f, 0f, 0.78f ),
		new( "leg_lower_L", "ankle_L", 3.6f, 2.8f, 0f, 0.72f ),
		new( "ankle_L", "ball_L", 2.6f, 2.7f, 2f, 0.62f ),
		new( "leg_upper_R", "leg_lower_R", 4.7f, 3.9f, 0f, 0.78f ),
		new( "leg_lower_R", "ankle_R", 3.6f, 2.8f, 0f, 0.72f ),
		new( "ankle_R", "ball_R", 2.6f, 2.7f, 2f, 0.62f )
	];

	private struct BodyHaloLink
	{
		public int From;
		public int To;
		public Vector3 Start;
		public Vector3 End;
	}

	private readonly BodyHaloLink[] _auraBodyLinks = new BodyHaloLink[MaxFireAuraTargets * BodyHaloParts.Length];

	private void BindAuraBody( int index, SkinnedModelRenderer renderer )
	{
		_fireAuras[index].BodyRenderer = renderer;
		BindAuraBodyLinks( renderer, _auraBodyLinks.AsSpan( index * BodyHaloParts.Length, BodyHaloParts.Length ) );
	}

	private static void BindAuraBodyLinks( SkinnedModelRenderer renderer, Span<BodyHaloLink> links )
	{
		if ( !renderer.IsValid() || renderer.Model is null )
		{
			links.Fill( new BodyHaloLink { From = -1, To = -1 } );
			return;
		}
		for ( int i = 0; i < BodyHaloParts.Length; i++ )
		{
			BodyHaloPart part = BodyHaloParts[i];
			var from = renderer.Model.Bones.GetBone( part.From );
			var to = renderer.Model.Bones.GetBone( part.To );
			links[i] = new BodyHaloLink
			{
				From = from?.Index ?? -1,
				To = to?.Index ?? -1
			};
		}
	}

	protected override void OnPreRender()
	{
		if ( Application.IsHeadless ) return;
		// Timeline seeks can advance several poses in one update. Read the skeleton once at render time.
		for ( int i = 0; i < _fireAuras.Length; i++ )
		{
			ref FireAuraSlot aura = ref _fireAuras[i];
			if ( aura.Visible && aura.DistanceTier == SpellVfxDistanceTier.NearFull && aura.HumanoidHalo
				&& (aura.Halo is not null || aura.DashHalo is not null) )
				UpdateAuraBody( i, ref aura );
		}
		CaptureDashWakeShapes();
	}

	private void UpdateAuraBody( int index, ref FireAuraSlot aura )
	{
		aura.HasBodyHalo = false;
		SkinnedModelRenderer renderer = aura.BodyRenderer;
		if ( !renderer.IsValid() ) return;
		aura.HasBodyHalo = ReadAuraBodyLinks( renderer.BoneWorldTransforms,
			_auraBodyLinks.AsSpan( index * BodyHaloParts.Length, BodyHaloParts.Length ) );
	}

	private static bool ReadAuraBodyLinks( ReadOnlySpan<Transform> bones, Span<BodyHaloLink> links )
	{
		for ( int i = 0; i < BodyHaloParts.Length; i++ )
		{
			ref BodyHaloLink link = ref links[i];
			if ( (uint)link.From >= bones.Length || (uint)link.To >= bones.Length ) return false;
			link.Start = bones[link.From].Position;
			link.End = bones[link.To].Position;
		}
		return true;
	}

	private void AppendAuraBody( int index, in FireAuraSlot aura, SpellVfxLayerDef halo, float opacity,
		Vector3 cameraPosition, Vector3 forward, ref int count )
	{
		float scale = MathF.Max( MathF.Abs( aura.Pose.Scale.x ), MathF.Abs( aura.Pose.Scale.y ) );
		for ( int i = 0; i < BodyHaloParts.Length; i++ )
		{
			BodyHaloPart part = BodyHaloParts[i];
			ref readonly BodyHaloLink link = ref _auraBodyLinks[index * BodyHaloParts.Length + i];
			Vector3 direction = (link.End - link.Start).Normal;
			Vector3 end = link.End + direction * (part.Extension * scale);
			AppendFireAuraHalo( link.Start, end, part.StartRadius * scale, aura.HaloTime + i * 0.31f,
				halo.SizeMin, halo.SizeMax, false, cameraPosition, forward, ref count,
				GetAuraHaloWake( in aura, link.Start, 3.5f * scale ), GetAuraHaloWake( in aura, end, 3.5f * scale ),
				BodyHaloSegments, part.EndRadius / part.StartRadius, part.Opacity * opacity, bodyPart: true );
		}
	}
}
