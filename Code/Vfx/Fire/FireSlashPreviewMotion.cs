using System;
using System.Globalization;

namespace Shura;

internal sealed class FireSlashPreviewMotion
{
	internal const string StaffSpinPath = "resources/vfx/fire/staff-spin-fx-trail.csv";
	internal const string KwangSlashPath = "resources/vfx/fire/kwang-fire-slash.csv";
	internal const string KwangSwordPath = "resources/vfx/fire/kwang-fire-sword.csv";
	private readonly List<PoseSample> _samples = new();

	internal float Duration => _samples.Count > 1 ? _samples[^1].Time : 0f;

	internal FireSlashPreviewMotion( string path )
	{
		if ( !FileSystem.Mounted.FileExists( path ) )
		{
			Log.Warning( $"Missing Unreal weapon preview trajectory: {path}" );
			return;
		}

		var rows = FileSystem.Mounted.ReadAllText( path ).Split( '\n', StringSplitOptions.RemoveEmptyEntries );
		var min = new Vector3( float.PositiveInfinity );
		var max = new Vector3( float.NegativeInfinity );
		for ( var i = 1; i < rows.Length; i++ )
		{
			var fields = rows[i].Split( ',' );
			if ( fields.Length != 8 )
				continue;

			var values = Array.ConvertAll( fields, field => float.Parse( field, CultureInfo.InvariantCulture ) );
			var position = new Vector3( values[1], -values[2], values[3] ) / 2.54f;
			var rotation = new Rotation( -values[4], values[5], -values[6], values[7] );
			_samples.Add( new( values[0], new Transform( position, rotation ) ) );
			min = Vector3.Min( min, position );
			max = Vector3.Max( max, position );
		}

		var center = (min + max) * 0.5f;
		for ( var i = 0; i < _samples.Count; i++ )
		{
			var sample = _samples[i];
			var pose = new Transform( sample.Pose.Position - center, sample.Pose.Rotation );
			_samples[i] = new( sample.Time, pose );
		}
	}

	internal Transform GetPose( float time, Transform anchor )
	{
		if ( _samples.Count < 2 )
			return anchor;

		time = Math.Clamp( time, 0f, Duration );
		var index = Math.Min( (int)(time * VfxReviewEffect.PreviewFramesPerSecond), _samples.Count - 2 );
		var a = _samples[index];
		var b = _samples[index + 1];
		var blend = Math.Clamp( (time - a.Time) / (b.Time - a.Time), 0f, 1f );
		var pose = global::Transform.Lerp( a.Pose, b.Pose, blend, true );
		return new Transform( anchor.PointToWorld( pose.Position ), anchor.Rotation * pose.Rotation, anchor.Scale );
	}

	private readonly record struct PoseSample( float Time, Transform Pose );
}
