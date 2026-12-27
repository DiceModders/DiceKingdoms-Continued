using System;

namespace DiceKingdoms.Meta
{
	[Serializable]
	public struct Version : IEquatable<Version>
	{
		public int major;

		public int minor;

		public int patch;

		/// <summary>Lobby "version" value; must match the original exactly ("v1.0.4").</summary>
		public string Render => $"v{major}.{minor}.{patch}";

		public Version(int major, int minor, int patch)
		{
			this.major = major;
			this.minor = minor;
			this.patch = patch;
		}

		public bool Equals(Version other) => major == other.major && minor == other.minor && patch == other.patch;

		public override bool Equals(object obj) => obj is Version other && Equals(other);

		public override int GetHashCode() => HashCode.Combine(major, minor, patch);

		public override string ToString() => Render;
	}
}
