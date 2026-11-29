#if UNITY_EDITOR || DEVELOPMENT_BUILD || ROTOK_DEV_TOOLS
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using RoadOfTheOldKing.Player;
using RoadOfTheOldKing.Progression;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace RoadOfTheOldKing.UI
{
    // F4, or both stick clicks on a pad: the runtime workbench (user, 28 Nov: "recreate it using our UI kit ... a really
    // nice and intuitive UI for fast and efficient dev work / runtime testing, including features we actually use").
    // The kit's option rows at half the menus' scale, top left, with Hero, World and Items side by side so nothing
    // scrolls (user: "why make the f4 panel one long thing i have to scroll through? why make it so big?"); Travel is a
    // second page. Speeds take any value, typed or stepped (user: "what if I want to make my player movement speed
    // custom?"). It pauses like any menu and reads its own keys and pad, since the menu input stands aside while it's
    // open. Every row calls DevRuntimeCommands, which editor automation can also call directly.
    [DefaultExecutionOrder(-300)]
    public sealed class DevToolsPanel : MonoBehaviour, IModalMenu
    {
        public static DevToolsPanel Instance { get; private set; }
        // While open, and on the frame it closes, other menus, the camera and the HUD leave input alone.
        public static bool CapturesInput => Instance != null && (Instance.IsOpen || Instance.noteOpen || Instance.closedFrame == Time.frameCount);
        public bool IsOpen { get; private set; }

        private const float NearbyRadius = 15f;
        // Rows per column before the next section starts a new one (Travel wraps its scenes the same way).
        private const int ColumnRows = 12;

        private DevRuntimeCommands commands;
        private VisualElement overlay;
        private VisualElement columns;
        private readonly List<VisualElement> columnList = new List<VisualElement>();
        private Label heading, status, result, overrides;
        private OptionList list;
        private bool onTravel;
        private int mainSelection;
        private PlayerControlLocks lockedPlayer;
        private IDisposable pause;
        private bool unlockPending;
        private float unlockBy;
        private int closedFrame = -1;
        private float refreshAt;
        private int heldVertical, heldHorizontal;
        private float verticalAt, horizontalAt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatic() => Instance = null;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (Instance != null) return;
            var host = new GameObject("Developer Tools (F4)");
            DontDestroyOnLoad(host);
            host.AddComponent<DevRuntimeCommands>();
            host.AddComponent<DevToolsPanel>();
        }

        private void Awake()
        {
            Instance = this;
            commands = GetComponent<DevRuntimeCommands>();
            var layout = Resources.Load<VisualTreeAsset>("DevTools/DevToolsMenu");
            var settings = Resources.Load<PanelSettings>("DevTools/DevToolsMenuPanel");
            if (layout == null || settings == null)
            { Debug.LogError("Dev tools need Resources/DevTools/DevToolsMenu and DevToolsMenuPanel."); enabled = false; return; }
            var document = gameObject.AddComponent<UIDocument>();
            document.panelSettings = settings; document.visualTreeAsset = layout;
            var root = document.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;
            overlay = root.Q("dev-overlay");
            heading = root.Q<Label>("heading"); status = root.Q<Label>("status");
            result = root.Q<Label>("result"); overrides = root.Q<Label>("overrides");
            columns = root.Q("rows");
            list = new OptionList(columns, root.Q<Label>("description"));
            overlay.style.display = DisplayStyle.None;
            commands.SceneChanged += OnSceneChanged;
#if UNITY_EDITOR
            BuildNoteBox(root);
#endif
        }

        private void Update()
        {
            if (Application.isFocused) PollInput();
            if (IsOpen) LockPlayer();
            if (unlockPending && Time.frameCount > closedFrame && (!ActionHeld() || Time.unscaledTime >= unlockBy)) ReleasePlayer();
            if (Time.unscaledTime >= refreshAt) { refreshAt = Time.unscaledTime + .15f; Refresh(); }
        }

        private void PollInput()
        {
            var keyboard = Keyboard.current;
            var pad = Gamepad.current;
#if UNITY_EDITOR
            if (noteOpen)
            {
                if (keyboard != null && (keyboard.escapeKey.wasPressedThisFrame || keyboard.f6Key.wasPressedThisFrame)) CloseNote(false);
                else if (keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)) CloseNote(true);
                return;
            }
            if (!IsOpen && keyboard != null && keyboard.f6Key.wasPressedThisFrame) { OpenNote(); return; }
#endif
            // F2 belongs to HudHider, in every build.
            bool chord = pad != null && pad.leftStickButton.isPressed && pad.rightStickButton.isPressed &&
                (pad.leftStickButton.wasPressedThisFrame || pad.rightStickButton.wasPressedThisFrame);
            if ((keyboard != null && keyboard.f4Key.wasPressedThisFrame) || chord) { if (IsOpen) Close(); else Open(); return; }
            if (!IsOpen) return;

            // Typing a value: Enter keeps it, Escape puts the old one back; nothing else moves.
            if (overlay.focusController?.focusedElement is TextField typing)
            {
                if ((keyboard != null && keyboard.escapeKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame))
                { ValueRow.Cancel(typing); typing.Blur(); }
                else if ((keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)) ||
                    (pad != null && pad.buttonSouth.wasPressedThisFrame)) typing.Blur();
                return;
            }
            bool shift = keyboard != null && (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);
            if (keyboard != null && keyboard.tabKey.wasPressedThisFrame) { JumpColumn(shift ? -1 : 1); return; }
            if (pad != null && pad.rightShoulder.wasPressedThisFrame) { JumpColumn(1); return; }
            if (pad != null && pad.leftShoulder.wasPressedThisFrame) { JumpColumn(-1); return; }

            bool Pressed(params bool[] any) { foreach (bool b in any) if (b) return true; return false; }
            float stickX = pad != null ? pad.leftStick.x.ReadValue() : 0f, stickY = pad != null ? pad.leftStick.y.ReadValue() : 0f;
            bool up = Pressed(keyboard != null && (keyboard.upArrowKey.isPressed || keyboard.wKey.isPressed), pad != null && pad.dpad.up.isPressed, stickY > .5f);
            bool down = Pressed(keyboard != null && (keyboard.downArrowKey.isPressed || keyboard.sKey.isPressed), pad != null && pad.dpad.down.isPressed, stickY < -.5f);
            bool left = Pressed(keyboard != null && (keyboard.leftArrowKey.isPressed || keyboard.aKey.isPressed), pad != null && pad.dpad.left.isPressed, stickX < -.5f);
            bool right = Pressed(keyboard != null && (keyboard.rightArrowKey.isPressed || keyboard.dKey.isPressed), pad != null && pad.dpad.right.isPressed, stickX > .5f);

            int vertical = (down ? 1 : 0) - (up ? 1 : 0);
            if (Repeat(vertical, ref heldVertical, ref verticalAt) > 0) list.Navigate(vertical);
            int horizontal = (right ? 1 : 0) - (left ? 1 : 0);
            int press = Repeat(horizontal, ref heldHorizontal, ref horizontalAt);
            if (press > 0) list.Adjust(horizontal, press == 2);

            if (Pressed(keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame),
                pad != null && pad.buttonSouth.wasPressedThisFrame)) list.Submit();
            else if (Pressed(keyboard != null && (keyboard.escapeKey.wasPressedThisFrame || keyboard.backspaceKey.wasPressedThisFrame),
                pad != null && (pad.buttonEast.wasPressedThisFrame || pad.startButton.wasPressedThisFrame))) Back();
        }

        // 0 nothing, 1 a fresh press, 2 a held repeat.
        private static int Repeat(int value, ref int held, ref float at)
        {
            if (value == 0) { held = 0; return 0; }
            if (value != held) { held = value; at = Time.unscaledTime + .35f; return 1; }
            if (Time.unscaledTime < at) return 0;
            at = Time.unscaledTime + .07f;
            return 2;
        }

        public void Open()
        {
            if (overlay == null || IsOpen) return;
            IsOpen = true; unlockPending = false;
            LockPlayer();
            commands.Combat?.Weapon?.CancelAction();
            commands.Player?.GetComponent<PlayerDash>()?.Cancel();
            MenuStack.Push(this);
            pause = SimulationPause.Acquire(true);
            overlay.style.display = DisplayStyle.Flex;
            heldVertical = heldHorizontal = 0;
            ShowMain(mainSelection);
            Refresh();
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            if (!onTravel) mainSelection = Math.Max(0, list.SelectedIndex);
            onTravel = false;
            overlay.style.display = DisplayStyle.None;
            MenuStack.Remove(this);
            pause?.Dispose(); pause = null;
            // The closing press stays out of play: the hero stays locked until attack and action buttons are let go
            // (at most a second), while movement and other menus work at once.
            unlockPending = true; unlockBy = Time.unscaledTime + 1f; closedFrame = Time.frameCount;
            Refresh();
        }

        public void Back()
        {
#if UNITY_EDITOR
            if (noteOpen) { CloseNote(false); return; }
#endif
            if (onTravel) ShowMain(mainSelection);
            else Close();
        }
        public void Navigate(int direction) { if (IsOpen) list.Navigate(direction); }
        public void Submit() { if (IsOpen) list.Submit(); }

        private void LockPlayer()
        {
            var target = commands.Player != null ? commands.Player.GetComponent<PlayerControlLocks>() : null;
            if (lockedPlayer == target) return;
            lockedPlayer?.Unlock(this); lockedPlayer = target; lockedPlayer?.Lock(this);
        }
        private void ReleasePlayer() { lockedPlayer?.Unlock(this); lockedPlayer = null; unlockPending = false; }

        private static bool ActionHeld()
        {
            var mouse = Mouse.current; var k = Keyboard.current; var pad = Gamepad.current;
            if (mouse != null && (mouse.leftButton.isPressed || mouse.rightButton.isPressed)) return true;
            if (k != null && (k.spaceKey.isPressed || k.enterKey.isPressed || k.escapeKey.isPressed || k.eKey.isPressed ||
                k.fKey.isPressed || k.qKey.isPressed || k.rKey.isPressed || k.f4Key.isPressed)) return true;
            return pad != null && (pad.buttonSouth.isPressed || pad.buttonEast.isPressed || pad.buttonWest.isPressed ||
                pad.rightShoulder.isPressed || pad.rightTrigger.isPressed || pad.leftTrigger.isPressed || pad.startButton.isPressed);
        }

        private void OnSceneChanged() { Close(); ReleasePlayer(); }
        private void OnDisable()
        {
            Close(); ReleasePlayer(); MenuStack.Remove(this);
            if (commands != null) commands.SceneChanged -= OnSceneChanged;
            if (Instance == this) Instance = null;
        }

        // ---- Pages ----

        private void ShowMain(int select)
        {
            onTravel = false;
            heading.text = "DEV TOOLS";
            var session = GameSession.Instance;
            var rows = new List<OptionList.Row>
            {
                new OptionList.Header("HERO"),
                Toggle("God mode", "", () => commands.GodMode, commands.SetGodMode),
                Toggle("Infinite stamina", "", () => commands.InfiniteStamina, commands.SetInfiniteStamina),
                Toggle("No collision", "Turning it back on returns you to open ground if you're inside a wall.", () => commands.NoCollision, on => commands.SetCollision(!on)),
                Value("Move speed", "Hold an arrow to run, or click the number and type.", () => commands.SpeedMultiplier, commands.SetSpeed, .1f, 5f),
                Command("Restore", "Health, stamina and flasks.", null, commands.RestorePlayer),
                Command("Respawn", "Reload at the checkpoint.", null, commands.Respawn),
                Command("Defeat the hero", "", null, () => { Close(); return commands.KillPlayer(); }),
                new OptionList.Header("WORLD"),
                Command("Travel", "", () => ">", () => { ShowTravel(); return true; }),
                Command("Defeat nearby enemies", "Within 15 units. Rewards and milestones apply.", null, () => commands.KillNearby(NearbyRadius)),
                Command("Reset enemies", "Back to their posts; fallen bosses rise again.", null, commands.ResetEnemies),
                Value("Game speed", "Hold an arrow to run, or click the number and type.", () => SimulationPause.UnpausedTimeScale, commands.SetGameSpeed, .05f, 5f),
                Toggle("Show collision", "Red solid, cyan bodies, yellow triggers, white what you're touching.", () => commands.ShowCollision, commands.SetShowCollision),
                new OptionList.Choice("Swing cues", "The new smear, or the old reach lines to compare.", new[] { "Smear", "Lines" },
                    () => RoadOfTheOldKing.Weapons.SwingSmear.ShowLines ? 1 : 0, i => Run(() => { RoadOfTheOldKing.Weapons.SwingSmear.ShowLines = i == 1; return true; })),
                new OptionList.Header("ITEMS"),
                Owned("Axe", () => session != null && session.Progress.hasAxe, commands.GiveAxe),
                Owned("Recall", () => session != null && session.Progress.recallUnlocked, commands.UnlockRecall),
            };
            foreach (WorldTool tool in Enum.GetValues(typeof(WorldTool)))
            {
                if (tool == WorldTool.None) continue;
                var item = tool;
                rows.Add(Owned(WorldToolNames.Display(tool), () => session != null && session.Progress.OwnsTool(item), () => commands.GiveTool(item)));
            }
            rows.Add(Command("Bronze Coins", "", () => "+100", () => commands.GiveCoins(100)));
            rows.Add(Command("Sun Shards", "", () => "+5", () => commands.GiveShards(5)));
            rows.Add(Command("Heart", "Three heart fragments.", () => "+1", () => commands.GiveHeartFragments(3)));
            rows.Add(Command("Clear overrides", "Everything above back to normal.", null, commands.ResetOverrides));
            Show(rows, select);
        }

        private void ShowTravel()
        {
            mainSelection = Math.Max(0, list.SelectedIndex);
            onTravel = true;
            heading.text = "TRAVEL";
            var rows = new List<OptionList.Row>();
            string scene = null, active = SceneManager.GetActiveScene().path;
            foreach (var entry in commands.GetDestinations())
            {
                if (entry.scenePath != scene)
                {
                    scene = entry.scenePath;
                    string name = Path.GetFileNameWithoutExtension(scene).ToUpperInvariant();
                    rows.Add(new OptionList.Header(scene == active ? name + " (HERE)" : name));
                }
                var destination = entry;
                rows.Add(Command(entry.label, entry.bonfire ? "Bonfire. No rest; the checkpoint stays." : "",
                    null, () => commands.TravelTo(destination) && CloseAfter()));
            }
            if (rows.Count == 0) rows.Add(new OptionList.Header("NO DESTINATIONS"));
            Show(rows, 0);
        }

        private bool CloseAfter() { Close(); return true; }

        // The list builds its rows in one container; they then move into columns, a section to a column while it fits.
        // The list keeps its order, so up and down read down a column and on into the next.
        private void Show(List<OptionList.Row> rows, int select)
        {
            list.Show(rows, select);
            columnList.Clear();
            VisualElement column = null;
            int count = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i] is OptionList.Header && column != null)
                {
                    int section = 1;
                    while (i + section < rows.Count && !(rows[i + section] is OptionList.Header)) section++;
                    if (count + section > ColumnRows) column = null;
                }
                if (column == null)
                {
                    column = new VisualElement();
                    column.AddToClassList("dev-column");
                    columnList.Add(column);
                    count = 0;
                }
                column.Add(rows[i].Element);
                count++;
            }
            foreach (var c in columnList) columns.Add(c);
        }

        // Tab or a bumper: the first row of the next or previous column.
        private void JumpColumn(int direction)
        {
            var current = list.SelectedRow?.Element?.parent;
            int from = columnList.IndexOf(current);
            if (from < 0 || columnList.Count < 2) return;
            var target = columnList[(from + direction + columnList.Count) % columnList.Count];
            foreach (var row in list.Rows)
                if (row.Selectable && row.Element.parent == target) { list.Select(row); return; }
        }

        // ---- Rows ----

        private OptionList.Row Toggle(string label, string description, Func<bool> get, Func<bool, bool> set) =>
            new OptionList.Choice(label, description, new[] { "Off", "On" }, () => get() ? 1 : 0, i => Run(() => set(i == 1)));

        private OptionList.Row Value(string label, string description, Func<float> get, Func<float, bool> set, float min, float max) =>
            new ValueRow(label, description, get, v => Run(() => set(v)), min, max, .05f);

        // A number between the arrows: they step it (held, they run on), and clicking it, or Enter, types any value.
        private sealed class ValueRow : OptionList.Row
        {
            private readonly Func<float> get;
            private readonly Action<float> set;
            private readonly float min, max, step;
            private TextField field;

            public ValueRow(string label, string description, Func<float> get, Action<float> set, float min, float max, float step)
                : base(label, description) { this.get = get; this.set = set; this.min = min; this.max = max; this.step = step; }

            public override bool Repeats => true;

            protected override void BuildControl(VisualElement control)
            {
                control.Add(Arrow("<", -1));
                field = new TextField { isDelayed = true, userData = this };
                field.AddToClassList("dev-number");
                field.RegisterCallback<PointerDownEvent>(_ => Owner?.Select(this), TrickleDown.TrickleDown);
                field.RegisterValueChangedCallback(e =>
                {
                    string text = e.newValue.Trim().TrimEnd('x', 'X');
                    if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float typed)) Apply(typed);
                    Refresh();
                });
                control.Add(field);
                control.Add(Arrow(">", 1));
                Refresh();
            }

            public override void Adjust(int direction) => Apply(Mathf.Round(get() / step + direction) * step);
            public override void Submit() { field?.Focus(); field?.SelectAll(); }
            public override void Refresh()
            {
                if (field != null && field.focusController?.focusedElement != field) field.SetValueWithoutNotify(Text(get()));
            }

            // Escape while typing: show the value that's still in force.
            public static void Cancel(TextField typing)
            {
                if (typing.userData is ValueRow row) typing.SetValueWithoutNotify(Text(row.get()));
            }

            private void Apply(float value) { set(Mathf.Clamp(value, min, max)); Changed(); }
            private static string Text(float value) => value.ToString("0.##", CultureInfo.InvariantCulture) + "x";
        }

        private OptionList.Row Command(string label, string description, Func<string> value, Func<bool> run) =>
            new CommandRow(label, description, value, () => Run(run), null);

        // Items: Give until it's held, then Owned (set aside, like a locked row).
        private OptionList.Row Owned(string label, Func<bool> owned, Func<bool> give) =>
            new CommandRow(label, "", () => owned() ? "Owned" : "Give", () => { if (!owned()) Run(give); }, owned);

        private void Run(Func<bool> command)
        {
            command();
            if (IsOpen) list.RefreshAll();
            Refresh();
        }

        // A command row in the settings layout: its name on the left, what it does or holds on the right.
        private sealed class CommandRow : OptionList.Row
        {
            private readonly Func<string> value;
            private readonly Action run;
            private readonly Func<bool> done;
            private Label text;

            public CommandRow(string label, string description, Func<string> value, Action run, Func<bool> done) : base(label, description)
            { this.value = value; this.run = run; this.done = done; }

            protected override void BuildControl(VisualElement control)
            {
                text = new Label { pickingMode = PickingMode.Ignore };
                text.AddToClassList("dev-value");
                control.Add(text);
                control.parent?.RegisterCallback<ClickEvent>(_ => { Owner?.Select(this); Submit(); });
                Refresh();
            }

            public override void Submit() => run?.Invoke();
            public override void Refresh()
            {
                if (text != null) text.text = value != null ? value() : "";
                Element?.EnableInClassList("locked", done != null && done());
            }
        }

        // ---- Status ----

        private void Refresh()
        {
            if (overlay == null) return;
            string flags = Flags();
            overrides.text = flags;
            overrides.style.display = !IsOpen && flags.Length > 0 && !commands.HudHidden ? DisplayStyle.Flex : DisplayStyle.None;
            if (!IsOpen) return;
            if (commands.HasPlayer)
            {
                var p = commands.Player; var pos = p.transform.position;
                status.text = $"{SceneManager.GetActiveScene().name}   {(p.IsAlive ? "HP " + p.Health.Health + "/" + p.Health.MaxHealth : "Defeated")}   {pos.x:0.0}, {pos.y:0.0}";
            }
            else status.text = SceneManager.GetActiveScene().name + "   no hero";
            result.text = commands.LastResult;
            result.EnableInClassList("error", !commands.LastSucceeded);
        }

        // Shown top right while the panel is closed, so a forgotten override is never a mystery.
        private string Flags()
        {
            var parts = new List<string>();
            if (commands.GodMode) parts.Add("GOD");
            if (commands.InfiniteStamina) parts.Add("STAMINA");
            if (commands.NoCollision) parts.Add("NO COLLISION");
            if (commands.ShowCollision) parts.Add(commands.Touching.Length > 0 ? "TOUCHING " + commands.Touching : "COLLISION");
            if (!Mathf.Approximately(commands.SpeedMultiplier, 1f)) parts.Add($"MOVE {commands.SpeedMultiplier:0.##}x");
            if (!Mathf.Approximately(SimulationPause.UnpausedTimeScale, 1f)) parts.Add($"TIME {SimulationPause.UnpausedTimeScale:0.##}x");
            return string.Join("   ", parts);
        }

#if UNITY_EDITOR
        // F6, editor only: one line into THOUGHTS, with where you were standing. It reaches the repo's own file.
        private VisualElement noteBox;
        private TextField noteField;
        private bool noteOpen;

        private void BuildNoteBox(VisualElement root)
        {
            noteBox = new VisualElement();
            noteBox.AddToClassList("kit-panel"); noteBox.AddToClassList("dev-note");
            var title = new Label("NOTE FOR THOUGHTS");
            title.AddToClassList("menu-heading");
            noteBox.Add(title);
            noteField = new TextField();
            noteBox.Add(noteField);
            root.Add(noteBox);
        }

        private void OpenNote()
        {
            noteOpen = true; unlockPending = false;
            LockPlayer();
            MenuStack.Push(this);
            pause = SimulationPause.Acquire(true);
            noteField.SetValueWithoutNotify("");
            noteBox.style.display = DisplayStyle.Flex;
            noteField.Focus();
        }

        private void CloseNote(bool save)
        {
            if (!noteOpen) return;
            noteOpen = false;
            noteBox.style.display = DisplayStyle.None;
            MenuStack.Remove(this);
            pause?.Dispose(); pause = null;
            unlockPending = true; unlockBy = Time.unscaledTime + 1f; closedFrame = Time.frameCount;
            noteBox.focusController?.focusedElement?.Blur();
            string text = noteField.value.Trim();
            if (save && text.Length > 0) HudNotifications.Post(AppendNote(text) ? "Noted." : "Couldn't write the note; see the console.", 2.5f);
        }

        // Adds to the end of the New section, keeping the file's line endings and everything already there.
        private bool AppendNote(string text)
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "DeveloperNotes", "THOUGHTS.md"));
            try
            {
                string file = File.ReadAllText(path);
                string ending = file.Contains("\r\n") ? "\r\n" : "\n";
                var lines = new List<string>(file.Replace("\r\n", "\n").Split('\n'));
                int headingLine = lines.IndexOf("## New");
                if (headingLine < 0) { Debug.LogError("THOUGHTS.md has no '## New' section."); return false; }
                int next = lines.FindIndex(headingLine + 1, l => l.StartsWith("## "));
                if (next < 0) next = lines.Count;
                int last = next - 1;
                while (last > headingLine && string.IsNullOrWhiteSpace(lines[last])) last--;
                lines.RemoveRange(last + 1, next - last - 1);
                if (last == headingLine) { lines.Insert(last + 1, ""); last++; }
                string where = SceneManager.GetActiveScene().name;
                if (commands.HasPlayer) { var p = commands.Player.transform.position; where += $" {p.x:0.#}, {p.y:0.#}"; }
                lines.Insert(last + 1, $"- {text} ({where})");
                lines.Insert(last + 2, "");
                File.WriteAllText(path, string.Join(ending, lines));
                return true;
            }
            catch (IOException e) { Debug.LogError("Couldn't write the note: " + e.Message); return false; }
        }
#else
        private bool noteOpen => false;
#endif
    }
}
#endif
