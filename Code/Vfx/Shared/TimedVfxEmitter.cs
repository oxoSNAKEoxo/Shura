using System;

namespace Shura;

public abstract class TimedVfxEmitter : VfxReviewEffect
{
	protected abstract float ConfiguredEmissionDuration { get; }
	protected abstract bool IsContinuous { get; }
	protected abstract string PreviewPath { get; }
	protected const float InchesPerCentimeter = 1f / 2.54f;
	protected const float StepDuration = 1f / (2 * PreviewFramesPerSecond);
	protected abstract float TailDuration { get; }
	protected float Elapsed => _step * StepDuration;
	protected float EmissionEnd { get; private set; }
	protected Random RandomStream { get; private set; }

	private FireSlashPreviewMotion _motion;
	private Transform _pose;
	private int _seed;
	private int _step;
	private float _remainder;
	private bool _ready;

	internal override bool IsPreviewReady => ManualPreview && _ready;
	internal override int PreviewFrame => _step / 2;
	internal override int PreviewEndFrame => (int)MathF.Ceiling( (PreviewEmissionDuration + TailDuration) * PreviewFramesPerSecond );
	private float PreviewEmissionDuration => IsContinuous ? (_motion?.Duration ?? 1f) : MathF.Max( 0f, ConfiguredEmissionDuration );

	protected override void OnEnabled()
	{
		_ready = CreateRenderer();
		if ( !_ready )
		{
			Enabled = false;
			return;
		}
		if ( ManualPreview && PreviewPath is { } path )
			_motion = new FireSlashPreviewMotion( path );
		RestartPreview();
	}

	protected override void OnDisabled()
	{
		_ready = false;
		_motion = null;
		ReleaseRenderer();
	}

	protected override void OnUpdate()
	{
		if ( ManualPreview || !_ready )
			return;

		_remainder += Time.Delta;
		var target = WorldTransform;
		var previous = _pose;
		var steps = (int)(_remainder / StepDuration);
		for ( var i = 1; i <= steps; i++ )
		{
			if ( Elapsed >= EmissionEnd + TailDuration )
			{
				GameObject.Destroy();
				return;
			}
			Advance( global::Transform.Lerp( previous, target, i / (float)steps, true ) );
		}
		_remainder -= steps * StepDuration;
	}

	public override void StopEmission() => EmissionEnd = Math.Min( EmissionEnd, Elapsed );

	internal override void RestartPreview()
	{
		_seed = Game.Random.Next();
		ResetTimeline();
	}

	internal override void BeginNextPreviewCycle() => RestartPreview();

	internal override void SeekPreview( int frame )
	{
		if ( !IsPreviewReady )
			return;
		var target = Math.Clamp( frame, 0, PreviewEndFrame ) * 2;
		if ( target < _step )
			ResetTimeline();
		while ( _step < target )
			Advance( PreviewPose( Elapsed + StepDuration ) );
	}

	private Transform PreviewPose( float time ) => _motion?.GetPose( time, WorldTransform ) ?? WorldTransform;

	private void ResetTimeline()
	{
		_step = 0;
		_remainder = 0f;
		EmissionEnd = ManualPreview ? PreviewEmissionDuration : IsContinuous ? float.PositiveInfinity : MathF.Max( 0f, ConfiguredEmissionDuration );
		_pose = PreviewPose( 0f );
		RandomStream = new Random( _seed );
		ResetEmitter( _pose );
	}

	private void Advance( Transform pose )
	{
		var previousTime = Elapsed;
		_step++;
		AdvanceEmitter( _pose, pose, previousTime );
		_pose = pose;
	}

	protected Transform BirthPose( Transform previous, Transform current, float birth, float previousTime ) =>
		global::Transform.Lerp( previous, current, Math.Clamp( (birth - previousTime) / StepDuration, 0f, 1f ), true );

	protected float Sample( float first, float last ) => first + (last - first) * RandomStream.NextSingle();
	protected static Vector3 FromUnreal( Vector3 value ) => new Vector3( value.x, -value.y, value.z ) * InchesPerCentimeter;
	protected abstract bool CreateRenderer();
	protected abstract void ReleaseRenderer();
	protected abstract void ResetEmitter( Transform pose );
	protected abstract void AdvanceEmitter( Transform previous, Transform current, float previousTime );
}
