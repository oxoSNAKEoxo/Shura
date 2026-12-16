namespace Shura;

/// <summary>Déclare qu'un événement doit lancer ou arrêter une composition existante.</summary>
[Title( "Couche événementielle VFX" ), Category( "Shura / VFX / Composition" )]
public sealed class VfxEventLayer : Component
{
	/// <summary>Événement qui lance la composition. Vide pour une couche uniquement chargée d'en arrêter une autre.</summary>
	[Property] public string EventId { get; set; } = VfxEvents.Activate;
	/// <summary>Événement qui arrête l'émission sans supprimer les particules survivantes.</summary>
	[Property] public string StopEventId { get; set; }
	/// <summary>Preset ou assemblage à instancier. La ressource racine doit contenir un VfxReviewEffect.</summary>
	[Property] public PrefabFile Effect { get; set; }
	/// <summary>Point du contexte qui fournit la pose de départ et le suivi éventuel.</summary>
	[Property] public VfxAttachmentMode Attachment { get; set; }
	/// <summary>Nom de l'attache lorsque Named Attachment est sélectionné, par exemple hand_R.</summary>
	[Property, ShowIf( nameof( UsesNamedAttachment ), true )] public string AttachmentName { get; set; }
	/// <summary>Suit l'attache pendant la vie de l'effet au lieu de conserver seulement sa pose initiale.</summary>
	[Property] public bool FollowAttachment { get; set; } = true;
	/// <summary>Décalage dans le repère de l'attache, en centimètres.</summary>
	[Property] public Vector3 OffsetCm { get; set; }
	/// <summary>Rotation locale supplémentaire appliquée à l'effet.</summary>
	[Property] public Rotation RotationOffset { get; set; } = Rotation.Identity;
	/// <summary>Multiplie l'échelle issue du contexte.</summary>
	[Property] public float Scale { get; set; } = 1f;
	/// <summary>Donnée du contexte utilisée comme facteur d'échelle.</summary>
	[Property] public VfxScalarSource ScaleSource { get; set; } = VfxScalarSource.One;
	/// <summary>Délai entre l'événement et l'instanciation, en secondes.</summary>
	[Property] public float Delay { get; set; }
	/// <summary>Durée avant l'arrêt de l'émission. Zéro laisse le preset ou l'appelant décider.</summary>
	[Property] public float Duration { get; set; }
	/// <summary>Autorise plusieurs instances simultanées de cette couche lors d'événements répétés.</summary>
	[Property] public bool AllowRetrigger { get; set; } = true;

	public bool UsesNamedAttachment => Attachment == VfxAttachmentMode.NamedAttachment;

	internal Transform Evaluate( VfxPlaybackContext context )
	{
		var attachment = context.Resolve( Attachment, AttachmentName );
		var localPosition = OffsetCm * (1f / 2.54f);
		var localScale = Vector3.One * (Scale * context.Scalar( ScaleSource ));
		return new Transform( attachment.PointToWorld( localPosition ), attachment.Rotation * RotationOffset, attachment.Scale * localScale );
	}
}
