using System;
using System.ComponentModel;
using Editor.Mcp;

namespace Shura.EditorTools;

public static partial class VfxReviewTools
{
	private const int MinimumChangedPixels = 5;

	public sealed record CheckResult( string Asset, string Kind, string Emitter, int ChangedPixels, string Error )
	{
		public bool Passed => Error is null;
	}

	public sealed record CheckReport( IReadOnlyList<CheckResult> Results )
	{
		public int Passed => Results.Count( result => result.Passed );
		public int Failed => Results.Count - Passed;
	}

	private static VfxReviewEffect[] ActiveEmitters( GameObject root ) =>
		root.Children.Where( child => child.Enabled )
			.Select( child => child.Components.Get<VfxReviewEffect>( FindMode.EverythingInSelf ) )
			.Where( child => child.IsValid() && child.Enabled ).ToArray();

	/// <summary>Vérifie le rendu de démarrage des effets, maîtres, variantes et surfaces dans une scène temporaire.</summary>
	[McpTool.ReadOnly( "vfx_quick_check" )]
	public static CheckReport QuickCheck( [Description( "Dossier de l’élément, par exemple fire. Vide pour tout vérifier." )] string element = "" )
	{
		if ( SceneEditorSession.Active?.IsPlaying == true )
			throw new InvalidOperationException( "Arrêter la lecture de la scène avant le contrôle rapide." );

		var entries = Discover().Where( entry => string.IsNullOrWhiteSpace( element ) ||
			entry.Folder.Equals( element.Trim(), StringComparison.OrdinalIgnoreCase ) ).ToArray();
		if ( entries.Length == 0 )
			throw new InvalidOperationException( "Aucun élément VFX trouvé pour ce contrôle." );

		var results = new List<CheckResult>();
		var scene = new Scene();
		try
		{
			using var scope = scene.Push();
			var camera = new GameObject( true, "Caméra de contrôle VFX" ).Components.Create<CameraComponent>();
			camera.EnablePostProcessing = false;
			camera.BackgroundColor = Color.Gray;
			var anchor = new GameObject( true, "Attache de contrôle VFX" );
			var origin = Vector3.Forward * 360f;
			var elevatedCamera = new GameObject( true, "Caméra de contrôle des effets au sol" ).Components.Create<CameraComponent>();
			elevatedCamera.EnablePostProcessing = false;
			elevatedCamera.BackgroundColor = camera.BackgroundColor;
			elevatedCamera.WorldPosition = origin - Rotation.From( new Angles( 25, 0, 0 ) ).Forward * 360f;
			elevatedCamera.WorldRotation = Rotation.LookAt( origin - elevatedCamera.WorldPosition );
			using var frame = new Bitmap( 384, 216 );
			camera.RenderToBitmap( frame );
			var reference = frame.GetPixels32();
			elevatedCamera.RenderToBitmap( frame );
			var elevatedReference = frame.GetPixels32();
			var masters = new HashSet<string>( StringComparer.OrdinalIgnoreCase );

			foreach ( var entry in entries )
			{
				foreach ( var prefab in entry.Effects )
				{
					VfxReviewEffect[] children = [];
					Run( prefab.ResourcePath, "Effet", null, () =>
					{
						var root = SceneUtility.GetPrefabScene( prefab )?.GetAllComponents<VfxCompositeEffect>()
							.FirstOrDefault( composition => composition.GameObject.Parent is null )?.GameObject;
						if ( root.IsValid() )
							children = ActiveEmitters( root );
						Spawn( prefab, children, null );
					} );
					for ( var index = 0; index < children.Length; index++ )
					{
						var child = children[index].GameObject;
						Run( prefab.ResourcePath, "Variante", child.Name, () => Spawn( prefab, children, index ) );
						if ( !string.IsNullOrEmpty( child.PrefabInstanceSource ) )
							masters.Add( child.PrefabInstanceSource );
					}
				}

				foreach ( var surface in entry.Surfaces )
					Run( surface.Name, "Surface", null, () =>
					{
						var sphere = Model.Load( "models/dev/sphere.vmdl" );
						var root = new GameObject( anchor, true, "Surface" );
						root.LocalScale = Vector3.One * (112f / sphere.Bounds.Size.x);
						var renderer = root.Components.Create<ModelRenderer>();
						renderer.Model = sphere;
						renderer.MaterialOverride = surface;
					} );
			}

			foreach ( var path in masters.OrderBy( path => path, StringComparer.OrdinalIgnoreCase ) )
			{
				var prefab = PrefabFile.Load( path );
				Run( path, "Maître", null, () => Spawn( prefab, [], null ) );
			}

			if ( string.IsNullOrWhiteSpace( element ) )
				Run( VfxLightEffect.PrefabPath, "Lumière", null, () =>
				{
					var prefab = PrefabFile.Load( VfxLightEffect.PrefabPath )
						?? throw new InvalidOperationException( "Prefab de lumière VFX introuvable." );
					var light = GameObject.Clone( prefab, global::Transform.Zero, anchor, false );
					if ( !light.Components.Get<VfxLightEffect>( FindMode.EverythingInSelf ).IsValid() )
						throw new InvalidOperationException( "Composant VFX Light introuvable." );
					light.Enabled = true;
				}, measureLighting: true );

			void Spawn( PrefabFile prefab, VfxReviewEffect[] children, int? isolatedIndex )
			{
				if ( prefab is null )
					throw new InvalidOperationException( "Prefab introuvable." );
				var root = GameObject.Clone( prefab, global::Transform.Zero, anchor, false );
				root.LocalPosition = Vector3.Zero;
				var effect = root.Components.Get<VfxReviewEffect>( FindMode.EverythingInSelf );
				if ( !effect.IsValid() || !effect.Enabled || effect.ManualPreview )
					throw new InvalidOperationException( "Le composant racine doit être actif en lecture normale." );
				if ( effect is VfxCompositeEffect )
				{
					var instances = ActiveEmitters( root );
					if ( instances.Length == 0 || !instances.Select( child => child.GameObject.PrefabInstanceSource )
						.SequenceEqual( children.Select( child => child.GameObject.PrefabInstanceSource ) ) )
						throw new InvalidOperationException( "Les enfants actifs ne correspondent pas aux instances de la composition." );
					for ( var i = 0; i < instances.Length; i++ )
					{
						var masterPath = children[i].GameObject.PrefabInstanceSource;
						if ( string.IsNullOrWhiteSpace( masterPath ) || PrefabFile.Load( masterPath ) is null )
							throw new InvalidOperationException( $"Prefab maître introuvable pour « {children[i].GameObject.Name} »." );
						if ( instances[i].ManualPreview )
							throw new InvalidOperationException( $"« {children[i].GameObject.Name} » est configuré en aperçu manuel." );
						if ( isolatedIndex.HasValue && isolatedIndex.Value != i )
							instances[i].GameObject.Enabled = false;
					}
				}
				root.Enabled = true;
			}

			void Run( string path, string kind, string emitter, Action setup, bool measureLighting = false )
			{
				var pixels = 0;
				string error = null;
				GameObject receiver = null;
				try
				{
					anchor.WorldPosition = origin;
					var baseline = reference;
					if ( measureLighting )
					{
						receiver = new GameObject( true, "Récepteur du contrôle d’éclairage" );
						receiver.WorldPosition = origin + Vector3.Forward * 95f;
						var renderer = receiver.Components.Create<ModelRenderer>();
						renderer.Model = Model.Load( "models/dev/sphere.vmdl" );
						receiver.WorldScale = Vector3.One * (90f / renderer.Model.Bounds.Size.x);
						scene.GameTick( 1d / 60d );
						camera.RenderToBitmap( frame );
						baseline = frame.GetPixels32();
					}
					setup();
					var lastStep = measureLighting ? 42 : 24;
					for ( var step = 0; step <= lastStep; step++ )
					{
						// Les rubans ont besoin de plusieurs poses distinctes pour produire une surface.
						var offset = Math.Clamp( step - 3, 0, 15 );
						anchor.WorldPosition = origin + Vector3.Right * (offset * 6f) + Vector3.Up * (offset * 2f);
						scene.GameTick( 1d / 60d );
						if ( step is 0 or 3 or 9 or 18 or 24 || measureLighting && step is 30 or 36 or 42 )
						{
							camera.RenderToBitmap( frame );
							pixels = Math.Max( pixels, CountChangedPixels( baseline, frame.GetPixels32() ) );
							if ( !measureLighting && pixels < MinimumChangedPixels )
							{
								elevatedCamera.RenderToBitmap( frame );
								pixels = Math.Max( pixels, CountChangedPixels( elevatedReference, frame.GetPixels32() ) );
							}
						}
					}
					if ( pixels < MinimumChangedPixels )
						error = $"Aucun rendu détecté pendant les {lastStep + 1} premiers pas de simulation.";
				}
				catch ( Exception exception )
				{
					error = exception.Message;
				}
				finally
				{
					receiver?.Destroy();
					foreach ( var child in anchor.Children.ToArray() )
						child.Destroy();
					scene.GameTick( 1d / 60d );
				}
				results.Add( new CheckResult( path, kind, emitter, pixels, error ) );
			}
		}
		finally
		{
			scene.Destroy();
		}
		return new CheckReport( results );
	}

	private static int CountChangedPixels( Color32[] reference, Color32[] current )
	{
		var changed = 0;
		for ( var i = 0; i < current.Length; i++ )
		{
			var a = reference[i];
			var b = current[i];
			if ( Math.Abs( a.r - b.r ) >= 5 || Math.Abs( a.g - b.g ) >= 5 || Math.Abs( a.b - b.b ) >= 5 )
				changed++;
		}
		return changed;
	}
}
