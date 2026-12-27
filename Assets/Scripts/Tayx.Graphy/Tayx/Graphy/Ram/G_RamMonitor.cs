using UnityEngine;
using UnityEngine.Profiling;

namespace Tayx.Graphy.Ram
{
	// Allocated, reserved and managed (mono) memory in MB.
	public class G_RamMonitor : MonoBehaviour
	{
		private const float MEGABYTE = 1048576f;

		public float AllocatedRam { get; private set; }

		public float ReservedRam { get; private set; }

		public float MonoRam { get; private set; }

		private void Update()
		{
			AllocatedRam = Profiler.GetTotalAllocatedMemoryLong() / MEGABYTE;
			ReservedRam = Profiler.GetTotalReservedMemoryLong() / MEGABYTE;
			MonoRam = Profiler.GetMonoUsedSizeLong() / MEGABYTE;
		}
	}
}
