using System.Globalization;
using NUnit.Framework;

namespace Stalis.QKonsole.Editor.Tests
{
    public class QKonsoleTests
    {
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
        public void CommandLog_EnforcesMaxCapacityAndIncrementsVersion()
        {
            var log = new CommandLog(2);
            int v0 = log.Version;
            log.HandleLog("a", TerminalLogType.Message);
            log.HandleLog("b", TerminalLogType.Warning);
            log.HandleLog("c", TerminalLogType.Error);

            Assert.AreEqual(2, log.Logs.Count);
            Assert.AreEqual("b", log.Logs[0].Message);
            Assert.AreEqual("c", log.Logs[1].Message);
            Assert.Greater(log.Version, v0);

            log.Clear();
            Assert.AreEqual(0, log.Logs.Count);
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

            Assert.IsTrue(shell.UnregisterCVar("speed"));
            Assert.IsFalse(shell.UnregisterCVar("speed"));
        }

        [Test]
        public void CommandShell_RegisterCommandValidatesArgCounts()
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
        }

        [Test]
        public void QKonsoleController_ProgrammaticOpenCloseToggle_WorkWithoutDefaultHotkey()
        {
            var go = new UnityEngine.GameObject("QKonsoleTestGO");
            try
            {
                var console = go.AddComponent<QKonsoleController>();
                var observed = new System.Collections.Generic.List<QKonsoleState>();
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
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
