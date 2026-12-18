namespace HHG.NameGenerator.Runtime
{
    public class NameTemplate
    {
        public string Pattern { get; }
        public float Weight { get; }

        public NameTemplate(string pattern, float weight)
        {
            Pattern = pattern;
            Weight = weight;
        }
    }
}
