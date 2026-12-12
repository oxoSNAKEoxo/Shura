namespace Shura;

[Title( "Présentation de projectile" ), Category( "Shura / VFX / Spells" )]
public sealed class ProjectileVfxComposition : Component
{
	internal static bool IsDeclaredBy( PrefabFile prefab ) =>
		prefab.RootObject?["Components"] is System.Text.Json.Nodes.JsonArray components
		&& components.Any( component => component?["__type"]?.GetValue<string>() == typeof( ProjectileVfxComposition ).FullName );

	[Property] public float DiameterCm { get; set; } = 60f;
	[Property] public Curve ChargeScale { get; set; } = new(
		new Curve.Frame( 0f, 0.2f ) { Mode = Curve.HandleMode.Linear },
		new Curve.Frame( 1f, 1f ) { Mode = Curve.HandleMode.Linear } );
}

[Title( "Fin de la couche VFX" ), Category( "Shura / VFX / Spells" )]
public sealed class ProjectileVfxLayer : Component
{
	/// <summary>Retire la couche avec le porteur. Par défaut, les particules déjà émises terminent leur vie.</summary>
	[Property] public bool DestroyOnExit { get; set; }
}
