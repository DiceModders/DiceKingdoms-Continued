using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Utility.Pooling
{
	// Prefab-keyed object pools. Freed instances are deactivated and parked under unallocatedHolder.
	// Pools with a buffer size are refilled in the background within a per-frame time budget.
	public class Pooling : MonoBehaviour
	{
		private interface IPool
		{
			int RequiredBuffering { get; }

			bool RequiresBuffering { get; }

			void Free(GameObject gameObject);

			void DoBuffering();
		}

		private class Pool<T> : IPool where T : Component
		{
			private readonly T prefab;

			private readonly Transform unallocatedHolder;

			private readonly Stack<T> unallocated = new Stack<T>();

			private readonly int poolNumber;

			private readonly Dictionary<GameObject, T> gameObjectToInstance = new Dictionary<GameObject, T>();

			private int allocatedCounter;

			public int BufferSize { get; set; }

			public int RequiredBuffering => Math.Max(BufferSize - unallocated.Count, 0);

			public bool RequiresBuffering => unallocated.Count < BufferSize;

			public Pool(T prefab, Transform unallocatedHolder, int poolNumber)
			{
				this.prefab = prefab;
				this.unallocatedHolder = unallocatedHolder;
				this.poolNumber = poolNumber;
			}

			public T Allocate(Vector3 position, Quaternion rotation, Transform parent)
			{
				T instance = Allocate();
				Transform transform = instance.transform;
				if (transform.parent != parent)
				{
					transform.SetParent(parent, false);
				}
				transform.SetPositionAndRotation(position, rotation);
				instance.gameObject.SetActive(true);
				return instance;
			}

			private T Allocate()
			{
				return unallocated.TryPop(out T instance) ? instance : AllocateNew();
			}

			private T AllocateNew()
			{
				T instance = UnityEngine.Object.Instantiate(prefab, unallocatedHolder);
				allocatedCounter++;
				instance.name = string.Format("{0} <{1:00}> #{2:0000}", prefab.name, poolNumber, allocatedCounter);
				GameObject gameObject = instance.gameObject;
				gameObject.AddComponent<PooledDestroyWatch>();
				gameObjectToInstance[gameObject] = instance;
				return instance;
			}

			private void Free(T allocated)
			{
				allocated.gameObject.SetActive(false);
				Transform transform = allocated.transform;
				if (transform.parent != unallocatedHolder)
				{
					transform.SetParent(unallocatedHolder, false);
				}
				unallocated.Push(allocated);
			}

			public void Free(GameObject gameObject)
			{
				Free(gameObjectToInstance[gameObject]);
			}

			public void DoBuffering()
			{
				if (RequiresBuffering)
				{
					Free(AllocateNew());
				}
			}
		}

		[Header("References")]
		[SerializeField]
		private Transform unallocatedHolder;

		[SerializeField]
		[Header("Constants")]
		private float millisecondBufferingBudget;

		[SerializeField]
		[Header("Debug")]
		private int bufferingRemaining;

		private readonly Dictionary<GameObject, IPool> poolByPrefab = new Dictionary<GameObject, IPool>();

		private readonly Dictionary<GameObject, IPool> poolByInstance = new Dictionary<GameObject, IPool>();

		private readonly Dictionary<GameObject, List<Action>> onFreeByInstance = new Dictionary<GameObject, List<Action>>();

		private readonly Dictionary<GameObject, List<Action>> onAllocateByInstance = new Dictionary<GameObject, List<Action>>();

		private readonly Stack<IPool> poolsRequiringBuffering = new Stack<IPool>();

		private int poolCounter;

		private static Pooling Instance { get; set; }

		protected void Awake()
		{
			if (Instance != null)
			{
				Destroy(gameObject);
				return;
			}
			Instance = this;
		}

		public static T Allocate<T>(T prefab, Transform parent) where T : Component
		{
			return Allocate(prefab, parent.position, parent.rotation, parent);
		}

		public static T Allocate<T>(T prefab, Vector3 position, Quaternion rotation, Transform parent) where T : Component
		{
			return Instance.DoAllocate(prefab, position, rotation, parent);
		}

		private T DoAllocate<T>(T prefab, Vector3 position, Quaternion rotation, Transform parent) where T : Component
		{
			Pool<T> pool = GetPool(prefab);
			bool requiredBuffering = pool.RequiresBuffering;
			T instance = pool.Allocate(position, rotation, parent);
			if (!requiredBuffering && pool.RequiresBuffering)
			{
				poolsRequiringBuffering.Push(pool);
			}
			GameObject gameObject = instance.gameObject;
			poolByInstance[gameObject] = pool;
			if (onAllocateByInstance.TryGetValue(gameObject, out List<Action> actions))
			{
				for (int i = 0; i < actions.Count; i++)
				{
					actions[i]();
				}
			}
			return instance;
		}

		public static void Free<T>(T instance) where T : Component
		{
			Free(instance.gameObject);
		}

		public static void Free(GameObject gameObject)
		{
			if (Instance != null)
			{
				Instance.DoFree(gameObject);
			}
		}

		private void DoFree(GameObject gameObject)
		{
			if (!poolByInstance.TryGetValue(gameObject, out IPool pool))
			{
				Debug.LogError("Freeing object which is not pooled: `" + gameObject.name + "`.", gameObject);
				Destroy(gameObject);
				return;
			}
			if (onFreeByInstance.TryGetValue(gameObject, out List<Action> actions))
			{
				for (int i = 0; i < actions.Count; i++)
				{
					actions[i]();
				}
			}
			pool.Free(gameObject);
		}

		public static void RegisterOnFree(Transform transform, Action action)
		{
			if (Instance != null)
			{
				Instance.DoRegisterOnFree(transform, action);
			}
		}

		// Registers on the nearest pooled ancestor (or the transform itself); no-op when none is pooled.
		private void DoRegisterOnFree(Transform transform, Action action)
		{
			Transform pooled = PooledAncestor(transform);
			if (pooled == null)
			{
				return;
			}
			ActionsOf(onFreeByInstance, pooled.gameObject).Add(action);
		}

		public static void RegisterOnAllocate(Transform transform, Action action)
		{
			if (Instance != null)
			{
				Instance.DoRegisterOnAllocate(transform, action);
			}
		}

		// Same lookup as DoRegisterOnFree; the action also runs once immediately.
		private void DoRegisterOnAllocate(Transform transform, Action action)
		{
			Transform pooled = PooledAncestor(transform);
			if (pooled == null)
			{
				return;
			}
			ActionsOf(onAllocateByInstance, pooled.gameObject).Add(action);
			action();
		}

		private Transform PooledAncestor(Transform transform)
		{
			while (!poolByInstance.ContainsKey(transform.gameObject))
			{
				transform = transform.parent;
				if (transform == null)
				{
					return null;
				}
			}
			return transform;
		}

		private static List<Action> ActionsOf(Dictionary<GameObject, List<Action>> byInstance, GameObject gameObject)
		{
			if (!byInstance.TryGetValue(gameObject, out List<Action> actions))
			{
				actions = new List<Action>();
				byInstance[gameObject] = actions;
			}
			return actions;
		}

		public static bool IsPooled<T>(T instance) where T : Component
		{
			return Instance != null && Instance.DoIsPooled(instance);
		}

		private bool DoIsPooled<T>(T instance) where T : Component
		{
			return poolByInstance.ContainsKey(instance.gameObject);
		}

		public static void SetBufferSize<T>(T prefab, int size) where T : Component
		{
			Instance.DoSetBufferSize(prefab, size);
		}

		private void DoSetBufferSize<T>(T prefab, int size) where T : Component
		{
			Pool<T> pool = GetPool(prefab);
			bool requiredBuffering = pool.RequiresBuffering;
			pool.BufferSize = size;
			if (!requiredBuffering && pool.RequiresBuffering)
			{
				poolsRequiringBuffering.Push(pool);
			}
		}

		private Pool<T> GetPool<T>(T prefab) where T : Component
		{
			GameObject key = prefab.gameObject;
			if (!poolByPrefab.TryGetValue(key, out IPool pool))
			{
				poolCounter++;
				pool = new Pool<T>(prefab, unallocatedHolder, poolCounter);
				poolByPrefab[key] = pool;
			}
			return (Pool<T>)pool;
		}

		// Background buffering: fills pools until the frame's time budget is spent.
		protected void Update()
		{
			if (poolsRequiringBuffering.Count == 0)
			{
				bufferingRemaining = 0;
				return;
			}
			long start = Stopwatch.GetTimestamp();
			double ticksPerMillisecond = Stopwatch.Frequency / 1000.0;
			while ((Stopwatch.GetTimestamp() - start) / ticksPerMillisecond < millisecondBufferingBudget
				&& poolsRequiringBuffering.TryPeek(out IPool pool))
			{
				pool.DoBuffering();
				if (!pool.RequiresBuffering)
				{
					IPool popped = poolsRequiringBuffering.Pop();
					Debug.Assert(popped == pool);
				}
			}
			int remaining = 0;
			foreach (IPool pending in poolsRequiringBuffering)
			{
				remaining += pending.RequiredBuffering;
			}
			bufferingRemaining = remaining;
		}

		protected void OnDestroy()
		{
			if (Instance == this)
			{
				Instance = null;
			}
		}
	}
}
