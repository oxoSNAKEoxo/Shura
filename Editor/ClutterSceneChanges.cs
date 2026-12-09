using System.Reflection;
using Sandbox.Clutter;

namespace Shura.EditorTools;

internal static class ClutterSceneChanges
{
	private static readonly MethodInfo SetUnsavedChanges = typeof( SceneEditorSession ).GetMethod(
		"SetUnsavedChanges", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic );

	private static ClutterGridSystem.ClutterStorage _storage;
	private static int _count;

	internal static void MarkModified( SceneEditorSession session )
	{
		if ( session is not null && !session.HasUnsavedChanges )
			SetUnsavedChanges?.Invoke( session, [true] );
	}

	[EditorEvent.Frame]
	private static void TrackPaintedClutter()
	{
		var session = SceneEditorSession.Active;
		var storage = session?.Scene?.GetSystem<ClutterGridSystem>()?.Storage;
		if ( storage is null )
		{
			_storage = null;
			return;
		}

		int count = storage.TotalCount;
		// The native brush writes the scene-system storage without marking the editor session dirty.
		if ( ReferenceEquals( _storage, storage ) && count != _count && EditorToolManager.CurrentModeName == nameof( ClutterTool ) )
			MarkModified( session );

		_storage = storage;
		_count = count;
	}
}
