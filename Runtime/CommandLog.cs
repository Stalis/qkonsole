// Adapted from stillwwater/command_terminal (MIT License, Copyright (c) 2018 Lucas).
using System.Collections.Generic;
using UnityEngine;

namespace Stalis.QKonsole
{
    public enum TerminalLogType
    {
        Error = LogType.Error,
        Assert = LogType.Assert,
        Warning = LogType.Warning,
        Message = LogType.Log,
        Exception = LogType.Exception,
        Input,
        ShellMessage
    }

    public readonly struct LogItem
    {
        public readonly TerminalLogType Type;
        public readonly string Message;
        public readonly string StackTrace;

        public LogItem(TerminalLogType type, string message, string stackTrace = "")
        {
            Type = type;
            Message = message ?? string.Empty;
            StackTrace = stackTrace ?? string.Empty;
        }
    }

    public sealed class CommandLog
    {
        private readonly List<LogItem> _logs = new List<LogItem>();
        private readonly int _maxItems;

        public IReadOnlyList<LogItem> Logs => _logs;
        public int Version { get; private set; }

        public CommandLog(int maxItems = 256)
        {
            _maxItems = Mathf.Max(1, maxItems);
        }

        public void HandleLog(string message, TerminalLogType type)
        {
            HandleLog(message, string.Empty, type);
        }

        public void HandleLog(string message, string stackTrace, TerminalLogType type)
        {
            _logs.Add(new LogItem(type, message, stackTrace));
            if (_logs.Count > _maxItems)
                _logs.RemoveAt(0);
            Version++;
        }

        public void Clear()
        {
            if (_logs.Count == 0)
                return;

            _logs.Clear();
            Version++;
        }
    }
}
