using System.Collections.Generic;

namespace HHG.NameGenerator.Runtime
{
    public class NameLexiconEntry
    {
        public string Text { get; }
        public IReadOnlyList<string> Tags { get; }
        public float Weight { get; }

        public NameLexiconEntry(string text, IReadOnlyList<string> tags, float weight)
        {
            Text = text;
            Tags = tags;
            Weight = weight;
        }
    }
}
