<p align="center">
  <img src="Documentation~/banner.png" alt="QKonsole — Quake-style drop-down dev console for Unity UI Toolkit" width="100%" />
</p>

<p align="center">
  <a href="https://unity.com/"><img src="https://img.shields.io/badge/Unity-6000.6%2B-000000?logo=unity&logoColor=white" alt="Unity 6000.6+" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-BSD_3--Clause-F6BE4F" alt="BSD 3-Clause License" /></a>
</p>

Quake-style drop-down developer console for Unity built on **UI Toolkit (`PanelRenderer`)** and the **Input System**.

## Features

- Drop-down overlay with **Small** (`38%`) and **Full** (`74%`) heights and animated slide transitions.
- Command shell with argument count validation, typed arguments (`Int`, `Float` with invariant culture, `Bool`), and `$variable` expansion.
- Typed CVars (`RegisterCVar` / `UnregisterCVar`) and shell variables via `set`.
- Command registration via delegates or `[RegisterCommand]` attribute scanning.
- Command history (`↑` / `↓`) with consecutive deduplication and prefix autocomplete (`Tab`).
- Unity log mirroring (`Application.logMessageReceived`) into a bounded buffer.
- Customizable appearance via CSS variables in [`Runtime/UI/QKonsole.uss`](Runtime/UI/QKonsole.uss).
- Optional default hotkey or full programmatic control.

## Requirements

- Unity `6000.6` or newer
- `com.unity.inputsystem` (Input System package)
- UI Toolkit (`PanelRenderer` component)

## Installation

Install via **Window > Package Manager > + > Add package from git URL…**:

```text
https://github.com/Stalis/qkonsole.git
```

Or add it to your project's `Packages/manifest.json`:

```json
{
  "dependencies": {
    "com.stalis.qkonsole": "https://github.com/Stalis/qkonsole.git"
  }
}
```

## Setup

1. Create a GameObject in your scene and add:
   - `PanelRenderer` referencing your `PanelSettings` asset and `Packages/com.stalis.qkonsole/Runtime/UI/QKonsole.uxml` (recommended `sortingOrder` higher than HUD, e.g. `100`).
   - `QKonsoleController`.
2. Enter Play Mode and toggle the console with `` ` `` or `` Shift+` ``.

## Controls

| Key | Action |
| --- | --- |
| `` ` `` | Toggle small view (configurable via `toggleKey`) |
| `` Shift+` `` | Toggle full view |
| `Esc` | Close console |
| `Enter` | Execute command |
| `Tab` | Autocomplete commands and CVars |
| `↑` / `↓` | Navigate command history |

## Built-in Commands

| Command | Description |
| --- | --- |
| `help [command]` | List commands/variables or show usage for a command |
| `clear` | Clear console output |
| `print <text>` | Print a message to the console |
| `set [variable] [value]` | List, read, or set CVars and shell variables |
| `quit` | Exit Play Mode in the Editor or quit the application |

## Usage

### Controlling open/close from code

By default, `useDefaultHotkey` is enabled (reads `Keyboard.current[toggleKey]` via Input System). To drive the console from your own `InputAction` or UI button instead, uncheck **Use Default Hotkey** in the Inspector (or set `console.UseDefaultHotkey = false`) and call:

```csharp
console.Open();            // small view
console.Open(full: true);  // full view
console.Close();
console.ToggleSmall();
console.ToggleFull();
console.SetState(QKonsoleState.Full);
```

### Registering CVars

```csharp
using Stalis.QKonsole;
using UnityEngine;

public class GameConsoleBridge : MonoBehaviour
{
    private void OnEnable()
    {
        var console = GetComponent<QKonsoleController>();
        console.RegisterCVar(
            "time_scale",
            () => Time.timeScale.ToString("0.###"),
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
}
```

### Registering commands

Register commands directly:

```csharp
console.RegisterCommand(
    "ping",
    args => console.Log(TerminalLogType.ShellMessage, "pong"),
    minArgs: 0,
    maxArgs: 0,
    help: "Check console responsiveness");
```

Or annotate static `void(CommandArg[])` methods with `[RegisterCommand]` and scan the assembly:

```csharp
using Stalis.QKonsole;

public static class MyCommands
{
    [RegisterCommand("greet", MinArgCount = 1, MaxArgCount = 1, Help = "Greet a user", Hint = "greet <name>")]
    private static void GreetCommand(CommandArg[] args)
    {
        UnityEngine.Debug.Log($"Hello, {args[0].String}");
    }
}

// During setup:
console.RegisterCommandsFromAssembly(typeof(MyCommands).Assembly);
```

### Theming

Override the custom properties declared on `.console-root` in [`Runtime/UI/QKonsole.uss`](Runtime/UI/QKonsole.uss) (`--console-bg`, `--console-accent`, `--console-height-small`, `--console-height-full`, etc.).

## Contributing

Contributions are welcome. If you want to fix a bug or add a feature, please open a **pull request** with a clear description of the change.

- Keep PRs focused on a single change.
- Add or update unit tests in [`Tests/Editor/QKonsoleTests.cs`](Tests/Editor/QKonsoleTests.cs) when modifying core shell, log, history, autocomplete, or controller behavior.
- For bugs and feature requests, please use the issue templates:
  - [Bug report](https://github.com/Stalis/qkonsole/issues/new?template=bug_report.yml)
  - [Feature request](https://github.com/Stalis/qkonsole/issues/new?template=feature_request.yml)

## License

Licensed under the [BSD 3-Clause License](LICENSE).

## Acknowledgements

Thanks to [`stillwwater/command_terminal`](https://github.com/stillwwater/command_terminal) — the core shell, log buffer, history, autocomplete, and `[RegisterCommand]` attribute are adapted from that project (MIT License, Copyright (c) 2018 Lucas).
