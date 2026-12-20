<p align="center">
  <img src="Documentation~/banner.png" alt="QKonsole — Quake-style drop-down dev console for Unity UI Toolkit" width="100%" />
</p>

# QKonsole

Quake-style drop-down developer console for Unity (`6000.6+`) built on **UI Toolkit + `PanelRenderer`** and the **Input System**.

## Requirements

- Unity `6000.6+`
- `com.unity.inputsystem` (declared in `package.json`, installed automatically by UPM)
- **Active Input Handling** set to **Input System Package** or **Both**

## Install

In Unity: **Window → Package Manager → + → Add package from git URL…**:

```text
https://github.com/Stalis/qkonsole.git#v0.3.0
```

(Or use **Add package from disk…** pointing at `package.json`.)

An example script is available under **Samples → Quick Start** in Package Manager.

## Release build safety

`disableInReleaseBuilds` is **enabled by default** (`true`). In non-Development player builds (`!Application.isEditor && !Debug.isDebugBuild`), QKonsole automatically disables itself and its `PanelRenderer` so developer commands are not shipped to players. Uncheck **Disable In Release Builds** in the Inspector if you intentionally want it active in release builds.

## Features

- **Log filters & search:** toggle `LOG`, `WARN`, `ERR`, and `SHELL` buttons or filter text from the toolbar.
- **Stack traces & copy:** log lines and stack traces are selectable for copying; click any log line with a stack trace to expand/collapse it.
- **Context-aware autocomplete (`Tab`):** completes commands for `help`, CVars and runtime shell variables for `set`/`get` and `$name`, and `clear` for `history`.
- **Command history (`history` / `↑↓`):** run `history` to list entered commands or `history clear` to clear them.

## Setup

**Recommended:** Use **GameObject → UI → QKonsole**. This creates a GameObject with `PanelRenderer` (pre-assigned `QKonsole.uxml` and your project's `PanelSettings`, if one exists) and `QKonsoleController`.

**Manual:**
1. Add a GameObject to your scene with:
   - `PanelRenderer` referencing your `PanelSettings` asset and `Packages/com.stalis.qkonsole/Runtime/UI/QKonsole.uxml` (recommended `sortingOrder` higher than HUD, e.g. `100`).
   - `QKonsoleController`.
2. Toggle in Play Mode with `` ` `` (small view), `` Shift+` `` (full view), or `Esc` (close).

If `panelSettings`, `visualTreeAsset`, or required UXML elements are missing, QKonsole logs an explicit error/warning in the Unity Console.

## Controlling open/close from code

By default, `useDefaultHotkey` is enabled (`` ` `` / `` Shift+` `` via Input System `Keyboard.current`). To drive the console from your own `InputAction` or UI button instead, uncheck **Use Default Hotkey** in the Inspector (or set `console.UseDefaultHotkey = false`) and call:

```csharp
console.Open();            // small view
console.Open(full: true);  // full view
console.Close();
console.ToggleSmall();
console.ToggleFull();
console.SetState(QKonsoleState.Full);
```

## Registering commands and variables

```csharp
using System.Globalization;
using Stalis.QKonsole;
using UnityEngine;

public class GameConsoleBridge : MonoBehaviour
{
    [SerializeField] private QKonsoleController console;

    private void OnEnable()
    {
        console.RegisterCommand(
            "greet",
            args => console.Log(TerminalLogType.ShellMessage, $"Hello, {CommandShell.JoinArguments(args)}!"),
            minArgs: 1,
            help: "Print a greeting",
            hint: "greet <name>");

        console.RegisterCVar(
            "time_scale",
            () => Time.timeScale.ToString("0.###", CultureInfo.InvariantCulture),
            arg =>
            {
                float v = arg.Float;
                if (console.Shell.IssuedErrorMessage != null) return null;
                if (v < 0f) return "time_scale must be >= 0.";
                Time.timeScale = v;
                return null;
            },
            "Simulation time multiplier");
    }

    private void OnDisable()
    {
        console.UnregisterCommand("greet");
        console.UnregisterCVar("time_scale");
    }
}
```

You can also register static methods with `[RegisterCommand]`:

```csharp
[RegisterCommand("fps", Help = "Print current approximate FPS")]
private static void FpsCommand(CommandArg[] args)
{
    float fps = Time.unscaledDeltaTime > 0f ? 1f / Time.unscaledDeltaTime : 0f;
    Debug.Log($"FPS: {fps:0.#}");
}

// Call once at startup:
console.RegisterCommandsFromAssembly(typeof(MyCommands).Assembly);
```

Command input supports double-quoted strings (`print "hello world"`), tab/whitespace splitting, and `$name` expansion for both CVars and shell variables (`print $time_scale`).

## Theming

Override any CSS custom property on `.console-root` in your own stylesheet:

| Variable | Purpose |
|---|---|
| `--console-bg` | Panel background color |
| `--console-header-bg` | Header bar background |
| `--console-input-bg` | Input row background |
| `--console-border` | Divider/border color |
| `--console-accent` | Accent color (title, caret, border, cursor) |
| `--console-text` | Default log text color |
| `--console-text-muted` | Hint and `Debug.Log` text color |
| `--console-shell` | Shell output text color |
| `--console-input-text` | Input text and echoed command color |
| `--console-warning` | Warning line color |
| `--console-error` | Error / assert / exception line color |
| `--console-height-small` | Height in Small mode (default `38%`) |
| `--console-height-full` | Height in Full mode (default `74%`) |

## License & Attribution

Licensed under the BSD 3-Clause License — see [LICENSE](LICENSE).

Core shell, log buffer, history, autocomplete, and `[RegisterCommand]` attribute are adapted from [`stillwwater/command_terminal`](https://github.com/stillwwater/command_terminal) (MIT License, Copyright (c) 2018 Lucas). Full MIT license text is included in [Third Party Notices.md](Third%20Party%20Notices.md).
