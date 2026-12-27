using System;
using System.Runtime.CompilerServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace DiceKingdoms.Environment
{
	[ExecuteInEditMode]
	[BurstCompile]
	public class Clouds : MonoBehaviour
	{
		[Serializable]
		public struct Parameters
		{
			[Header("Constants")]
			public float altitude;

			public float gridPeriod;

			public float maxDistance;

			public float scaleFactor;

			public int marginPeriods;

			[System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.U1)]
			public bool castShadows;

			[Header("Wind")]
			public float2 windSpeed;

			[Range(0f, 1f)]
			public float windSpeedSplit;

			public float deformSpeed;

			[Header("Mask")]
			public float maskNoiseScale;

			public float maskThreshold;

			public float maskTransition;

			[Header("Altitude Transition")]
			public float altitudeTransitionMargin;

			public float altitudeTransitionPower;

			[Header("Variations")]
			public float3 maxRandomOffset;
		}

		public delegate void FillInstances_00000B0F_0024PostfixBurstDelegate(in Parameters parameters, in float elapsed, in float altitudeScaleFactor, in UnsafeList<float2> viewportAtCloudAltitude, ref UnsafeList<float4x4> instances);

		internal static class FillInstances_00000B0F_0024BurstDirectCall
		{
			private static IntPtr Pointer;

			private static IntPtr DeferredCompilation;

			[BurstDiscard]
			private static void GetFunctionPointerDiscard(ref IntPtr P_0)
			{
			}

			private static IntPtr GetFunctionPointer()
			{
				return (IntPtr)0;
			}

			public static void Constructor()
			{
			}

			public static void Initialize()
			{
			}

			public static void Invoke(in Parameters parameters, in float elapsed, in float altitudeScaleFactor, in UnsafeList<float2> viewportAtCloudAltitude, ref UnsafeList<float4x4> instances)
			{
			}
		}

		[Header("References")]
		[SerializeField]
		private Mesh cloudMesh;

		[SerializeField]
		private Material material;

		[SerializeField]
		[Header("Parameters")]
		private Parameters parameters;

		private int matricesCount;

		private Matrix4x4[] matricesBuffer;

		private static float Elapsed => 0f;

		protected void OnEnable()
		{
		}

		protected void OnDisable()
		{
		}

		private void Draw(ScriptableRenderContext scriptableRenderContext, Camera camera)
		{
		}

		private void DrawMatrices(Camera camera)
		{
		}

		[BurstCompile]
		public static void FillInstances(in Parameters parameters, in float elapsed, in float altitudeScaleFactor, in UnsafeList<float2> viewportAtCloudAltitude, ref UnsafeList<float4x4> instances)
		{
		}

		private static int2 WorldToGrid(in Parameters parameters, in float elapsed, in float2 position)
		{
			return default;
		}

		private static float2 GridToWorld(in Parameters parameters, in float elapsed, in int2 position)
		{
			return default;
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		[BurstCompile]
		public static void FillInstances_0024BurstManaged(in Parameters parameters, in float elapsed, in float altitudeScaleFactor, in UnsafeList<float2> viewportAtCloudAltitude, ref UnsafeList<float4x4> instances)
		{
		}
	}
}
