namespace Shura;

public abstract class LightningEmitter : TimedVfxEmitter
{
	public enum ReviewMotion { Static, Swing, Spin }

	/// <summary>Durée d’émission en secondes lorsque Continuous est désactivé.</summary>
	[Property] public float EmissionDuration { get; set; }
	/// <summary>Émet tant que l’effet est actif. À l’arrêt, les particules déjà nées terminent leur vie.</summary>
	[Property] public bool Continuous { get; set; }
	/// <summary>Mouvement de démonstration utilisé par VFX Review. En jeu, l’émetteur suit son porteur.</summary>
	[Property] public ReviewMotion Motion { get; set; }

	/// <summary>Bornes du tirage de la période du clignotement, en secondes.</summary>
	[Property, Group( "Appearance" ), ShowIf( nameof( UsesFlicker ), true )] public Vector2 FlickerPeriodSeconds { get; set; } = new( 0f, 0.1f );
	/// <summary>Bornes du tirage de l’amplitude du clignotement.</summary>
	[Property, Group( "Appearance" ), ShowIf( nameof( UsesFlicker ), true )] public Vector2 FlickerAmplitudeRange { get; set; } = new( 0f, 0.1f );
	/// <summary>Multiplicateur aléatoire appliqué à l’amplitude du clignotement.</summary>
	[Property, Group( "Appearance" ), ShowIf( nameof( UsesFlicker ), true )] public Vector2 FlickerGainRange { get; set; } = new( 0.618182f, 7.724895f );

	public virtual bool UsesFlicker => true;

	protected Vector2 SampleFlicker() => new(
		System.Math.Max( StepDuration, Sample( FlickerPeriodSeconds.x, FlickerPeriodSeconds.y ) ),
		Sample( FlickerAmplitudeRange.x, FlickerAmplitudeRange.y ) * Sample( FlickerGainRange.x, FlickerGainRange.y ) );

	protected override float ConfiguredEmissionDuration => EmissionDuration;
	protected override bool IsContinuous => Continuous;
	protected override string PreviewPath => Motion switch
	{
		ReviewMotion.Swing => FireSlashPreviewMotion.KwangSlashPath,
		ReviewMotion.Spin => FireSlashPreviewMotion.StaffSpinPath,
		_ => null
	};
}
