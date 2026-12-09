using System.Collections.Concurrent;

namespace Shura;

internal static class VfxRenderAttributePool
{
	private static readonly ConcurrentQueue<RenderAttributes> Available = new();

	internal static RenderAttributes Rent() =>
		Available.TryDequeue( out var attributes ) ? attributes : new RenderAttributes();

	internal static void Return( RenderAttributes attributes )
	{
		attributes.Clear();
		Available.Enqueue( attributes );
	}
}
