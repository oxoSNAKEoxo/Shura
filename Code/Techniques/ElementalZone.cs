using System;

namespace Shura;

internal sealed record ElementalZoneProfile( TechniqueId Spell, SpellElement Element, Vector3 SizeCm, float Duration, int Damage = 0, float RehitSeconds = 0f )
{
	internal float Speed { get; init; }
	internal Knockback? Push { get; init; }
	internal StatusApplication Status { get; init; }
}

public sealed partial class ElementalZone : Component
{
	[Property] private TechniqueId Spell { get; set; }
	[Property] private SpellElement Element { get; set; }
	[Property] private Vector3 Size { get; set; }
	[Property] private float Duration { get; set; }
	[Property] private bool IsWave { get; set; }
	[Sync( SyncFlags.FromHost )] private bool Breaking { get; set; }

	private TechniqueCaster _caster;
	private ElementalZoneProfile _profile;
	private TimeSince _age;
	private TimeUntil _breakEnds;
	private TimeSince _breakAge;
	private bool _sawBreak;
	private Vector3 _previousPosition;
	private HashSet<Guid> _inside = new();
	private HashSet<Guid> _occupiedNow = new();
	private readonly Dictionary<Guid, float> _nextHit = new();
	private readonly List<VfxReviewEffect> _emitters = [];
	private List<VfxLightEffect> _lights = [];
	private LineRenderer[] _strokes = [];
	private ModelRenderer _sheet;
	private Material _sheetMaterial;
	private (Color Outer, Color Inner) _colors;
	private Vector3 _meshSize;
	private SpellVfxPart _part;
	private bool _preview;
	private TechniqueAudioPlayback _audio;
	private bool _audioEnded;
	private Vector3 VisualSize => Size * (_part?.VisualScale ?? 1f);

	internal static void Place( TechniqueCaster caster, Vector3 position, Rotation facing, ElementalZoneProfile profile )
	{
		var zone = Create( caster.Scene, position, facing, profile );
		zone._caster = caster;
		zone._profile = profile;
		zone.GameObject.NetworkSpawn( true, null );
	}

	internal static ElementalZone Preview( Scene scene, Vector3 position, Rotation facing, ElementalZoneProfile profile, bool breaking )
	{
		var zone = Create( scene, position, facing, profile );
		zone._preview = true;
		zone.Breaking = breaking;
		zone.GameObject.NetworkMode = NetworkMode.Never;
		zone.GameObject.Enabled = true;
		return zone;
	}

	private static ElementalZone Create( Scene scene, Vector3 position, Rotation facing, ElementalZoneProfile profile )
	{
		var obj = scene.CreateObject( false );
		obj.Name = $"Technique · {(profile.Speed > 0f ? "Ressac" : $"Mur {profile.Element}")}";
		obj.WorldPosition = position;
		obj.WorldRotation = facing;
		var zone = obj.Components.Create<ElementalZone>();
		zone.Spell = profile.Spell;
		zone.Element = profile.Element;
		zone.Size = profile.SizeCm / 2.54f;
		zone.Duration = profile.Duration;
		zone.IsWave = profile.Speed > 0f;
		return zone;
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost || _profile is null )
			return;
		if ( Breaking )
		{
			if ( _breakEnds <= 0f )
				GameObject.Destroy();
			return;
		}
		if ( !_caster.IsValid() || _age >= Duration )
		{
			BeginBreak();
			return;
		}

		if ( IsWave && !AdvanceWave() )
		{
			BeginBreak();
			return;
		}
		CheckContacts();
		_previousPosition = WorldPosition;
	}

	private bool AdvanceWave()
	{
		var next = WorldPosition + WorldRotation.Forward * (_profile.Speed * Time.Delta);
		var height = Vector3.Up * (Size.z * 0.4f);
		var obstacle = _caster.TraceTerrain( WorldPosition + height, next + height );
		var floor = _caster.TraceTerrain( next + Vector3.Up * 18f, next - Vector3.Up * 30f );
		if ( obstacle.Hit || obstacle.StartedSolid || !floor.Hit || floor.Normal.z < GroundTargeting.Standard.MinimumNormalZ )
			return false;

		WorldPosition = floor.EndPosition;
		return true;
	}

	private void BeginBreak()
	{
		if ( !IsWave && Element != SpellElement.Lightning )
		{
			GameObject.Destroy();
			return;
		}
		Breaking = true;
		// Les sprites Lightning actuels vivent au plus 0,42 s après l'arrêt ; conserver leur parent jusqu'à leur extinction.
		_breakEnds = IsWave ? 0.28f : 0.6f;
	}

	private void CheckContacts()
	{
		_occupiedNow.Clear();
		var step = MathF.Max( 0f, Vector3.Dot( WorldPosition - _previousPosition, WorldRotation.Forward ) );
		var waveHeight = IsWave ? Size.z * WaveHeight() : Size.z;
		foreach ( var player in Scene.GetAllComponents<PlayerController>() )
		{
			var health = player.Components.Get<CombatHealth>();
			if ( player.GameObject == _caster.GameObject || health?.IsKnockedOut != false )
				continue;
			var offset = WorldRotation.Inverse * (player.WorldPosition - WorldPosition);
			var radius = player.BodyRadius;
			if ( offset.x < -Size.x * 0.5f - radius - step || offset.x > Size.x * 0.5f + radius ||
				MathF.Abs( offset.y ) > Size.y * 0.5f + radius || offset.z > waveHeight ||
				player.EyePosition.z < WorldPosition.z )
				continue;

			var id = player.GameObject.Id;
			_occupiedNow.Add( id );
			if ( IsWave ? _nextHit.ContainsKey( id ) :
				(_profile.RehitSeconds > 0f ? Time.Now < _nextHit.GetValueOrDefault( id ) : _inside.Contains( id )) )
				continue;

			_nextHit[id] = Time.Now + _profile.RehitSeconds;
			Hit( player, health, !_inside.Contains( id ) );
		}
		(_inside, _occupiedNow) = (_occupiedNow, _inside);
	}

	private void Hit( PlayerController player, CombatHealth health, bool entered )
	{
		var damage = _profile.Damage > 0 ? health.TakeDamage( _profile.Damage, _caster.GameObject, WorldPosition ) : DamageResult.NoDamage;
		var effects = player.Components.Get<CombatStatusEffects>();
		if ( !health.IsKnockedOut && damage is not (DamageResult.Parried or DamageResult.Substituted) )
		{
			if ( _profile.Status is { } status )
				effects?.Grant( status, report: entered );
			if ( _profile.Push is { } push )
				effects?.ApplyDisplacement( WorldRotation.Forward, knockback: push );
		}
		if ( !entered && _profile.Damage == 0 )
			return;
		var height = Element == SpellElement.Water ? 8f : 30f;
		var kind = Element is SpellElement.Fire or SpellElement.Lightning ? SpellImpactKind.WallContact : SpellImpactKind.Contact;
		var normal = Element == SpellElement.Lightning
			? WorldRotation.Forward * (Vector3.Dot( player.WorldPosition - WorldPosition, WorldRotation.Forward ) >= 0f ? 1f : -1f)
			: Vector3.Up;
		ElementalSpellImpact.Emit( Scene, Element, kind, player.WorldPosition + Vector3.Up * height, normal, spell: Spell );
	}

}
