namespace Utility.SoftFloat
{
    // Helpers the original game added to the library:
    // sq = x * x; clamp = x < min ? min : x > max ? max : x.
    public static partial class mathsf
    {
        public static sfloat sq(sfloat x) => x * x;

        public static sfloat clamp(sfloat x, sfloat min, sfloat max)
        {
            if (x < min) return min;
            if (x > max) return max;
            return x;
        }
    }
}