using UnityEngine;
using UnityEngine.CrashReportHandler;

namespace Utility.Pooling
{
	// Added to every pooled instance: reports pooled objects destroyed outside of quitting or scene unloading.
	public class PooledDestroyWatch : MonoBehaviour
	{
		private static bool quitting;

		private static bool quittingCallbackRegistered;

		protected void Awake()
		{
			if (!quittingCallbackRegistered)
			{
				Application.quitting += QuittingCallback;
				quittingCallbackRegistered = true;
			}
		}

		private static void QuittingCallback()
		{
			Debug.Log("Quitting.");
			CrashReportHandler.enableCaptureExceptions = false;
			quitting = true;
		}

		protected void OnDestroy()
		{
			if (!quitting && gameObject.scene.isLoaded)
			{
				Debug.LogError("Destroying pooled object: `" + name + "`.", this);
			}
		}
	}
}
