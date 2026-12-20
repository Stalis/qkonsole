// Adapted from stillwwater/command_terminal (MIT License, Copyright (c) 2018 Lucas).
using System.Collections.Generic;

namespace Stalis.QKonsole
{
    public sealed class CommandHistory
    {
        private readonly List<string> _history = new List<string>();
        private int _position;

        public int Count => _history.Count;

        public void Push(string commandString)
        {
            if (string.IsNullOrWhiteSpace(commandString))
                return;

            string trimmed = commandString.Trim();
            if (_history.Count == 0 || _history[_history.Count - 1] != trimmed)
                _history.Add(trimmed);

            _position = _history.Count;
        }

        public string Next()
        {
            if (_history.Count == 0)
                return string.Empty;

            _position++;
            if (_position >= _history.Count)
            {
                _position = _history.Count;
                return string.Empty;
            }

            return _history[_position];
        }

        public string Previous()
        {
            if (_history.Count == 0)
                return string.Empty;

            _position--;
            if (_position < 0)
                _position = 0;

            return _history[_position];
        }

        public void ResetCursor()
        {
            _position = _history.Count;
        }

        public void Clear()
        {
            _history.Clear();
            _position = 0;
        }
    }
}
