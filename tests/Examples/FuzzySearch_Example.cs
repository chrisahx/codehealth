using System;
using System.Collections.Generic;
using System.Linq;

namespace Examples
{
    /// <summary>
    /// Searches strings using case-insensitive, normalized Levenshtein distance.
    /// </summary>
    /// <example>
    /// var service = new FuzzySearchService();
    /// var matches = service.Search("aple", new[] { "apple", "maple", "banana" });
    /// // Returns "apple", "maple", ordered by similarity.
    /// </example>
    public sealed class FuzzySearchService
    {
        /// <summary>
        /// Returns matching original strings, ordered from most to least similar.
        /// Equal-scoring matches keep their original order. Null entries are ignored.
        /// </summary>
        /// <param name="query">The string to search for.</param>
        /// <param name="candidates">The strings to search.</param>
        /// <param name="minimumSimilarity">
        /// Minimum score from 0 to 1 (inclusive). A score of 1 means an exact
        /// case-insensitive match; 0 allows every candidate.
        /// </param>
        public IReadOnlyList<string> Search(
            string query,
            IEnumerable<string> candidates,
            double minimumSimilarity = 0.6)
        {
            if (query == null)
                throw new ArgumentNullException(nameof(query));
            if (candidates == null)
                throw new ArgumentNullException(nameof(candidates));
            if (double.IsNaN(minimumSimilarity) || minimumSimilarity < 0 || minimumSimilarity > 1)
                throw new ArgumentOutOfRangeException(nameof(minimumSimilarity), "Must be between 0 and 1.");

            string normalizedQuery = query.ToUpperInvariant();
            var matches = new List<(string Value, double Score)>();

            foreach (string candidate in candidates)
            {
                if (candidate == null)
                    continue;

                string normalizedCandidate = candidate.ToUpperInvariant();
                int maximumLength = Math.Max(normalizedQuery.Length, normalizedCandidate.Length);
                double score = maximumLength == 0
                    ? 1.0
                    : 1.0 - (double)LevenshteinDistance(normalizedQuery, normalizedCandidate) / maximumLength;

                if (score >= minimumSimilarity)
                    matches.Add((candidate, score));
            }

            return matches
                .OrderByDescending(match => match.Score)
                .Select(match => match.Value)
                .ToList();
        }

        // Counts the fewest character insertions, deletions, and substitutions
        // needed to transform one string into the other.
        private static int LevenshteinDistance(string source, string target)
        {
            // Keep the shorter string in the columns to use O(min(m, n)) memory.
            if (source.Length < target.Length)
            {
                string temporary = source;
                source = target;
                target = temporary;
            }

            var previous = new int[target.Length + 1];
            var current = new int[target.Length + 1];

            for (int column = 0; column <= target.Length; column++)
                previous[column] = column;

            for (int row = 1; row <= source.Length; row++)
            {
                current[0] = row;

                for (int column = 1; column <= target.Length; column++)
                {
                    int substitutionCost = source[row - 1] == target[column - 1] ? 0 : 1;
                    current[column] = Math.Min(
                        Math.Min(previous[column] + 1, current[column - 1] + 1),
                        previous[column - 1] + substitutionCost);
                }

                int[] temporary = previous;
                previous = current;
                current = temporary;
            }

            return previous[target.Length];
        }
    }
}
