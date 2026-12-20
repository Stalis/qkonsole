// Adapted from stillwwater/command_terminal (MIT License, Copyright (c) 2018 Lucas).
using System;
using System.Collections;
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
        private sealed class RingBuffer : IReadOnlyList<LogItem>
        {
            private readonly LogItem[] _items;
            private int _head;
            private int _count;

            public int Count => _count;

            public LogItem this[int index]
            {
                get
                {
                    if ((uint)index >= (uint)_count)
                        throw new ArgumentOutOfRangeException(nameof(index));
                    return _items[(_head + index) % _items.Length];
                }
            }

            public RingBuffer(int capacity)
            {
                _items = new LogItem[Math.Max(1, capacity)];
            }

            public void Add(LogItem item)
            {
                if (_count < _items.Length)
                {
                    _items[(_head + _count) % _items.Length] = item;
                    _count++;
                }
                else
                {
                    _items[_head] = item;
                    _head = (_head + 1) % _items.Length;
                }
            }

            public void Clear()
            {
                Array.Clear(_items, 0, _items.Length);
                _head = 0;
                _count = 0;
            }

            public IEnumerator<LogItem> GetEnumerator()
            {
                for (int i = 0; i < _count; i++)
                    yield return this[i];
            }

            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }

        private readonly RingBuffer _logs;

        public IReadOnlyList<LogItem> Logs => _logs;
        public int Version { get; private set; }
        public int ClearCount { get; private set; }

        public CommandLog(int maxItems = 256)
        {
            _logs = new RingBuffer(maxItems);
        }

        public void HandleLog(string message, TerminalLogType type)
        {
            HandleLog(message, string.Empty, type);
        }

        public void HandleLog(string message, string stackTrace, TerminalLogType type)
        {
            _logs.Add(new LogItem(type, message, stackTrace));
            Version++;
        }

        public void Clear()
        {
            if (_logs.Count == 0)
                return;

            _logs.Clear();
            ClearCount++;
            Version++;
        }
    }
}
