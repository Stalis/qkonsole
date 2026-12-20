using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;

namespace Stalis.QKonsole.Editor.Tests
{
    public class QKonsoleTests
    {
        private static int _fixtureCalls;

        private static class TestCommandFixture
        {
            [RegisterCommand("fx_echo", Help = "Fixture echo")]
            public static void Echo(CommandArg[] args) => _fixtureCalls++;

            [RegisterCommand("fx_echo")]
            public static void DuplicateEcho(CommandArg[] args) => _fixtureCalls++;

            [RegisterCommand]
            public static void Command(CommandArg[] args) => _fixtureCalls++;

            [RegisterCommand("fx_nonvoid")]
            public static int NonVoid(CommandArg[] args) => 1;

            [RegisterCommand("fx_generic")]
            public static void GenericCmd<T>(CommandArg[] args) => _fixtureCalls++;

            [RegisterCommand("fx_badparams")]
            public static void BadParams(int x) => _fixtureCalls++;
        }

        [Test]
        public void CommandHistory_PushesDeduplicatesAndNavigates()
        {
            var history = new CommandHistory();
            history.Push("");
            history.Push("   ");
            history.Push("help");
            history.Push("help");
            history.Push("set speed 5");

            Assert.AreEqual(2, history.Count);
            Assert.AreEqual("set speed 5", history.Previous());
            Assert.AreEqual("help", history.Previous());
            Assert.AreEqual("help", history.Previous());
            Assert.AreEqual("set speed 5", history.Next());
            Assert.AreEqual(string.Empty, history.Next());
        }

        [Test]
        public void CommandHistory_EnforcesMaxCapacity()
        {
            var history = new CommandHistory(2);
            history.Push("one");
            history.Push("two");
            history.Push("three");

            Assert.AreEqual(2, history.Count);
            Assert.AreEqual("three", history.Previous());
            Assert.AreEqual("two", history.Previous());
            Assert.AreEqual("two", history.Previous());
        }

        [Test]
        public void CommandAutocomplete_CompletesSingleMultiWordAndDeduplicates()
        {
            var ac = new CommandAutocomplete();
            ac.Register("set");
            ac.Register("time_scale");
            ac.Register("TIME_SCALE");
            ac.Register("help");

            string text = "set ti";
            int width = 0;
            string[] matches = ac.Complete(ref text, ref width);

            Assert.AreEqual(1, matches.Length);
            Assert.AreEqual("set time_scale", text);
        }

        [Test]
        public void CommandAutocomplete_MultipleMatchesReturnsCommonPrefix()
        {
            var ac = new CommandAutocomplete();
            ac.Register("time_scale");
            ac.Register("time_step");
            ac.Register("help");

            string text = "ti";
            int width = 0;
            string[] matches = ac.Complete(ref text, ref width);

            Assert.AreEqual(2, matches.Length);
            Assert.AreEqual("time_s", text);

            string missing = "zzz";
            int missingWidth = 0;
            Assert.AreEqual(0, ac.Complete(ref missing, ref missingWidth).Length);
            Assert.AreEqual("zzz", missing);
        }

        [Test]
        public void CommandAutocomplete_CompleteFromCandidates_PreservesDollarAndSorts()
        {
            var ac = new CommandAutocomplete();
            string text = "echo $ti";
            int width = 0;
            string[] matches = ac.Complete(ref text, ref width, new[] { "time_step", "time_scale", "TIME_SCALE", "help" });

            CollectionAssert.AreEqual(new[] { "time_scale", "time_step" }, matches);
            Assert.AreEqual("echo $time_s", text);
        }

        [Test]
        public void CommandLog_EnforcesMaxCapacityAndTracksVersionAndClearCount()
        {
            var log = new CommandLog(2);
            int v0 = log.Version;
            int c0 = log.ClearCount;
            log.HandleLog("a", TerminalLogType.Message);
            log.HandleLog("b", TerminalLogType.Warning);
            log.HandleLog("c", TerminalLogType.Error);

            Assert.AreEqual(2, log.Logs.Count);
            Assert.AreEqual("b", log.Logs[0].Message);
            Assert.AreEqual("c", log.Logs[1].Message);
            Assert.Greater(log.Version, v0);
            Assert.AreEqual(c0, log.ClearCount);

            log.Clear();
            Assert.AreEqual(0, log.Logs.Count);
            Assert.AreEqual(c0 + 1, log.ClearCount);
        }

        [Test]
        public void CommandArg_IntAndBoolParseValidAndReportInvalid()
        {
            var shell = new CommandShell();

            Assert.AreEqual(42, new CommandArg("42", shell).Int);
            Assert.IsNull(shell.IssuedErrorMessage);
            Assert.AreEqual(0, new CommandArg("nope", shell).Int);
            Assert.IsNotNull(shell.IssuedErrorMessage);

            shell.RunCommand(null, null);
            Assert.IsNull(shell.IssuedErrorMessage);

            Assert.IsTrue(new CommandArg("true", shell).Bool);
            Assert.IsTrue(new CommandArg("1", shell).Bool);
            Assert.IsFalse(new CommandArg("FALSE", shell).Bool);
            Assert.IsFalse(new CommandArg("0", shell).Bool);
            Assert.IsNull(shell.IssuedErrorMessage);

            Assert.IsFalse(new CommandArg("maybe", shell).Bool);
            Assert.IsNotNull(shell.IssuedErrorMessage);
        }

        [Test]
        public void CommandShell_CVarSetGetAndValidation_WorkWithInvariantFloat()
        {
            float value = 1f;
            var log = new CommandLog(16);
            var shell = new CommandShell((type, msg) => log.HandleLog(msg, type));
            shell.AddCommand("set", shell.ExecuteSetCommand);
            shell.RegisterCVar(
                "speed",
                () => value.ToString("0.###", CultureInfo.InvariantCulture),
                arg =>
                {
                    float parsed = arg.Float;
                    if (shell.IssuedErrorMessage != null)
                        return null;
                    if (parsed < 0f)
                        return "speed must be >= 0";
                    value = parsed;
                    return null;
                },
                "Test speed");

            shell.RunCommand("set speed 3.25");
            Assert.IsNull(shell.IssuedErrorMessage);
            Assert.AreEqual(3.25f, value, 1e-4f);

            shell.RunCommand("set speed -1");
            Assert.IsNotNull(shell.IssuedErrorMessage);
            Assert.AreEqual(3.25f, value, 1e-4f);

            shell.RunCommand("set speed not_a_float");
            Assert.IsNotNull(shell.IssuedErrorMessage);
            Assert.AreEqual(3.25f, value, 1e-4f);

            // Direct RunCommand overload clears previous error before running a valid call.
            shell.RunCommand("set", new[] { new CommandArg("speed"), new CommandArg("2.5") });
            Assert.IsNull(shell.IssuedErrorMessage);
            Assert.AreEqual(2.5f, value, 1e-4f);

            Assert.IsTrue(shell.UnregisterCVar("speed"));
            Assert.IsFalse(shell.UnregisterCVar("speed"));
        }

        [Test]
        public void CommandShell_QuotesWhitespaceCVarExpansionAndTrimming()
        {
            var received = new List<string>();
            var shell = new CommandShell();
            shell.AddCommand("  echo  ", args =>
            {
                received.Clear();
                for (int i = 0; i < args.Length; i++)
                    received.Add(args[i].String);
            });
            shell.AddCommand("set", shell.ExecuteSetCommand);
            shell.RegisterCVar("rate", () => "2.5", _ => null, "Sample rate");
            shell.SetVariable("player", "Alice");

            shell.RunCommand("echo\t\"hello world\"\t$rate\t$player\t\"$rate\"");
            Assert.IsNull(shell.IssuedErrorMessage);
            CollectionAssert.AreEqual(new[] { "hello world", "2.5", "Alice", "$rate" }, received);

            shell.RunCommand("set $bad 1");
            Assert.IsNotNull(shell.IssuedErrorMessage);
            Assert.IsFalse(shell.Variables.ContainsKey("$BAD"));
        }

        [Test]
        public void CommandShell_RegisterCommandValidatesArgCountsAndUnregisters()
        {
            int called = 0;
            var shell = new CommandShell();
            shell.AddCommand("ping", _ => called++, minArgs: 1, maxArgs: 1, help: "Ping", hint: "ping <target>");

            shell.RunCommand("ping");
            Assert.AreEqual(0, called);
            Assert.IsNotNull(shell.IssuedErrorMessage);

            shell.RunCommand("ping localhost");
            Assert.AreEqual(1, called);
            Assert.IsNull(shell.IssuedErrorMessage);

            Assert.IsTrue(shell.UnregisterCommand("ping"));
            Assert.IsFalse(shell.UnregisterCommand("ping"));

            shell.RunCommand("ping localhost");
            Assert.AreEqual(1, called);
            Assert.IsNotNull(shell.IssuedErrorMessage);
        }

        [Test]
        public void CommandShell_RegisterCommandsFromAssembly_HandlesInvalidSignaturesAndInfersNames()
        {
            _fixtureCalls = 0;
            var errors = new List<string>();
            var shell = new CommandShell((type, msg) =>
            {
                if (type == TerminalLogType.Error)
                    errors.Add(msg);
            });

            // Calling RegisterCommandsFromAssembly scans this assembly including TestCommandFixture.
            shell.RegisterCommandsFromAssembly(typeof(QKonsoleTests).Assembly);

            Assert.IsTrue(shell.Commands.ContainsKey("FX_ECHO"));
            Assert.IsTrue(shell.Commands.ContainsKey("COMMAND"));
            Assert.IsFalse(shell.Commands.ContainsKey("FX_NONVOID"));
            Assert.IsFalse(shell.Commands.ContainsKey("FX_GENERIC"));
            Assert.IsFalse(shell.Commands.ContainsKey("FX_BADPARAMS"));
            Assert.GreaterOrEqual(errors.Count, 4);

            shell.RunCommand("fx_echo");
            shell.RunCommand("command");
            Assert.AreEqual(2, _fixtureCalls);
        }

        [Test]
        public void QKonsoleBuiltinCommands_HelpSortsCommandsAlphabetically()
        {
            var lines = new List<string>();
            var log = new CommandLog(32);
            var shell = new CommandShell((_, msg) => lines.Add(msg));
            QKonsoleBuiltinCommands.Register(shell, log);
            shell.AddCommand("zeta", _ => { }, help: "Last");
            shell.AddCommand("alpha", _ => { }, help: "First");

            shell.RunCommand("help");
            int alphaIndex = lines.FindIndex(l => l.Contains("alpha"));
            int clearIndex = lines.FindIndex(l => l.Contains("clear"));
            int zetaIndex = lines.FindIndex(l => l.Contains("zeta"));

            Assert.GreaterOrEqual(alphaIndex, 0);
            Assert.Less(alphaIndex, clearIndex);
            Assert.Less(clearIndex, zetaIndex);
        }

        [Test]
        public void QKonsoleBuiltinCommands_GetReadsCVarAndVariableAndReportsUnknown()
        {
            var lines = new List<string>();
            var log = new CommandLog(32);
            var shell = new CommandShell((_, msg) => lines.Add(msg));
            QKonsoleBuiltinCommands.Register(shell, log);
            shell.RegisterCVar("rate", () => "2.5", _ => null, "Sample rate");
            shell.SetVariable("player", "Alice");

            shell.RunCommand("get rate");
            Assert.IsNull(shell.IssuedErrorMessage);
            Assert.AreEqual("rate = 2.5", lines[lines.Count - 1]);

            shell.RunCommand("get player");
            Assert.IsNull(shell.IssuedErrorMessage);
            Assert.AreEqual("player = Alice", lines[lines.Count - 1]);

            shell.RunCommand("get missing");
            Assert.IsNotNull(shell.IssuedErrorMessage);

            shell.RunCommand("get \"$rate\"");
            Assert.IsNotNull(shell.IssuedErrorMessage);

            shell.RunCommand("get");
            Assert.IsNotNull(shell.IssuedErrorMessage);
        }

        [Test]
        public void QKonsoleBuiltinCommands_HistoryListsAndClears()
        {
            var lines = new List<string>();
            var log = new CommandLog(32);
            var history = new CommandHistory(8);
            var shell = new CommandShell((_, msg) => lines.Add(msg));
            QKonsoleBuiltinCommands.Register(shell, log, history: history);

            shell.RunCommand("history");
            Assert.AreEqual("History is empty.", lines[lines.Count - 1]);

            history.Push("help");
            history.Push("set rate 2");
            lines.Clear();
            shell.RunCommand("history");
            Assert.IsNull(shell.IssuedErrorMessage);
            CollectionAssert.AreEqual(new[] { "  1  help", "  2  set rate 2" }, lines);

            shell.RunCommand("history bogus");
            Assert.IsNotNull(shell.IssuedErrorMessage);

            shell.RunCommand("history clear");
            Assert.IsNull(shell.IssuedErrorMessage);
            Assert.AreEqual(0, history.Count);
        }

        [Test]
        public void QKonsoleController_ContextAwareAutocompleteAndReleaseFlag()
        {
            var go = new UnityEngine.GameObject("QKonsoleAutocompleteTestGO");
            try
            {
                var console = go.AddComponent<QKonsoleController>();
                Assert.IsTrue(console.DisableInReleaseBuilds);
                console.DisableInReleaseBuilds = false;
                Assert.IsFalse(console.DisableInReleaseBuilds);

                console.RegisterCVar("my_cvar", () => "1", _ => null);
                console.Shell.SetVariable("my_var", "42");

                var setCandidates = new List<string>(console.GetAutocompleteCandidates("set my"));
                CollectionAssert.Contains(setCandidates, "my_cvar");
                CollectionAssert.Contains(setCandidates, "my_var");
                CollectionAssert.DoesNotContain(setCandidates, "HELP");

                var getCandidates = new List<string>(console.GetAutocompleteCandidates("get my"));
                CollectionAssert.Contains(getCandidates, "my_cvar");
                CollectionAssert.Contains(getCandidates, "my_var");

                var dollarCandidates = new List<string>(console.GetAutocompleteCandidates("print $my"));
                CollectionAssert.Contains(dollarCandidates, "my_cvar");
                CollectionAssert.Contains(dollarCandidates, "my_var");

                var helpCandidates = new List<string>(console.GetAutocompleteCandidates("help he"));
                CollectionAssert.Contains(helpCandidates, "HELP");
                CollectionAssert.DoesNotContain(helpCandidates, "my_var");

                var historyCandidates = new List<string>(console.GetAutocompleteCandidates("history c"));
                CollectionAssert.AreEqual(new[] { "clear" }, historyCandidates);

                Assert.IsNull(console.GetAutocompleteCandidates("he"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void QKonsoleController_ProgrammaticOpenCloseToggleAndCommandLifecycle()
        {
            var go = new UnityEngine.GameObject("QKonsoleTestGO");
            try
            {
                var console = go.AddComponent<QKonsoleController>();
                var observed = new List<QKonsoleState>();
                console.OnStateChanged += observed.Add;

                Assert.IsTrue(console.UseDefaultHotkey);
                console.UseDefaultHotkey = false;
                Assert.IsFalse(console.UseDefaultHotkey);
                Assert.IsFalse(console.IsOpen);
                Assert.AreEqual(QKonsoleState.Closed, console.State);

                console.Open();
                Assert.IsTrue(console.IsOpen);
                Assert.AreEqual(QKonsoleState.Small, console.State);

                console.Open(full: true);
                Assert.AreEqual(QKonsoleState.Full, console.State);

                console.ToggleFull();
                Assert.IsFalse(console.IsOpen);

                console.ToggleSmall();
                Assert.AreEqual(QKonsoleState.Small, console.State);

                console.Close();
                Assert.IsFalse(console.IsOpen);

                CollectionAssert.AreEqual(
                    new[] { QKonsoleState.Small, QKonsoleState.Full, QKonsoleState.Closed, QKonsoleState.Small, QKonsoleState.Closed },
                    observed);

                int calls = 0;
                console.RegisterCommand("sample_cmd", _ => calls++);
                console.RegisterCommand("sample_cmd", _ => calls++);
                Assert.IsNotNull(console.Shell.IssuedErrorMessage);
                Assert.IsTrue(console.UnregisterCommand("sample_cmd"));
                Assert.IsFalse(console.UnregisterCommand("sample_cmd"));
                Assert.AreEqual(0, calls);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
