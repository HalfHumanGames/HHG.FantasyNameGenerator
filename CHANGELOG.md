# Changelog

## [Unreleased]
### Added
- `FantasyNameGenerator.GenerateName(random, bannedNames)`: randomness from a caller-supplied `System.Func<float>`, and names that look like a banned name (same name, same first three letters, or two edits or fewer apart) are rerolled. `IsLookAlike` exposes the check.
- `NameGrammar` and `NameGrammarAsset`: names from a tagged lexicon and weighted templates for a `NameContext`, generated and ranked, with randomness from a caller-supplied `System.Func<float>`. Names over the max length are shortened with `@short` templates and `@synonyms`. Words of `bannedNames` (and of the last generated name) are never used; words and templates of recent names score lower.
### Changed
- Renamed the package from HHG.FantasyNameGenerator to HHG.NameGenerator (`com.halfhumangames.namegenerator`, assembly and namespace `HHG.NameGenerator.Runtime`), since it now makes more than fantasy character names.
- No longer depends on HHG.Common.
- Removed `using System;`.
