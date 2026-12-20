using System;
using System.Collections.Generic;
using System.Reflection;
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
        private const string ActiveFilterClassName = "is-active";
        private const string ExpandedClassName = "is-expanded";

        [Header("Console")]
        [SerializeField] [Tooltip("Disable QKonsole in non-Development player builds.")] private bool disableInReleaseBuilds = true;
        [SerializeField] private bool useDefaultHotkey = true;
        [SerializeField] private Key toggleKey = Key.Backquote;
        [SerializeField] private bool unlockCursorWhenOpen = true;
        [SerializeField] [Min(16)] private int bufferSize = 256;
        [SerializeField] [Min(1)] private int historySize = 128;
        [SerializeField] private bool mirrorUnityLogs = true;
        [SerializeField] private string welcomeMessage = "QKonsole ready. Type 'help' for commands.";

        private PanelRenderer _panelRenderer;
        private VisualElement _consoleRoot;
        private VisualElement _consolePanel;
        private Label _hintLabel;
        private Button _filterLogBtn;
        private Button _filterWarningBtn;
        private Button _filterErrorBtn;
        private Button _filterShellBtn;
        private TextField _searchField;
        private ScrollView _logScrollView;
        private VisualElement _logContainer;
        private TextField _inputField;
        private VisualElement _textInputElement;
        private IVisualElementScheduledItem _focusSchedule;
        private IVisualElementScheduledItem _scrollSchedule;

        private CommandLog _log;
        private CommandShell _shell;
        private CommandHistory _history;
        private CommandAutocomplete _autocomplete;

        private int _uiVersion = -1;
        private int _renderedLogVersion = -1;
        private int _renderedClearCount = -1;
        private int _suppressHotkeyFrame = -1;
        private bool _pendingScrollToBottom;
        private bool _hasSavedCursorState;
        private CursorLockMode _savedCursorLockState;
        private bool _savedCursorVisible;
        private bool _showLog = true;
        private bool _showWarning = true;
        private bool _showError = true;
        private bool _showShell = true;
        private string _searchText = string.Empty;
        private QKonsoleState _state = QKonsoleState.Closed;

        public event Action<QKonsoleState> OnStateChanged;

        public VisualElement Root { get; private set; }
        public QKonsoleState State => _state;
        public bool IsOpen => _state != QKonsoleState.Closed;

        public bool DisableInReleaseBuilds
        {
            get => disableInReleaseBuilds;
            set => disableInReleaseBuilds = value;
        }

        public bool UseDefaultHotkey
        {
            get => useDefaultHotkey;
            set
            {
                useDefaultHotkey = value;
                UpdateHintText();
            }
        }

        public Key ToggleKey
        {
            get => toggleKey;
            set
            {
                toggleKey = value;
                UpdateHintText();
            }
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

        private bool IsBlockedInCurrentBuild()
        {
            return disableInReleaseBuilds && !Application.isEditor && !Debug.isDebugBuild;
        }

        private bool IsFilterActive =>
            !_showLog || !_showWarning || !_showError || !_showShell || !string.IsNullOrEmpty(_searchText);

        private void Awake()
        {
            _panelRenderer = GetComponent<PanelRenderer>();
            if (IsBlockedInCurrentBuild())
            {
                enabled = false;
                if (_panelRenderer)
                    _panelRenderer.enabled = false;
                return;
            }

            EnsureCoreInitialized();
        }

        private void OnEnable()
        {
            if (!_panelRenderer)
                _panelRenderer = GetComponent<PanelRenderer>();

            if (IsBlockedInCurrentBuild())
            {
                enabled = false;
                if (_panelRenderer)
                    _panelRenderer.enabled = false;
                return;
            }

            EnsureCoreInitialized();

            if (_panelRenderer)
            {
                if (_panelRenderer.panelSettings == null)
                    Debug.LogError("[QKonsole] PanelRenderer.panelSettings is not assigned. Assign a PanelSettings asset (or use GameObject > UI > QKonsole).", this);

                if (_panelRenderer.visualTreeAsset == null)
                    Debug.LogError("[QKonsole] PanelRenderer.visualTreeAsset is not assigned. Assign Packages/com.stalis.qkonsole/Runtime/UI/QKonsole.uxml (or use GameObject > UI > QKonsole).", this);

                _panelRenderer.RegisterUIReloadCallback(OnUIReload);
            }

            if (mirrorUnityLogs)
                Application.logMessageReceived += HandleUnityLog;
        }

        private void OnDisable()
        {
            if (_state != QKonsoleState.Closed)
                SetState(QKonsoleState.Closed);

            _focusSchedule?.Pause();
            _focusSchedule = null;
            _scrollSchedule?.Pause();
            _scrollSchedule = null;

            if (_hasSavedCursorState)
                RestoreCursorState();

            if (_panelRenderer)
                _panelRenderer.UnregisterUIReloadCallback(OnUIReload);

            Application.logMessageReceived -= HandleUnityLog;
        }

        private void Update()
        {
            if (_suppressHotkeyFrame >= 0 && Time.frameCount > _suppressHotkeyFrame + 1)
                _suppressHotkeyFrame = -1;

            if (useDefaultHotkey)
            {
                var keyboard = Keyboard.current;
                if (keyboard != null && keyboard[toggleKey].wasPressedThisFrame)
                {
                    bool shiftHeld = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
                    if (shiftHeld)
                        ToggleFull();
                    else
                        ToggleSmall();

                    if (_state != QKonsoleState.Closed)
                        _suppressHotkeyFrame = Time.frameCount;
                }
            }

            if (_state != QKonsoleState.Closed && Root != null)
            {
                if (_renderedLogVersion != _log.Version)
                    RefreshLogView();

                if (_pendingScrollToBottom)
                    ScheduleScrollToBottom();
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
            if (!string.IsNullOrEmpty(_shell.IssuedErrorMessage))
                Log(TerminalLogType.Error, _shell.IssuedErrorMessage);
            RebuildAutocomplete();
        }

        public bool UnregisterCommand(string name)
        {
            if (_shell == null)
                return false;

            bool removed = _shell.UnregisterCommand(name);
            if (removed)
                RebuildAutocomplete();
            return removed;
        }

        public void RegisterCommandsFromAssembly(Assembly assembly)
        {
            EnsureCoreInitialized();
            _shell.RegisterCommandsFromAssembly(assembly);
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

        public IEnumerable<string> GetAutocompleteCandidates(string input)
        {
            EnsureCoreInitialized();
            string text = input ?? string.Empty;
            int lastSpace = text.LastIndexOf(' ');
            string lastWord = lastSpace < 0 ? text : text.Substring(lastSpace + 1);

            if (lastWord.StartsWith("$", StringComparison.Ordinal))
                return GetVariableAndCVarNames();

            if (lastSpace < 0)
                return null;

            string trimmed = text.TrimStart();
            int firstSpace = trimmed.IndexOf(' ');
            if (firstSpace < 0)
                return null;

            string firstToken = trimmed.Substring(0, firstSpace).ToLowerInvariant();
            string afterFirst = trimmed.Substring(firstSpace + 1);
            if (afterFirst.TrimStart().IndexOf(' ') >= 0)
                return null;

            return firstToken switch
            {
                "help" => _shell.Commands.Keys,
                "set" => GetVariableAndCVarNames(),
                "get" => GetVariableAndCVarNames(),
                "history" => new[] { "clear" },
                _ => null
            };
        }

        private IEnumerable<string> GetVariableAndCVarNames()
        {
            var names = new List<string>(_shell.CVars.Count + _shell.Variables.Count);
            foreach (var kv in _shell.CVars)
                names.Add(kv.Value.Name);
            foreach (var key in _shell.Variables.Keys)
                names.Add(key.ToLowerInvariant());
            return names;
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
                _suppressHotkeyFrame = -1;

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
                _scrollSchedule?.Pause();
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
                _hintLabel = null;
                _filterLogBtn = null;
                _filterWarningBtn = null;
                _filterErrorBtn = null;
                _filterShellBtn = null;
                _searchField = null;
                _logScrollView = null;
                _logContainer = null;
                _inputField = null;
                _textInputElement = null;
                return;
            }

            _consoleRoot = Root.Q<VisualElement>("console-root") ?? Root;
            _consolePanel = Root.Q<VisualElement>("console-panel");
            _hintLabel = Root.Q<Label>("console-hint");
            _filterLogBtn = Root.Q<Button>("console-filter-log");
            _filterWarningBtn = Root.Q<Button>("console-filter-warning");
            _filterErrorBtn = Root.Q<Button>("console-filter-error");
            _filterShellBtn = Root.Q<Button>("console-filter-shell");
            _searchField = Root.Q<TextField>("console-search");
            _logScrollView = Root.Q<ScrollView>("console-log-scroll");
            _logContainer = Root.Q<VisualElement>("console-log-container");
            _inputField = Root.Q<TextField>("console-input");
            _textInputElement = _inputField?.Q("unity-text-input");

            if (_logContainer == null || _inputField == null)
                Debug.LogWarning("[QKonsole] Required UXML elements ('console-log-container' and/or 'console-input') were not found in visualTreeAsset.", this);

            if (_searchField != null)
            {
                _searchField.textEdition.placeholder = "Filter...";
                _searchField.SetValueWithoutNotify(_searchText);
            }

            BindInputCallbacks();
            UpdateFilterButtonStates();
            UpdateHintText();
            _renderedLogVersion = -1;
            _renderedClearCount = -1;
            ApplyStateVisuals();
            RefreshLogView();
        }

        private void UpdateHintText()
        {
            if (_hintLabel == null)
                return;

            if (!useDefaultHotkey)
            {
                _hintLabel.text = "TAB autocomplete  ·  ↑↓ history  ·  ESC close";
                return;
            }

            string keyLabel = toggleKey == Key.Backquote ? "`" : toggleKey.ToString().ToUpperInvariant();
            _hintLabel.text = $"TAB autocomplete  ·  ↑↓ history  ·  SHIFT+{keyLabel} expand  ·  {keyLabel} / ESC close";
        }

        private void BindInputCallbacks()
        {
            if (_inputField != null)
            {
                _inputField.RegisterCallback<KeyDownEvent>(OnInputKeyDown, TrickleDown.TrickleDown);
                _inputField.RegisterValueChangedCallback(OnInputValueChanged);
            }

            if (_filterLogBtn != null)
                _filterLogBtn.clicked += OnToggleFilterLog;
            if (_filterWarningBtn != null)
                _filterWarningBtn.clicked += OnToggleFilterWarning;
            if (_filterErrorBtn != null)
                _filterErrorBtn.clicked += OnToggleFilterError;
            if (_filterShellBtn != null)
                _filterShellBtn.clicked += OnToggleFilterShell;

            _searchField?.RegisterValueChangedCallback(OnSearchValueChanged);
            _logContainer?.RegisterCallback<GeometryChangedEvent>(OnLogGeometryChanged);
        }

        private void UnbindInputCallbacks()
        {
            if (_inputField != null)
            {
                _inputField.UnregisterCallback<KeyDownEvent>(OnInputKeyDown, TrickleDown.TrickleDown);
                _inputField.UnregisterValueChangedCallback(OnInputValueChanged);
            }

            if (_filterLogBtn != null)
                _filterLogBtn.clicked -= OnToggleFilterLog;
            if (_filterWarningBtn != null)
                _filterWarningBtn.clicked -= OnToggleFilterWarning;
            if (_filterErrorBtn != null)
                _filterErrorBtn.clicked -= OnToggleFilterError;
            if (_filterShellBtn != null)
                _filterShellBtn.clicked -= OnToggleFilterShell;

            _searchField?.UnregisterValueChangedCallback(OnSearchValueChanged);
            _logContainer?.UnregisterCallback<GeometryChangedEvent>(OnLogGeometryChanged);
        }

        private void OnToggleFilterLog()
        {
            _showLog = !_showLog;
            ApplyFilterChange();
        }

        private void OnToggleFilterWarning()
        {
            _showWarning = !_showWarning;
            ApplyFilterChange();
        }

        private void OnToggleFilterError()
        {
            _showError = !_showError;
            ApplyFilterChange();
        }

        private void OnToggleFilterShell()
        {
            _showShell = !_showShell;
            ApplyFilterChange();
        }

        private void OnSearchValueChanged(ChangeEvent<string> evt)
        {
            _searchText = (evt.newValue ?? string.Empty).Trim();
            _renderedLogVersion = -1;
            RefreshLogView();
        }

        private void ApplyFilterChange()
        {
            UpdateFilterButtonStates();
            _renderedLogVersion = -1;
            RefreshLogView();
        }

        private void UpdateFilterButtonStates()
        {
            _filterLogBtn?.EnableInClassList(ActiveFilterClassName, _showLog);
            _filterWarningBtn?.EnableInClassList(ActiveFilterClassName, _showWarning);
            _filterErrorBtn?.EnableInClassList(ActiveFilterClassName, _showError);
            _filterShellBtn?.EnableInClassList(ActiveFilterClassName, _showShell);
        }

        private void OnLogGeometryChanged(GeometryChangedEvent evt)
        {
            if (!_pendingScrollToBottom || _state == QKonsoleState.Closed)
                return;

            ScrollToBottomNow();
        }

        private void EnsureCoreInitialized()
        {
            if (_shell != null)
                return;

            _log = new CommandLog(bufferSize);
            _history = new CommandHistory(historySize);
            _autocomplete = new CommandAutocomplete();
            _shell = new CommandShell(Log);

            QKonsoleBuiltinCommands.Register(_shell, _log, history: _history);
            RebuildAutocomplete();

            if (!string.IsNullOrEmpty(welcomeMessage))
                Log(TerminalLogType.ShellMessage, welcomeMessage);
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

            if (_searchField != null)
            {
                _searchField.SetEnabled(isOpen);
                _searchField.focusable = isOpen;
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
            _searchField?.Blur();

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

            if (_suppressHotkeyFrame < 0 || Time.frameCount > _suppressHotkeyFrame + 1)
                return;

            string prev = evt.previousValue ?? string.Empty;
            string next = evt.newValue ?? string.Empty;
            if (next.Length == prev.Length + 1 && next.StartsWith(prev, StringComparison.Ordinal))
            {
                char inserted = next[next.Length - 1];
                bool isBackquoteAlias = toggleKey == Key.Backquote && (inserted == '`' || inserted == 'ё' || inserted == 'Ё');
                if (Time.frameCount == _suppressHotkeyFrame || isBackquoteAlias)
                {
                    _suppressHotkeyFrame = -1;
                    _inputField.SetValueWithoutNotify(prev);
                    MoveCaretToEnd();
                }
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

            if (useDefaultHotkey)
            {
                var keyboard = Keyboard.current;
                bool hotkeyPressed = (keyboard != null && keyboard[toggleKey].wasPressedThisFrame)
                    || (toggleKey == Key.Backquote && evt.keyCode == KeyCode.BackQuote);
                if (hotkeyPressed)
                {
                    evt.StopPropagation();
                    evt.StopImmediatePropagation();
                    return;
                }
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
            var candidates = GetAutocompleteCandidates(headText);
            string[] matches = candidates != null
                ? _autocomplete.Complete(ref headText, ref formatWidth, candidates)
                : _autocomplete.Complete(ref headText, ref formatWidth);

            if (matches.Length > 0)
                _inputField.SetValueWithoutNotify(headText);

            if (matches.Length > 1)
            {
                Log(TerminalLogType.ShellMessage, string.Join("   ", matches));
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

            if (_renderedLogVersion == _log.Version && _renderedClearCount == _log.ClearCount)
                return;

            var logs = _log.Logs;
            int delta = _log.Version - _renderedLogVersion;
            bool canAppendIncrementally = !IsFilterActive
                && _renderedLogVersion >= 0
                && _renderedClearCount == _log.ClearCount
                && delta > 0
                && delta < logs.Count
                && _logContainer.childCount > 0;

            _renderedLogVersion = _log.Version;
            _renderedClearCount = _log.ClearCount;

            if (canAppendIncrementally)
            {
                int overflow = _logContainer.childCount + delta - logs.Count;
                for (int i = 0; i < overflow; i++)
                    _logContainer.RemoveAt(0);

                for (int i = logs.Count - delta; i < logs.Count; i++)
                    _logContainer.Add(CreateLogElement(logs[i]));
                return;
            }

            _logContainer.Clear();
            for (int i = 0; i < logs.Count; i++)
            {
                if (IsLogVisible(logs[i]))
                    _logContainer.Add(CreateLogElement(logs[i]));
            }
        }

        private bool IsLogVisible(LogItem item)
        {
            bool typeAllowed = item.Type switch
            {
                TerminalLogType.Message => _showLog,
                TerminalLogType.Warning => _showWarning,
                TerminalLogType.Error => _showError,
                TerminalLogType.Assert => _showError,
                TerminalLogType.Exception => _showError,
                _ => _showShell
            };

            if (!typeAllowed)
                return false;

            if (string.IsNullOrEmpty(_searchText))
                return true;

            return item.Message.IndexOf(_searchText, StringComparison.OrdinalIgnoreCase) >= 0
                || item.StackTrace.IndexOf(_searchText, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static VisualElement CreateLogElement(LogItem item)
        {
            var label = new Label(item.Message);
            label.selection.isSelectable = true;
            label.AddToClassList("console-log-line");
            label.AddToClassList(GetLogClassName(item.Type));

            if (string.IsNullOrEmpty(item.StackTrace))
                return label;

            var entry = new VisualElement();
            entry.AddToClassList("console-log-entry");

            label.AddToClassList("has-stacktrace");
            var stackLabel = new Label(item.StackTrace.TrimEnd());
            stackLabel.selection.isSelectable = true;
            stackLabel.AddToClassList("console-log-stacktrace");

            label.RegisterCallback<ClickEvent>(_ => stackLabel.ToggleInClassList(ExpandedClassName));

            entry.Add(label);
            entry.Add(stackLabel);
            return entry;
        }

        private void ScheduleScrollToBottom()
        {
            if (_logScrollView == null)
                return;

            _scrollSchedule?.Pause();
            _scrollSchedule = _logScrollView.schedule.Execute(ScrollToBottomNow);
        }

        private void ScrollToBottomNow()
        {
            _pendingScrollToBottom = false;
            var scroller = _logScrollView?.verticalScroller;
            if (scroller != null)
                _logScrollView.scrollOffset = new Vector2(0f, scroller.highValue);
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
