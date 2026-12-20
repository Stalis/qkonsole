# Changelog

All notable changes to this package will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.3.0] - 2026-12-20

### Added
- Clickable stack trace expand/collapse on log entries that carry a `StackTrace`, plus selectable/copyable text on log lines and stack traces.
- Log level filter toggles (`LOG`, `WARN`, `ERR`, `SHELL`) and text filter field in the console toolbar.
- Context-aware `Tab` autocomplete (`help` completes commands, `set`/`get` and `$name` complete CVars and runtime shell variables, `history` completes `clear`).
- Built-in `history` command (`history` lists numbered entries, `history clear` clears history) and `CommandHistory.Items`.
- `disableInReleaseBuilds` guard (enabled by default) that disables QKonsole and its `PanelRenderer` in non-Development player builds.
- Added `repository` and `documentationUrl` to `package.json` and documented pinned Git tag installation (`#v0.3.0`).

## [0.2.0] - 2026-12-20

### Added
- Declared `com.unity.inputsystem` dependency, `license`, `keywords`, and `samples` in `package.json`.
- Added `Third Party Notices.md` with the full MIT license text for `stillwwater/command_terminal`.
- Added **GameObject → UI → QKonsole** Editor menu item to create a pre-wired `PanelRenderer` + `QKonsoleController`.
- Added built-in `get <variable>` command sharing variable lookup logic with `set`.
- Added `UnregisterCommand` on `CommandShell` and `QKonsoleController`, and error logging on duplicate command registration.
- Added `QKonsoleBuiltinCommands` to keep built-in command registration separate from `QKonsoleController` and testable without a `GameObject`.
- Added `Samples~/QuickStart` integration example and expanded `README.md` with install, `[RegisterCommand]`, and theming docs.
- Added `CommandLog.ClearCount` and optional `maxItems` limit (default `128`) on `CommandHistory`.
- Added `ToggleKey` property on `QKonsoleController` and dynamic `console-hint` text matching hotkey settings.
- Added explicit error/warning logs when `PanelSettings`, `visualTreeAsset`, or required UXML elements are missing.
- Expanded EditMode NUnit tests from 6 to 13 covering parsing, assembly registration, sorting, `get`, autocomplete common prefix, and lifecycle.

### Changed
- `CommandLog` now uses an O(1) ring buffer instead of `List.RemoveAt(0)`.
- `QKonsoleController.RefreshLogView` now appends/removes log labels incrementally instead of rebuilding the whole container on every log line.
- `help` and `set` now list commands, CVars, and variables sorted alphabetically.
- `CompleteInput` now joins multiple matches with spaces instead of `PadRight` column alignment.
- Trimmed `.gitignore` to package-relevant rules.

### Fixed
- `RegisterCommandsFromAssembly` now handles `ReflectionTypeLoadException`, validates `void` return type and non-generic methods, preserves/logs all errors instead of overwriting `IssuedErrorMessage`, and avoids empty names when a method is literally named `Command`.
- `RunCommand(string, CommandArg[])` now clears stale `IssuedErrorMessage` and safely ignores null/empty command names.
- Command parser now supports double-quoted strings (with `\"` / `\\` escapes), arbitrary whitespace separators, and `$name` expansion for both CVars and shell variables; `AddCommand` trims command names.
- `set` and `get` reject variable names starting with `$` instead of creating unusable `$`-prefixed entries.
- Hotkey character suppression is now scoped to the toggle frame and works for any `toggleKey` and Small ↔ Full transitions.
- `OnDisable` now closes an open console cleanly so cursor state stays consistent.
- Consolidated duplicate scroll-to-bottom logic into a single scheduled helper.

### Removed
- Removed empty `Tests/Runtime/` assembly definition.

## [0.1.0]

- Initial release of QKonsole: UI Toolkit (`PanelRenderer`) drop-down console, Input System hotkey toggling, `CommandShell` with CVars and `[RegisterCommand]`, `CommandLog`, `CommandHistory`, `CommandAutocomplete`, and initial EditMode tests.
