using System;
using Sandbox;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	public const string FireTrailDefinitionPath = "spell_vfx/spells/fire-trail.svfx";
	private const int FireTrailSequence = -4;
	private const int MaxFireTrails = 24;
	private const float TrailDiscontinuity = 256f;
	private const float TrailMinMoveUnits = 0.35f;

	private readonly FireTrailSlot[] _fireTrails = new FireTrailSlot[MaxFireTrails];
	private static Vector3 _fireTrailFlameCurlOffset = new( 1280f, 340f, 920f );
	private static Vector3 _fireTrailEmber1CurlOffset = new( 2140f, 510f, 1390f );
	private static Vector3 _fireTrailEmber2CurlOffset = new( 860f, 1920f, 430f );
	private float _fireVfxSimTime;

	// Exact Shura FireParticleCurves.cs LUTs (zero alloc static arrays).
	private static readonly float[] TrailFlameScaleLut =
	[
		0.000000f, 0.094928f, 0.214232f, 0.350762f, 0.497364f, 0.646889f, 0.792185f, 0.926100f,
		1.041483f, 1.131184f, 1.188049f, 1.212758f, 1.233399f, 1.253273f, 1.272395f, 1.290779f,
		1.308436f, 1.325382f, 1.341629f, 1.357191f, 1.372082f, 1.386315f, 1.399904f, 1.412861f,
		1.425202f, 1.436939f, 1.448085f, 1.458654f, 1.468661f, 1.478117f, 1.487038f, 1.495436f,
		1.503324f, 1.510717f, 1.517628f, 1.524070f, 1.530058f, 1.535603f, 1.540721f, 1.545424f,
		1.549727f, 1.553642f, 1.557182f, 1.560363f, 1.563197f, 1.565697f, 1.567877f, 1.569751f,
		1.571332f, 1.572635f, 1.573671f, 1.574455f, 1.575000f,
	];

	private static readonly float[] TrailFlameBellOpacityLut =
	[
		0.000000f, 0.001756f, 0.006906f, 0.015278f, 0.026697f, 0.040989f, 0.057979f, 0.077495f,
		0.099360f, 0.123402f, 0.149446f, 0.177319f, 0.206845f, 0.237852f, 0.270164f, 0.303608f,
		0.338010f, 0.373195f, 0.408990f, 0.445220f, 0.481711f, 0.518289f, 0.554780f, 0.591010f,
		0.626805f, 0.661990f, 0.696392f, 0.729836f, 0.762148f, 0.793154f, 0.822681f, 0.850554f,
		0.876598f, 0.900640f, 0.922506f, 0.942021f, 0.959011f, 0.973303f, 0.984722f, 0.993093f,
		0.998244f, 1.000000f, 0.998244f, 0.993094f, 0.984722f, 0.973303f, 0.959011f, 0.942021f,
		0.922505f, 0.900640f, 0.876598f, 0.850554f, 0.822681f, 0.793155f, 0.762148f, 0.729836f,
		0.696392f, 0.661990f, 0.626805f, 0.591010f, 0.554780f, 0.518289f, 0.481711f, 0.445220f,
		0.408990f, 0.373196f, 0.338010f, 0.303608f, 0.270164f, 0.237852f, 0.206846f, 0.177319f,
		0.149446f, 0.123402f, 0.099360f, 0.077495f, 0.057979f, 0.040989f, 0.026697f, 0.015278f,
		0.006906f, 0.001756f, 0.000000f,
	];

	private struct FireTrailSlot
	{
		public GameObject Target;
		public SkinnedModelRenderer Skeleton;
		public int BoneIndex;
		public Vector3 LocalBase;
		public Vector3 LocalTip;
		public float FallbackRadius;
		public SpellVfxLayerDef Ribbon;
		public SpellVfxLayerDef Flames;
		public SpellVfxLayerDef Embers;
		public bool Active;
		public bool HasPreviousPose;
		public Vector3 PreviousBase;
		public Vector3 PreviousTip;
		public Vector3 PreviousTipDelta;
		public bool HasPreviousTipDelta;
		public float Age;
		public float RibbonLife;
		public float Distance;
		public float LastMovementTime;
		public float FlameCredit;
		public float EmberCredit;
		public int PointStart;
		public int PointCount;
		public SpellVfxDistanceTier Tier;
		public bool AudioMoving;
		public float AudioQuietTime;
	}

	/// <summary>
	/// Attaches an adaptive weapon/limb fire trail tracking [localBase -> localTip] in target or bone space.
	/// Zero allocations; movement is owned by the target controller.
	/// </summary>
	public void BeginFireTrail( GameObject target, SpellVfxDefinition spell, Vector3 localBase, Vector3 localTip,
		float fallbackRadius = 4f, SkinnedModelRenderer skeleton = null, int boneIndex = -1,
		Func<string, bool> isLayerEnabled = null )
	{
		if ( Application.IsHeadless || !_poolsInitialized || !target.IsValid() || target.Scene != Scene || spell?.Layers is null )
			return;

		FireTrailSlot trail = new()
		{
			Target = target,
			Skeleton = skeleton,
			BoneIndex = boneIndex,
			LocalBase = localBase,
			LocalTip = localTip,
			FallbackRadius = MathF.Max( 0.5f, fallbackRadius ),
			Active = true
		};

		foreach ( SpellVfxLayerDef layer in spell.Layers )
		{
			if ( layer is null || !layer.Enabled || layer.Phase != SpellVfxPhase.Trail )
				continue;
			if ( isLayerEnabled is not null && !isLayerEnabled( layer.Id ) )
				continue;

			switch ( layer.Kind )
			{
				case SpellVfxLayerKind.FireTrailRibbon:
					trail.Ribbon = layer;
					trail.RibbonLife = Math.Clamp( layer.TrailLifetimeSeconds, 0f, 0.8f );
					break;
				case SpellVfxLayerKind.FireTrailFlames:
					trail.Flames = layer;
					break;
				case SpellVfxLayerKind.FireTrailEmbers:
					trail.Embers = layer;
					break;
			}
		}

		if ( trail.Ribbon is null && trail.Flames is null && trail.Embers is null )
			return;

		int freeIndex = -1;
		int existingIndex = -1;
		for ( int i = 0; i < _fireTrails.Length; i++ )
		{
			ref FireTrailSlot slot = ref _fireTrails[i];
			if ( slot.Target == target && slot.BoneIndex == boneIndex )
				existingIndex = i;
			if ( !slot.Active && slot.PointCount == 0 && freeIndex < 0 )
				freeIndex = i;
		}

		int targetIndex = existingIndex >= 0 ? existingIndex : freeIndex;
		if ( targetIndex < 0 )
			return;

		_fireTrails[targetIndex] = trail;
	}

	/// <summary>Stops emitting new trail points and particles, letting the active trail dissipate naturally.</summary>
	public void EndFireTrail( GameObject target )
	{
		if ( !target.IsValid() ) return;
		for ( int i = 0; i < _fireTrails.Length; i++ )
		{
			ref FireTrailSlot trail = ref _fireTrails[i];
			if ( trail.Target == target )
				trail.Active = false;
		}
	}

	private void ClearFireTrails()
	{
		Array.Clear( _fireTrails );
		_fireVfxSimTime = 0f;
		_fireTrailFlameCurlOffset = new Vector3( 0.65f, 0.125f, 0.37f ) * (4096f * (float)_rng.NextDouble());
		_fireTrailEmber1CurlOffset = new Vector3( 0.65f, 0.125f, 0.37f ) * (4096f * (float)_rng.NextDouble());
		_fireTrailEmber2CurlOffset = new Vector3( 0.65f, 0.125f, 0.37f ) * (4096f * (float)_rng.NextDouble());
	}

	private void SimulateFireTrails( float dt )
	{
		for ( int i = 0; i < _fireTrails.Length; i++ )
		{
			ref FireTrailSlot trail = ref _fireTrails[i];
			if ( !trail.Active && trail.PointCount == 0 )
				continue;

			trail.Age += dt;

			if ( trail.Active )
			{
				if ( !trail.Target.IsValid() || !trail.Target.Active )
				{
					trail.Active = false;
				}
				else
				{
					SampleFireTrail( ref trail, i, dt );
				}
			}

			PruneFireTrailPoints( ref trail, i );

			if ( trail.PointCount >= 2 )
			{
				FireTrailPoint tail = GetFireTrailPoint( in trail, i, 0 );
				FireTrailPoint head = GetFireTrailPoint( in trail, i, trail.PointCount - 1 );
				Vector3 min = Vector3.Min( Vector3.Min( tail.Base, tail.Tip ), Vector3.Min( head.Base, head.Tip ) );
				Vector3 max = Vector3.Max( Vector3.Max( tail.Base, tail.Tip ), Vector3.Max( head.Base, head.Tip ) );
				Vector3 center = (min + max) * 0.5f;
				float bounds = (max - min).Length * 0.5f + 24f;
				trail.Tier = EvaluateCulling( center, bounds, out _ );
			}
			else
			{
				trail.Tier = SpellVfxDistanceTier.Culled;
			}

			if ( !trail.Active && trail.PointCount == 0 )
			{
				trail = default;
			}
		}
	}

	private void SampleFireTrail( ref FireTrailSlot trail, int index, float dt )
	{
		Transform pose = trail.Target.WorldTransform;
		if ( trail.BoneIndex >= 0 )
		{
			if ( !SpellVfxBoneAnchor.TryGetBoneWorldTransform( trail.Skeleton, trail.BoneIndex, out Transform bonePose ) )
				return;
			pose = bonePose;
		}

		Vector3 worldBase = pose.PointToWorld( trail.LocalBase );
		Vector3 worldTip = pose.PointToWorld( trail.LocalTip );
		if ( !float.IsFinite( worldBase.x ) || !float.IsFinite( worldBase.y ) || !float.IsFinite( worldBase.z ) ||
			!float.IsFinite( worldTip.x ) || !float.IsFinite( worldTip.y ) || !float.IsFinite( worldTip.z ) )
		{
			return;
		}

		if ( !trail.HasPreviousPose )
		{
			trail.HasPreviousPose = true;
			trail.PreviousBase = worldBase;
			trail.PreviousTip = worldTip;
			return;
		}

		Vector3 baseDelta = worldBase - trail.PreviousBase;
		Vector3 tipDelta = worldTip - trail.PreviousTip;
		float tipDist = tipDelta.Length;
		float midDist = ((worldBase + worldTip) * 0.5f - (trail.PreviousBase + trail.PreviousTip) * 0.5f).Length;
		float moveDist = MathF.Max( tipDist, midDist );

		if ( !float.IsFinite( moveDist ) || moveDist > TrailDiscontinuity )
		{
			trail.AudioMoving = false;
			trail.AudioQuietTime = 0f;
			trail.PointStart = 0;
			trail.PointCount = 0;
			trail.FlameCredit = 0f;
			trail.EmberCredit = 0f;
			trail.HasPreviousTipDelta = false;
			trail.PreviousBase = worldBase;
			trail.PreviousTip = worldTip;
			return;
		}

		if ( moveDist < TrailMinMoveUnits )
		{
			trail.AudioQuietTime += dt;
			if ( trail.AudioQuietTime >= 0.16f ) trail.AudioMoving = false;
			trail.HasPreviousTipDelta = false;
			return;
		}
		if ( !trail.AudioMoving )
		{
			trail.AudioMoving = true;
			PlaySpellAudio( SpellElementId.Fire, "trail", (worldBase + worldTip) * 0.5f );
		}
		trail.AudioQuietTime = 0f;

		if ( trail.Ribbon is not null && trail.RibbonLife > 0f )
		{
			if ( trail.PointCount == 0 )
			{
				RecordFireTrailPoint( ref trail, index, new FireTrailPoint( trail.PreviousBase, trail.PreviousTip, trail.Age - dt, trail.Distance ) );
			}
			RecordFireTrailPoint( ref trail, index, new FireTrailPoint( worldBase, worldTip, trail.Age, trail.Distance + moveDist ) );
		}

		Vector3 prevTip = trail.PreviousTip;
		Vector3 tipTanA = tipDelta;
		Vector3 tipTanB = tipDelta;
		if ( trail.HasPreviousTipDelta )
		{
			float prevLen = trail.PreviousTipDelta.Length;
			if ( prevLen > 0.01f && tipDist > 0.01f )
			{
				Vector3 avgDir = trail.PreviousTipDelta / prevLen + tipDelta / tipDist;
				if ( avgDir.LengthSquared > 0.0001f )
				{
					tipTanA = avgDir.Normal * tipDist;
					tipTanB = tipDelta * 2f - tipTanA;
				}
			}
		}
		trail.PreviousTipDelta = tipDelta;
		trail.HasPreviousTipDelta = true;

		float emitDist = tipDist > 0.01f ? tipDist : moveDist;
		Vector3 prevBase = trail.PreviousBase;
		trail.Distance += moveDist;
		trail.LastMovementTime = trail.Age;
		trail.PreviousBase = worldBase;
		trail.PreviousTip = worldTip;

		Vector3 midStart = (prevBase + prevTip) * 0.5f;
		Vector3 midEnd = (worldBase + worldTip) * 0.5f;
		float bladeHalfLen = (worldTip - worldBase).Length * 0.5f;
		SpellVfxDistanceTier tier = EvaluateCulling( (midStart + midEnd) * 0.5f, moveDist * 0.5f + bladeHalfLen + 20f, out _ );
		if ( tier >= SpellVfxDistanceTier.FarSilhouette )
			return;

		float density = _scalability.GlobalParticleDensity * (tier == SpellVfxDistanceTier.MidReduced ? 0.50f : 1f);
		float safeDt = MathF.Max( dt, 0.001f );
		EmitTrailParticles( trail.Flames, _flameParticlePool, prevTip, worldTip, tipTanA, tipTanB, emitDist, safeDt, density, isFlame: true, ref trail.FlameCredit );
		EmitTrailParticles( trail.Embers, _coreParticlePool, prevTip, worldTip, tipTanA, tipTanB, emitDist, safeDt, density, isFlame: false, ref trail.EmberCredit );
	}

	private void EmitTrailParticles( SpellVfxLayerDef layer, ParticleEffect pool, Vector3 prevTip, Vector3 worldTip,
		Vector3 tipTanA, Vector3 tipTanB, float moveDist, float dt, float density, bool isFlame, ref float credit )
	{
		if ( layer is null || !pool.IsValid() || layer.DistancePerParticleCm <= 0f )
			return;

		float spacing = MathF.Max( 0.25f, layer.DistancePerParticleCm * InchesPerCm ) / MathF.Max( 0.01f, density );
		float traveled = (1f - credit) * spacing;
		credit = (credit + moveDist / spacing) % 1f;

		for ( ; traveled <= moveDist && pool.ParticleCount < pool.MaxParticles; traveled += spacing )
		{
			float stepT = Math.Clamp( traveled / moveDist, 0f, 1f );
			// Smooth Hermite arc along the outer blade edge (Tip) to eliminate polygonal corners on fast swings.
			Vector3 basePos = Hermite( prevTip, tipTanA, worldTip, tipTanB, stepT );

			float spread = SampleRange( layer.SpawnRadiusMin, layer.SpawnRadiusMax );
			Vector3 randomDir = new( SampleRange( -1f, 1f ), SampleRange( -1f, 1f ), SampleRange( -0.6f, 0.85f ) );
			if ( randomDir.LengthSquared < 0.001f ) randomDir = Vector3.Up;
			randomDir = randomDir.Normal;

			Vector3 pos = basePos + randomDir * spread;
			float speed = MathF.Max( 0f, SampleRange( layer.SpeedMin, layer.SpeedMax ) );
			Vector3 velocity = randomDir * speed;

			float life = Math.Clamp( SampleRange( layer.LifetimeMin, layer.LifetimeMax ), 0.04f, 1.2f );
			float drag = MathF.Max( 0f, SampleRange( layer.DragMin, layer.DragMax ) );

			Particle p = pool.Emit( pos, (float)_rng.NextDouble() );
			p.Sequence = FireTrailSequence;
			p.StartPosition = pos;
			p.Velocity = velocity;
			p.DeathTime = p.BornTime + life;
			p.HitTime = 0f;
			p.HitNormal = new Vector3( SampleRange( 0f, MathF.Tau ), layer.BuoyancyUp - layer.GravityDown, layer.CurlStrength );

			if ( isFlame )
			{
				// Scale flame height proportionally with configured width.
				float width = SampleRange( layer.SizeMin, layer.SizeMax );
				float height = width * SampleRange( 1.45f, 1.65f );
				p.HitPos = new Vector3( life, drag, 0f );
				p.Color = new Color( width, height, 0f, 1f );
				// Store dynamic material params (noiseScale in [0.5, 1.2], distortion in [0.1, 0.2]).
				p.Angles = new Angles( SampleRange( 0.5f, 1.2f ), SampleRange( 0.1f, 0.2f ), 0f );
				p.Size = new Vector3( width, height, 0f );
			}
			else
			{
				float size = MathF.Max( 0.05f, SampleRange( layer.SizeMin, layer.SizeMax ) );
				p.HitPos = new Vector3( life, drag, _rng.Next( 0, 6 ) );
				p.Color = new Color( size, SampleRange( 0.85f, 1.35f ), 0f, 1f );
				// Pitch stores Ember1 (0) / Ember2 (1) dual-field curl selection; Roll stays sprite roll.
				p.Angles = new Angles( _rng.Next( 0, 2 ), 0f, SampleRange( -180f, 180f ) );
				p.Size = new Vector3( size, size, size );
			}
			p.Alpha = 0f;
		}
	}

	private static void ApplyFireTrailParticleStep( Particle p, bool isFlame )
	{
		float step = p.Age;
		p.HitTime += step;
		p.Age = 0f;
		float life = MathF.Max( 0.01f, p.HitPos.x );
		if ( RetireExpiredParticle( p, life, p.HitTime ) )
			return;

		float age01 = Math.Clamp( p.HitTime / life, 0f, 1f );
		if ( step > 0f )
		{
			Vector3 acceleration = Vector3.Up * p.HitNormal.y;
			if ( p.HitNormal.z > 0f )
			{
				// Exact Shura FireSlashTrailEffect.cs world-space Curl 3D (shared offset, freq 16, Unreal Y-flip).
				bool secondary = !isFlame && p.Angles.pitch >= 0.5f;
				Vector3 seed = isFlame ? _fireTrailFlameCurlOffset : secondary ? _fireTrailEmber2CurlOffset : _fireTrailEmber1CurlOffset;
				Vector3 curl = SampleFireWakeCurl( p.Position, seed, secondary, p.BornTime + p.HitTime );
				acceleration += curl * p.HitNormal.z;
			}
			p.Velocity += acceleration * step;
			if ( p.HitPos.y > 0f )
				p.Velocity /= 1f + p.HitPos.y * step;
		}

		if ( isFlame )
		{
			float scale = SampleLut( TrailFlameScaleLut, age01 );
			p.Size = new Vector3( p.Color.r * scale, p.Color.g * scale, 0f );
			float bell = SampleLut( TrailFlameBellOpacityLut, age01 );
			// Shura FlameOpacity = 15f; shader applies saturate(emissionMask * particleAlpha) * lifetimeFade.
			p.Alpha = MathF.Max( 0f, bell * 15f );
		}
		else
		{
			// Single taper (1.0 -> 0.40) is applied in DrawOctagonAtlasPool.
			float baseSize = MathF.Max( 0.05f, p.Color.r );
			p.Size = new Vector3( baseSize, baseSize, baseSize );
			float fadeIn = age01 < 0.05f ? (age01 / 0.05f) : 1f;
			float fadeOut = age01 < 0.65f ? 1f : Math.Clamp( (1f - age01) / 0.35f, 0f, 1f );
			float twinkle = 0.78f + 0.22f * MathF.Sin( p.HitTime * 16f + p.HitNormal.x );
			p.Alpha = Math.Clamp( fadeIn * fadeOut * twinkle, 0f, 1f );
		}
	}

	private static Vector3 SampleFireWakeCurl( Vector3 position, Vector3 seed, bool secondary, float elapsed )
	{
		Vector3 posCm = new Vector3( position.x, -position.y, position.z ) / InchesPerCm;
		Vector3 scroll = secondary ? new Vector3( 0f, -1f, 1f ) : Vector3.One;
		Vector3 curl = SpellVfxCurlField.Sample( posCm, seed, 16f, scroll, elapsed );
		curl.y = -curl.y;
		return curl;
	}
}
