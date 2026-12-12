namespace Shura;

[Title( "VFX Review Element" ), Category( "Shura / VFX" )]
public sealed class VfxReviewElement : Component
{
	/// <summary>Nom affiché pour cet élément dans la liste de VFX Review.</summary>
	[Property] public string ElementName { get; set; }
	/// <summary>Nom du dossier de cet élément sous Assets/vfx.</summary>
	[Property, Hide] public string ElementFolder { get; set; }
	/// <summary>Prefabs d’effets disponibles dans la revue de cet élément.</summary>
	[Property] public List<PrefabFile> Effects { get; set; } = [];
	[Property] public List<PrefabFile> ProjectileVariants { get; set; } = [];
	/// <summary>Matériaux autonomes présentés sur les sphères de la vue d’ensemble.</summary>
	[Property] public List<Material> SurfaceMaterials { get; set; } = [];

	// A scene's serialized reference can retain the previous prefab after an editor save.
	internal static PrefabFile ResolvePrefab( PrefabFile prefab ) =>
		string.IsNullOrEmpty( prefab?.ResourcePath ) ? prefab : PrefabFile.Load( prefab.ResourcePath );

	internal static EmitterChild[] EmittersFor( PrefabFile effect )
	{
		effect = ResolvePrefab( effect );
		if ( effect is null )
			return [];

		var composition = SceneUtility.GetPrefabScene( effect )?.GetAllComponents<VfxCompositeEffect>()
			.FirstOrDefault( candidate => candidate.GameObject.Parent is null );
		if ( !composition.IsValid() )
			return [];

		return composition.ChildEffects.Select( (child, index) =>
			new EmitterChild( index, child.GameObject.Name, child.GameObject.PrefabInstanceSource ) ).ToArray();
	}

	internal readonly record struct EmitterChild( int Index, string Name, string MasterPath );

	internal static string EffectName( PrefabFile prefab ) =>
		prefab.RootObject["Name"]?.GetValue<string>() ?? System.IO.Path.GetFileNameWithoutExtension( prefab.ResourcePath );
}
