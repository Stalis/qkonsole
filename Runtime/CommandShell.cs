// Adapted from stillwwater/command_terminal (MIT License, Copyright (c) 2018 Lucas).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace Stalis.QKonsole
{
    public struct CommandInfo
    {
        public Action<CommandArg[]> Proc;
        public int MinArgCount;
        public int MaxArgCount;
        public string Help;
        public string Hint;
    }

    public readonly struct CommandArg
    {
        private readonly CommandShell _shell;

        public string String { get; }

        public CommandArg(string value, CommandShell shell = null)
        {
            String = value ?? string.Empty;
            _shell = shell;
        }

        public int Int
        {
            get
            {
                if (int.TryParse(String, NumberStyles.Integer, CultureInfo.InvariantCulture, out int intValue))
                    return intValue;

                TypeError("int");
                return 0;
            }
        }

        public float Float
        {
            get
            {
                if (float.TryParse(String, NumberStyles.Float, CultureInfo.InvariantCulture, out float floatValue)
                    && !float.IsNaN(floatValue)
                    && !float.IsInfinity(floatValue))
                {
                    return floatValue;
                }

                TypeError("float");
                return 0f;
            }
        }

        public bool Bool
        {
            get
            {
                if (string.Equals(String, "TRUE", StringComparison.OrdinalIgnoreCase) || String == "1")
                    return true;

                if (string.Equals(String, "FALSE", StringComparison.OrdinalIgnoreCase) || String == "0")
                    return false;

                TypeError("bool");
                return false;
            }
        }

        public override string ToString() => String;

        private void TypeError(string expectedType)
        {
            _shell?.IssueErrorMessage("Incorrect type for '{0}', expected <{1}>", String, expectedType);
        }
    }

    public sealed class CommandShell
    {
        public sealed class CVarBinding
        {
            public string Name { get; }
            public string Help { get; }
            public Func<string> Getter { get; }
            public Func<CommandArg, string> Setter { get; }

            public CVarBinding(string name, Func<string> getter, Func<CommandArg, string> setter, string help)
            {
                Name = name;
                Getter = getter;
                Setter = setter;
                Help = help ?? string.Empty;
            }
        }

        private readonly Dictionary<string, CommandInfo> _commands = new Dictionary<string, CommandInfo>();
        private readonly Dictionary<string, CommandArg> _variables = new Dictionary<string, CommandArg>();
        private readonly Dictionary<string, CVarBinding> _cvars = new Dictionary<string, CVarBinding>();
        private readonly Action<TerminalLogType, string> _logSink;

        public string IssuedErrorMessage { get; private set; }
        public IReadOnlyDictionary<string, CommandInfo> Commands => _commands;
        public IReadOnlyDictionary<string, CommandArg> Variables => _variables;
        public IReadOnlyDictionary<string, CVarBinding> CVars => _cvars;

        public CommandShell(Action<TerminalLogType, string> logSink = null)
        {
            _logSink = logSink;
        }

        public void RegisterCommandsFromAssembly(Assembly assembly)
        {
            IssuedErrorMessage = null;
            if (assembly == null)
                return;

            const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                types = ex.Types;
                IssueErrorMessage("Some types in assembly '{0}' failed to load.", assembly.GetName().Name);
                WriteLog(TerminalLogType.Warning, IssuedErrorMessage);
            }

            for (int t = 0; t < types.Length; t++)
            {
                var type = types[t];
                if (type == null)
                    continue;

                foreach (var method in type.GetMethods(flags))
                {
                    var attribute = Attribute.GetCustomAttribute(
                        method, typeof(RegisterCommandAttribute)) as RegisterCommandAttribute;
                    if (attribute == null)
                        continue;

                    var methodParams = method.GetParameters();
                    if (method.ReturnType != typeof(void)
                        || method.IsGenericMethodDefinition
                        || methodParams.Length != 1
                        || methodParams[0].ParameterType != typeof(CommandArg[]))
                    {
                        IssueErrorMessage(
                            "Command method {0}.{1} must have signature void(CommandArg[]).",
                            type.Name,
                            method.Name);
                        WriteLog(TerminalLogType.Error, IssuedErrorMessage);
                        continue;
                    }

                    string commandName = string.IsNullOrWhiteSpace(attribute.Name)
                        ? InferCommandName(method.Name)
                        : attribute.Name;

                    var proc = (Action<CommandArg[]>)Delegate.CreateDelegate(typeof(Action<CommandArg[]>), method);
                    string previousError = IssuedErrorMessage;
                    AddCommand(commandName, proc, attribute.MinArgCount, attribute.MaxArgCount, attribute.Help, attribute.Hint);
                    if (IssuedErrorMessage != null)
                        WriteLog(TerminalLogType.Error, IssuedErrorMessage);
                    else if (previousError != null)
                        IssuedErrorMessage = previousError;
                }
            }
        }

        public void RunCommand(string line)
        {
            IssuedErrorMessage = null;
            var arguments = new List<CommandArg>();

            string remaining = (line ?? string.Empty).Trim();
            while (remaining.Length > 0)
            {
                var argument = EatArgument(ref remaining, out bool wasQuoted);
                if (!wasQuoted && argument.String.Length == 0)
                    continue;

                if (!wasQuoted && argument.String.Length > 1 && argument.String[0] == '$')
                {
                    string variableName = argument.String.Substring(1).ToUpperInvariant();
                    if (_cvars.TryGetValue(variableName, out var cvar))
                        argument = new CommandArg(cvar.Getter != null ? cvar.Getter() : string.Empty, this);
                    else if (_variables.TryGetValue(variableName, out var varVal))
                        argument = new CommandArg(varVal.String, this);
                }

                arguments.Add(argument);
            }

            if (arguments.Count == 0)
                return;

            string commandName = arguments[0].String;
            arguments.RemoveAt(0);
            RunCommand(commandName, arguments.ToArray());
        }

        public void RunCommand(string commandName, CommandArg[] arguments)
        {
            IssuedErrorMessage = null;
            if (string.IsNullOrWhiteSpace(commandName))
                return;

            string trimmedName = commandName.Trim();
            string key = trimmedName.ToUpperInvariant();
            if (!_commands.TryGetValue(key, out var command))
            {
                IssueErrorMessage("Command '{0}' not found. Type 'help' for available commands.", trimmedName.ToLowerInvariant());
                return;
            }

            int argCount = arguments?.Length ?? 0;
            string errorPrefix = null;
            int requiredArg = 0;

            if (argCount < command.MinArgCount)
            {
                errorPrefix = command.MinArgCount == command.MaxArgCount ? "exactly" : "at least";
                requiredArg = command.MinArgCount;
            }
            else if (command.MaxArgCount > -1 && argCount > command.MaxArgCount)
            {
                errorPrefix = command.MinArgCount == command.MaxArgCount ? "exactly" : "at most";
                requiredArg = command.MaxArgCount;
            }

            if (errorPrefix != null)
            {
                string plural = requiredArg == 1 ? string.Empty : "s";
                IssueErrorMessage(
                    "{0} requires {1} {2} argument{3}",
                    trimmedName.ToLowerInvariant(),
                    errorPrefix,
                    requiredArg,
                    plural);

                if (!string.IsNullOrEmpty(command.Hint))
                    IssuedErrorMessage += $"\n  Usage: {command.Hint}";
                return;
            }

            command.Proc?.Invoke(arguments ?? Array.Empty<CommandArg>());
        }

        public void AddCommand(string name, CommandInfo info)
        {
            IssuedErrorMessage = null;
            if (string.IsNullOrWhiteSpace(name))
                return;

            string normalized = name.Trim();
            string key = normalized.ToUpperInvariant();
            if (_commands.ContainsKey(key))
            {
                IssueErrorMessage("Command '{0}' is already defined.", normalized.ToLowerInvariant());
                return;
            }

            _commands.Add(key, info);
        }

        public void AddCommand(
            string name,
            Action<CommandArg[]> proc,
            int minArgs = 0,
            int maxArgs = -1,
            string help = "",
            string hint = null)
        {
            AddCommand(name, new CommandInfo
            {
                Proc = proc,
                MinArgCount = minArgs,
                MaxArgCount = maxArgs,
                Help = help ?? string.Empty,
                Hint = hint
            });
        }

        public bool UnregisterCommand(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return false;

            return _commands.Remove(name.Trim().ToUpperInvariant());
        }

        public void RegisterCVar(string name, Func<string> getter, Func<CommandArg, string> setter, string help = "")
        {
            if (string.IsNullOrWhiteSpace(name))
                return;

            string normalized = name.Trim().ToLowerInvariant();
            string key = normalized.ToUpperInvariant();
            _cvars[key] = new CVarBinding(normalized, getter, setter, help);
        }

        public bool UnregisterCVar(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return false;

            return _cvars.Remove(name.Trim().ToUpperInvariant());
        }

        public void SetVariable(string name, string value)
        {
            SetVariable(name, new CommandArg(value, this));
        }

        public void SetVariable(string name, CommandArg value)
        {
            if (string.IsNullOrWhiteSpace(name))
                return;

            string key = name.Trim().ToUpperInvariant();
            _variables[key] = value;
        }

        public CommandArg GetVariable(string name)
        {
            string key = (name ?? string.Empty).Trim().ToUpperInvariant();
            if (_variables.TryGetValue(key, out var value))
                return value;

            IssueErrorMessage("No variable named '{0}'", name);
            return new CommandArg(string.Empty, this);
        }

        public void ExecuteGetCommand(CommandArg[] args)
        {
            if (args == null || args.Length == 0)
            {
                IssueErrorMessage("get requires exactly 1 argument\n  Usage: get <variable>");
                return;
            }

            string rawName = args[0].String;
            if (rawName.StartsWith("$"))
            {
                IssueErrorMessage("Variable name must not start with '$': '{0}'.", rawName);
                return;
            }

            string key = rawName.ToUpperInvariant();
            if (_cvars.TryGetValue(key, out var cvar))
            {
                string current = cvar.Getter != null ? cvar.Getter() : string.Empty;
                WriteLog(TerminalLogType.ShellMessage, $"{cvar.Name} = {current}");
                return;
            }

            if (_variables.TryGetValue(key, out var existing))
                WriteLog(TerminalLogType.ShellMessage, $"{rawName.ToLowerInvariant()} = {existing}");
            else
                IssueErrorMessage("Unknown variable '{0}'. Type 'set' to list variables.", rawName);
        }

        public void ExecuteSetCommand(CommandArg[] args)
        {
            if (args.Length == 0)
            {
                if (_cvars.Count == 0 && _variables.Count == 0)
                {
                    WriteLog(TerminalLogType.ShellMessage, "No variables registered.");
                    return;
                }

                var cvarKeys = new List<string>(_cvars.Keys);
                cvarKeys.Sort(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < cvarKeys.Count; i++)
                {
                    var binding = _cvars[cvarKeys[i]];
                    string current = binding.Getter != null ? binding.Getter() : string.Empty;
                    string helpSuffix = string.IsNullOrEmpty(binding.Help) ? string.Empty : $"  —  {binding.Help}";
                    WriteLog(TerminalLogType.ShellMessage, $"{binding.Name} = {current}{helpSuffix}");
                }

                var varKeys = new List<string>(_variables.Keys);
                varKeys.Sort(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < varKeys.Count; i++)
                {
                    string k = varKeys[i];
                    WriteLog(TerminalLogType.ShellMessage, $"{k.ToLowerInvariant()} = {_variables[k]}");
                }

                return;
            }

            string rawName = args[0].String;
            if (rawName.StartsWith("$"))
            {
                IssueErrorMessage("Variable name must not start with '$': '{0}'.", rawName);
                return;
            }

            string key = rawName.ToUpperInvariant();
            if (args.Length == 1)
            {
                ExecuteGetCommand(args);
                return;
            }

            if (_cvars.TryGetValue(key, out var cvar))
            {
                string joined = JoinArguments(args, 1);
                var valueArg = new CommandArg(joined, this);
                IssuedErrorMessage = null;
                string error = cvar.Setter?.Invoke(valueArg);
                if (!string.IsNullOrEmpty(error))
                {
                    IssueErrorMessage("{0}", error);
                    return;
                }

                if (IssuedErrorMessage != null)
                    return;

                string updated = cvar.Getter != null ? cvar.Getter() : joined;
                WriteLog(TerminalLogType.ShellMessage, $"{cvar.Name} = {updated}");
                return;
            }

            string val = JoinArguments(args, 1);
            SetVariable(rawName, val);
            WriteLog(TerminalLogType.ShellMessage, $"{rawName.ToLowerInvariant()} = {val}");
        }

        public void IssueErrorMessage(string format, params object[] args)
        {
            IssuedErrorMessage = args == null || args.Length == 0
                ? format
                : string.Format(CultureInfo.InvariantCulture, format, args);
        }

        public void WriteLog(TerminalLogType type, string message)
        {
            _logSink?.Invoke(type, message);
        }

        public static string JoinArguments(CommandArg[] args, int start = 0)
        {
            if (args == null || start >= args.Length)
                return string.Empty;

            var sb = new StringBuilder();
            for (int i = start; i < args.Length; i++)
            {
                sb.Append(args[i].String);
                if (i < args.Length - 1)
                    sb.Append(' ');
            }

            return sb.ToString();
        }

        private static string InferCommandName(string methodName)
        {
            int index = methodName.IndexOf("COMMAND", StringComparison.OrdinalIgnoreCase);
            if (index < 0)
                return methodName;

            string inferred = methodName.Remove(index, 7);
            return string.IsNullOrWhiteSpace(inferred) ? methodName : inferred;
        }

        private CommandArg EatArgument(ref string s, out bool wasQuoted)
        {
            wasQuoted = false;
            int i = 0;
            while (i < s.Length && char.IsWhiteSpace(s[i]))
                i++;

            if (i >= s.Length)
            {
                s = string.Empty;
                return new CommandArg(string.Empty, this);
            }

            var sb = new StringBuilder();
            if (s[i] == '"')
            {
                wasQuoted = true;
                i++;
                while (i < s.Length && s[i] != '"')
                {
                    if (s[i] == '\\' && i + 1 < s.Length && (s[i + 1] == '"' || s[i + 1] == '\\'))
                        i++;
                    sb.Append(s[i]);
                    i++;
                }

                if (i < s.Length && s[i] == '"')
                    i++;
            }
            else
            {
                while (i < s.Length && !char.IsWhiteSpace(s[i]))
                {
                    sb.Append(s[i]);
                    i++;
                }
            }

            while (i < s.Length && char.IsWhiteSpace(s[i]))
                i++;

            s = i < s.Length ? s.Substring(i) : string.Empty;
            return new CommandArg(sb.ToString(), this);
        }
    }
}
