using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stalis.QKonsole
{
    public static class QKonsoleBuiltinCommands
    {
        public static void Register(CommandShell shell, CommandLog log, Action quitAction = null, CommandHistory history = null)
        {
            if (shell == null)
                return;

            shell.AddCommand(
                "clear",
                _ => log?.Clear(),
                minArgs: 0,
                maxArgs: 0,
                help: "Clear console output");

            shell.AddCommand(
                "help",
                args => HandleHelpCommand(shell, args),
                minArgs: 0,
                maxArgs: 1,
                help: "List commands or inspect a command",
                hint: "help [command]");

            shell.AddCommand(
                "print",
                args => shell.WriteLog(TerminalLogType.ShellMessage, CommandShell.JoinArguments(args)),
                minArgs: 0,
                maxArgs: -1,
                help: "Print a message to the console",
                hint: "print <text>");

            shell.AddCommand(
                "get",
                shell.ExecuteGetCommand,
                minArgs: 1,
                maxArgs: 1,
                help: "Read a console variable",
                hint: "get <variable>");

            shell.AddCommand(
                "set",
                shell.ExecuteSetCommand,
                minArgs: 0,
                maxArgs: -1,
                help: "List, read, or set console variables",
                hint: "set [variable] [value]");

            shell.AddCommand(
                "quit",
                _ =>
                {
                    if (quitAction != null)
                    {
                        quitAction();
                        return;
                    }

#if UNITY_EDITOR
                    UnityEditor.EditorApplication.isPlaying = false;
#else
                    Application.Quit();
#endif
                },
                minArgs: 0,
                maxArgs: 0,
                help: "Exit play mode or quit application");

            if (history != null)
            {
                shell.AddCommand(
                    "history",
                    args => HandleHistoryCommand(shell, history, args),
                    minArgs: 0,
                    maxArgs: 1,
                    help: "Show or clear command history",
                    hint: "history [clear]");
            }
        }

        private static void HandleHistoryCommand(CommandShell shell, CommandHistory history, CommandArg[] args)
        {
            if (args.Length == 1)
            {
                if (string.Equals(args[0].String, "clear", StringComparison.OrdinalIgnoreCase))
                {
                    history.Clear();
                    shell.WriteLog(TerminalLogType.ShellMessage, "History cleared.");
                    return;
                }

                shell.IssueErrorMessage("Unknown history option '{0}'.\n  Usage: history [clear]", args[0].String);
                return;
            }

            if (history.Count == 0)
            {
                shell.WriteLog(TerminalLogType.ShellMessage, "History is empty.");
                return;
            }

            var items = history.Items;
            for (int i = 0; i < items.Count; i++)
                shell.WriteLog(TerminalLogType.ShellMessage, $"  {i + 1}  {items[i]}");
        }

        private static void HandleHelpCommand(CommandShell shell, CommandArg[] args)
        {
            if (args.Length == 0)
            {
                shell.WriteLog(TerminalLogType.ShellMessage, "Commands:");
                var commandKeys = new List<string>(shell.Commands.Keys);
                commandKeys.Sort(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < commandKeys.Count; i++)
                {
                    string key = commandKeys[i];
                    shell.WriteLog(TerminalLogType.ShellMessage, $"  {key.ToLowerInvariant()}  —  {shell.Commands[key].Help}");
                }

                if (shell.CVars.Count > 0)
                {
                    shell.WriteLog(TerminalLogType.ShellMessage, "Variables (use 'set <name> <value>'):");
                    var cvarKeys = new List<string>(shell.CVars.Keys);
                    cvarKeys.Sort(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < cvarKeys.Count; i++)
                    {
                        var binding = shell.CVars[cvarKeys[i]];
                        shell.WriteLog(TerminalLogType.ShellMessage, $"  {binding.Name}  —  {binding.Help}");
                    }
                }
                return;
            }

            string lookup = args[0].String.Trim().ToUpperInvariant();
            if (!shell.Commands.TryGetValue(lookup, out var info))
            {
                shell.IssueErrorMessage("Command '{0}' not found.", args[0].String);
                return;
            }

            if (string.IsNullOrEmpty(info.Hint))
                shell.WriteLog(TerminalLogType.ShellMessage, info.Help);
            else
                shell.WriteLog(TerminalLogType.ShellMessage, $"{info.Help}\n  Usage: {info.Hint}");
        }
    }
}
