// Zeiterfassung - gemeinsame Oberflächen-Helfer (aus Tappy / Feedy übernommen)
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Zeiterfassung
{
    public static class Ui
    {
        /// <summary>Für Tests: Meldungsfenster unterdrücken und stattdessen diese Antwort liefern.</summary>
        public static Func<string, MessageBoxButtons, DialogResult> MessageHook;

        public static DialogResult Message(IWin32Window owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            if (MessageHook != null) return MessageHook(text, buttons);
            Form temp = null;
            Form f = owner as Form;
            if (f == null || !f.Visible)
            {
                temp = new Form();
                temp.TopMost = true;
                temp.ShowInTaskbar = false;
                temp.StartPosition = FormStartPosition.Manual;
                temp.Location = new Point(-32000, -32000);
                temp.Size = new Size(1, 1);
                temp.Show();
                owner = temp;
            }
            try { return MessageBox.Show(owner, text, caption, buttons, icon); }
            finally { if (temp != null) temp.Dispose(); }
        }

        public static string OneLine(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder(s.Length);
            bool space = false;
            foreach (char c in s)
            {
                if (char.IsWhiteSpace(c) || char.IsControl(c)) { space = sb.Length > 0; continue; }
                if (space) { sb.Append(' '); space = false; }
                sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>
        /// Setzt den Listeninhalt nur dann neu, wenn er sich unterscheidet. So liest der
        /// Screenreader nach einer stillen Aktualisierung nichts erneut vor.
        /// </summary>
        public static void SetItems(ListBox list, string[] items, int selectIndex)
        {
            bool same = list.Items.Count == items.Length;
            for (int i = 0; same && i < items.Length; i++)
                if (!string.Equals(list.Items[i] as string, items[i], StringComparison.Ordinal)) same = false;
            if (!same)
            {
                list.BeginUpdate();
                try
                {
                    list.Items.Clear();
                    list.Items.AddRange(items);
                }
                finally { list.EndUpdate(); }
            }
            Select(list, selectIndex);
        }

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        private const int LB_GETCARETINDEX = 0x019F, LB_SETCARETINDEX = 0x019E, LB_SETANCHORINDEX = 0x019C;
        private static bool nativeCaretUnavailable = Environment.OSVersion.Platform != PlatformID.Win32NT;
        /// <summary>Für Tests: zuletzt gesetzte Fokusmarke je Aufruf.</summary>
        public static int LastCaretIndex = -1;

        public static void Select(ListBox list, int index)
        {
            if (list.Items.Count == 0) return;
            if (index < 0) index = 0;
            if (index >= list.Items.Count) index = list.Items.Count - 1;
            if (list.SelectionMode == SelectionMode.One)
            {
                if (list.SelectedIndex != index) list.SelectedIndex = index;
                return;
            }
            if (!(list.SelectedIndices.Count == 1 && list.SelectedIndices[0] == index))
            {
                list.ClearSelected();
                list.SelectedIndex = index;
            }
            SetCaret(list, index);
        }

        /// <summary>
        /// Listen mit Mehrfachauswahl führen neben der Auswahl eine eigene Fokusmarke. Diese liest der
        /// Screenreader vor, und von ihr aus bewegen sich die Pfeiltasten. Nach dem Entfernen von Zeilen
        /// bleibt sie sonst auf einer falschen Zeile stehen - deshalb wird sie hier ausdrücklich mitgeführt.
        /// </summary>
        public static void SetCaret(ListBox list, int index)
        {
            LastCaretIndex = index;
            if (nativeCaretUnavailable || !list.IsHandleCreated) return;
            try
            {
                int cur = SendMessage(list.Handle, LB_GETCARETINDEX, IntPtr.Zero, IntPtr.Zero).ToInt32();
                SendMessage(list.Handle, LB_SETANCHORINDEX, (IntPtr)index, IntPtr.Zero);
                if (cur != index) SendMessage(list.Handle, LB_SETCARETINDEX, (IntPtr)index, IntPtr.Zero);
            }
            catch (Exception) { nativeCaretUnavailable = true; }
        }
    }
}
