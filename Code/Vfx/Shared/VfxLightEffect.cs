using System;

namespace Shura;

[Title( "VFX Light" ), Category( "Shura / VFX" )]
public sealed class VfxLightEffect : Component
{
	public const string PrefabPath = "vfx/shared/lights/vfx-light.prefab";

	/// <summary>Couleur de la lumière ponctuelle projetée sur le décor.</summary>
	[Property] public Color LightColor { get; set; } = new( 1f, 0.92f, 0.78f );
	/// <summary>Rayon d’influence de la lumière, en unités s&amp;box. 1 unité vaut 2,54 cm.</summary>
	[Property] public float Radius { get; set; } = 128f;
	/// <summary>Niveau maximal de la lumière, avant application des fondus.</summary>
	[Property] public float Intensity { get; set; } = 3f;
	/// <summary>Règle la décroissance de la lumière avec la distance à sa source.</summary>
	[Property] public float Attenuation { get; set; } = 8f;
	/// <summary>Temps de montée jusqu’à l’intensité maximale, en secondes.</summary>
	[Property] public float FadeIn { get; set; } = 0.025f;
	/// <summary>Maintient la lumière jusqu’à ce que sa technique appelle Stop et déclenche le fondu.</summary>
	[Property] public bool HoldUntilStopped { get; set; }
	/// <summary>Temps à intensité maximale avant le fondu automatique, en secondes.</summary>
	[Property, ShowIf( nameof( HoldUntilStopped ), false )] public float HoldDuration { get; set; } = 0.035f;
	/// <summary>Durée du fondu d’extinction, en secondes. 0 coupe la lumière immédiatement.</summary>
	[Property] public float FadeOut { get; set; } = 0.18f;
	/// <summary>Intensité relative pendant la montée. L’axe horizontal va de 0 au départ à 1 à la fin de Fade In.</summary>
	[Property, Group( "Curves" )] public Curve FadeInCurve { get; set; } = VfxCurves.SmoothIn;
	/// <summary>Intensité relative pendant l’extinction. L’axe horizontal va de 0 au début à 1 à la fin de Fade Out.</summary>
	[Property, Group( "Curves" )] public Curve FadeOutCurve { get; set; } = VfxCurves.SmoothOut;
	/// <summary>Amplitude du vacillement ou scintillement de la lumière (0 = fixe).</summary>
	[Property] public float FlickerAmplitude { get; set; } = 0f;
	/// <summary>Vitesse du vacillement ou scintillement.</summary>
	[Property] public float FlickerSpeed { get; set; } = 18f;

	internal float IntensityScale { get; set; } = 1f;

	private PointLight _light;
	private float _elapsed;
	private float _stoppedAt;
	private float _stopLevel;
	private float _flickerPhase;

	private float ReleaseStart => Math.Min( _stoppedAt,
		HoldUntilStopped ? float.PositiveInfinity : Math.Max( 0f, FadeIn ) + Math.Max( 0f, HoldDuration ) );

	protected override void OnEnabled()
	{
		_elapsed = 0f;
		_stoppedAt = float.PositiveInfinity;
		_stopLevel = 1f;
		_flickerPhase = Random.Shared.NextSingle() * MathF.Tau;
		_light = new GameObject( GameObject, true, "VFX Point Light" ).Components.Create<PointLight>();
		_light.Shadows = false;
		UpdateLight();
	}

	protected override void OnUpdate()
	{
		_elapsed += Time.Delta;
		UpdateLight();
	}

	/// <summary>Fade out now, including when the light is still fading in.</summary>
	public void Stop()
	{
		if ( !_light.IsValid() || _elapsed >= ReleaseStart )
			return;

		_stopLevel = FadeInCurve.Evaluate( NormalizedTime( _elapsed, FadeIn ) );
		_stoppedAt = _elapsed;
		UpdateLight();
	}

	protected override void OnDisabled()
	{
		if ( _light.IsValid() )
		{
			_light.Enabled = false;
			_light.GameObject.Destroy();
		}
		_light = null;
	}

	private void UpdateLight()
	{
		if ( !_light.IsValid() )
			return;

		var releaseAge = _elapsed - ReleaseStart;
		if ( releaseAge >= Math.Max( 0f, FadeOut ) )
		{
			GameObject.Destroy();
			return;
		}

		var envelope = releaseAge >= 0f
			? _stopLevel * FadeOutCurve.Evaluate( NormalizedTime( releaseAge, FadeOut ) )
			: FadeInCurve.Evaluate( NormalizedTime( _elapsed, FadeIn ) );
		_light.LightColor = LightColor;
		_light.Radius = Math.Max( 0.01f, Radius );
		_light.Attenuation = Math.Max( 0f, Attenuation );
		var flicker = FlickerAmplitude > 0f
			? 1f + FlickerAmplitude * (0.6f * MathF.Sin( _elapsed * FlickerSpeed + _flickerPhase )
				+ 0.4f * MathF.Sin( _elapsed * FlickerSpeed * 2.37f + _flickerPhase * 1.7f ))
			: 1f;
		_light.Intensity = Math.Max( 0f, Intensity * IntensityScale * flicker ) * Math.Max( 0f, envelope );
	}

	private static float NormalizedTime( float time, float duration ) =>
		duration > 0f ? Math.Clamp( time / duration, 0f, 1f ) : 1f;
}
