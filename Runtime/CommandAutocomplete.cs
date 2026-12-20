// Adapted from stillwwater/command_terminal (MIT License, Copyright (c) 2018 Lucas).
using System.Collections.Generic;

namespace Stalis.QKonsole
{
    public sealed class CommandAutocomplete
    {
        private readonly List<string> _knownWords = new List<string>();
        private readonly HashSet<string> _knownSet = new HashSet<string>();
        private readonly List<string> _buffer = new List<string>();

        public void Register(string word)
        {
            if (string.IsNullOrWhiteSpace(word))
                return;

            string normalized = word.Trim().ToLowerInvariant();
            if (_knownSet.Add(normalized))
                _knownWords.Add(normalized);
        }

        public void Clear()
        {
            _knownWords.Clear();
            _knownSet.Clear();
            _buffer.Clear();
        }

        public string[] Complete(ref string text, ref int formatWidth)
        {
            return Complete(ref text, ref formatWidth, _knownWords);
        }

        public string[] Complete(ref string text, ref int formatWidth, IEnumerable<string> candidates)
        {
            string input = text ?? string.Empty;
            string partialWord = EatLastWord(input, out string prefix).ToLowerInvariant();

            bool preserveDollar = partialWord.Length > 0 && partialWord[0] == '$';
            if (preserveDollar)
            {
                prefix += "$";
                partialWord = partialWord.Substring(1);
            }

            _buffer.Clear();
            if (candidates != null)
            {
                var seen = new HashSet<string>();
                foreach (var candidate in candidates)
                {
                    if (string.IsNullOrWhiteSpace(candidate))
                        continue;

                    string known = candidate.Trim().ToLowerInvariant();
                    if (!known.StartsWith(partialWord) || !seen.Add(known))
                        continue;

                    _buffer.Add(known);
                    if (known.Length > formatWidth)
                        formatWidth = known.Length;
                }
            }

            _buffer.Sort(System.StringComparer.OrdinalIgnoreCase);
            string[] completions = _buffer.ToArray();
            _buffer.Clear();

            if (completions.Length > 0)
                text = prefix + CommonPrefix(completions);

            return completions;
        }

        private static string EatLastWord(string text, out string prefix)
        {
            int lastSpace = text.LastIndexOf(' ');
            if (lastSpace < 0)
            {
                prefix = string.Empty;
                return text;
            }

            prefix = text.Substring(0, lastSpace + 1);
            return text.Substring(lastSpace + 1);
        }

        private static string CommonPrefix(string[] words)
        {
            if (words.Length == 0)
                return string.Empty;

            if (words.Length == 1)
                return words[0];

            string first = words[0];
            int length = first.Length;

            for (int w = 1; w < words.Length; w++)
            {
                string word = words[w];
                if (length > word.Length)
                    length = word.Length;

                for (int i = 0; i < length; i++)
                {
                    if (word[i] != first[i])
                    {
                        length = i;
                        break;
                    }
                }
            }

            return first.Substring(0, length);
        }
    }
}
