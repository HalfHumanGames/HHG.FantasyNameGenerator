using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace HHG.NameGenerator.Runtime
{
    // A tagged lexicon plus weighted templates, parsed from text:
    //   # comment
    //   @slot adj Red Orange       words below go in slot "adj", tagged Red and Orange
    //   Crimson, Scarlet*2         comma separated; *n sets a weight (default 1)
    //   @templates
    //   30 {group} of the {adj:secondary} {noun:sigil}
    //   @banned
    //   Some Famous Phrase         names containing it are rejected
    //   @short
    //   10 {adj:secondary} {nouns:sigil}   templates only used to shorten a name over the max length
    //   @synonyms
    //   Sunscorched > Sunburnt     shorter words swapped in when shortening
    // {slot:role} picks a word whose tags match that role; {slot} picks an untagged word or one matching any role.
    // Each name generates several candidates, rejects weak ones and keeps the best scored one.
    // A candidate over the max length is shortened by strategies in random order until it fits.
    // Names spread out over time: the last name's words are banned from the next one, and words or templates
    // from the few names before it score lower
    public class NameGrammar
    {
        private const float alliterationScore = 1f;
        private const float randomScore = 3f;
        private const float recentPenalty = 2f;
        private const int minStemLength = 4;
        private const int sharedPrefixLength = 5;

        private enum Section
        {
            Slot,
            Templates,
            Banned,
            ShortTemplates,
            Synonyms
        }

        private enum Shortening
        {
            UseSynonyms,
            UseShortTemplate
        }

        private static readonly Regex tripleLetterRegex = new Regex(@"(\w)\1\1", RegexOptions.IgnoreCase);
        private static readonly Regex tokenRegex = new Regex(@"\{(\w+)(?::(\w+))?\}");
        private static readonly HashSet<string> stopWords = new HashSet<string> { "of", "the", "and", "a", "an", "for", "to", "in", "on", "at", "by", "with", "from" };
        private static readonly char[] wordSeparators = { ' ', '-' };
        private static readonly char[] wordPunctuation = { '.', ',', '!', '?', ':', ';', '"', '\'', '(', ')' };
        private static readonly Shortening[] shortenings = (Shortening[])System.Enum.GetValues(typeof(Shortening));

        private readonly Dictionary<string, List<NameLexiconEntry>> slots = new Dictionary<string, List<NameLexiconEntry>>();
        private readonly List<NameTemplate> templates = new List<NameTemplate>();
        private readonly List<NameTemplate> shortTemplates = new List<NameTemplate>();
        private readonly List<string> bannedPhrases = new List<string>();
        private readonly Dictionary<string, string> synonyms = new Dictionary<string, string>();
        private readonly List<string> words = new List<string>();
        private readonly StringBuilder shortBuilder = new StringBuilder();
        private readonly HashSet<string> shortRoles = new HashSet<string>();
        private readonly List<(string Name, int Seed, NameTemplate Template, float Score)> candidates = new List<(string Name, int Seed, NameTemplate Template, float Score)>();
        private readonly List<HashSet<string>> recentWords = new List<HashSet<string>>();
        private readonly List<NameTemplate> recentTemplates = new List<NameTemplate>();

        private float totalTemplateWeight;
        private float totalShortTemplateWeight;

        public static NameGrammar Parse(string text)
        {
            NameGrammar grammar = new NameGrammar();
            Section section = Section.Slot;
            List<NameLexiconEntry> slot = null;
            string[] tags = System.Array.Empty<string>();

            foreach (string rawLine in Regex.Split(text, @"\r?\n"))
            {
                string line = rawLine.Trim();

                if (line.Length == 0 || line.StartsWith("#")) continue;

                if (line.StartsWith("@"))
                {
                    string[] parts = line.Substring(1).Split(' ', System.StringSplitOptions.RemoveEmptyEntries);

                    switch (parts[0])
                    {
                        case "slot":
                            section = Section.Slot;
                            slot = grammar.GetOrCreateSlot(parts[1]);
                            tags = parts[2..];
                            break;
                        case "templates":
                            section = Section.Templates;
                            break;
                        case "banned":
                            section = Section.Banned;
                            break;
                        case "short":
                            section = Section.ShortTemplates;
                            break;
                        case "synonyms":
                            section = Section.Synonyms;
                            break;
                    }

                    continue;
                }

                switch (section)
                {
                    case Section.Slot:
                        foreach (string word in line.Split(','))
                        {
                            string entry = word.Trim();

                            if (entry.Length > 0) slot.Add(ParseEntry(entry, tags));
                        }
                        break;
                    case Section.Templates:
                        grammar.totalTemplateWeight += AddTemplate(line, grammar.templates);
                        break;
                    case Section.ShortTemplates:
                        grammar.totalShortTemplateWeight += AddTemplate(line, grammar.shortTemplates);
                        break;
                    case Section.Banned:
                        grammar.bannedPhrases.Add(line);
                        break;
                    case Section.Synonyms:
                        string[] pair = line.Split('>');
                        grammar.synonyms[pair[0].Trim()] = pair[1].Trim();
                        break;
                }
            }

            return grammar;
        }

        // random returns [0, 1), so the caller decides the stream (seeded, pseudorandom or not); recentCount is how many past names to spread from
        public string Generate(NameContext context, System.Func<float> random, int candidateCount, int maxLength, int minCoverage, int recentCount, IEnumerable<string> bannedNames = null)
        {
            int seed = NameHash.Combine(context.GetSeed(), (int)(random() * int.MaxValue));
            int requiredCoverage = System.Math.Min(minCoverage, context.RoleCount);
            HashSet<string> bannedWords = GetBannedWords(bannedNames);
            StringBuilder builder = new StringBuilder();
            HashSet<string> coveredRoles = new HashSet<string>();
            (string Name, NameTemplate Template) fallback = (null, null);

            if (recentWords.Count > 0)
            {
                bannedWords ??= new HashSet<string>();
                bannedWords.UnionWith(recentWords[0]);
            }

            candidates.Clear();

            for (int i = 0; i < candidateCount; i++)
            {
                int candidateSeed = NameHash.Combine(seed, i);
                NameTemplate template = PickTemplate(templates, totalTemplateWeight, NameHash.ToUnit(NameHash.Combine(candidateSeed, -1)));

                builder.Clear();
                coveredRoles.Clear();

                if (!TryExpand(template, context, candidateSeed, builder, coveredRoles)) continue;

                string name = Capitalize(builder);

                if (fallback.Name == null) fallback = (name, template);

                if (coveredRoles.Count < requiredCoverage || !IsValid(name, bannedWords)) continue;

                // Length and covering more roles than required earn nothing, so long templates don't always win
                float score = CountAlliteration() * alliterationScore
                    - (CountRecentWords() + (recentTemplates.Contains(template) ? 1 : 0)) * recentPenalty
                    + NameHash.ToUnit(NameHash.Combine(candidateSeed, -2)) * randomScore;

                candidates.Add((name, candidateSeed, template, score));
            }

            // The best candidate wins regardless of length; only one that can't be shortened to fit falls through to the next
            candidates.Sort((candidate, other) => other.Score.CompareTo(candidate.Score));

            foreach ((string name, int candidateSeed, NameTemplate template, _) in candidates)
            {
                if (name.Length <= maxLength) return Remember(name, template, recentCount);

                string shortened = name;

                if (TryShorten(ref shortened, context, candidateSeed, maxLength, requiredCoverage) && IsValid(shortened, bannedWords)) return Remember(shortened, template, recentCount);
            }

            return fallback.Name != null ? Remember(fallback.Name, fallback.Template, recentCount) : string.Empty;
        }

        public void ClearRecent()
        {
            recentWords.Clear();
            recentTemplates.Clear();
        }

        private string Remember(string name, NameTemplate template, int recentCount)
        {
            SplitContentWords(name);
            recentWords.Insert(0, new HashSet<string>(words));
            recentTemplates.Insert(0, template);

            if (recentWords.Count > recentCount)
            {
                recentWords.RemoveRange(recentCount, recentWords.Count - recentCount);
                recentTemplates.RemoveRange(recentCount, recentTemplates.Count - recentCount);
            }

            return name;
        }

        // Fills words for scoring
        private bool IsValid(string name, HashSet<string> bannedWords)
        {
            if (IsBanned(name)) return false;

            SplitContentWords(name);
            return !HasRepeatedStem() && !HasBannedWord(bannedWords);
        }

        private static NameLexiconEntry ParseEntry(string entry, string[] tags)
        {
            int star = entry.LastIndexOf('*');

            if (star < 0) return new NameLexiconEntry(entry, tags, 1f);

            float weight = float.Parse(entry.Substring(star + 1), CultureInfo.InvariantCulture);
            return new NameLexiconEntry(entry.Substring(0, star).Trim(), tags, weight);
        }

        private List<NameLexiconEntry> GetOrCreateSlot(string name)
        {
            if (!slots.TryGetValue(name, out List<NameLexiconEntry> slot))
            {
                slot = new List<NameLexiconEntry>();
                slots[name] = slot;
            }

            return slot;
        }

        private static float AddTemplate(string line, List<NameTemplate> list)
        {
            int space = line.IndexOf(' ');
            float weight = float.Parse(line.Substring(0, space), CultureInfo.InvariantCulture);
            list.Add(new NameTemplate(line.Substring(space + 1).Trim(), weight));
            return weight;
        }

        private static NameTemplate PickTemplate(List<NameTemplate> list, float totalWeight, float unit)
        {
            float target = unit * totalWeight;

            foreach (NameTemplate template in list)
            {
                target -= template.Weight;

                if (target < 0f) return template;
            }

            return list[^1];
        }

        private static string Capitalize(StringBuilder builder)
        {
            return char.ToUpperInvariant(builder[0]) + builder.ToString(1, builder.Length - 1);
        }

        // Applies every strategy in a random order, stopping as soon as the name fits
        private bool TryShorten(ref string name, NameContext context, int candidateSeed, int maxLength, int requiredCoverage)
        {
            int start = (int)(NameHash.ToUnit(NameHash.Combine(candidateSeed, -3)) * shortenings.Length);

            for (int i = 0; i < shortenings.Length && name.Length > maxLength; i++)
            {
                switch (shortenings[(start + i) % shortenings.Length])
                {
                    case Shortening.UseSynonyms:
                        name = UseSynonyms(name);
                        break;
                    case Shortening.UseShortTemplate:
                        name = UseShortTemplate(name, context, candidateSeed, requiredCoverage);
                        break;
                }
            }

            return name.Length <= maxLength;
        }

        private string UseSynonyms(string name)
        {
            string[] parts = name.Split(' ');

            for (int i = 0; i < parts.Length; i++)
            {
                if (synonyms.TryGetValue(parts[i], out string synonym)) parts[i] = synonym;
            }

            return string.Join(" ", parts);
        }

        // Tokens hash by their text, so a short template reuses the words its shared tokens picked in the long one
        private string UseShortTemplate(string name, NameContext context, int candidateSeed, int requiredCoverage)
        {
            if (shortTemplates.Count == 0) return name;

            NameTemplate template = PickTemplate(shortTemplates, totalShortTemplateWeight, NameHash.ToUnit(NameHash.Combine(candidateSeed, -4)));

            shortBuilder.Clear();
            shortRoles.Clear();

            if (!TryExpand(template, context, candidateSeed, shortBuilder, shortRoles) || shortRoles.Count < requiredCoverage) return name;

            return Capitalize(shortBuilder);
        }

        // Each token draws from its own hash of the candidate seed, so editing one slot's words doesn't reshuffle the others
        private bool TryExpand(NameTemplate template, NameContext context, int candidateSeed, StringBuilder builder, HashSet<string> coveredRoles)
        {
            string pattern = template.Pattern;
            int last = 0;

            foreach (Match match in tokenRegex.Matches(pattern))
            {
                builder.Append(pattern, last, match.Index - last);

                string slot = match.Groups[1].Value;
                string role = match.Groups[2].Success ? match.Groups[2].Value : null;
                float unit = NameHash.ToUnit(NameHash.Combine(candidateSeed, NameHash.Of(match.Value)));

                if (!TryPick(slot, role, context, unit, out NameLexiconEntry entry)) return false;

                builder.Append(entry.Text);

                if (role != null) coveredRoles.Add(role);

                context.AddRolesWithAnyTag(entry.Tags, coveredRoles);
                last = match.Index + match.Length;
            }

            builder.Append(pattern, last, pattern.Length - last);
            return builder.Length > 0;
        }

        private bool TryPick(string slotName, string role, NameContext context, float unit, out NameLexiconEntry picked)
        {
            picked = null;

            if (!slots.TryGetValue(slotName, out List<NameLexiconEntry> slot)) return false;

            float totalWeight = 0f;

            foreach (NameLexiconEntry entry in slot)
            {
                if (CanPick(entry, role, context)) totalWeight += entry.Weight;
            }

            if (totalWeight <= 0f) return false;

            float target = unit * totalWeight;

            foreach (NameLexiconEntry entry in slot)
            {
                if (!CanPick(entry, role, context)) continue;

                picked = entry;
                target -= entry.Weight;

                if (target < 0f) break;
            }

            return true;
        }

        private static bool CanPick(NameLexiconEntry entry, string role, NameContext context)
        {
            return role != null ? context.RoleHasAnyTag(role, entry.Tags) : entry.Tags.Count == 0 || context.AnyRoleHasAnyTag(entry.Tags);
        }

        // Also rejects compounds that run three letters together, like "Brasssilk"
        private bool IsBanned(string name)
        {
            if (tripleLetterRegex.IsMatch(name)) return true;

            foreach (string phrase in bannedPhrases)
            {
                if (name.IndexOf(phrase, System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }

            return false;
        }

        private void SplitContentWords(string name)
        {
            words.Clear();

            foreach (string part in name.Split(wordSeparators, System.StringSplitOptions.RemoveEmptyEntries))
            {
                string word = part.Trim(wordPunctuation).ToLowerInvariant();

                if (word.EndsWith("'s")) word = word.Substring(0, word.Length - 2);

                if (word.Length > 0 && !stopWords.Contains(word)) words.Add(word);
            }
        }

        // Rejects names like "Golden Gold" or "Bloodsworn Bloodfangs"
        private bool HasRepeatedStem()
        {
            for (int i = 0; i < words.Count; i++)
            {
                for (int j = i + 1; j < words.Count; j++)
                {
                    if (ShareStem(words[i], words[j])) return true;
                }
            }

            return false;
        }

        private static bool ShareStem(string word, string other)
        {
            if (word == other || word + "s" == other || other + "s" == word) return true;
            if (word.Length >= minStemLength && other.Contains(word)) return true;
            if (other.Length >= minStemLength && word.Contains(other)) return true;

            return word.Length >= sharedPrefixLength && other.Length >= sharedPrefixLength && string.CompareOrdinal(word, 0, other, 0, sharedPrefixLength) == 0;
        }

        private int CountAlliteration()
        {
            int count = 0;

            for (int i = 1; i < words.Count; i++)
            {
                if (words[i][0] == words[i - 1][0]) count++;
            }

            return count;
        }

        // Words from names already taken, like the player's warband: "The Crimson Spiders" bans "Crimson" and "Spider" too
        private bool HasBannedWord(HashSet<string> bannedWords)
        {
            if (bannedWords == null) return false;

            foreach (string word in words)
            {
                foreach (string bannedWord in bannedWords)
                {
                    if (ShareStem(word, bannedWord)) return true;
                }
            }

            return false;
        }

        // The last name's words are already banned, so only older names count
        private int CountRecentWords()
        {
            int count = 0;

            foreach (string word in words)
            {
                for (int i = 1; i < recentWords.Count; i++)
                {
                    if (recentWords[i].Any(recentWord => ShareStem(word, recentWord)))
                    {
                        count++;
                        break;
                    }
                }
            }

            return count;
        }

        private HashSet<string> GetBannedWords(IEnumerable<string> bannedNames)
        {
            if (bannedNames == null) return null;

            HashSet<string> bannedWords = new HashSet<string>();

            foreach (string bannedName in bannedNames)
            {
                if (string.IsNullOrWhiteSpace(bannedName)) continue;

                SplitContentWords(bannedName);
                bannedWords.UnionWith(words);
            }

            return bannedWords;
        }
    }
}
