// Zeiterfassung - Oberfläche (Windows Forms, vollständig per Tastatur und Screenreader bedienbar)
//
// Aufbau und Grundsätze der Barrierefreiheit wie in Tappy / Feedy:
//  - Nur Standard-Controls (ListBox, TextBox, CheckedListBox, Label, Button, StatusStrip, Menü),
//    die NVDA, JAWS und die Windows-Sprachausgabe von Haus aus kennen.
//  - Jedes Control hat einen sprechenden AccessibleName; Beschriftungen stehen direkt vor ihrem Feld.
//  - Ein Fenster mit wenigen Ansichten (Startseite, Report, Todo-Liste); der Fokus landet nach jedem
//    Schritt verlässlich auf dem richtigen Element.
//  - Alles ist per Tastatur erreichbar; F1 nennt in jeder Ansicht die Tasten.
//  - Listen und Menüs: Pfeil rechts und Eingabe gehen vor, Pfeil links und Escape gehen zurück.
//  - Rückmeldungen stehen in der Statusleiste und werden zusätzlich angesagt - mit kurzer Verzögerung,
//    damit sie nicht von der Fokus-Ansage nach dem Schließen eines Dialogs abgebrochen werden.
//  - Auswahlen (Woche, Tag, Zielgruppe, Sprache) sind Listen statt Klapplisten: Der gewählte Wert wird
//    beim Bewegen mit den Pfeiltasten zuverlässig vorgelesen.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Zeiterfassung
{
    public interface IPage
    {
        void FocusMain();
        string HelpText { get; }
        /// <summary>Inhalt frisch aus den Dateien aufbauen.</summary>
        void Reload();
        string Title { get; }
    }

    // =====================================================================================
    // Menüs mit einheitlicher Bedienung: rechts/Eingabe = vor, links/Escape = zurück
    // =====================================================================================
    public static class MenuNav
    {
        public static ToolStripItem Selected(ToolStrip strip)
        {
            foreach (ToolStripItem item in strip.Items)
                if (item.Selected) return item;
            return null;
        }

        /// <summary>true, wenn der gewählte Eintrag kein Untermenü hat und ausgeführt werden kann.</summary>
        public static bool IsRunnableLeaf(ToolStripItem item)
        {
            if (item == null || !item.Enabled) return false;
            ToolStripMenuItem mi = item as ToolStripMenuItem;
            return mi != null && !mi.HasDropDownItems;
        }
    }

    /// <summary>Hauptmenü: Pfeil links schließt das Menü, Pfeil rechts wirkt wie die Eingabetaste.</summary>
    public sealed class NavMenu : ContextMenuStrip
    {
        protected override bool ProcessCmdKey(ref Message m, Keys keyData)
        {
            if (keyData == Keys.Left)
            {
                Close(ToolStripDropDownCloseReason.Keyboard);
                return true;
            }
            if (keyData == Keys.Right && MenuNav.IsRunnableLeaf(MenuNav.Selected(this)))
                return ProcessDialogKey(Keys.Enter);
            return base.ProcessCmdKey(ref m, keyData);
        }
    }

    /// <summary>Ein Menüpunkt: Textschlüssel, angezeigte Taste, Aktion.</summary>
    public sealed class MenuAction
    {
        public string Key;
        public string Keys;
        public Action Run;

        public MenuAction(string key, string keys, Action run) { Key = key; Keys = keys; Run = run; }
    }

    // =====================================================================================
    // Ansagen: immer erst, nachdem der Fokus zur Ruhe gekommen ist
    // =====================================================================================
    /// <summary>
    /// Sagt Rückmeldungen mit kurzer Verzögerung an. Grund: Schließt sich ein Dialog oder Menü, meldet der
    /// Screenreader gleich darauf das Element, das den Fokus erhält - eine sofortige Ansage würde davon
    /// abgebrochen und ginge verloren. Nach der Verzögerung wird sie hinter die Fokus-Ansage gereiht.
    /// Mehrere Meldungen kurz nacheinander werden zusammen angesagt.
    /// </summary>
    public static class Speech
    {
        public static Announcer Announcer;
        public const int AfterFocusMs = 450;
        public const int ShortMs = 120;
        private static readonly Timer timer = new Timer();
        private static readonly List<string> pending = new List<string>();
        private static bool hooked;
        /// <summary>Für Tests: alles, was angesagt wurde.</summary>
        public static readonly List<string> History = new List<string>();

        /// <summary>Text nach delayMs ansagen (ersetzt nichts: wartende Texte werden angehängt).</summary>
        public static void Say(string text, int delayMs)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (!hooked) { timer.Tick += delegate { Flush(); }; hooked = true; }
            if (pending.Count == 0 || pending[pending.Count - 1] != text) pending.Add(text);
            timer.Stop();
            timer.Interval = Math.Max(10, delayMs);
            timer.Start();
        }

        private static void Flush()
        {
            timer.Stop();
            if (pending.Count == 0) return;
            string text = string.Join(" ", pending.ToArray());
            pending.Clear();
            History.Add(text);
            if (Announcer != null) Announcer.Say(FocusedControl(), text);
        }

        /// <summary>Das Control mit dem Fokus im aktiven Fenster (Quelle für UI-Automation-Benachrichtigungen).</summary>
        private static Control FocusedControl()
        {
            Control c = Form.ActiveForm;
            if (c == null && Application.OpenForms.Count > 0) c = Application.OpenForms[Application.OpenForms.Count - 1];
            while (true)
            {
                ContainerControl cc = c as ContainerControl;
                if (cc == null || cc.ActiveControl == null) return c;
                c = cc.ActiveControl;
            }
        }
    }

    // =====================================================================================
    // Startseite: die Funktionen als Liste
    // =====================================================================================
    public sealed class HomePage : UserControl, IPage
    {
        private readonly MainForm main;
        public readonly ListBox List = new ListBox();
        private List<MenuAction> actions = new List<MenuAction>();

        public HomePage(MainForm main)
        {
            this.main = main;
            Dock = DockStyle.Fill;
            List.Dock = DockStyle.Fill;
            List.IntegralHeight = false;
            List.Font = new Font(SystemFonts.MessageBoxFont.FontFamily, 12f);
            List.TabIndex = 0;
            List.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (HandleKey(e.KeyData)) { e.Handled = true; e.SuppressKeyPress = true; }
            };
            List.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Right) return;
                int i = List.IndexFromPoint(e.Location);
                if (i >= 0) Ui.Select(List, i);
            };
            List.MouseUp += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Right) { main.ShowMenuAt(List, e.Location); return; }
                if (e.Button != MouseButtons.Left || Control.ModifierKeys != Keys.None) return;
                int i = List.IndexFromPoint(e.Location);
                if (i >= 0 && i == List.SelectedIndex) Open();
            };
            Controls.Add(List);
        }

        public string Title { get { return L.T("cs.home.title"); } }
        public string HelpText { get { return L.T("cs.help.home"); } }
        public void FocusMain() { List.Focus(); }

        public void SetActions(List<MenuAction> list) { actions = list; Reload(); }

        public void Reload()
        {
            string[] rows = new string[actions.Count];
            for (int i = 0; i < actions.Count; i++) rows[i] = L.T(actions[i].Key);
            List.AccessibleName = L.T("cs.home.title");
            List.AccessibleDescription = L.T("cs.home.desc");
            Ui.SetItems(List, rows, List.SelectedIndex < 0 ? 0 : List.SelectedIndex);
        }

        public void Open()
        {
            int i = List.SelectedIndex;
            if (i >= 0 && i < actions.Count) actions[i].Run();
        }

        public bool HandleKey(Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Enter:
                case Keys.Right: Open(); return true;
                case Keys.Left: main.ShowMenu(); return true;
                case Keys.Escape: main.Back(); return true;
                case Keys.Apps:
                case Keys.Shift | Keys.F10: main.ShowMenuAt(List, MainForm.MenuPointAtSelection(List)); return true;
            }
            return main.HandleGlobalKey(keyData);
        }
    }

    // =====================================================================================
    // Textansicht für Task-Report und Todo-Report (nur lesen)
    // =====================================================================================
    public sealed class TextPage : UserControl, IPage
    {
        private readonly MainForm main;
        public readonly TextBox Box = new TextBox();
        private Func<string> getText;
        private Func<string> getTitle;
        private string helpKey = "cs.help.report";

        public TextPage(MainForm main)
        {
            this.main = main;
            Dock = DockStyle.Fill;
            Box.Dock = DockStyle.Fill;
            Box.Multiline = true;
            Box.ReadOnly = true;
            Box.WordWrap = false;
            Box.ScrollBars = ScrollBars.Both;
            Box.Font = new Font(FontFamily.GenericMonospace, 11f);
            Box.TabIndex = 0;
            Box.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (HandleKey(e.KeyData)) { e.Handled = true; e.SuppressKeyPress = true; }
            };
            Controls.Add(Box);
        }

        public string Title { get { return getTitle != null ? getTitle() : ""; } }
        public string HelpText { get { return L.T(helpKey); } }
        public void FocusMain() { Box.Focus(); }

        public void Open(Func<string> title, Func<string> text, string help)
        {
            getTitle = title;
            getText = text;
            helpKey = help;
            Reload();
            Box.SelectionStart = 0;
            Box.SelectionLength = 0;
        }

        public void Reload()
        {
            if (getText == null) return;
            string text = getText();
            if (Box.Text != text) Box.Text = text;
            Box.AccessibleName = Title;
            main.UpdateTitle();
        }

        public bool HandleKey(Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Escape: main.Back(); return true;
                case Keys.Left:
                    // Pfeil links geht nur am Textanfang zurück - sonst bewegt er wie gewohnt die Schreibmarke.
                    if (Box.SelectionStart == 0 && Box.SelectionLength == 0) { main.Back(); return true; }
                    return false;
                case Keys.F5: main.RefreshCurrent(true); return true;
                case Keys.Control | Keys.A: Box.SelectAll(); return true;
            }
            return main.HandleGlobalKey(keyData);
        }
    }

    // =====================================================================================
    // Offene Todos einer Zielgruppe
    // =====================================================================================
    public sealed class TodoPage : UserControl, IPage
    {
        private readonly MainForm main;
        public readonly ListBox List = new ListBox();
        private readonly List<string> ids = new List<string>();
        public string Scope = "Woche";

        public TodoPage(MainForm main)
        {
            this.main = main;
            Dock = DockStyle.Fill;
            List.Dock = DockStyle.Fill;
            List.IntegralHeight = false;
            List.HorizontalScrollbar = true;
            List.Font = new Font(SystemFonts.MessageBoxFont.FontFamily, 12f);
            List.TabIndex = 0;
            List.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (HandleKey(e.KeyData)) { e.Handled = true; e.SuppressKeyPress = true; }
            };
            List.DoubleClick += delegate { Open(); };
            Controls.Add(List);
        }

        public string Title { get { return L.T("todos.title", L.Scope(Scope)); } }
        public string HelpText { get { return L.T("cs.help.todos"); } }
        public void FocusMain() { List.Focus(); }

        public string SelectedId
        {
            get { int i = List.SelectedIndex; return i >= 0 && i < ids.Count ? ids[i] : null; }
        }

        public void Reload()
        {
            string keep = SelectedId;
            int index = List.SelectedIndex;
            ids.Clear();
            List<string> rows = new List<string>();
            try
            {
                foreach (Todo t in Store.OpenTodos(main.Store.LoadTodos(), Scope))
                {
                    rows.Add(t.Category + " -> " + t.Subcategory + " | " + t.Task + " | " + Ui.OneLine(t.FirstLine)
                        + " (" + (t.Created.HasValue ? Dates.Ymd(t.Created.Value) : "") + ")");
                    ids.Add(t.Id);
                }
                if (rows.Count == 0) { rows.Add(L.T("todos.none", L.Scope(Scope))); ids.Add(null); }
            }
            catch (LoadException)
            {
                rows.Clear(); ids.Clear();
                rows.Add(L.T("todos.loadError")); ids.Add(null);
            }
            int sel = keep != null ? ids.IndexOf(keep) : -1;
            if (sel < 0) sel = index < 0 ? 0 : index;
            List.AccessibleName = Title;
            List.AccessibleDescription = L.T("cs.todos.desc");
            Ui.SetItems(List, rows.ToArray(), sel);
            main.UpdateTitle();
        }

        public void Open()
        {
            string id = SelectedId;
            if (id != null) main.OpenTodoDetail(id);
        }

        public bool HandleKey(Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Enter:
                case Keys.Right: Open(); return true;
                case Keys.Left:
                case Keys.Escape: main.Back(); return true;
                case Keys.F5: main.RefreshCurrent(true); return true;
                case Keys.Insert: main.AddTodo(); return true;
                case Keys.Apps:
                case Keys.Shift | Keys.F10: main.ShowMenuAt(List, MainForm.MenuPointAtSelection(List)); return true;
            }
            return main.HandleGlobalKey(keyData);
        }
    }

    // =====================================================================================
    // Dialoge
    // =====================================================================================
    public static class DialogParts
    {
        public static void Prepare(Form f, string title, bool topMost)
        {
            f.Text = title;
            f.StartPosition = FormStartPosition.CenterScreen;
            f.TopMost = topMost;
            f.FormBorderStyle = FormBorderStyle.FixedDialog;
            f.MaximizeBox = false;
            f.MinimizeBox = false;
            f.ShowInTaskbar = false;
            f.AutoScaleMode = AutoScaleMode.Font;
            f.Font = SystemFonts.MessageBoxFont;
            f.ClientSize = new Size(560, 10);
            f.AutoSize = true;
            f.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        }

        public static TableLayoutPanel Table()
        {
            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Fill;
            t.AutoSize = true;
            t.ColumnCount = 1;
            t.Padding = new Padding(12);
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 540f));
            return t;
        }

        public static string PlainName(string label) { return label.Replace("&", "").Trim().TrimEnd(':', '…').Trim(); }

        public static Label AddLabel(TableLayoutPanel t, string label, ref int tab)
        {
            Label l = new Label();
            l.Text = label;
            l.AutoSize = true;
            l.MaximumSize = new Size(540, 0);
            l.Margin = new Padding(0, 8, 0, 2);
            l.TabIndex = tab++;
            t.Controls.Add(l);
            return l;
        }

        public static void AddField(TableLayoutPanel t, string label, TextBox box, string value, int maxLength, ref int tab)
        {
            AddLabel(t, label, ref tab);
            box.MaxLength = maxLength;
            box.Text = value ?? "";
            box.Dock = DockStyle.Fill;
            box.TabIndex = tab++;
            box.AccessibleName = PlainName(label);
            t.Controls.Add(box);
        }

        /// <summary>
        /// Auswahl als kleine Liste. Bewusst keine Klappliste (ComboBox): Bei einer zugeklappten Klappliste
        /// sagen Screenreader den mit den Pfeiltasten gewählten Wert nicht zuverlässig an - bei einer Liste immer.
        /// </summary>
        public static void AddChoice(TableLayoutPanel t, string label, ListBox list, IList<string> items, int selected, int rows, ref int tab)
        {
            AddLabel(t, label, ref tab);
            list.SelectionMode = SelectionMode.One;
            list.IntegralHeight = false;
            list.Font = SystemFonts.MessageBoxFont;
            list.Dock = DockStyle.Fill;
            list.TabIndex = tab++;
            list.AccessibleName = PlainName(label);
            list.AccessibleDescription = L.T("cs.choice.desc");
            SetChoices(list, items, selected);
            int rowHeight = Math.Max(list.ItemHeight, list.Font.Height + 2);
            list.Height = rowHeight * Math.Max(1, Math.Min(rows, Math.Max(1, items.Count))) + 8;
            t.Controls.Add(list);
        }

        public static void SetChoices(ListBox list, IList<string> items, int selected)
        {
            list.BeginUpdate();
            list.Items.Clear();
            foreach (string s in items) list.Items.Add(s);
            list.EndUpdate();
            if (list.Items.Count == 0) return;
            int i = Math.Max(0, Math.Min(selected, list.Items.Count - 1));
            list.SelectedIndex = i;
            try { list.TopIndex = Math.Max(0, i - Math.Max(0, list.Height / Math.Max(1, list.ItemHeight) - 1)); } catch (Exception) { }
        }

        public static Button MakeButton(string text, EventHandler click)
        {
            Button b = new Button();
            b.Text = text;
            b.AutoSize = true;
            b.AccessibleName = PlainName(text);
            if (click != null) b.Click += click;
            return b;
        }

        /// <summary>OK und Abbrechen. acceptEnter = false: die Eingabetaste löst OK nicht aus (mehrzeilige Felder).</summary>
        public static void AddButtons(Form f, TableLayoutPanel t, string okText, EventHandler onOk, bool acceptEnter, ref int tab)
        {
            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.FlowDirection = FlowDirection.RightToLeft;
            buttons.AutoSize = true;
            buttons.Dock = DockStyle.Fill;
            buttons.Margin = new Padding(0, 12, 0, 0);
            buttons.TabIndex = tab++;
            Button cancel = MakeButton(L.T("btn.cancel"), null);
            cancel.DialogResult = DialogResult.Cancel;
            Button ok = MakeButton(okText, onOk);
            ok.TabIndex = 0;
            cancel.TabIndex = 1;
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);
            t.Controls.Add(buttons);
            if (acceptEnter) f.AcceptButton = ok;
            f.CancelButton = cancel;
        }
    }

    /// <summary>Auswahl aus einer Liste: Eingabe oder Pfeil rechts wählt, Escape oder Pfeil links geht zurück.</summary>
    public sealed class SelectDialog : Form
    {
        public readonly ListBox List = new ListBox();
        public int ResultIndex = -1;

        public SelectDialog(string title, IList<string> items, int preselect, bool topMost)
        {
            Text = title;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = topMost;
            ShowInTaskbar = false;
            MinimizeBox = false;
            MaximizeBox = false;
            Font = SystemFonts.MessageBoxFont;
            ClientSize = new Size(560, 380);
            MinimumSize = new Size(320, 200);
            List.Dock = DockStyle.Fill;
            List.IntegralHeight = false;
            List.HorizontalScrollbar = true;
            List.Font = new Font(SystemFonts.MessageBoxFont.FontFamily, 12f);
            List.AccessibleName = title;
            List.AccessibleDescription = L.T("cs.select.desc");
            foreach (string s in items) List.Items.Add(s ?? "");
            List.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyData == Keys.Enter || e.KeyData == Keys.Right) { Accept(); e.Handled = true; e.SuppressKeyPress = true; }
                else if (e.KeyData == Keys.Escape || e.KeyData == Keys.Left) { DialogResult = DialogResult.Cancel; e.Handled = true; e.SuppressKeyPress = true; }
            };
            List.DoubleClick += delegate { Accept(); };
            Controls.Add(List);
            Shown += delegate { Activate(); List.Focus(); Ui.Select(List, preselect); };
        }

        private void Accept()
        {
            if (List.SelectedIndex < 0) return;
            ResultIndex = List.SelectedIndex;
            DialogResult = DialogResult.OK;
        }
    }

    /// <summary>Einzeilige Eingabe.</summary>
    public sealed class InputDialog : Form
    {
        public readonly TextBox Box = new TextBox();

        public InputDialog(string title, string label, string initial, bool topMost)
        {
            DialogParts.Prepare(this, title, topMost);
            TableLayoutPanel t = DialogParts.Table();
            int tab = 0;
            DialogParts.AddField(t, label, Box, initial, 500, ref tab);
            DialogParts.AddButtons(this, t, L.T("btn.ok"), delegate { DialogResult = DialogResult.OK; }, true, ref tab);
            Controls.Add(t);
            // Pfeil links geht nur zurück, solange nichts eingegeben ist.
            Box.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyData == Keys.Left && Box.TextLength == 0) { DialogResult = DialogResult.Cancel; e.Handled = true; e.SuppressKeyPress = true; }
            };
            Shown += delegate { Activate(); Box.Focus(); Box.SelectAll(); };
        }
    }

    /// <summary>Mehrzeilige Eingabe. Tabulator verlässt das Feld, Strg+Eingabe speichert.</summary>
    public sealed class TextAreaDialog : Form
    {
        public readonly TextBox Box = new TextBox();

        public TextAreaDialog(string title, string label, string initial, bool topMost)
        {
            DialogParts.Prepare(this, title, topMost);
            TableLayoutPanel t = DialogParts.Table();
            int tab = 0;
            Box.Multiline = true;
            Box.AcceptsReturn = true;
            Box.AcceptsTab = false;
            Box.ScrollBars = ScrollBars.Vertical;
            Box.Height = 240;
            DialogParts.AddField(t, label, Box, initial, 20000, ref tab);
            Box.AccessibleDescription = L.T("cs.textarea.desc");
            DialogParts.AddButtons(this, t, L.T("btn.ok"), delegate { DialogResult = DialogResult.OK; }, false, ref tab);
            Controls.Add(t);
            Shown += delegate { Activate(); Box.Focus(); Box.SelectionStart = Box.TextLength; };
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.Enter)) { DialogResult = DialogResult.OK; return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    public sealed class EntryResult
    {
        public int Minutes;
        public DateTime Date;
        public Dictionary<string, string> Extras = new Dictionary<string, string>(StringComparer.Ordinal);
    }

    /// <summary>
    /// Dauer eintragen: Der Fokus steht auf den Minuten; mit Tabulator folgen Woche, Tag, ggf. Uhrzeit und
    /// eigene Felder (Vorgabe: jetzt). Eingabe speichert, Escape bricht ab.
    /// </summary>
    public sealed class EntryDialog : Form
    {
        private readonly TextBox minutes = new TextBox();
        private readonly ListBox week = new ListBox();
        private readonly ListBox day = new ListBox();
        private readonly TextBox time;
        private readonly List<KeyValuePair<string, TextBox>> custom = new List<KeyValuePair<string, TextBox>>();
        private readonly List<DateTime> weeks = new List<DateTime>();
        private readonly DateTime now = DateTime.Now;
        public EntryResult Result;

        public EntryDialog(string taskLabel, List<ColumnDef> activeColumns, bool topMost)
        {
            DialogParts.Prepare(this, L.T("entry.title", taskLabel), topMost);
            bool needTime = false;
            List<string> customFields = new List<string>();
            foreach (ColumnDef c in activeColumns)
            {
                if (c.Field == "StartTime" || c.Field == "EndTime") needTime = true;
                if (c.IsCustom) customFields.Add(c.Field);
            }
            // Wochen wie die Tage aufsteigend: nach unten wird es später; die aktuelle Woche steht ganz unten.
            DateTime cur = Dates.WeekMonday(now);
            List<string> weekLabels = new List<string>();
            for (int i = Store.EntryWeeksBack; i >= 0; i--)
            {
                weeks.Add(cur.AddDays(-7 * i));
                weekLabels.Add(Dates.WeekLabel(weeks[weeks.Count - 1]));
            }
            TableLayoutPanel t = DialogParts.Table();
            int tab = 0;
            DialogParts.AddField(t, L.T("entry.minutes"), minutes, "", 6, ref tab);
            DialogParts.AddChoice(t, L.T("entry.week"), week, weekLabels, weekLabels.Count - 1, 4, ref tab);
            DialogParts.AddChoice(t, L.T("entry.day"), day, DayLabels(), ((int)now.DayOfWeek + 6) % 7, 7, ref tab);
            week.SelectedIndexChanged += delegate { DialogParts.SetChoices(day, DayLabels(), Math.Max(0, day.SelectedIndex)); };
            if (needTime)
            {
                time = new TextBox();
                DialogParts.AddField(t, L.T("entry.time"), time, now.ToString("HH:mm", CultureInfo.InvariantCulture), 5, ref tab);
            }
            foreach (string f in customFields)
            {
                TextBox b = new TextBox();
                DialogParts.AddField(t, Columns.CustomName(f) + ":", b, "", 500, ref tab);
                custom.Add(new KeyValuePair<string, TextBox>(f, b));
            }
            DialogParts.AddButtons(this, t, L.T("btn.ok"), delegate { TrySave(); }, true, ref tab);
            Controls.Add(t);
            Shown += delegate { Activate(); minutes.Focus(); };
        }

        private List<string> DayLabels()
        {
            DateTime mon = weeks[Math.Max(0, Math.Min(week.SelectedIndex < 0 ? weeks.Count - 1 : week.SelectedIndex, weeks.Count - 1))];
            string[] names = L.Weekdays;
            List<string> labels = new List<string>();
            for (int i = 0; i < 7; i++) labels.Add(names[i] + ", " + Dates.Ymd(mon.AddDays(i)));
            return labels;
        }

        private void TrySave()
        {
            int mins;
            if (!int.TryParse(minutes.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out mins) || mins <= 0)
            {
                Ui.Message(this, L.T("msg.invalidMinutes"), L.T("msg.hint"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                minutes.Focus();
                minutes.SelectAll();
                return;
            }
            EntryResult r = new EntryResult();
            string clock = null;
            if (time != null)
            {
                clock = Dates.ParseClock(time.Text);
                if (clock == null)
                {
                    Ui.Message(this, L.T("msg.invalidTime"), L.T("msg.hint"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    time.Focus();
                    time.SelectAll();
                    return;
                }
                r.Extras["StartTime"] = clock;
            }
            foreach (KeyValuePair<string, TextBox> kv in custom) r.Extras[kv.Key] = kv.Value.Text.Trim();
            DateTime d = weeks[Math.Max(0, week.SelectedIndex)].AddDays(Math.Max(0, day.SelectedIndex));
            if (clock == null) clock = now.ToString("HH:mm", CultureInfo.InvariantCulture);
            string[] p = clock.Split(':');
            r.Minutes = mins;
            r.Date = d.AddHours(int.Parse(p[0], CultureInfo.InvariantCulture)).AddMinutes(int.Parse(p[1], CultureInfo.InvariantCulture));
            Result = r;
            DialogResult = DialogResult.OK;
        }
    }

    /// <summary>Ein Todo ansehen, Beschreibung ändern, in eine andere Zielgruppe verschieben oder als erledigt verbuchen.</summary>
    public sealed class TodoDetailDialog : Form
    {
        private readonly MainForm main;
        private readonly string todoId;
        private readonly TextBox info = new TextBox();
        private readonly TextBox desc = new TextBox();
        private readonly ListBox scope = new ListBox();
        private string origDescription;
        private string currentScope;
        private readonly Todo todo;
        /// <summary>Rückmeldung für die Statusleiste nach dem Schließen.</summary>
        public string StatusMessage;

        public TodoDetailDialog(MainForm main, Todo todo, bool topMost)
        {
            this.main = main;
            this.todo = todo;
            todoId = todo.Id;
            origDescription = todo.Description ?? "";
            currentScope = todo.Scope;
            DialogParts.Prepare(this, L.T("detail.title", todo.Task), topMost);
            TableLayoutPanel t = DialogParts.Table();
            int tab = 0;
            info.Multiline = true;
            info.ReadOnly = true;
            info.Height = 84;
            DialogParts.AddField(t, L.T("cs.detail.infoLabel"), info, "", 4000, ref tab);
            SetInfo();
            desc.Multiline = true;
            desc.AcceptsReturn = true;
            desc.AcceptsTab = false;
            desc.ScrollBars = ScrollBars.Vertical;
            desc.Height = 200;
            DialogParts.AddField(t, L.T("cs.detail.descLabel"), desc, origDescription.Replace("\r\n", "\n").Replace("\n", "\r\n"), 20000, ref tab);
            desc.AccessibleDescription = L.T("cs.textarea.desc2");
            List<string> scopes = new List<string>();
            foreach (string s in Store.Scopes) scopes.Add(L.Scope(s));
            DialogParts.AddChoice(t, L.T("cs.detail.scopeLabel"), scope, scopes, Math.Max(0, Array.IndexOf(Store.Scopes, todo.Scope)), 4, ref tab);

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.FlowDirection = FlowDirection.LeftToRight;
            buttons.AutoSize = true;
            buttons.Dock = DockStyle.Fill;
            buttons.Margin = new Padding(0, 12, 0, 0);
            buttons.TabIndex = tab++;
            Button move = DialogParts.MakeButton(L.T("detail.move"), delegate { MoveScope(); });
            Button done = DialogParts.MakeButton(L.T("detail.done"), delegate { Done(); });
            Button close = DialogParts.MakeButton(L.T("detail.close"), delegate { SaveDescriptionIfChanged(); DialogResult = DialogResult.Cancel; });
            move.TabIndex = 0; done.TabIndex = 1; close.TabIndex = 2;
            buttons.Controls.Add(move);
            buttons.Controls.Add(done);
            buttons.Controls.Add(close);
            t.Controls.Add(buttons);
            Controls.Add(t);
            Shown += delegate { Activate(); desc.Focus(); desc.SelectionStart = desc.TextLength; };
        }

        private string DescText { get { return desc.Text.Replace("\r\n", "\n"); } }

        private void SetInfo()
        {
            info.Text = L.T("detail.info", L.Scope(currentScope), todo.Category, todo.Subcategory, todo.Task,
                todo.Created.HasValue ? todo.Created.Value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : "").Replace("\r\n", "\n").Replace("\n", "\r\n");
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                SaveDescriptionIfChanged();
                DialogResult = DialogResult.Cancel;
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private bool Guarded(Action a)
        {
            try { a(); return true; }
            catch (LoadException ex) { Ui.Message(this, L.T("msg.loadError", ex.FilePath), L.T("msg.error"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
            catch (SaveException ex) { Ui.Message(this, L.T("msg.saveError", ex.FilePath), L.T("msg.error"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
            return false;
        }

        /// <summary>Die Beschreibung wird nur gespeichert, wenn sie hier geändert wurde.</summary>
        private void SaveDescriptionIfChanged()
        {
            string text = DescText;
            if (text == origDescription.Replace("\r\n", "\n")) return;
            Guarded(delegate
            {
                if (main.Store.UpdateTodo(todoId, delegate(Todo x) { x.Description = text; })) origDescription = text;
            });
        }

        private void MoveScope()
        {
            string newScope = Store.Scopes[Math.Max(0, scope.SelectedIndex)];
            if (newScope == currentScope) return;
            string text = DescText;
            Guarded(delegate
            {
                if (main.Store.UpdateTodo(todoId, delegate(Todo x) { x.Scope = newScope; x.Description = text; }))
                {
                    currentScope = newScope;
                    origDescription = text;
                    SetInfo();
                    main.SetStatus(L.T("detail.moved", L.Scope(newScope)), true);
                }
                else Ui.Message(this, L.T("detail.gone"), L.T("msg.hint"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            });
        }

        private void Done()
        {
            Guarded(delegate
            {
                // aktuellen Stand prüfen: evtl. schon auf einem anderen Computer erledigt
                Todo cur = Store.Find(main.Store.LoadTodos(), todoId);
                if (cur == null) { Ui.Message(this, L.T("detail.gone"), L.T("msg.hint"), MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                if (cur.Done) { Ui.Message(this, L.T("detail.alreadyDone"), L.T("msg.info"), MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                EntryResult e;
                using (EntryDialog d = new EntryDialog(todo.Task, main.Store.LoadColumnsAll().ActiveWorklog(), TopMost))
                {
                    if (d.ShowDialog(this) != DialogResult.OK || d.Result == null) return;
                    e = d.Result;
                }
                main.Store.WriteTaskEntry(e.Date, todo.Category, todo.Subcategory, todo.Task, e.Minutes, e.Extras);
                string text = DescText;
                main.Store.UpdateTodo(todoId, delegate(Todo x)
                {
                    x.Description = text;
                    x.Done = true;
                    x.DoneMinutes = e.Minutes;
                    x.DoneDate = DateTime.Now;
                });
                StatusMessage = L.T("detail.booked");
                DialogResult = DialogResult.OK;
            });
        }
    }

    /// <summary>Spalten der Worklog-CSV: an- und abwählen, Reihenfolge, Überschrift, eigene Felder.</summary>
    public sealed class WorklogColumnsDialog : Form
    {
        private readonly CheckedListBox list = new CheckedListBox();
        private readonly List<ColumnDef> cols = new List<ColumnDef>();
        private bool refreshing;
        public List<ColumnDef> Result;

        public WorklogColumnsDialog(List<ColumnDef> all, bool topMost)
        {
            foreach (ColumnDef c in all) cols.Add(c.Clone());
            DialogParts.Prepare(this, L.T("columns.titleWorklog"), topMost);
            TableLayoutPanel t = DialogParts.Table();
            int tab = 0;
            DialogParts.AddLabel(t, L.T("cs.columns.listLabel"), ref tab);
            list.Height = 250;
            list.Dock = DockStyle.Fill;
            list.CheckOnClick = false;
            list.IntegralHeight = false;
            list.TabIndex = tab++;
            list.AccessibleName = DialogParts.PlainName(L.T("cs.columns.listLabel"));
            list.AccessibleDescription = L.T("cs.columns.listDesc");
            list.ItemCheck += delegate(object s, ItemCheckEventArgs e)
            {
                if (refreshing || e.Index < 0 || e.Index >= cols.Count) return;
                // Keine eigene Ansage: Screenreader melden "aktiviert"/"deaktiviert" bei Kontrollkästchen selbst.
                cols[e.Index].Active = e.NewValue == CheckState.Checked;
            };
            list.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyData == (Keys.Alt | Keys.Up)) { MoveSelected(-1); e.Handled = true; e.SuppressKeyPress = true; }
                else if (e.KeyData == (Keys.Alt | Keys.Down)) { MoveSelected(1); e.Handled = true; e.SuppressKeyPress = true; }
                else if (e.KeyData == Keys.F2) { EditHeader(); e.Handled = true; e.SuppressKeyPress = true; }
                else if (e.KeyData == Keys.Insert) { AddCustom(); e.Handled = true; e.SuppressKeyPress = true; }
                else if (e.KeyData == Keys.Delete) { RemoveCustom(); e.Handled = true; e.SuppressKeyPress = true; }
            };
            t.Controls.Add(list);

            FlowLayoutPanel actions = new FlowLayoutPanel();
            actions.FlowDirection = FlowDirection.LeftToRight;
            actions.AutoSize = true;
            actions.Dock = DockStyle.Fill;
            actions.Margin = new Padding(0, 8, 0, 0);
            actions.TabIndex = tab++;
            int bt = 0;
            foreach (Button b in new[]
            {
                DialogParts.MakeButton(L.T("columns.up"), delegate { MoveSelected(-1); }),
                DialogParts.MakeButton(L.T("columns.down"), delegate { MoveSelected(1); }),
                DialogParts.MakeButton(L.T("columns.header"), delegate { EditHeader(); }),
                DialogParts.MakeButton(L.T("columns.addCustom"), delegate { AddCustom(); }),
                DialogParts.MakeButton(L.T("columns.removeCustom"), delegate { RemoveCustom(); }),
                DialogParts.MakeButton(L.T("columns.reset"), delegate { cols.Clear(); foreach (ColumnDef c in Columns.Default().Worklog) cols.Add(c); Rebuild(0); Speech.Say(L.T("cs.columns.resetDone"), Speech.ShortMs); })
            })
            {
                b.TabIndex = bt++;
                actions.Controls.Add(b);
            }
            t.Controls.Add(actions);
            Label note = DialogParts.AddLabel(t, L.T("columns.noteWorklog") + "\n" + L.T("cs.columns.keys"), ref tab);
            note.ForeColor = SystemColors.GrayText;
            DialogParts.AddButtons(this, t, L.T("btn.save"), delegate { TrySave(); }, false, ref tab);
            Controls.Add(t);
            Shown += delegate { Activate(); Rebuild(0); list.Focus(); };
        }

        private void Rebuild(int select)
        {
            refreshing = true;
            list.BeginUpdate();
            list.Items.Clear();
            foreach (ColumnDef c in cols) list.Items.Add(L.T("cs.columns.row", Columns.FieldDisplay(c.Field), c.Header), c.Active);
            list.EndUpdate();
            refreshing = false;
            if (cols.Count > 0) list.SelectedIndex = Math.Max(0, Math.Min(select, cols.Count - 1));
        }

        private void MoveSelected(int delta)
        {
            int i = list.SelectedIndex, j = i + delta;
            if (i < 0 || j < 0 || j >= cols.Count) return;
            ColumnDef c = cols[i];
            cols.RemoveAt(i);
            cols.Insert(j, c);
            Rebuild(j);
            Speech.Say(L.T("cs.columns.moved", Columns.FieldDisplay(c.Field), j + 1, cols.Count), Speech.ShortMs);
        }

        private void EditHeader()
        {
            int i = list.SelectedIndex;
            if (i < 0) return;
            using (InputDialog d = new InputDialog(Columns.FieldDisplay(cols[i].Field), L.T("columns.headerLabel"), cols[i].Header, TopMost))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string v = Store.CleanField(d.Box.Text);
                if (v.Length == 0) return;
                cols[i].Header = v;
            }
            Rebuild(i);
            list.Focus();
            Speech.Say(L.T("cs.columns.row", Columns.FieldDisplay(cols[i].Field), cols[i].Header), Speech.AfterFocusMs);
        }

        private void AddCustom()
        {
            string name;
            using (InputDialog d = new InputDialog(DialogParts.PlainName(L.T("columns.addCustom")), L.T("columns.customName"), "", TopMost))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                name = Store.CleanField(d.Box.Text).Replace(":", "");
            }
            if (name.Length == 0) return;
            foreach (ColumnDef c in cols) if (c.Field == "Custom:" + name) return;
            ColumnDef n = new ColumnDef();
            n.Field = "Custom:" + name;
            n.Header = name;
            n.Active = true;
            int pos = list.SelectedIndex >= 0 ? list.SelectedIndex + 1 : cols.Count;
            cols.Insert(pos, n);
            Rebuild(pos);
            list.Focus();
            Speech.Say(L.T("cs.columns.added", Columns.FieldDisplay(n.Field), pos + 1, cols.Count), Speech.AfterFocusMs);
        }

        private void RemoveCustom()
        {
            int i = list.SelectedIndex;
            if (i < 0) return;
            if (!cols[i].IsCustom)
            {
                Ui.Message(this, L.T("columns.onlyCustom"), L.T("msg.hint"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string removed = Columns.FieldDisplay(cols[i].Field);
            cols.RemoveAt(i);
            Rebuild(i);
            Speech.Say(L.T("cs.columns.removed", removed), Speech.ShortMs);
        }

        private void TrySave()
        {
            bool date = false, duration = false;
            foreach (ColumnDef c in cols)
            {
                if (!c.Active) continue;
                if (c.Field == "Date") date = true;
                if (c.Field == "Minutes" || c.Field == "Hours") duration = true;
            }
            if (!date || !duration)
            {
                Ui.Message(this, L.T("columns.needWorklog"), L.T("msg.hint"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                list.Focus();
                return;
            }
            Result = cols;
            DialogResult = DialogResult.OK;
        }
    }

    /// <summary>Spalten des Todo-Reports: je Zeile "* Spalte1 | Spalte2 | ...", jede Spalte mit einem Format.</summary>
    public sealed class TodoColumnsDialog : Form
    {
        private readonly ListBox list = new ListBox();
        private readonly List<ColumnDef> cols = new List<ColumnDef>();
        public List<ColumnDef> Result;

        public TodoColumnsDialog(List<ColumnDef> current, bool topMost)
        {
            foreach (ColumnDef c in current) cols.Add(c.Clone());
            DialogParts.Prepare(this, L.T("columns.titleTodo"), topMost);
            TableLayoutPanel t = DialogParts.Table();
            int tab = 0;
            DialogParts.AddLabel(t, L.T("cs.columns.listLabel"), ref tab);
            list.Height = 200;
            list.Dock = DockStyle.Fill;
            list.IntegralHeight = false;
            list.TabIndex = tab++;
            list.AccessibleName = DialogParts.PlainName(L.T("cs.columns.listLabel"));
            list.AccessibleDescription = L.T("cs.columns.todoDesc");
            list.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyData == (Keys.Alt | Keys.Up)) { MoveSelected(-1); e.Handled = true; e.SuppressKeyPress = true; }
                else if (e.KeyData == (Keys.Alt | Keys.Down)) { MoveSelected(1); e.Handled = true; e.SuppressKeyPress = true; }
                else if (e.KeyData == Keys.F2) { EditFormat(); e.Handled = true; e.SuppressKeyPress = true; }
                else if (e.KeyData == Keys.Insert) { Add(); e.Handled = true; e.SuppressKeyPress = true; }
                else if (e.KeyData == Keys.Delete) { RemoveSelected(); e.Handled = true; e.SuppressKeyPress = true; }
            };
            t.Controls.Add(list);
            FlowLayoutPanel actions = new FlowLayoutPanel();
            actions.FlowDirection = FlowDirection.LeftToRight;
            actions.AutoSize = true;
            actions.Dock = DockStyle.Fill;
            actions.Margin = new Padding(0, 8, 0, 0);
            actions.TabIndex = tab++;
            int bt = 0;
            foreach (Button b in new[]
            {
                DialogParts.MakeButton(L.T("columns.add"), delegate { Add(); }),
                DialogParts.MakeButton(L.T("columns.remove"), delegate { RemoveSelected(); }),
                DialogParts.MakeButton(L.T("columns.up"), delegate { MoveSelected(-1); }),
                DialogParts.MakeButton(L.T("columns.down"), delegate { MoveSelected(1); }),
                DialogParts.MakeButton(L.T("columns.format"), delegate { EditFormat(); }),
                DialogParts.MakeButton(L.T("columns.reset"), delegate { cols.Clear(); foreach (ColumnDef c in Columns.Default().Todo) cols.Add(c); Rebuild(0); Speech.Say(L.T("cs.columns.resetDone"), Speech.ShortMs); })
            })
            {
                b.TabIndex = bt++;
                actions.Controls.Add(b);
            }
            t.Controls.Add(actions);
            Label note = DialogParts.AddLabel(t, L.T("columns.noteTodo") + "\n" + L.T("cs.columns.keys"), ref tab);
            note.ForeColor = SystemColors.GrayText;
            DialogParts.AddButtons(this, t, L.T("btn.save"), delegate { TrySave(); }, false, ref tab);
            Controls.Add(t);
            Shown += delegate { Activate(); Rebuild(0); list.Focus(); };
        }

        private void Rebuild(int select)
        {
            string[] rows = new string[cols.Count];
            for (int i = 0; i < cols.Count; i++) rows[i] = L.T("cs.columns.todoRow", Columns.FieldDisplay(cols[i].Field), cols[i].Format);
            list.BeginUpdate();
            list.Items.Clear();
            list.Items.AddRange(rows);
            list.EndUpdate();
            if (cols.Count > 0) list.SelectedIndex = Math.Max(0, Math.Min(select, cols.Count - 1));
        }

        private void MoveSelected(int delta)
        {
            int i = list.SelectedIndex, j = i + delta;
            if (i < 0 || j < 0 || j >= cols.Count) return;
            ColumnDef c = cols[i];
            cols.RemoveAt(i);
            cols.Insert(j, c);
            Rebuild(j);
            Speech.Say(L.T("cs.columns.moved", Columns.FieldDisplay(c.Field), j + 1, cols.Count), Speech.ShortMs);
        }

        private void RemoveSelected()
        {
            int i = list.SelectedIndex;
            if (i < 0) return;
            string removed = Columns.FieldDisplay(cols[i].Field);
            cols.RemoveAt(i);
            Rebuild(i);
            Speech.Say(L.T("cs.columns.removed", removed), Speech.ShortMs);
        }

        private void EditFormat()
        {
            int i = list.SelectedIndex;
            if (i < 0) return;
            using (InputDialog d = new InputDialog(Columns.FieldDisplay(cols[i].Field), L.T("columns.formatLabel"), cols[i].Format, TopMost))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string v = d.Box.Text.Trim();
                if (v.Length == 0) return;
                cols[i].Format = v;
            }
            Rebuild(i);
            list.Focus();
            Speech.Say(L.T("cs.columns.todoRow", Columns.FieldDisplay(cols[i].Field), cols[i].Format), Speech.AfterFocusMs);
        }

        private void Add()
        {
            List<string> avail = new List<string>();
            foreach (string f in Columns.TodoFields)
            {
                bool present = false;
                foreach (ColumnDef c in cols) if (c.Field == f) present = true;
                if (!present) avail.Add(f);
            }
            List<string> labels = new List<string>();
            foreach (string f in avail) labels.Add(Columns.FieldDisplay(f));
            labels.Add(L.T("columns.custom"));
            string field;
            using (SelectDialog d = new SelectDialog(L.T("columns.selectField"), labels, 0, TopMost))
            {
                if (d.ShowDialog(this) != DialogResult.OK || d.ResultIndex < 0) return;
                if (d.ResultIndex < avail.Count) field = avail[d.ResultIndex];
                else
                {
                    using (InputDialog n = new InputDialog(L.T("columns.selectField"), L.T("columns.customName"), "", TopMost))
                    {
                        if (n.ShowDialog(this) != DialogResult.OK) return;
                        string name = Store.CleanField(n.Box.Text).Replace(":", "");
                        if (name.Length == 0) return;
                        field = "Custom:" + name;
                    }
                    foreach (ColumnDef c in cols) if (c.Field == field) return;
                }
            }
            ColumnDef nc = new ColumnDef();
            nc.Field = field;
            nc.Format = "{value}";
            int pos = list.SelectedIndex >= 0 ? list.SelectedIndex + 1 : cols.Count;
            cols.Insert(pos, nc);
            Rebuild(pos);
            list.Focus();
            Speech.Say(L.T("cs.columns.added", Columns.FieldDisplay(nc.Field), pos + 1, cols.Count), Speech.AfterFocusMs);
        }

        private void TrySave()
        {
            if (cols.Count == 0)
            {
                Ui.Message(this, L.T("columns.needOne"), L.T("msg.hint"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            Result = cols;
            DialogResult = DialogResult.OK;
        }
    }

    /// <summary>Einstellungen: Name, Export-Pfad, Sprache, Spalten.</summary>
    public sealed class SettingsDialog : Form
    {
        public readonly TextBox NameBox = new TextBox();
        public readonly TextBox PathBox = new TextBox();
        public readonly ListBox LangBox = new ListBox();

        public SettingsDialog(MainForm main, Settings s, bool topMost)
        {
            DialogParts.Prepare(this, L.T("settings.title"), topMost);
            TableLayoutPanel t = DialogParts.Table();
            int tab = 0;
            DialogParts.AddField(t, L.T("settings.user"), NameBox, s.UserName, 200, ref tab);
            DialogParts.AddField(t, L.T("settings.export"), PathBox, s.ExportPath, 1000, ref tab);
            Button browse = DialogParts.MakeButton(L.T("settings.browse"), delegate { Browse(); });
            browse.AccessibleName = L.T("settings.browseTitle");
            browse.TabIndex = tab++;
            t.Controls.Add(browse);
            List<string> langs = new List<string>();
            int sel = 0;
            for (int i = 0; i < Store.Languages.Length; i++)
            {
                langs.Add(Store.Languages[i][1]);
                if (Store.Languages[i][0] == s.Language) sel = i;
            }
            DialogParts.AddChoice(t, L.T("settings.language"), LangBox, langs, sel, 2, ref tab);
            FlowLayoutPanel colButtons = new FlowLayoutPanel();
            colButtons.FlowDirection = FlowDirection.LeftToRight;
            colButtons.AutoSize = true;
            colButtons.Dock = DockStyle.Fill;
            colButtons.Margin = new Padding(0, 12, 0, 0);
            colButtons.TabIndex = tab++;
            Button wl = DialogParts.MakeButton(L.T("settings.columnsWorklog"), delegate { main.EditWorklogColumns(this); });
            Button td = DialogParts.MakeButton(L.T("settings.columnsTodo"), delegate { main.EditTodoColumns(this); });
            wl.TabIndex = 0; td.TabIndex = 1;
            colButtons.Controls.Add(wl);
            colButtons.Controls.Add(td);
            t.Controls.Add(colButtons);
            Label note = DialogParts.AddLabel(t, L.T("settings.storedAt", main.Store.SettingsFile), ref tab);
            note.ForeColor = SystemColors.GrayText;
            DialogParts.AddButtons(this, t, L.T("btn.save"), delegate { DialogResult = DialogResult.OK; }, true, ref tab);
            Controls.Add(t);
            Shown += delegate { Activate(); NameBox.Focus(); NameBox.SelectAll(); };
        }

        public string SelectedLanguage { get { return Store.Languages[Math.Max(0, LangBox.SelectedIndex)][0]; } }

        private void Browse()
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = L.T("settings.browseTitle");
                try { if (PathBox.Text.Trim().Length > 0 && Directory.Exists(PathBox.Text.Trim())) dlg.SelectedPath = PathBox.Text.Trim(); } catch (Exception) { }
                if (dlg.ShowDialog(this) == DialogResult.OK) PathBox.Text = dlg.SelectedPath;
            }
            PathBox.Focus();
        }
    }

    // =====================================================================================
    // Hauptfenster mit Menüleiste, Startseite und Symbol im Infobereich
    // =====================================================================================
    public sealed class MainForm : Form
    {
        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        private const int WM_HOTKEY = 0x0312;
        private const int HotkeyWindow = 1;   // Strg+Alt+Z
        private const int HotkeyTask = 2;     // Strg+Alt+A

        public readonly Store Store;
        public readonly Announcer Announcer = new Announcer();
        public readonly UiSettings UiCfg;
        public readonly HomePage Home;
        public readonly TextPage TextView;
        public readonly TodoPage Todos;
        private readonly Panel host = new Panel();
        private readonly StatusStrip strip = new StatusStrip();
        private readonly ToolStripStatusLabel statusLabel = new ToolStripStatusLabel();
        private readonly NotifyIcon tray = new NotifyIcon();
        private readonly MenuStrip menuBar = new MenuStrip();
        private readonly NavMenu menu = new NavMenu();
        private readonly Timer refreshTimer = new Timer();
        private readonly List<ToolStripMenuItem> announceItems = new List<ToolStripMenuItem>();
        private ToolStripMenuItem todayItem;
        private Control current;
        private bool exiting;
        private bool hotkeyWindowOk, hotkeyTaskOk;
        private bool busy;
        private int todayMinutes;
        public string StatusText = "";

        public MainForm(Store store, UiSettings uiCfg)
        {
            Store = store;
            UiCfg = uiCfg;
            Announcer.Enabled = uiCfg.Announce;
            Speech.Announcer = Announcer;
            Text = L.T("app.title");
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(900, 540);
            MinimumSize = new Size(420, 300);
            KeyPreview = false;
            Font = SystemFonts.MessageBoxFont;
            try { Icon = SystemIcons.Application; } catch (Exception) { }

            statusLabel.Spring = true;
            statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            strip.Items.Add(statusLabel);
            strip.SizingGrip = true;
            strip.TabStop = false;

            host.Dock = DockStyle.Fill;
            Home = new HomePage(this);
            TextView = new TextPage(this);
            Todos = new TodoPage(this);
            TextView.Visible = false;
            Todos.Visible = false;
            host.Controls.Add(Home);
            host.Controls.Add(TextView);
            host.Controls.Add(Todos);
            current = Home;

            menuBar.Dock = DockStyle.Top;
            Controls.Add(host);
            Controls.Add(strip);
            Controls.Add(menuBar);
            MainMenuStrip = menuBar;
            BuildMenus();

            try { tray.Icon = SystemIcons.Application; } catch (Exception) { }
            tray.Text = L.T("app.title");
            tray.ContextMenuStrip = menu;
            tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) OpenWindow(); };

            refreshTimer.Interval = 60000;   // auch Buchungen anderer Computer erfassen
            refreshTimer.Tick += delegate { UpdateToday(); };
            Activated += delegate { UpdateToday(); };
        }

        /// <summary>Symbol im Infobereich anzeigen, Tastenkürzel registrieren, Fenster zeigen.</summary>
        public void StartBackground(bool showWindow)
        {
            IntPtr h = Handle;   // Fensterhandle erzeugen (registriert die Tastenkürzel)
            if (h == IntPtr.Zero) return;
            try { tray.Visible = true; } catch (Exception ex) { Log.Error("Infobereich: " + ex.Message); }
            refreshTimer.Start();
            UpdateToday();
            string start = L.T("cs.status.ready", TodayText());
            if (Environment.OSVersion.Platform == PlatformID.Win32NT && (!hotkeyWindowOk || !hotkeyTaskOk))
                start += " " + L.T("cs.status.hotkeyTaken");
            SetStatus(start, false);
            if (showWindow) OpenWindow();
        }

        public Control CurrentPage { get { return current; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { hotkeyWindowOk = RegisterHotKey(Handle, HotkeyWindow, 3, 0x5A); } catch (Exception) { hotkeyWindowOk = false; }
            try { hotkeyTaskOk = RegisterHotKey(Handle, HotkeyTask, 3, 0x41); } catch (Exception) { hotkeyTaskOk = false; }
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            try { if (hotkeyWindowOk) UnregisterHotKey(Handle, HotkeyWindow); } catch (Exception) { }
            try { if (hotkeyTaskOk) UnregisterHotKey(Handle, HotkeyTask); } catch (Exception) { }
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY)
            {
                int id = (int)m.WParam;
                if (id == HotkeyWindow)
                {
                    if (busy) return;   // ein Dialog ist offen
                    if (Visible && ContainsFocus) HideWindow(); else OpenWindow();
                    return;
                }
                if (id == HotkeyTask) { AddTask(); return; }
            }
            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideWindow();
            }
            base.OnFormClosing(e);
        }

        // ---------------------------------------------------------------- Menüs

        private List<MenuAction> MainActions()
        {
            List<MenuAction> a = new List<MenuAction>();
            a.Add(new MenuAction("menu.addTask", L.T("cs.key.addTask"), AddTask));
            a.Add(new MenuAction("menu.remTask", null, RemoveTask));
            a.Add(new MenuAction("menu.report", L.T("cs.key.report"), TaskReport));
            a.Add(null);
            a.Add(new MenuAction("menu.addCat", null, AddCategory));
            a.Add(new MenuAction("menu.remCat", null, RemoveCategory));
            a.Add(null);
            a.Add(new MenuAction("menu.addTodo", L.T("cs.key.addTodo"), AddTodo));
            a.Add(new MenuAction("menu.todos", L.T("cs.key.todos"), ShowTodos));
            a.Add(new MenuAction("menu.todoReport", null, TodoReport));
            a.Add(null);
            a.Add(new MenuAction("menu.export", L.T("cs.key.export"), ExportReports));
            a.Add(new MenuAction("menu.settings", null, ShowSettings));
            return a;
        }

        private static ToolStripMenuItem Item(ToolStripItemCollection target, string text, string keys, EventHandler handler)
        {
            ToolStripMenuItem item = new ToolStripMenuItem(text);
            item.Click += handler;
            // Die Taste steht rechts im Eintrag und wird auch vom Screenreader vorgelesen.
            if (!string.IsNullOrEmpty(keys)) item.ShortcutKeyDisplayString = keys;
            target.Add(item);
            return item;
        }

        private static ToolStripMenuItem Item(ToolStripItemCollection target, MenuAction a)
        {
            Action run = a.Run;
            return Item(target, L.T(a.Key), a.Keys, delegate { run(); });
        }

        /// <summary>
        /// Eintrag zum An- und Abschalten der Ansagen. Der Zustand steht im Text selbst ("... : ein" / "... : aus"):
        /// Das Häkchen eines Menüeintrags lesen Screenreader bei Windows-Forms-Menüs nicht zuverlässig vor.
        /// </summary>
        private ToolStripMenuItem AnnounceItem(ToolStripItemCollection target)
        {
            ToolStripMenuItem item = Item(target, AnnounceText(), null, delegate { ToggleAnnounce(); });
            item.Checked = UiCfg.Announce;
            return item;
        }

        private string AnnounceText() { return L.T(UiCfg.Announce ? "cs.menu.announceOn" : "cs.menu.announceOff"); }

        private void UpdateAnnounceItems()
        {
            string text = AnnounceText();
            foreach (ToolStripMenuItem item in announceItems)
            {
                if (item.Text != text) item.Text = text;
                item.Checked = UiCfg.Announce;
            }
        }

        private static ToolStripMenuItem Group(ToolStripItemCollection target, string text)
        {
            ToolStripMenuItem item = new ToolStripMenuItem(text);
            target.Add(item);
            return item;
        }

        /// <summary>Menüs aufbauen; wird nach einem Sprachwechsel erneut aufgerufen.</summary>
        private void BuildMenus()
        {
            List<MenuAction> actions = MainActions();
            announceItems.Clear();
            menuBar.Items.Clear();
            menu.Items.Clear();
            menuBar.AccessibleName = L.T("cs.menu.bar");
            menu.AccessibleName = L.T("cs.menu.main");
            strip.AccessibleName = L.T("cs.status.name");

            // Menüleiste (Alt oder F10): übliche Windows-Bedienung
            ToolStripMenuItem file = Group(menuBar.Items, L.T("cs.menu.file"));
            Item(file.DropDownItems, actions[11]);
            Item(file.DropDownItems, L.T("cs.menu.dataFolder"), null, delegate { ShowDataFolder(); });
            file.DropDownItems.Add(new ToolStripSeparator());
            Item(file.DropDownItems, L.T("cs.menu.hide"), "Escape", delegate { HideWindow(); });
            Item(file.DropDownItems, L.T("menu.exit"), null, delegate { ExitApp(); });
            ToolStripMenuItem tasks = Group(menuBar.Items, L.T("cs.menu.tasks"));
            for (int i = 0; i <= 2; i++) Item(tasks.DropDownItems, actions[i]);
            ToolStripMenuItem cats = Group(menuBar.Items, L.T("cs.menu.cats"));
            for (int i = 4; i <= 5; i++) Item(cats.DropDownItems, actions[i]);
            ToolStripMenuItem todos = Group(menuBar.Items, L.T("cs.menu.todos"));
            for (int i = 7; i <= 9; i++) Item(todos.DropDownItems, actions[i]);
            ToolStripMenuItem extras = Group(menuBar.Items, L.T("cs.menu.extras"));
            Item(extras.DropDownItems, actions[12]);
            Item(extras.DropDownItems, L.T("settings.columnsWorklog"), null, delegate { Guard(delegate { EditWorklogColumns(this); }); });
            Item(extras.DropDownItems, L.T("settings.columnsTodo"), null, delegate { Guard(delegate { EditTodoColumns(this); }); });
            extras.DropDownItems.Add(new ToolStripSeparator());
            Item(extras.DropDownItems, L.T("cs.menu.refresh"), "F5", delegate { RefreshCurrent(true); });
            announceItems.Add(AnnounceItem(extras.DropDownItems));
            ToolStripMenuItem help = Group(menuBar.Items, L.T("cs.menu.help"));
            Item(help.DropDownItems, L.T("cs.menu.keys"), "F1", delegate { ShowHelp(); });
            Item(help.DropDownItems, L.T("cs.menu.today"), "F2", delegate { SayToday(); });
            Item(help.DropDownItems, L.T("cs.menu.about"), null, delegate { ShowAbout(); });
            foreach (ToolStripItem top in menuBar.Items)
            {
                ToolStripMenuItem mi = top as ToolStripMenuItem;
                if (mi != null) mi.DropDownOpening += delegate { UpdateMenuState(); };
            }
            if (!menuOpeningHooked) menuBar.MenuActivate += delegate { UpdateMenuState(); };

            // Hauptmenü (Pfeil links auf der Startseite, Kontexttaste, Symbol im Infobereich):
            // dieselbe flache Reihenfolge wie in der PowerShell- und der Linux-Variante.
            todayItem = new ToolStripMenuItem(TodayText());
            todayItem.Enabled = false;
            menu.Items.Add(todayItem);
            menu.Items.Add(new ToolStripSeparator());
            List<MenuAction> home = new List<MenuAction>();
            foreach (MenuAction a in actions)
            {
                if (a == null) { menu.Items.Add(new ToolStripSeparator()); continue; }
                Item(menu.Items, a);
                home.Add(a);
            }
            menu.Items.Add(new ToolStripSeparator());
            Item(menu.Items, L.T("cs.menu.open"), L.T("cs.key.window"), delegate { OpenWindow(); });
            announceItems.Add(AnnounceItem(menu.Items));
            Item(menu.Items, L.T("cs.menu.keys"), "F1", delegate { ShowHelp(); });
            menu.Items.Add(new ToolStripSeparator());
            Item(menu.Items, L.T("menu.exit"), null, delegate { ExitApp(); });
            if (!menuOpeningHooked) { menu.Opening += delegate { UpdateMenuState(); }; menuOpeningHooked = true; }

            Home.SetActions(home);
        }

        private bool menuOpeningHooked;

        private void UpdateMenuState()
        {
            UpdateToday();
            UpdateAnnounceItems();
        }

        private static void SelectFirst(ToolStrip strip)
        {
            foreach (ToolStripItem item in strip.Items)
                if (item.Enabled && item.Available && !(item is ToolStripSeparator)) { item.Select(); return; }
        }

        public void ShowMenu()
        {
            menu.Show(this, new Point(16, menuBar.Height + 16));
            SelectFirst(menu);
        }

        public void ShowMenuAt(Control control, Point point)
        {
            control.Focus();
            menu.Show(control, point);
            SelectFirst(menu);
        }

        public static Point MenuPointAtSelection(ListBox list)
        {
            Point p = new Point(16, 16);
            int i = list.SelectedIndex;
            if (i >= 0)
            {
                try
                {
                    Rectangle rc = list.GetItemRectangle(i);
                    int y = Math.Max(0, Math.Min(rc.Bottom, list.ClientSize.Height));
                    p = new Point(rc.Left + 16, y);
                }
                catch (Exception) { }
            }
            return p;
        }

        /// <summary>Tasten, die in jeder Ansicht gelten.</summary>
        public bool HandleGlobalKey(Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Insert:
                case Keys.Control | Keys.N: AddTask(); return true;
                case Keys.Control | Keys.T: AddTodo(); return true;
                case Keys.Control | Keys.L: ShowTodos(); return true;
                case Keys.Control | Keys.R: TaskReport(); return true;
                case Keys.Control | Keys.E: ExportReports(); return true;
                case Keys.F1: ShowHelp(); return true;
                case Keys.F2: SayToday(); return true;
                case Keys.F5: RefreshCurrent(true); return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- Navigation

        private void ShowPage(Control page)
        {
            // Reihenfolge ist für Screenreader wichtig: erst die neue Ansicht zeigen und fokussieren,
            // dann die alte ausblenden. Sonst fällt der Fokus kurz auf das Fenster selbst zurück.
            Control old = current;
            current = page;
            if (old != page)
            {
                page.Visible = true;
                page.BringToFront();
            }
            UpdateTitle();
            if (!Visible) OpenWindow();
            IPage p = page as IPage;
            if (p != null && Visible) p.FocusMain();
            if (old != null && old != page) old.Visible = false;
        }

        private void FocusCurrent()
        {
            IPage p = current as IPage;
            if (p != null && Visible) p.FocusMain();
        }

        public void UpdateTitle()
        {
            IPage p = current as IPage;
            if (current == Home || p == null) Text = L.T("app.title") + " – " + TodayText();
            else Text = p.Title + " – " + L.T("app.title");
        }

        public void Back()
        {
            if (current != Home)
            {
                ShowPage(Home);
                UpdateToday();
                SetStatus(TodayText(), false);
                return;
            }
            HideWindow();
        }

        /// <summary>Aktuelle Ansicht frisch aus den Dateien aufbauen.</summary>
        public void RefreshCurrent(bool speak)
        {
            IPage p = current as IPage;
            try { if (p != null) p.Reload(); }
            catch (LoadException ex) { ShowLoadError(ex.FilePath); }
            UpdateToday();
            if (speak) SetStatus(L.T("status.refreshed", TodayText()), true);
        }

        public void OpenWindow()
        {
            UpdateToday();
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
            FocusCurrent();
        }

        public void HideWindow()
        {
            if (current != Home) ShowPage(Home);
            Hide();
        }

        // ---------------------------------------------------------------- Status, Tagessumme, Hilfe

        public string TodayText() { return L.T("tray.today", todayMinutes, Dates.ToHhMm(todayMinutes)); }

        /// <summary>Tagessumme neu berechnen: Fenstertitel, Hauptmenü und Symbol im Infobereich.</summary>
        public void UpdateToday()
        {
            try
            {
                todayMinutes = Store.TodayTotal();
                string text = TodayText();
                if (todayItem != null && todayItem.Text != text) todayItem.Text = text;
                string title = current == Home ? L.T("app.title") + " – " + text : Text;
                if (Text != title) Text = title;
                SetTrayText(L.T("app.title") + ": " + text);
            }
            catch (Exception ex) { Log.Error("UpdateToday: " + ex.Message); }
        }

        private void SetTrayText(string t)
        {
            try { tray.Text = t.Length > 63 ? t.Substring(0, 62) + "…" : t; } catch (Exception) { }
        }

        public void SetStatus(string text, bool speak)
        {
            StatusText = text ?? "";
            statusLabel.Text = Ui.OneLine(StatusText);
            if (speak)
            {
                Announcer.Enabled = UiCfg.Announce;
                Speech.Say(StatusText, Speech.AfterFocusMs);
            }
        }

        public void SayToday()
        {
            UpdateToday();
            SetStatus(TodayText(), true);
        }

        private void ToggleAnnounce()
        {
            UiCfg.Announce = !UiCfg.Announce;
            UiCfg.Save();
            string msg = L.T(UiCfg.Announce ? "cs.status.announceOn" : "cs.status.announceOff");
            UpdateAnnounceItems();
            // Auch das Ausschalten wird noch angesagt; danach gilt die neue Einstellung.
            Announcer.Enabled = true;
            Announcer.Say(ActiveControl ?? this, msg);
            Announcer.Enabled = UiCfg.Announce;
            SetStatus(msg, UiCfg.Announce);
        }

        public void ShowHelp()
        {
            IPage p = current as IPage;
            string text = (p != null ? p.HelpText : "") + "\n\n" + L.T("cs.help.common");
            Ui.Message(this, text.Replace("\r\n", "\n").Replace("\n", "\r\n"), L.T("cs.help.title"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            FocusCurrent();
        }

        private void ShowAbout()
        {
            Ui.Message(this, L.T("cs.about", Program.Version, Store.DataDir, Store.SettingsFile).Replace("\r\n", "\n").Replace("\n", "\r\n"),
                L.T("app.title"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            FocusCurrent();
        }

        private void ShowDataFolder()
        {
            try
            {
                // Es wird ausschließlich der eigene Datenordner im Explorer geöffnet.
                System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo("explorer.exe", "\"" + Store.DataDir + "\"");
                psi.UseShellExecute = false;
                System.Diagnostics.Process.Start(psi);
            }
            catch (Exception ex)
            {
                Log.Error("Datenordner konnte nicht angezeigt werden: " + ex.Message);
                SetStatus(Store.DataDir, true);
            }
        }

        // ---------------------------------------------------------------- Dialog-Helfer

        private bool DialogsOnTop { get { return !Visible; } }
        private IWin32Window DialogOwner { get { return Visible ? this : null; } }

        private void ShowLoadError(string path)
        {
            Ui.Message(this, L.T("msg.loadError", path).Replace("\r\n", "\n").Replace("\n", "\r\n"), L.T("msg.error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private void ShowSaveError(string path)
        {
            Ui.Message(this, L.T("msg.saveError", path).Replace("\r\n", "\n").Replace("\n", "\r\n"), L.T("msg.error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private void Info(string text, string title)
        {
            Ui.Message(this, text.Replace("\r\n", "\n").Replace("\n", "\r\n"), title ?? L.T("msg.info"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private bool YesNo(string text, string title)
        {
            return Ui.Message(this, text.Replace("\r\n", "\n").Replace("\n", "\r\n"), title ?? L.T("msg.question"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
        }

        /// <summary>Auswahl aus einer Liste; -1 = zurück.</summary>
        public int Choose(string title, IList<string> items, int preselect)
        {
            using (SelectDialog d = new SelectDialog(title, items, preselect, DialogsOnTop))
                return d.ShowDialog(DialogOwner) == DialogResult.OK ? d.ResultIndex : -1;
        }

        private string ChooseText(string title, IList<string> items)
        {
            int i = Choose(title, items, 0);
            return i >= 0 ? items[i] : null;
        }

        /// <summary>Einzeilige Eingabe; null = abgebrochen.</summary>
        public string Ask(string title, string label, string initial)
        {
            using (InputDialog d = new InputDialog(title, label, initial, DialogsOnTop))
                return d.ShowDialog(DialogOwner) == DialogResult.OK ? d.Box.Text : null;
        }

        /// <summary>
        /// Führt eine Aktion aus und fängt Lade- und Speicherfehler ab. Schlägt das Lesen fehl, wird nichts
        /// gespeichert - so kann kein alter oder leerer Stand eine Datei überschreiben.
        /// </summary>
        public void Guard(Action a)
        {
            if (busy) return;   // z. B. Tastenkürzel, während schon ein Dialog offen ist
            busy = true;
            try { a(); }
            catch (LoadException ex) { ShowLoadError(ex.FilePath); }
            catch (SaveException ex) { ShowSaveError(ex.FilePath); }
            catch (Exception ex)
            {
                Log.Error("Fehler in Aktion: " + ex);
                Ui.Message(this, ex.Message, L.T("msg.error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                busy = false;
                UpdateToday();
                FocusCurrent();
            }
        }

        // ---------------------------------------------------------------- Tasks

        /// <summary>Kategorie, Unterkategorie und Task wählen. null = abgebrochen.</summary>
        private string[] SelectTaskTriple()
        {
            CategoryData data = Store.LoadCategories();
            Dictionary<string, List<string>> catalog = Store.LoadTaskCatalog();
            if (data.Cats.Count == 0) { Info(L.T("msg.needCats"), L.T("msg.hint")); return null; }
            string cat = ChooseText(L.T("sel.category"), Store.SortAlpha(data.Cats.Keys));
            if (cat == null) return null;
            List<string> subs = Store.SortAlpha(data.Cats[cat]);
            if (subs.Count == 0) { Info(L.T("msg.noSubs"), L.T("msg.hint")); return null; }
            string sub = ChooseText(L.T("sel.subcategory"), subs);
            if (sub == null) return null;
            string key = Store.TaskKey(cat, sub);
            List<string> options = catalog.ContainsKey(key) ? Store.SortAlpha(catalog[key]) : new List<string>();
            options.Add(L.T("sel.newTask"));   // immer als letzter Eintrag
            int ti = Choose(L.T("sel.task"), options, 0);
            if (ti < 0) return null;
            string task;
            if (ti == options.Count - 1)
            {
                task = Ask(L.T("dlg.newTask.title"), L.T("dlg.newTask.label"), "");
                if (task == null || task.Trim().Length == 0) return null;
                task = task.Trim();
                Store.AddTaskToCatalog(key, task);
            }
            else task = options[ti];
            return new[] { cat, sub, task };
        }

        private EntryResult AskEntry(string taskLabel)
        {
            using (EntryDialog d = new EntryDialog(taskLabel, Store.LoadColumnsAll().ActiveWorklog(), DialogsOnTop))
                return d.ShowDialog(DialogOwner) == DialogResult.OK ? d.Result : null;
        }

        public void AddTask()
        {
            Guard(delegate
            {
                string[] sel = SelectTaskTriple();
                if (sel == null) return;
                EntryResult e = AskEntry(sel[2]);
                if (e == null) return;
                Store.WriteTaskEntry(e.Date, sel[0], sel[1], sel[2], e.Minutes, e.Extras);
                UpdateToday();
                SetStatus(L.T("status.booked", sel[2], e.Minutes, Dates.Ymd(e.Date), TodayText()), true);
            });
        }

        /// <summary>Gespeicherte Tasks aus der Auswahlliste löschen. Gebuchte Einträge bleiben erhalten.</summary>
        public void RemoveTask()
        {
            Guard(delegate
            {
                CategoryData data = Store.LoadCategories();
                if (data.Cats.Count == 0) { Info(L.T("msg.needCats"), L.T("msg.hint")); return; }
                string cat = ChooseText(L.T("sel.category"), Store.SortAlpha(data.Cats.Keys));
                if (cat == null) return;
                List<string> subs = Store.SortAlpha(data.Cats[cat]);
                if (subs.Count == 0) { Info(L.T("msg.noSubs"), L.T("msg.hint")); return; }
                string sub = ChooseText(L.T("sel.subcategory"), subs);
                if (sub == null) return;
                string key = Store.TaskKey(cat, sub);
                while (true)   // nach dem Löschen wieder die verbleibenden Tasks zeigen
                {
                    Dictionary<string, List<string>> catalog = Store.LoadTaskCatalog();
                    List<string> tasks = catalog.ContainsKey(key) ? Store.SortAlpha(catalog[key]) : new List<string>();
                    if (tasks.Count == 0) { Info(L.T("task.none"), L.T("msg.hint")); return; }
                    string task = ChooseText(L.T("task.remSelect"), tasks);
                    if (task == null) return;
                    if (!YesNo(L.T("task.remConfirm", task, cat, sub), L.T("menu.remTask"))) continue;
                    catalog = Store.LoadTaskCatalog();   // unmittelbar vor der Änderung frisch laden
                    List<string> remaining = new List<string>();
                    if (catalog.ContainsKey(key))
                        foreach (string x in catalog[key]) if (x != task) remaining.Add(x);
                    if (remaining.Count > 0) catalog[key] = remaining; else catalog.Remove(key);
                    Store.SaveTaskCatalog(catalog);
                    SetStatus(L.T("status.taskRemoved", task), true);
                }
            });
        }

        /// <summary>Woche wählen (aktuelle Woche vorausgewählt). null = abgebrochen oder keine Dateien.</summary>
        private DateTime? SelectWeek(string title)
        {
            List<DateTime> weeks = Store.ListWeeks();
            if (weeks.Count == 0) return null;
            DateTime cur = Dates.WeekMonday(DateTime.Now);
            int pre = weeks.IndexOf(cur);
            if (pre < 0) pre = weeks.Count - 1;
            List<string> labels = new List<string>();
            foreach (DateTime w in weeks) labels.Add(Dates.WeekLabel(w));
            int i = Choose(title ?? L.T("week.select"), labels, pre);
            return i >= 0 ? (DateTime?)weeks[i] : null;
        }

        public void TaskReport()
        {
            Guard(delegate
            {
                List<DateTime> weeks = Store.ListWeeks();
                if (weeks.Count == 0) { SetStatus(L.T("report.noData"), true); return; }
                DateTime? sel = SelectWeek(null);
                if (!sel.HasValue) return;
                DateTime mon = sel.Value;
                int minutes = 0;
                TextView.Open(
                    delegate { return L.T("cs.report.title", Dates.IsoWeek(mon), Dates.ToHhMm(minutes), Dates.Ymd(mon), Dates.Ymd(mon.AddDays(6))); },
                    delegate
                    {
                        WeekReport rep = Store.GetWeekReport(mon);
                        minutes = rep.Minutes;
                        List<string> lines = new List<string>(rep.Lines);
                        if (!rep.HasEntries) lines.Add(L.T(rep.FileExists ? "report.noEntries" : "report.noData"));
                        return string.Join("\r\n", lines.ToArray());
                    },
                    "cs.help.report");
                ShowPage(TextView);
                SetStatus(TextView.Title, false);
            });
        }

        // ---------------------------------------------------------------- Kategorien

        public void AddCategory()
        {
            Guard(delegate
            {
                CategoryData data = Store.LoadCategories();
                List<string> options = Store.SortAlpha(data.Cats.Keys);
                options.Add(L.T("cat.new"));
                int i = Choose(L.T("sel.category"), options, 0);
                if (i < 0) return;
                string cat;
                if (i == options.Count - 1)
                {
                    cat = Ask(L.T("cat.newTitle"), L.T("cat.newLabel"), "");
                    if (cat == null || cat.Trim().Length == 0) return;
                    cat = cat.Trim();
                }
                else cat = options[i];
                string sub = Ask(L.T("cat.subTitle"), L.T("cat.subLabel", cat), "");
                if (sub == null || sub.Trim().Length == 0) return;
                sub = sub.Trim();
                data = Store.LoadCategories();   // unmittelbar vor der Änderung frisch laden
                List<string> list;
                if (!data.Cats.TryGetValue(cat, out list)) { list = new List<string>(); data.Cats[cat] = list; }
                if (!list.Contains(sub))
                {
                    list.Add(sub);
                    Store.SaveCategories(data);
                }
                SetStatus(L.T("status.catAdded", cat, sub), true);
            });
        }

        public void RemoveCategory()
        {
            Guard(delegate
            {
                CategoryData data = Store.LoadCategories();
                if (data.Cats.Count == 0) { Info(L.T("msg.needCats"), L.T("msg.hint")); return; }
                string cat = ChooseText(L.T("cat.remSelect"), Store.SortAlpha(data.Cats.Keys));
                if (cat == null) return;
                List<string> options = Store.SortAlpha(data.Cats[cat]);
                options.Add(L.T("cat.remAll"));
                int i = Choose(L.T("cat.remSub"), options, 0);
                if (i < 0) return;
                bool all = i == options.Count - 1;
                string sub = all ? null : options[i];
                data = Store.LoadCategories();
                Dictionary<string, List<string>> catalog = Store.LoadTaskCatalog();
                if (all)
                {
                    data.Cats.Remove(cat);
                    foreach (string k in new List<string>(catalog.Keys))
                        if (k.StartsWith(cat + "::", StringComparison.Ordinal)) catalog.Remove(k);
                }
                else
                {
                    if (data.Cats.ContainsKey(cat)) data.Cats[cat].Remove(sub);
                    catalog.Remove(Store.TaskKey(cat, sub));
                }
                Store.SaveCategories(data);
                Store.SaveTaskCatalog(catalog);
                SetStatus(all ? L.T("status.catRemoved", cat) : L.T("status.subRemoved", sub, cat), true);
            });
        }

        // ---------------------------------------------------------------- Todos

        private string SelectScope(string title)
        {
            List<string> labels = new List<string>();
            foreach (string s in Store.Scopes) labels.Add(L.Scope(s));
            int i = Choose(title, labels, 0);
            return i >= 0 ? Store.Scopes[i] : null;
        }

        public void AddTodo()
        {
            Guard(delegate
            {
                string scope = SelectScope(L.T("todo.scopeTitle"));
                if (scope == null) return;
                string[] sel = SelectTaskTriple();
                if (sel == null) return;
                string desc;
                using (TextAreaDialog d = new TextAreaDialog(L.T("todo.descTitle"), L.T("todo.descLabel"), "", DialogsOnTop))
                {
                    if (d.ShowDialog(DialogOwner) != DialogResult.OK) return;
                    desc = d.Box.Text.Replace("\r\n", "\n");
                }
                Todo t = new Todo();
                foreach (ColumnDef c in Store.LoadColumnsAll().Todo)
                {
                    if (!c.IsCustom) continue;
                    string name = Columns.CustomName(c.Field);
                    string v = Ask(name, name + ":", "");
                    if (v == null) return;
                    t.Extra[name] = v.Trim();
                }
                t.Id = Guid.NewGuid().ToString();
                t.Scope = scope;
                t.Category = sel[0];
                t.Subcategory = sel[1];
                t.Task = sel[2];
                t.Description = desc;
                t.Created = DateTime.Now;
                List<Todo> todos = Store.LoadTodos();   // frisch laden, anhängen, sofort speichern
                todos.Add(t);
                Store.SaveTodos(todos);
                if (current == Todos) Todos.Reload();
                SetStatus(L.T("todo.saved"), true);
            });
        }

        public void ShowTodos()
        {
            Guard(delegate
            {
                string scope = SelectScope(L.T("todo.showScope"));
                if (scope == null) return;
                Todos.Scope = scope;
                Todos.Reload();
                ShowPage(Todos);
                SetStatus(Todos.Title, false);
            });
        }

        public void OpenTodoDetail(string id)
        {
            Guard(delegate
            {
                Todo todo = Store.Find(Store.LoadTodos(), id);
                if (todo == null) { Info(L.T("detail.gone"), L.T("msg.hint")); Todos.Reload(); return; }
                string status;
                using (TodoDetailDialog d = new TodoDetailDialog(this, todo, DialogsOnTop))
                {
                    d.ShowDialog(DialogOwner);
                    status = d.StatusMessage;
                }
                Todos.Reload();
                UpdateToday();
                if (status != null) SetStatus(status + " " + TodayText(), true);
            });
        }

        public void TodoReport()
        {
            Guard(delegate
            {
                TextView.Open(
                    delegate { return L.T("menu.todoReport"); },
                    delegate
                    {
                        try { return string.Join("\r\n", Store.TodoReportLines(Store.LoadTodos(), DateTime.Now).ToArray()); }
                        catch (LoadException) { return L.T("todoReport.loadError"); }
                    },
                    "cs.help.report");
                ShowPage(TextView);
                SetStatus(TextView.Title, false);
            });
        }

        // ---------------------------------------------------------------- Export und Einstellungen

        public void ExportReports()
        {
            Guard(delegate
            {
                Settings s = Store.LoadSettings();
                if (!s.Complete)
                {
                    Info(L.T("export.needSettings"), L.T("export.title"));
                    if (!EditSettings()) return;
                    s = Store.LoadSettings();
                    if (!s.Complete) return;
                }
                DateTime mon;
                if (Store.ListWeeks().Count == 0) mon = Dates.WeekMonday(DateTime.Now);   // noch gar keine Worklogs
                else
                {
                    DateTime? sel = SelectWeek(L.T("export.selectWeek"));
                    if (!sel.HasValue) return;
                    mon = sel.Value;
                }
                List<string> files;
                try { files = Store.ExportReports(mon, s.UserName, s.ExportPath); }
                catch (IOException ex) { Info(L.T("export.failed", ex.Message), L.T("export.title")); return; }
                catch (UnauthorizedAccessException ex) { Info(L.T("export.failed", ex.Message), L.T("export.title")); return; }
                SetStatus(L.T("status.exported", files.Count, s.ExportPath), false);
                Info(L.T("export.done", s.ExportPath, string.Join("\n", files.ToArray())), L.T("export.title"));
            });
        }

        public void ShowSettings()
        {
            Guard(delegate { EditSettings(); });
        }

        /// <summary>true, wenn gespeichert wurde.</summary>
        private bool EditSettings()
        {
            Settings s = Store.LoadSettings();
            string name, path, lang;
            using (SettingsDialog d = new SettingsDialog(this, s, DialogsOnTop))
            {
                if (d.ShowDialog(DialogOwner) != DialogResult.OK) return false;
                name = d.NameBox.Text.Trim();
                path = d.PathBox.Text.Trim();
                lang = d.SelectedLanguage;
            }
            if (path.Length > 0 && !Directory.Exists(path))
            {
                if (YesNo(L.T("settings.createDir", path), L.T("settings.title")))
                {
                    try { Directory.CreateDirectory(path); }
                    catch (Exception ex) { Info(L.T("settings.createDirFailed", ex.Message), L.T("msg.error")); return false; }
                }
            }
            s.UserName = name;
            s.ExportPath = path;
            s.Language = lang;
            Store.SaveSettings(s);
            if (L.Lang != lang)
            {
                L.Lang = lang;
                BuildMenus();
                RefreshCurrent(false);
                UpdateTitle();
            }
            SetStatus(L.T("status.settingsSaved"), true);
            return true;
        }

        public void EditWorklogColumns(Form owner)
        {
            List<ColumnDef> result;
            using (WorklogColumnsDialog d = new WorklogColumnsDialog(Store.LoadColumnsAll().Worklog, owner == this ? DialogsOnTop : owner.TopMost))
            {
                if (d.ShowDialog(owner.Visible ? owner : null) != DialogResult.OK || d.Result == null) return;
                result = d.Result;
            }
            try { Store.SaveColumnsPart(true, result); SetStatus(L.T("status.columnsSaved"), true); }
            catch (SaveException ex) { ShowSaveError(ex.FilePath); }
        }

        public void EditTodoColumns(Form owner)
        {
            List<ColumnDef> result;
            using (TodoColumnsDialog d = new TodoColumnsDialog(Store.LoadColumnsAll().Todo, owner == this ? DialogsOnTop : owner.TopMost))
            {
                if (d.ShowDialog(owner.Visible ? owner : null) != DialogResult.OK || d.Result == null) return;
                result = d.Result;
            }
            try { Store.SaveColumnsPart(false, result); SetStatus(L.T("status.columnsSaved"), true); }
            catch (SaveException ex) { ShowSaveError(ex.FilePath); }
        }

        public void ExitApp()
        {
            // Beim Beenden wird nichts gespeichert: Alle Änderungen wurden bereits sofort geschrieben.
            exiting = true;
            refreshTimer.Stop();
            try { tray.Visible = false; tray.Dispose(); } catch (Exception) { }
            Application.Exit();
        }
    }

    /// <summary>Einstellungen nur dieser Oberfläche (lokal je Computer), getrennt von settings.json der anderen Varianten.</summary>
    public sealed class UiSettings
    {
        public string FilePath;
        public bool Announce = true;

        public static UiSettings Load(string path)
        {
            UiSettings s = new UiSettings();
            s.FilePath = path;
            try
            {
                string raw = Files.ReadText(path, false);
                if (raw != null)
                {
                    Dictionary<string, object> d = Json.ParseObject(raw);
                    s.Announce = Json.Bool(d, "Announce", true);
                }
            }
            catch (Exception) { }
            return s;
        }

        public void Save()
        {
            try
            {
                Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.Ordinal);
                d["Announce"] = Announce;
                Files.WriteLines(FilePath, new[] { Json.Write(d, true) });
            }
            catch (Exception ex) { Log.Error("Einstellungen der Oberfläche: " + ex.Message); }
        }
    }
}
