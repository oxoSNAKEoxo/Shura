namespace Shura;

public sealed partial class TechniqueActions
{
	private ElementalDefense _elementalDefense;

	internal bool StartElementalDefense( ElementalDefenseProfile profile )
	{
		if ( _elementalDefense.IsValid() )
			_elementalDefense.End();
		_elementalDefense = ElementalDefense.Start( Controller, profile );
		return true;
	}

	internal int AbsorbWithElementalDefense( int amount, Vector3 origin ) =>
		_elementalDefense.IsValid() ? _elementalDefense.Absorb( amount, origin ) : amount;

	private void EndElementalDefense()
	{
		if ( _elementalDefense.IsValid() )
			_elementalDefense.End();
	}
}
