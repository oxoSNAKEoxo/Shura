namespace Shura;

public abstract class NiagaraTimedEmitter : TimedVfxEmitter
{
	public enum ReviewMotion { Static, Swing, Spin, Sword }

	/// <summary>Durée d’émission en secondes lorsque Continuous est désactivé.</summary>
	[Property] public float EmissionDuration { get; set; }
	/// <summary>Émet tant que l’effet est actif. À l’arrêt, les particules déjà nées terminent leur vie.</summary>
	[Property] public bool Continuous { get; set; }
	/// <summary>Mouvement de démonstration utilisé par VFX Review. En jeu, l’émetteur suit son porteur.</summary>
	[Property] public ReviewMotion Motion { get; set; }

	protected override float ConfiguredEmissionDuration => EmissionDuration;
	protected override bool IsContinuous => Continuous;
	protected override string PreviewPath => Motion switch
	{
		ReviewMotion.Swing => FireSlashPreviewMotion.KwangSlashPath,
		ReviewMotion.Spin => FireSlashPreviewMotion.StaffSpinPath,
		ReviewMotion.Sword => FireSlashPreviewMotion.KwangSwordPath,
		_ => null
	};
}
