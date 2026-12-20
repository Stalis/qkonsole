using Stalis.QKonsole;
using UnityEngine;

/// <summary>
/// Minimal integration example for QKonsole.
/// Attach to any GameObject alongside (or referencing) a QKonsoleController.
/// </summary>
public class QKonsoleQuickStart : MonoBehaviour
{
    [SerializeField] private QKonsoleController console;

    private void Awake()
    {
        if (console == null)
            console = FindFirstObjectByType<QKonsoleController>();
    }

    private void OnEnable()
    {
        if (console == null)
            return;

        console.RegisterCommandsFromAssembly(typeof(QKonsoleQuickStart).Assembly);

        console.RegisterCommand(
            "greet",
            args => console.Log(TerminalLogType.ShellMessage, $"Hello, {CommandShell.JoinArguments(args)}!"),
            minArgs: 1,
            help: "Print a greeting",
            hint: "greet <name>");

        console.RegisterCVar(
            "time_scale",
            () => Time.timeScale.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture),
            arg =>
            {
                float value = arg.Float;
                if (console.Shell.IssuedErrorMessage != null)
                    return null;
                if (value < 0f)
                    return "time_scale must be >= 0.";
                Time.timeScale = value;
                return null;
            },
            "Simulation time multiplier");
    }

    private void OnDisable()
    {
        if (console == null)
            return;

        console.UnregisterCommand("greet");
        console.UnregisterCVar("time_scale");
    }

    [RegisterCommand("fps", Help = "Print current approximate FPS")]
    private static void FpsCommand(CommandArg[] args)
    {
        float fps = Time.unscaledDeltaTime > 0f ? 1f / Time.unscaledDeltaTime : 0f;
        Debug.Log($"FPS: {fps:0.#}");
    }
}
