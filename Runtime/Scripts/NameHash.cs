namespace HHG.NameGenerator.Runtime
{
    // Stable across runs and platforms (unlike string.GetHashCode), so seeded names never change between sessions
    public static class NameHash
    {
        public static int Of(string text)
        {
            unchecked
            {
                uint hash = 2166136261;

                foreach (char character in text)
                {
                    hash = (hash ^ character) * 16777619;
                }

                return (int)hash;
            }
        }

        public static int Combine(int seed, int value)
        {
            unchecked
            {
                uint hash = (uint)seed ^ ((uint)value + 0x9E3779B9 + ((uint)seed << 6) + ((uint)seed >> 2));
                hash ^= hash >> 16;
                hash *= 0x7FEB352D;
                hash ^= hash >> 15;
                hash *= 0x846CA68B;
                hash ^= hash >> 16;
                return (int)hash;
            }
        }

        // In [0, 1)
        public static float ToUnit(int hash) => (uint)hash / 4294967296f;
    }
}
