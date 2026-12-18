using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace HHG.NameGenerator.Runtime
{
    [CreateAssetMenu(fileName = "Name Grammar", menuName = "HHG/Name Generator/Name Grammar")]
    public class NameGrammarAsset : ScriptableObject
    {
        [SerializeField] private TextAsset lexicon;
        [SerializeField] private int candidateCount = 24;
        [SerializeField] private int maxLength = 28;
        [SerializeField] private int minCoverage = 2;
        [SerializeField] private int recentCount = 4;

        private NameGrammar grammar;

        private NameGrammar Grammar => grammar ??= NameGrammar.Parse(lexicon.text);

        public string Generate(NameContext context, System.Func<float> random, IEnumerable<string> bannedNames = null)
        {
            return Grammar.Generate(context, random, candidateCount, maxLength, minCoverage, recentCount, bannedNames);
        }

        private void OnValidate()
        {
            grammar = null;
        }
    }
}
