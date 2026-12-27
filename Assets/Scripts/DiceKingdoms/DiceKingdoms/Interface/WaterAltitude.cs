using Unity.Burst;
using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	// CPU copy of the water shader's displacement: two Shader Graph gradient noises scrolling along x and z.
	[BurstCompile]
	public static class WaterAltitude
	{
		public struct Parameters
		{
			public float timeScale;

			public float positionScale;

			public float amplitude;

			private static readonly int materialTimeScale = Shader.PropertyToID("_DisplacementTimeScale");

			private static readonly int materialPositionScale = Shader.PropertyToID("_DisplacementScale");

			private static readonly int materialAmplitude = Shader.PropertyToID("_DisplacementAmplitude");

			public static Parameters FromMaterial(Material waterMaterial)
			{
				return new Parameters
				{
					timeScale = waterMaterial.GetFloat(materialTimeScale),
					positionScale = waterMaterial.GetFloat(materialPositionScale),
					amplitude = waterMaterial.GetFloat(materialAmplitude)
				};
			}
		}

		private const float SECOND_OFFSET = 50f;

		private static float mod289(float x)
		{
			return x - math.floor(x * (1f / 289f)) * 289f;
		}

		private static float2 mod289(float2 x)
		{
			return x - math.floor(x * (1f / 289f)) * 289f;
		}

		private static float3 mod289(float3 x)
		{
			return x - math.floor(x * (1f / 289f)) * 289f;
		}

		private static float4 mod289(float4 x)
		{
			return x - math.floor(x * (1f / 289f)) * 289f;
		}

		private static float2 water_altitude_Unity_GradientNoise_Dir_float(float2 p)
		{
			p = mod289(p);
			float x = mod289((34f * p.x + 1f) * p.x) + p.y;
			x = mod289((34f * x + 1f) * x);
			x = math.frac(x / 41f) * 2f - 1f;
			return math.normalize(new float2(x - math.floor(x + 0.5f), math.abs(x) - 0.5f));
		}

		private static void water_altitude_Unity_GradientNoise_float(float2 UV, float Scale, out float Out)
		{
			float2 p = UV * Scale;
			float2 ip = math.floor(p);
			float2 fp = p - ip;
			float d00 = math.dot(water_altitude_Unity_GradientNoise_Dir_float(ip), fp);
			float d01 = math.dot(water_altitude_Unity_GradientNoise_Dir_float(ip + new float2(0f, 1f)), fp - new float2(0f, 1f));
			float d10 = math.dot(water_altitude_Unity_GradientNoise_Dir_float(ip + new float2(1f, 0f)), fp - new float2(1f, 0f));
			float d11 = math.dot(water_altitude_Unity_GradientNoise_Dir_float(ip + new float2(1f, 1f)), fp - new float2(1f, 1f));
			fp = fp * fp * fp * (fp * (fp * 6f - 15f) + 10f);
			Out = math.lerp(math.lerp(d00, d01, fp.y), math.lerp(d10, d11, fp.y), fp.x) + 0.5f;
		}

		private static float water_noise_component(float time, float time_scale, float position_scale, float2 world_position, float2 time_direction, float2 offset)
		{
			float2 uv = world_position + offset + time_direction * time * time_scale;
			water_altitude_Unity_GradientNoise_float(uv, position_scale, out float result);
			return result;
		}

		private static float water_noise(float time, float time_scale, float position_scale, float2 world_position)
		{
			float a = water_noise_component(time, time_scale, position_scale, world_position, new float2(1f, 0f), float2.zero);
			float b = water_noise_component(time, time_scale, position_scale, world_position, new float2(0f, 1f), new float2(SECOND_OFFSET));
			return (a + b) * 0.5f;
		}

		private static void water_altitude_float(float time, float time_scale, float position_scale, float amplitude, float2 world_position, out float altitude)
		{
			altitude = (water_noise(time, time_scale, position_scale, world_position) - 0.5f) * 2f * amplitude;
		}

		public static float Altitude(Parameters parameters, float2 worldPosition)
		{
			return Altitude(in parameters, Time.timeSinceLevelLoad, worldPosition);
		}

		private static float Altitude(in Parameters parameters, float time, float2 worldPosition)
		{
			water_altitude_float(time, parameters.timeScale, parameters.positionScale, parameters.amplitude, worldPosition, out float altitude);
			return altitude;
		}

		// Everything a floating object needs (5 altitudes, 40 hashed gradients), compiled by Burst: height at the position,
		// pitch and roll from the slope over its length and width.
		[BurstCompile]
		public static void Float(in Parameters parameters, float time, in float2 position, float length, float width, out float height, out float pitch, out float roll)
		{
			height = Altitude(in parameters, time, position);
			float front = Altitude(in parameters, time, position + new float2(0f, length * 0.5f));
			float back = Altitude(in parameters, time, position - new float2(0f, length * 0.5f));
			pitch = math.atan((front - back) / length);
			float right = Altitude(in parameters, time, position + new float2(width * 0.5f, 0f));
			float left = Altitude(in parameters, time, position - new float2(width * 0.5f, 0f));
			roll = math.atan((right - left) / width);
		}
	}
}
