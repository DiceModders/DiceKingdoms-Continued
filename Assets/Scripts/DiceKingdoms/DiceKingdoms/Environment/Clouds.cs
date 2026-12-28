using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Utility;

namespace DiceKingdoms.Environment
{
	// Clouds of many big stones, seen only from above them: one stone per cell of a grid that drifts with the wind, where a
	// noise (drifting faster and changing) is above the threshold. They grow while the camera rises through them.
	// Rebuild: the original's numbers, but as a Burst job that fills one buffer, drawn with RenderMeshInstanced.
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

		[BurstCompile]
		private struct FillJob : IJob
		{
			public Parameters parameters;

			public float elapsed;

			public float scale;

			// What the camera sees at the height of the clouds, counterclockwise.
			public float2x4 view;

			public NativeList<Matrix4x4> instances;

			public void Execute()
			{
				instances.Clear();
				float2 min = math.min(math.min(view.c0, view.c1), math.min(view.c2, view.c3));
				float2 max = math.max(math.max(view.c0, view.c1), math.max(view.c2, view.c3));
				float2 drift = parameters.windSpeed * (parameters.windSpeedSplit * elapsed);
				int2 from = (int2)math.round((min + drift) / parameters.gridPeriod) - parameters.marginPeriods;
				int2 to = (int2)math.round((max + drift) / parameters.gridPeriod) + parameters.marginPeriods;
				float margin = parameters.marginPeriods * parameters.gridPeriod;
				int left = MAX_CELLS;
				for (int y = from.y; y <= to.y; y++)
				{
					for (int x = from.x; x <= to.x; x++)
					{
						if (--left < 0)
						{
							return;
						}
						float2 position = new float2(x, y) * parameters.gridPeriod - drift;
						if (IsSeen(position, margin))
						{
							Fill(new int2(x, y), position);
						}
					}
				}
			}

			private bool IsSeen(float2 position, float margin)
			{
				for (int i = 0; i < 4; i++)
				{
					float2 a = view[i], b = view[(i + 1) & 3];
					float2 inwards = math.normalizesafe(new float2(a.y - b.y, b.x - a.x));
					if (math.dot(position - a, inwards) < -margin)
					{
						return false;
					}
				}
				return true;
			}

			private void Fill(int2 cell, float2 position)
			{
				float3 at = (position + parameters.windSpeed * elapsed).X0Y() + math.up() * (parameters.deformSpeed * elapsed);
				float mask = noise.cnoise(at / parameters.maskNoiseScale);
				if (mask <= parameters.maskThreshold)
				{
					return;
				}
				uint index = (uint)(cell.y + cell.x * 4096);
				var random = Unity.Mathematics.Random.CreateFromIndex(index == uint.MaxValue ? 0 : index);
				float3 offset = random.NextFloat3(-parameters.maxRandomOffset, parameters.maxRandomOffset);
				quaternion rotation = random.NextQuaternionRotation();
				float size = math.pow((mask - parameters.maskThreshold) / (1f - parameters.maskThreshold), parameters.maskTransition);
				instances.Add(float4x4.TRS(position.X0Y() + math.up() * parameters.altitude + offset, rotation,
					size * parameters.scaleFactor * scale));
			}
		}

		private const int MAX_CELLS = 4095;

		// Limit of one instanced draw.
		private const int MAX_DRAW = 1023;

		[Header("References")]
		[SerializeField]
		private Mesh cloudMesh;

		[SerializeField]
		private Material material;

		[SerializeField]
		[Header("Parameters")]
		private Parameters parameters;

		private NativeList<Matrix4x4> instances;

		protected void OnEnable()
		{
			instances = new NativeList<Matrix4x4>(MAX_DRAW, Allocator.Persistent);
			RenderPipelineManager.beginCameraRendering += Draw;
		}

		protected void OnDisable()
		{
			RenderPipelineManager.beginCameraRendering -= Draw;
			instances.Dispose();
		}

		private void Draw(ScriptableRenderContext context, Camera camera)
		{
			float above = camera.transform.position.y - parameters.altitude;
			if (above <= 0f || (camera.cullingMask & (1 << gameObject.layer)) == 0)
			{
				return;
			}
			float2x4 view = default;
			for (int i = 0; i < 4; i++)
			{
				Ray ray = camera.ViewportPointToRay(new Vector3((i + 1) / 2 % 2, i / 2, 0f));
				float distance = ray.direction.y < -1e-5f
					? math.clamp((parameters.altitude - ray.origin.y) / ray.direction.y, 0f, parameters.maxDistance)
					: parameters.maxDistance;
				view[i] = ((float3)ray.GetPoint(distance)).xz;
			}
			new FillJob
			{
				parameters = parameters,
				elapsed = Time.time,
				scale = math.pow(math.saturate(above / parameters.altitudeTransitionMargin), parameters.altitudeTransitionPower),
				view = view,
				instances = instances
			}.Run();

			var render = new RenderParams(material)
			{
				camera = camera,
				layer = gameObject.layer,
				shadowCastingMode = parameters.castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
				receiveShadows = false,
				worldBounds = new Bounds(camera.transform.position, Vector3.one * (parameters.maxDistance * 4f))
			};
			for (int start = 0; start < instances.Length; start += MAX_DRAW)
			{
				Graphics.RenderMeshInstanced(render, cloudMesh, 0, instances.AsArray(), math.min(MAX_DRAW, instances.Length - start), start);
			}
		}
	}
}
