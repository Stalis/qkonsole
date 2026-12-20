using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stalis.QKonsole
{
    public static class QKonsoleBuiltinCommands
    {
        public static void Register(CommandShell shell, CommandLog log, Action quitAction = null)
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
