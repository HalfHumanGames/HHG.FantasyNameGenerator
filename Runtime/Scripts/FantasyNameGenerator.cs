using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace HHG.NameGenerator.Runtime
{
    public class FantasyNameGenerator : MonoBehaviour
    {
        private const string vowels = "aeiou";
        private const string consonants = "bcdfghjklmnpqrstvwxyz";
        private const string middleLetters = "aeioulnrst";
        private const int lookAlikePrefixLength = 3;
        private const int lookAlikeDistance = 2;
        private const int maxBannedAttempts = 50;

        [SerializeField] private int minLength = 4;
        [SerializeField] private int maxLength = 8;
        [SerializeField] private float middleLetterChance = 0.35f;
        [SerializeField] private TextAsset prefixesFile;
        [SerializeField] private TextAsset suffixesFile;

        private List<string> prefixes = new List<string>();
        private List<string> suffixes = new List<string>();

        private bool loaded;

        private void Awake()
        {
            EnsureInputFilesAreLoaded();
        }

        private void EnsureInputFilesAreLoaded()
        {
            if (loaded) return;

            loaded = true;

            if (prefixesFile == null)
            {
                Debug.LogError("No prefix file assigned!", this);
                return;
            }

            if (suffixesFile == null)
            {
                Debug.LogError("No suffix file assigned!", this);
                return;
            }

            LoadFileContentsIntoList(prefixesFile.text, prefixes);
            LoadFileContentsIntoList(suffixesFile.text, suffixes);
        }

        private void LoadFileContentsIntoList(string text, List<string> list)
        {
            list.Clear();
            list.AddRange(Regex.Split(text, @"\r?\n").Select(s => s.Trim()).Where(s => s.Length > 0));
        }

        private static int Range(System.Func<float> random, int max) => System.Math.Min((int)(random() * max), max - 1);

        private string InsertMiddleLetter(string prefix, string suffix, System.Func<float> random)
        {
            if (prefix.Length == 0 || suffix.Length == 0)
            {
                return prefix + suffix;
            }

            char prefixLastChar = prefix[^1];
            char suffixFirstChar = suffix[0];

            bool prefixIsVowel = vowels.Contains(prefixLastChar);
            bool suffixIsVowel = vowels.Contains(suffixFirstChar);

            string validMiddleLetters;

            if (!prefixIsVowel && !suffixIsVowel)
            {
                validMiddleLetters = vowels;
            }
            else if (prefixIsVowel && suffixIsVowel)
            {
                validMiddleLetters = consonants;
            }
            else
            {
                validMiddleLetters = middleLetters;
            }

            char middleLetter;

            do
            {
                middleLetter = validMiddleLetters[Range(random, validMiddleLetters.Length)];
            }
            while (middleLetter == prefixLastChar || middleLetter == suffixFirstChar);

            return prefix + middleLetter + suffix;
        }

        public void GenerateNames(int count, List<string> names)
        {
            EnsureInputFilesAreLoaded();

            names.Clear();

            for (int i = 0; i < count; i++)
            {
                names.Add(GenerateName());
            }
        }

        public string GenerateName() => GenerateName(() => Random.value);

        // random returns [0, 1), so the caller decides the stream; names that look like a banned one (like a teammate's) are rerolled
        public string GenerateName(System.Func<float> random, IEnumerable<string> bannedNames = null)
        {
            string name = GenerateUncheckedName(random);

            if (bannedNames == null) return name;

            for (int i = 0; i < maxBannedAttempts && bannedNames.Any(bannedName => IsLookAlike(name, bannedName)); i++)
            {
                name = GenerateUncheckedName(random);
            }

            return name;
        }

        // Same name, same opening (Aldor and Aldan) or only a letter or two apart (Bren and Bran)
        public static bool IsLookAlike(string name, string other)
        {
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(other)) return false;

            string first = name.ToLowerInvariant();
            string second = other.ToLowerInvariant();

            if (first.Length >= lookAlikePrefixLength && second.Length >= lookAlikePrefixLength && string.CompareOrdinal(first, 0, second, 0, lookAlikePrefixLength) == 0) return true;

            return GetEditDistance(first, second) <= lookAlikeDistance;
        }

        private static int GetEditDistance(string first, string second)
        {
            int[] previous = new int[second.Length + 1];
            int[] current = new int[second.Length + 1];

            for (int j = 0; j <= second.Length; j++) previous[j] = j;

            for (int i = 1; i <= first.Length; i++)
            {
                current[0] = i;

                for (int j = 1; j <= second.Length; j++)
                {
                    int cost = first[i - 1] == second[j - 1] ? 0 : 1;
                    current[j] = System.Math.Min(System.Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
                }

                (previous, current) = (current, previous);
            }

            return previous[second.Length];
        }

        private string GenerateUncheckedName(System.Func<float> random)
        {
            EnsureInputFilesAreLoaded();

            if (prefixes.Count == 0 || suffixes.Count == 0)
            {
                Debug.LogError("Prefix or Suffix list is empty. Check your text file assignments.", this);
                return string.Empty;
            }

            int length;
            string prefix = string.Empty;
            string suffix = string.Empty;

            do
            {
                prefix = prefixes[Range(random, prefixes.Count)];
                suffix = suffixes[Range(random, suffixes.Count)];

                length = prefix.Length + suffix.Length;

            } while(prefix.ToLower() == suffix.ToLower() || length < minLength || length > maxLength);

            char prefixLastChar = prefix[^1];
            char suffixFirstChar = suffix[0];

            bool insertMiddleChar = random() < middleLetterChance || prefixLastChar == suffixFirstChar || length < maxLength;

            string name = insertMiddleChar ? InsertMiddleLetter(prefix, suffix, random) : prefix + suffix;

            return name;
        }

        [ContextMenu(nameof(Test))]
        private void Test()
        {
            EnsureInputFilesAreLoaded();

            StringBuilder sb = new StringBuilder();

            for (int i = 0; i < 1000; i++)
            {
                sb.AppendLine(GenerateName());
            }

            Debug.Log(sb.ToString());
        }
    }
}
