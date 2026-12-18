using System.Collections.Generic;

namespace HHG.NameGenerator.Runtime
{
    // What a name is about: each role (like a banner's primary color or emblem) carries the lexicon tags it stands for.
    // The same roles and salt always give the same seed; the generator mixes it with the caller's random source
    public class NameContext
    {
        public int Salt => salt;
        public int RoleCount => roles.Count;

        private readonly int salt;
        private readonly List<KeyValuePair<string, string[]>> roles = new List<KeyValuePair<string, string[]>>();

        public NameContext(int salt = 0)
        {
            this.salt = salt;
        }

        public NameContext AddRole(string role, params string[] tags)
        {
            roles.Add(new KeyValuePair<string, string[]>(role, tags));
            return this;
        }

        public bool RoleHasAnyTag(string role, IReadOnlyList<string> tags)
        {
            foreach (KeyValuePair<string, string[]> pair in roles)
            {
                if (pair.Key == role && HasAnyTag(pair.Value, tags)) return true;
            }

            return false;
        }

        public bool AnyRoleHasAnyTag(IReadOnlyList<string> tags)
        {
            foreach (KeyValuePair<string, string[]> pair in roles)
            {
                if (HasAnyTag(pair.Value, tags)) return true;
            }

            return false;
        }

        public void AddRolesWithAnyTag(IReadOnlyList<string> tags, HashSet<string> coveredRoles)
        {
            foreach (KeyValuePair<string, string[]> pair in roles)
            {
                if (HasAnyTag(pair.Value, tags)) coveredRoles.Add(pair.Key);
            }
        }

        public int GetSeed()
        {
            int seed = NameHash.Combine(NameHash.Of("seed"), salt);

            foreach (KeyValuePair<string, string[]> pair in roles)
            {
                seed = NameHash.Combine(seed, NameHash.Of(pair.Key));

                foreach (string tag in pair.Value)
                {
                    seed = NameHash.Combine(seed, NameHash.Of(tag));
                }
            }

            return seed;
        }

        private static bool HasAnyTag(string[] roleTags, IReadOnlyList<string> tags)
        {
            foreach (string tag in tags)
            {
                if (System.Array.IndexOf(roleTags, tag) >= 0) return true;
            }

            return false;
        }
    }
}
