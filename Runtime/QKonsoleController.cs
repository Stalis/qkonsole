using System;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Stalis.QKonsole
{
    public enum QKonsoleState
    {
        Closed,
        Small,
        Full
    }

    /// <summary>
    /// Quake-style drop-down developer console built on UI Toolkit + PanelRenderer,
    /// using the adapted MIT command_terminal core (CommandShell, CommandLog, CommandHistory, CommandAutocomplete).
    /// Toggle with backquote (`) for small view or Shift+` for full view.
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    public class QKonsoleController : MonoBehaviour
    {
        private const string OpenClassName = "is-open";
        private const string FullClassName = "is-full";

        [Header("Console")]
        [SerializeField] private bool useDefaultHotkey = true;
        [SerializeField] private Key toggleKey = Key.Backquote;
        [SerializeField] private bool unlockCursorWhenOpen = true;
        [SerializeField] [Min(16)] private int bufferSize = 256;
        [SerializeField] private bool mirrorUnityLogs = true;
        [SerializeField] private string welcomeMessage = "QKonsole ready. Type 'help' for commands.";

        private PanelRenderer _panelRenderer;
        private VisualElement _consoleRoot;
        private VisualElement _consolePanel;
        private ScrollView _logScrollView;
        private VisualElement _logContainer;
        private TextField _inputField;
        private VisualElement _textInputElement;
        private IVisualElementScheduledItem _focusSchedule;

        private CommandLog _log;
        private CommandShell _shell;
        private CommandHistory _history;
        private CommandAutocomplete _autocomplete;

        private int _uiVersion = -1;
        private int _renderedLogVersion = -1;
        private bool _suppressNextBackquoteChar;
        private bool _pendingScrollToBottom;
        private bool _hasSavedCursorState;
        private CursorLockMode _savedCursorLockState;
        private bool _savedCursorVisible;
        private QKonsoleState _state = QKonsoleState.Closed;

        public event Action<QKonsoleState> OnStateChanged;

        public VisualElement Root { get; private set; }
        public QKonsoleState State => _state;
        public bool IsOpen => _state != QKonsoleState.Closed;

        public bool UseDefaultHotkey
        {
            get => useDefaultHotkey;
            set => useDefaultHotkey = value;
        }

        public bool UnlockCursorWhenOpen
        {
            get => unlockCursorWhenOpen;
            set => unlockCursorWhenOpen = value;
        }
        public CommandLog Buffer
        {
            get
            {
                EnsureCoreInitialized();
                return _log;
            }
        }

        public CommandShell Shell
        {
            get
            {
                EnsureCoreInitialized();
                return _shell;
            }
        }

        public CommandHistory History
        {
            get
            {
                EnsureCoreInitialized();
                return _history;
            }
        }

        public CommandAutocomplete Autocomplete
        {
            get
            {
                EnsureCoreInitialized();
                return _autocomplete;
            }
        }

        private void Awake()
        {
            _panelRenderer = GetComponent<PanelRenderer>();
            EnsureCoreInitialized();
        }

        private void OnEnable()
        {
            EnsureCoreInitialized();

            if (!_panelRenderer)
                _panelRenderer = GetComponent<PanelRenderer>();

            if (_panelRenderer)
                _panelRenderer.RegisterUIReloadCallback(OnUIReload);

            if (mirrorUnityLogs)
                Application.logMessageReceived += HandleUnityLog;
        }

        private void OnDisable()
        {
            _focusSchedule?.Pause();
            _focusSchedule = null;

            if (_hasSavedCursorState)
                RestoreCursorState();

            if (_panelRenderer)
                _panelRenderer.UnregisterUIReloadCallback(OnUIReload);

            Application.logMessageReceived -= HandleUnityLog;
        }

        private void Update()
        {
            if (useDefaultHotkey)
            {
                var keyboard = Keyboard.current;
                if (keyboard != null && keyboard[toggleKey].wasPressedThisFrame)
                {
                    bool wasClosed = _state == QKonsoleState.Closed;
                    bool shiftHeld = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
                    if (shiftHeld)
                        ToggleFull();
                    else
                        ToggleSmall();

                    if (wasClosed && _state != QKonsoleState.Closed && toggleKey == Key.Backquote)
                        _suppressNextBackquoteChar = true;
                }
            }

            if (_state != QKonsoleState.Closed && Root != null)
            {
                if (_renderedLogVersion != _log.Version)
                    RefreshLogView();

                if (_pendingScrollToBottom)
                    ScrollLogToBottom();
            }
        }

        public void RegisterCommand(
            string name,
            Action<CommandArg[]> proc,
            int minArgs = 0,
            int maxArgs = -1,
            string help = "",
            string hint = null)
        {
            EnsureCoreInitialized();
            _shell.AddCommand(name, proc, minArgs, maxArgs, help, hint);
            RebuildAutocomplete();
        }

        public void RegisterCommandsFromAssembly(Assembly assembly)
        {
            EnsureCoreInitialized();
            _shell.RegisterCommandsFromAssembly(assembly);
            if (!string.IsNullOrEmpty(_shell.IssuedErrorMessage))
                Log(TerminalLogType.Error, _shell.IssuedErrorMessage);
            RebuildAutocomplete();
        }

        public void RegisterCVar(string name, Func<string> getter, Func<CommandArg, string> setter, string help = "")
        {
            EnsureCoreInitialized();
            _shell.RegisterCVar(name, getter, setter, help);
            RebuildAutocomplete();
        }

        public void UnregisterCVar(string name)
        {
            if (_shell == null)
                return;

            if (_shell.UnregisterCVar(name))
                RebuildAutocomplete();
        }

        public void RebuildAutocomplete()
        {
            EnsureCoreInitialized();
            _autocomplete.Clear();

            foreach (var command in _shell.Commands)
                _autocomplete.Register(command.Key);

            foreach (var cvar in _shell.CVars)
                _autocomplete.Register(cvar.Key);
        }

        public void Open(bool full = false)
        {
            SetState(full ? QKonsoleState.Full : QKonsoleState.Small);
        }

        public void Close()
        {
            SetState(QKonsoleState.Closed);
        }

        public void ToggleSmall()
        {
            SetState(_state == QKonsoleState.Small ? QKonsoleState.Closed : QKonsoleState.Small);
        }

        public void ToggleFull()
        {
            SetState(_state == QKonsoleState.Full ? QKonsoleState.Closed : QKonsoleState.Full);
        }

        public void SetState(QKonsoleState newState)
        {
            EnsureCoreInitialized();

            if (_state == newState)
                return;

            bool wasOpen = _state != QKonsoleState.Closed;
            _state = newState;
            bool isOpen = _state != QKonsoleState.Closed;

            if (!isOpen)
                _suppressNextBackquoteChar = false;

            if (unlockCursorWhenOpen && Application.isPlaying)
            {
                if (isOpen && !wasOpen)
                    SaveAndUnlockCursor();
                else if (!isOpen && wasOpen)
                    RestoreCursorState();
            }

            ApplyStateVisuals();

            if (isOpen)
            {
                _history.ResetCursor();
                RefreshLogView();
                _pendingScrollToBottom = true;
                FocusInputDeferred();
            }
            else
            {
                _focusSchedule?.Pause();
                ClearConsoleFocus();
            }

            OnStateChanged?.Invoke(_state);
        }

        public void ExecuteLine(string line)
        {
            EnsureCoreInitialized();

            string trimmed = (line ?? string.Empty).Trim();
            if (trimmed.Length == 0)
                return;

            Log(TerminalLogType.Input, $"> {trimmed}");
            _history.Push(trimmed);
            _shell.RunCommand(trimmed);

            if (!string.IsNullOrEmpty(_shell.IssuedErrorMessage))
                Log(TerminalLogType.Error, $"Error: {_shell.IssuedErrorMessage}");

            RefreshLogView();
            _pendingScrollToBottom = true;
        }

        public void Log(TerminalLogType type, string message)
        {
            EnsureCoreInitialized();
            _log.HandleLog(message, type);
        }

        private void OnUIReload(PanelRenderer panelRenderer, VisualElement rootElement, int version)
        {
            if (version == _uiVersion && rootElement == Root)
                return;

            UnbindInputCallbacks();

            _uiVersion = version;
            Root = rootElement;

            if (Root == null)
            {
                _consoleRoot = null;
                _consolePanel = null;
                _logScrollView = null;
                _logContainer = null;
                _inputField = null;
                _textInputElement = null;
                return;
            }

            _consoleRoot = Root.Q<VisualElement>("console-root") ?? Root;
            _consolePanel = Root.Q<VisualElement>("console-panel");
            _logScrollView = Root.Q<ScrollView>("console-log-scroll");
            _logContainer = Root.Q<VisualElement>("console-log-container");
            _inputField = Root.Q<TextField>("console-input");
            _textInputElement = _inputField?.Q("unity-text-input");

            BindInputCallbacks();
            _renderedLogVersion = -1;
            ApplyStateVisuals();
            RefreshLogView();
        }

        private void BindInputCallbacks()
        {
            if (_inputField != null)
            {
                _inputField.RegisterCallback<KeyDownEvent>(OnInputKeyDown, TrickleDown.TrickleDown);
                _inputField.RegisterValueChangedCallback(OnInputValueChanged);
            }

            _logContainer?.RegisterCallback<GeometryChangedEvent>(OnLogGeometryChanged);
        }

        private void UnbindInputCallbacks()
        {
            if (_inputField != null)
            {
                _inputField.UnregisterCallback<KeyDownEvent>(OnInputKeyDown, TrickleDown.TrickleDown);
                _inputField.UnregisterValueChangedCallback(OnInputValueChanged);
            }

            _logContainer?.UnregisterCallback<GeometryChangedEvent>(OnLogGeometryChanged);
        }

        private void OnLogGeometryChanged(GeometryChangedEvent evt)
        {
            if (!_pendingScrollToBottom || _state == QKonsoleState.Closed || _logScrollView == null)
                return;

            _pendingScrollToBottom = false;
            var scroller = _logScrollView.verticalScroller;
            if (scroller != null)
                _logScrollView.scrollOffset = new Vector2(0f, scroller.highValue);
        }

        private void EnsureCoreInitialized()
        {
            if (_shell != null)
                return;

            _log = new CommandLog(bufferSize);
            _history = new CommandHistory();
            _autocomplete = new CommandAutocomplete();
            _shell = new CommandShell(Log);

            RegisterBuiltinCommands();
            RebuildAutocomplete();

            if (!string.IsNullOrEmpty(welcomeMessage))
                Log(TerminalLogType.ShellMessage, welcomeMessage);
        }

        private void RegisterBuiltinCommands()
        {
            _shell.AddCommand(
                "clear",
                _ => _log.Clear(),
                minArgs: 0,
                maxArgs: 0,
                help: "Clear console output");

            _shell.AddCommand(
                "help",
                HandleHelpCommand,
                minArgs: 0,
                maxArgs: 1,
                help: "List commands or inspect a command",
                hint: "help [command]");

            _shell.AddCommand(
                "print",
                args => Log(TerminalLogType.ShellMessage, CommandShell.JoinArguments(args)),
                minArgs: 0,
                maxArgs: -1,
                help: "Print a message to the console",
                hint: "print <text>");

            _shell.AddCommand(
                "set",
                _shell.ExecuteSetCommand,
                minArgs: 0,
                maxArgs: -1,
                help: "List, read, or set console variables",
                hint: "set [variable] [value]");

            _shell.AddCommand(
                "quit",
                _ =>
                {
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

        private void HandleHelpCommand(CommandArg[] args)
        {
            if (args.Length == 0)
            {
                Log(TerminalLogType.ShellMessage, "Commands:");
                foreach (var kv in _shell.Commands)
                    Log(TerminalLogType.ShellMessage, $"  {kv.Key.ToLowerInvariant()}  —  {kv.Value.Help}");

                if (_shell.CVars.Count > 0)
                {
                    Log(TerminalLogType.ShellMessage, "Variables (use 'set <name> <value>'):");
                    foreach (var kv in _shell.CVars)
                        Log(TerminalLogType.ShellMessage, $"  {kv.Value.Name}  —  {kv.Value.Help}");
                }
                return;
            }

            string key = args[0].String.ToUpperInvariant();
            if (!_shell.Commands.TryGetValue(key, out var info))
            {
                _shell.IssueErrorMessage("Command '{0}' not found.", args[0].String);
                return;
            }

            if (string.IsNullOrEmpty(info.Hint))
                Log(TerminalLogType.ShellMessage, info.Help);
            else
                Log(TerminalLogType.ShellMessage, $"{info.Help}\n  Usage: {info.Hint}");
        }

        private void ApplyStateVisuals()
        {
            if (Root == null)
                return;

            bool isOpen = _state != QKonsoleState.Closed;
            bool isFull = _state == QKonsoleState.Full;

            Root.pickingMode = isOpen ? PickingMode.Position : PickingMode.Ignore;

            var target = _consoleRoot ?? Root;
            target.pickingMode = isOpen ? PickingMode.Position : PickingMode.Ignore;
            target.EnableInClassList(OpenClassName, isOpen);
            target.EnableInClassList(FullClassName, isFull);

            if (_consolePanel != null)
            {
                _consolePanel.SetEnabled(isOpen);
                _consolePanel.pickingMode = isOpen ? PickingMode.Position : PickingMode.Ignore;
            }

            if (_inputField != null)
            {
                _inputField.SetEnabled(isOpen);
                _inputField.focusable = isOpen;
            }

            if (_textInputElement != null)
                _textInputElement.focusable = isOpen;

            if (!isOpen)
                ClearConsoleFocus();
        }

        private void ClearConsoleFocus()
        {
            _textInputElement?.Blur();
            _inputField?.Blur();

            if (Root?.focusController?.focusedElement is VisualElement focused)
            {
                var scope = _consoleRoot ?? Root;
                if (focused == scope || scope.Contains(focused))
                    focused.Blur();
            }
        }

        private void SaveAndUnlockCursor()
        {
            if (!_hasSavedCursorState)
            {
                _savedCursorLockState = UnityEngine.Cursor.lockState;
                _savedCursorVisible = UnityEngine.Cursor.visible;
                _hasSavedCursorState = true;
            }

            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
        }

        private void RestoreCursorState()
        {
            if (!_hasSavedCursorState)
                return;

            UnityEngine.Cursor.lockState = _savedCursorLockState;
            UnityEngine.Cursor.visible = _savedCursorVisible;
            _hasSavedCursorState = false;
        }

        private void FocusInputDeferred()
        {
            if (_inputField == null)
                return;

            _focusSchedule?.Pause();
            _focusSchedule = _inputField.schedule.Execute(() =>
            {
                if (_state == QKonsoleState.Closed || _inputField == null)
                    return;

                _inputField.Focus();
                MoveCaretToEnd();
            });
        }

        private void OnInputValueChanged(ChangeEvent<string> evt)
        {
            if (_state == QKonsoleState.Closed)
            {
                if (_inputField != null && evt.newValue != evt.previousValue)
                    _inputField.SetValueWithoutNotify(evt.previousValue);
                return;
            }

            if (!_suppressNextBackquoteChar)
                return;

            _suppressNextBackquoteChar = false;
            if (evt.newValue != null && (evt.newValue.EndsWith("`") || evt.newValue.EndsWith("ё") || evt.newValue.EndsWith("Ё")))
            {
                string cleaned = evt.newValue.Substring(0, evt.newValue.Length - 1);
                _inputField.SetValueWithoutNotify(cleaned);
                MoveCaretToEnd();
            }
        }

        private void OnInputKeyDown(KeyDownEvent evt)
        {
            if (_state == QKonsoleState.Closed)
            {
                evt.StopPropagation();
                ClearConsoleFocus();
                return;
            }

            if (useDefaultHotkey && toggleKey == Key.Backquote && evt.keyCode == KeyCode.BackQuote)
            {
                evt.StopPropagation();
                evt.StopImmediatePropagation();
                return;
            }

            switch (evt.keyCode)
            {
                case KeyCode.Escape:
                    evt.StopPropagation();
                    SetState(QKonsoleState.Closed);
                    break;

                case KeyCode.Return:
                case KeyCode.KeypadEnter:
                    evt.StopPropagation();
                    string commandText = _inputField.value;
                    _inputField.SetValueWithoutNotify(string.Empty);
                    ExecuteLine(commandText);
                    FocusInputDeferred();
                    break;

                case KeyCode.UpArrow:
                    evt.StopPropagation();
                    _inputField.SetValueWithoutNotify(_history.Previous());
                    MoveCaretToEnd();
                    break;

                case KeyCode.DownArrow:
                    evt.StopPropagation();
                    _inputField.SetValueWithoutNotify(_history.Next());
                    MoveCaretToEnd();
                    break;

                case KeyCode.Tab:
                    evt.StopPropagation();
                    CompleteInput();
                    MoveCaretToEnd();
                    break;
            }
        }

        private void CompleteInput()
        {
            string headText = _inputField.value ?? string.Empty;
            int formatWidth = 0;
            string[] matches = _autocomplete.Complete(ref headText, ref formatWidth);

            if (matches.Length > 0)
                _inputField.SetValueWithoutNotify(headText);

            if (matches.Length > 1)
            {
                var sb = new StringBuilder();
                for (int i = 0; i < matches.Length; i++)
                    sb.Append(matches[i].PadRight(formatWidth + 3));

                Log(TerminalLogType.ShellMessage, sb.ToString());
                RefreshLogView();
                _pendingScrollToBottom = true;
            }
        }

        private void MoveCaretToEnd()
        {
            if (_inputField == null)
                return;

            int end = _inputField.value?.Length ?? 0;
            _inputField.cursorIndex = end;
            _inputField.selectIndex = end;
        }

        private void RefreshLogView()
        {
            if (_logContainer == null || _log == null)
                return;

            _renderedLogVersion = _log.Version;
            _logContainer.Clear();

            var logs = _log.Logs;
            for (int i = 0; i < logs.Count; i++)
            {
                var item = logs[i];
                var label = new Label(item.Message);
                label.AddToClassList("console-log-line");
                label.AddToClassList(GetLogClassName(item.Type));
                _logContainer.Add(label);
            }
        }

        private void ScrollLogToBottom()
        {
            if (_logScrollView == null)
                return;

            _logScrollView.schedule.Execute(() =>
            {
                if (_logScrollView == null)
                    return;

                var scroller = _logScrollView.verticalScroller;
                if (scroller != null)
                    _logScrollView.scrollOffset = new Vector2(0f, scroller.highValue);
                _pendingScrollToBottom = false;
            });
        }

        private void HandleUnityLog(string message, string stackTrace, LogType type)
        {
            if (_log == null)
                return;

            _log.HandleLog(message, stackTrace, (TerminalLogType)type);
            if (_state != QKonsoleState.Closed)
                _pendingScrollToBottom = true;
        }

        private static string GetLogClassName(TerminalLogType type)
        {
            return type switch
            {
                TerminalLogType.Input => "console-log-input",
                TerminalLogType.ShellMessage => "console-log-shell",
                TerminalLogType.Warning => "console-log-warning",
                TerminalLogType.Error => "console-log-error",
                TerminalLogType.Assert => "console-log-error",
                TerminalLogType.Exception => "console-log-error",
                _ => "console-log-message"
            };
        }
    }
}
