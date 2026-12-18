using System;
using System.Reflection;
using System.Text.Json.Nodes;
using Sandbox.Clutter;
using Sandbox.Helpers;
using Instance = Sandbox.Clutter.ClutterGridSystem.ClutterStorage.Instance;

namespace Shura.EditorTools;

internal sealed class ClutterEditHistory( Scene scene, string name )
{
	private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
	private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
	private static readonly Type BlobSerializer = typeof( Scene ).Assembly.GetType( "Sandbox.BlobDataSerializer", throwOnError: true );
	private static readonly MethodInfo CaptureBlobs = BlobSerializer.GetMethod( "Capture", Static );
	private static readonly MethodInfo SaveBlobs = FindJsonMethod( CaptureBlobs.ReturnType, "SaveTo", Members );
	private static readonly MethodInfo LoadBlobs = FindJsonMethod( BlobSerializer, "LoadFrom", Static );
	private static readonly GameObject.SerializeOptions SaveOptions = new();
	private static readonly GameObject.DeserializeOptions RefreshOptions;

	private readonly Dictionary<Guid, ObjectState> _objectsBefore = new();
	private readonly Dictionary<string, Instance[]> _legacyBefore = new( StringComparer.OrdinalIgnoreCase );

	private sealed record ObjectState( Guid Parent, JsonObject Data );

	static ClutterEditHistory()
	{
		typeof( GameObject.SerializeOptions ).GetProperty( "SerializeForUndo", Members ).SetValue( SaveOptions, true );
		var type = typeof( GameObject.DeserializeOptions );
		object options = new GameObject.DeserializeOptions();
		type.GetProperty( "IsRefreshing", Members ).SetValue( options, true );
		type.GetProperty( "ClearAbsentFields", Members ).SetValue( options, true );
		RefreshOptions = (GameObject.DeserializeOptions)options;
	}

	internal void RecordObject( GameObject gameObject )
	{
		if ( !_objectsBefore.ContainsKey( gameObject.Id ) )
			_objectsBefore.Add( gameObject.Id, Capture( gameObject ) );
	}

	internal void RecordCreated( GameObject gameObject )
	{
		_objectsBefore.TryAdd( gameObject.Id, null );
	}

	internal void RecordLegacy( string modelPath )
	{
		if ( !_legacyBefore.ContainsKey( modelPath ) )
			_legacyBefore.Add( modelPath, scene.GetSystem<ClutterGridSystem>().Storage.GetInstances( modelPath ).ToArray() );
	}

	internal void Commit() => Commit( SceneEditorSession.Resolve( scene )?.UndoSystem );

	internal void Commit( UndoSystem undo )
	{
		if ( undo is null || (_objectsBefore.Count == 0 && _legacyBefore.Count == 0) )
			return;

		var grid = scene.GetSystem<ClutterGridSystem>();
		var objectsAfter = _objectsBefore.Keys.ToDictionary( id => id, id => Capture( scene.Directory.FindByGuid( id ) ) );
		var legacyAfter = _legacyBefore.Keys.ToDictionary( path => path, path => grid.Storage.GetInstances( path ).ToArray() );
		undo.Insert( name, () => Restore( _objectsBefore, _legacyBefore ), () => Restore( objectsAfter, legacyAfter ) );
	}

	private static ObjectState Capture( GameObject gameObject )
	{
		if ( !gameObject.IsValid() || gameObject.IsDestroyed )
			return null;

		var captureArgs = CaptureBlobs.GetParameters().Length == 0 ? null : new object[] { false };
		using var blobs = (IDisposable)CaptureBlobs.Invoke( null, captureArgs );
		var json = gameObject.Serialize( SaveOptions );
		SaveBlobs.Invoke( blobs, [json] );
		return new ObjectState( gameObject.Parent?.Id ?? Guid.Empty, json );
	}

	private void Restore( Dictionary<Guid, ObjectState> objects, Dictionary<string, Instance[]> legacy )
	{
		using var scope = scene.Push();
		foreach ( var (id, state) in objects )
		{
			var gameObject = scene.Directory.FindByGuid( id );
			if ( state is null )
			{
				gameObject?.DestroyImmediate();
				continue;
			}

			// A snapshot owns the contents of the painted layer, including its prefab children.
			bool exists = gameObject.IsValid() && !gameObject.IsDestroyed;
			gameObject = exists ? gameObject : new GameObject( false );
			var json = state.Data.DeepClone().AsObject();
			using var blobs = (IDisposable)LoadBlobs.Invoke( null, [json] );
			gameObject.Deserialize( json, exists ? RefreshOptions : default );
			var parent = scene.Directory.FindByGuid( state.Parent ) ?? scene;
			gameObject.SetParent( parent, false );
			if ( gameObject.Components.Get<ClutterComponent>() is { } layer )
				ClutterByDefinitionTool.RefreshLayer( layer );
		}

		if ( legacy.Count > 0 )
		{
			var grid = scene.GetSystem<ClutterGridSystem>();
			foreach ( var (path, instances) in legacy )
			{
				grid.Storage.ClearModel( path );
				if ( instances.Length > 0 )
					grid.Storage.AddInstances( path, instances );
			}
			grid.Flush();
		}

		ClutterSceneChanges.MarkModified( SceneEditorSession.Resolve( scene ) );
	}

	private static MethodInfo FindJsonMethod( Type type, string name, BindingFlags flags )
	{
		return type.GetMethods( flags ).Single( method => method.Name == name
			&& method.GetParameters() is [var parameter] && parameter.ParameterType.IsAssignableFrom( typeof( JsonObject ) ) );
	}
}
