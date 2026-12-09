namespace Shura;

internal sealed class FrontalGesture
{
	private const string Punch = "Melee_Punch_Attack_Right";
	// Peak forward reach measured on the human model's right-hand bone.
	private const float ContactCycle = 0.142f;

	private readonly float _windup;
	private readonly float _recovery;
	private readonly SkinnedModelRenderer _body;
	private readonly string _previousSequence;
	private readonly float _previousRate;
	private readonly bool _previousLooping;
	private TimeSince _phaseStarted;
	private bool _recovering;
	private bool _active;

	internal FrontalGesture( GameObject actor, float windup, float recovery )
	{
		_windup = System.Math.Max( windup, 0.01f );
		_recovery = System.Math.Max( recovery, 0.01f );
		_body = actor.GetComponentsInChildren<SkinnedModelRenderer>()
			.FirstOrDefault( body => body.UseAnimGraph && body.Sequence.SequenceNames.Contains( Punch ) );
		if ( !_body.IsValid() )
			return;

		_previousSequence = _body.Sequence.Name;
		_previousRate = _body.Sequence.PlaybackRate;
		_previousLooping = _body.Sequence.Looping;
		_body.UseAnimGraph = false;
		_body.Sequence.Name = Punch;
		_body.Sequence.Looping = false;
		_body.Sequence.PlaybackRate = 0f;
		_phaseStarted = 0f;
		_active = true;
	}

	internal void Update( bool preparing )
	{
		if ( !_active || !_body.IsValid() )
			return;
		if ( !preparing && !_recovering )
		{
			_recovering = true;
			_phaseStarted = 0f;
		}

		var phaseProgress = System.Math.Clamp( (float)_phaseStarted / (_recovering ? _recovery : _windup), 0f, 1f );
		_body.Sequence.TimeNormalized = _recovering
			? ContactCycle + (1f - ContactCycle) * phaseProgress
			: ContactCycle * phaseProgress;
	}

	internal void Stop()
	{
		if ( !_active || !_body.IsValid() )
			return;
		_body.Sequence.Name = _previousSequence;
		_body.Sequence.Looping = _previousLooping;
		_body.Sequence.PlaybackRate = _previousRate;
		_body.UseAnimGraph = true;
		_active = false;
	}
}
