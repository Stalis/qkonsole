# QKonsole

Quake-style drop-down developer console for Unity (`6000.6+`) built on **UI Toolkit + `PanelRenderer`** and the **Input System**.

## Setup

1. Add a GameObject to your scene with:
   - `PanelRenderer` referencing your `PanelSettings` asset and `Packages/com.stalis.qkonsole/Runtime/UI/QKonsole.uxml` (recommended `sortingOrder` higher than HUD, e.g. `100`).
   - `QKonsoleController`.
2. Toggle in Play Mode with `` ` `` (small view), `` Shift+` `` (full view), or `Esc` (close).

## Registering commands and variables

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

Or use `console.RegisterCommand(...)` / `console.RegisterCommandsFromAssembly(typeof(MyCommands).Assembly)` with `[RegisterCommand]`.

## Attribution

Core shell, log buffer, history, autocomplete, and `[RegisterCommand]` attribute are adapted from [`stillwwater/command_terminal`](https://github.com/stillwwater/command_terminal) (MIT License, Copyright (c) 2018 Lucas).
