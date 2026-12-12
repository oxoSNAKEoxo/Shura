using System;

namespace Shura;

[Title( "Liseré de flammes au sol" ), Category( "Shura / VFX / Fire" )]
public sealed class FireWallGroundLayer : Component
{
	[Property] public float LengthCm { get; set; } = 450f;
	[Property] public float WidthCm { get; set; } = 5.588f;
	[Property] public float HeightCm { get; set; } = 5.08f;
	[Property] public float RippleCm { get; set; } = 3.81f;
	[Property, Range( 0f, 1f )] public float Opacity { get; set; } = 0.65f;
	[Property] public float Duration { get; set; } = 5f;

	private TimeSince _age;
	private LineRenderer _line;

	protected override void OnStart()
	{
		if ( Application.IsDedicatedServer || WidthCm <= 0f )
			return;
		_age = 0f;
		_line = ElementalSpellVfx.Stroke( Scene, GameObject, "Liseré au sol", WidthCm / 2.54f );
		ElementalSpellVfx.SetColor( _line, ElementalSpellVfx.Colors( SpellElement.Fire ), Opacity );
	}

	protected override void OnUpdate()
	{
		if ( !_line.IsValid() )
			return;
		if ( Duration > 0f && _age >= Duration )
		{
			GameObject.Destroy();
			return;
		}
		var points = new List<Vector3>( 25 );
		for ( var i = 0; i <= 24; i++ )
		{
			var side = (i / 24f - 0.5f) * LengthCm;
			var height = HeightCm + MathF.Sin( i * 0.87f - _age * 12f ) * RippleCm;
			points.Add( WorldPosition + WorldRotation * (new Vector3( -2.54f, side, height ) / 2.54f) );
		}
		_line.VectorPoints = points;
	}
}
