using Unity.Mathematics;
using UnityEngine;
using Pool = Utility.Pooling.Pooling;

namespace DiceKingdoms.Interface
{
	// Swaps a figure (unit or inhabitant) for its ragdoll: the pooled ragdoll copies the figure's pose (scale, local
	// position and rotation of every active child, matched in order), its colours plus a tint, and gets an impulse.
	public class ReplaceWithRagdoll : MonoBehaviour
	{
		[Header("References")]
		public Ragdoll ragdollPrefab;

		private ColoredPaperUtils coloredPaper;

		public ColoredPaperUtils ColoredPaper => coloredPaper;

		protected void Awake()
		{
			coloredPaper = GetComponent<ColoredPaperUtils>();
		}

		public void CreateRagdoll(float3 impulse, ColoredPaperUtils.TintColors tint)
		{
			TempEffects tempEffects = TempEffects.Instance;
			Ragdoll ragdoll = Pool.Allocate(ragdollPrefab, tempEffects != null ? tempEffects.transform : null);
			Transform source = transform;
			Transform target = ragdoll.transform;
			Copy(source, target);
			target.SetPositionAndRotation(source.position, source.rotation);
			ColoredPaperUtils paper = ragdoll.ColoredPaper;
			if (paper != null)
			{
				paper.CopyFrom(coloredPaper);
				paper.Tint(tint);
			}
			ragdoll.Teleport();
			Rigidbody receiver = ragdoll.ForceReceiver;
			if (receiver != null)
			{
				receiver.AddForce(impulse, ForceMode.Impulse);
			}
		}

		// Pairs the active children of both hierarchies in order.
		private static void Copy(Transform old, Transform @new)
		{
			@new.localScale = old.localScale;
			old.GetLocalPositionAndRotation(out Vector3 localPosition, out Quaternion localRotation);
			@new.SetLocalPositionAndRotation(localPosition, localRotation);
			int oldCount = old.childCount;
			int newCount = @new.childCount;
			int i = 0;
			int j = 0;
			while (true)
			{
				while (i < oldCount && !old.GetChild(i).gameObject.activeSelf)
				{
					i++;
				}
				while (j < newCount && !@new.GetChild(j).gameObject.activeSelf)
				{
					j++;
				}
				if (i >= oldCount || j >= newCount)
				{
					return;
				}
				Copy(old.GetChild(i), @new.GetChild(j));
				i++;
				j++;
			}
		}
	}
}
