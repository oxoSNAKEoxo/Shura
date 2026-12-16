using System;

namespace Shura;

/// <summary>Module de planification des naissances. La simulation et le rendu restent propriétaires de l'émetteur.</summary>
public abstract class VfxEmissionModule : Component
{
	/// <summary>Nom de la couche ciblée sur le parent. Vide pour cibler l'émetteur porteur du module.</summary>
	[Property, Group( "Emission" )] public string TargetEmitter { get; set; }
	/// <summary>Temps avant la première naissance de ce module, en secondes.</summary>
	[Property, Group( "Emission" )] public float StartDelay { get; set; }
	/// <summary>Fenêtre d'activité après le délai. Zéro laisse la durée de l'émetteur ou son arrêt décider.</summary>
	[Property, Group( "Emission" )] public float Duration { get; set; }

	internal virtual float EndTime => StartDelay + MathF.Max( 0f, Duration );
	internal abstract bool IsIndefinite { get; }

	internal abstract void ResetEmission();
	internal abstract void Advance( float previousTime, float currentTime, Action<float> emit );
	internal virtual void AdvanceMotion( Transform previous, Transform current, float previousTime, float currentTime,
		Action<Transform, float> emit ) { }
	internal abstract int EstimateMaxParticles( float tailDuration, float stepDuration );

	protected bool Includes( float time ) =>
		time >= StartDelay - 0.000001f && (Duration <= 0f || time <= StartDelay + Duration + 0.000001f);

	internal static VfxEmissionModule[] Resolve( GameObject emitter )
	{
		var modules = emitter.Components.GetAll<VfxEmissionModule>( FindMode.EverythingInSelf ).ToList();
		if ( emitter.Parent.IsValid() )
			modules.AddRange( emitter.Parent.Components.GetAll<VfxEmissionModule>( FindMode.EverythingInSelf )
				.Where( module => string.Equals( module.TargetEmitter, emitter.Name, StringComparison.OrdinalIgnoreCase ) ) );
		return modules.Where( module => module.Enabled ).ToArray();
	}
}

[Title( "Salve VFX" ), Category( "Shura / VFX / Emission" )]
public sealed class VfxBurstEmission : VfxEmissionModule
{
	/// <summary>Nombre de particules émises à chaque salve.</summary>
	[Property, Group( "Emission" )] public int Count { get; set; } = 1;
	/// <summary>Temps entre deux salves. Zéro produit une seule salve.</summary>
	[Property, Group( "Emission" )] public float Interval { get; set; }

	private float _nextTime;

	internal override bool IsIndefinite => Interval > 0f && Duration <= 0f;
	internal override float EndTime => Interval <= 0f && Duration <= 0f ? StartDelay : base.EndTime;

	internal override void ResetEmission() => _nextTime = StartDelay;

	internal override void Advance( float previousTime, float currentTime, Action<float> emit )
	{
		if ( Count <= 0 )
			return;
		while ( _nextTime <= currentTime + 0.000001f )
		{
			if ( _nextTime >= previousTime - 0.000001f && Includes( _nextTime ) )
				for ( var index = 0; index < Count; index++ )
					emit( _nextTime );
			if ( Interval <= 0f )
			{
				_nextTime = float.PositiveInfinity;
				break;
			}
			_nextTime += Interval;
		}
	}

	internal override int EstimateMaxParticles( float tailDuration, float stepDuration )
	{
		var repetitions = Interval > 0f ? MathF.Ceiling( tailDuration / Interval ) + 1 : 1;
		return Math.Max( 0, (int)(Count * repetitions) );
	}
}

[Title( "Débit temporel VFX" ), Category( "Shura / VFX / Emission" )]
public sealed class VfxRateEmission : VfxEmissionModule
{
	/// <summary>Nombre de naissances par seconde.</summary>
	[Property, Group( "Emission" )] public float Rate { get; set; } = 1f;

	private int _nextIndex;

	internal override bool IsIndefinite => Rate > 0f && Duration <= 0f;

	internal override void ResetEmission() => _nextIndex = 1;

	internal override void Advance( float previousTime, float currentTime, Action<float> emit )
	{
		if ( Rate <= 0f )
			return;
		var expected = (int)MathF.Floor( (currentTime - StartDelay) * Rate + 0.000001f );
		while ( _nextIndex <= expected )
		{
			var time = StartDelay + _nextIndex / Rate;
			if ( time >= previousTime - 0.000001f && Includes( time ) )
				emit( time );
			_nextIndex++;
		}
	}

	internal override int EstimateMaxParticles( float tailDuration, float stepDuration ) =>
		Math.Max( 0, (int)MathF.Ceiling( Rate * (tailDuration + stepDuration * 2f) ) + 1 );
}

[Title( "Émission par distance VFX" ), Category( "Shura / VFX / Emission" )]
public sealed class VfxDistanceEmission : VfxEmissionModule
{
	/// <summary>Distance parcourue entre deux naissances, en centimètres.</summary>
	[Property, Group( "Emission" )] public float SpacingCm { get; set; } = 20f;
	/// <summary>Distance maximale acceptée sur un pas. Au-delà, le module considère une téléportation et ne réémet pas le trajet.</summary>
	[Property, Group( "Emission" )] public float MaximumStepDistanceCm { get; set; } = 5000f;
	/// <summary>Nombre maximal de naissances produites par un pas de simulation.</summary>
	[Property, Group( "Emission" )] public int MaximumBirthsPerStep { get; set; } = 512;

	private float _distanceRemainder;

	internal override bool IsIndefinite => SpacingCm > 0f && Duration <= 0f;

	internal override void ResetEmission() => _distanceRemainder = 0f;
	internal override void Advance( float previousTime, float currentTime, Action<float> emit ) { }

	internal override void AdvanceMotion( Transform previous, Transform current, float previousTime, float currentTime,
		Action<Transform, float> emit )
	{
		if ( SpacingCm <= 0f || currentTime <= previousTime || currentTime < StartDelay )
			return;
		var distance = (current.Position - previous.Position).Length * 2.54f;
		if ( distance <= 0f || distance > MaximumStepDistanceCm )
		{
			if ( distance > MaximumStepDistanceCm )
				_distanceRemainder = 0f;
			return;
		}

		var end = Duration > 0f ? Math.Min( currentTime, StartDelay + Duration ) : currentTime;
		var startFraction = Math.Clamp( (Math.Max( previousTime, StartDelay ) - previousTime) / (currentTime - previousTime), 0f, 1f );
		var endFraction = Math.Clamp( (end - previousTime) / (currentTime - previousTime), 0f, 1f );
		if ( endFraction <= startFraction )
			return;

		var spacing = Math.Max( 0.1f, SpacingCm );
		var available = distance * (endFraction - startFraction);
		var total = _distanceRemainder + available;
		var births = Math.Min( (int)(total / spacing), Math.Max( 0, MaximumBirthsPerStep ) );
		var first = spacing - _distanceRemainder;
		for ( var index = 0; index < births; index++ )
		{
			var fraction = startFraction + (first + index * spacing) / distance;
			if ( fraction > endFraction + 0.000001f )
				break;
			var time = previousTime + (currentTime - previousTime) * fraction;
			if ( Includes( time ) )
				emit( global::Transform.Lerp( previous, current, fraction, true ), time );
		}
		_distanceRemainder = total - (int)(total / spacing) * spacing;
	}

	internal override int EstimateMaxParticles( float tailDuration, float stepDuration ) => Math.Max( 1, MaximumBirthsPerStep );
}
