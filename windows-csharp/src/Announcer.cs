// Zeiterfassung - Ansagen für Screenreader (NVDA, JAWS, Sprachausgabe/Narrator)
using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Zeiterfassung
{
    /// <summary>
    /// Sagt kurze Rückmeldungen an, die sonst nur sichtbar wären (z. B. "5 neue Artikel").
    /// Reihenfolge der Wege:
    ///  1. NVDA direkt, falls nvdaControllerClient64.dll bzw. nvdaControllerClient32.dll neben Zeiterfassung.exe liegt.
    ///  2. JAWS über dessen COM-Schnittstelle, falls installiert.
    ///  3. UI-Automation-Benachrichtigung (Narrator, NVDA, JAWS neuerer Versionen).
    /// Jeder Weg ist optional; schlägt einer fehl, wird still der nächste versucht.
    /// Unabhängig davon steht jede Meldung in der Statusleiste (NVDA: NVDA+Ende).
    /// </summary>
    public sealed class Announcer
    {
        [DllImport("nvdaControllerClient64.dll", EntryPoint = "nvdaController_testIfRunning")]
        private static extern int Nvda64Test();
        [DllImport("nvdaControllerClient64.dll", EntryPoint = "nvdaController_speakText", CharSet = CharSet.Unicode)]
        private static extern int Nvda64Speak(string text);
        [DllImport("nvdaControllerClient32.dll", EntryPoint = "nvdaController_testIfRunning")]
        private static extern int Nvda32Test();
        [DllImport("nvdaControllerClient32.dll", EntryPoint = "nvdaController_speakText", CharSet = CharSet.Unicode)]
        private static extern int Nvda32Speak(string text);

        private bool nvdaDllMissing;
        private bool jawsMissing;
        private object jaws;
        private bool uiaMissing;
        public bool Enabled = true;
        /// <summary>Zuletzt angesagter Text (auch für Tests).</summary>
        public string LastText;
        public string LastChannel = "";

        public void Say(Control source, string text)
        {
            LastText = text;
            LastChannel = "";
            if (!Enabled || string.IsNullOrEmpty(text)) return;
            if (SayNvda(text)) { LastChannel = "nvda"; return; }
            if (SayJaws(text)) { LastChannel = "jaws"; return; }
            if (SayUia(source, text)) { LastChannel = "uia"; return; }
        }

        private bool SayNvda(string text)
        {
            if (nvdaDllMissing) return false;
            try
            {
                if (IntPtr.Size == 8)
                {
                    if (Nvda64Test() != 0) return false;
                    return Nvda64Speak(text) == 0;
                }
                if (Nvda32Test() != 0) return false;
                return Nvda32Speak(text) == 0;
            }
            catch (DllNotFoundException) { nvdaDllMissing = true; }
            catch (EntryPointNotFoundException) { nvdaDllMissing = true; }
            catch (BadImageFormatException) { nvdaDllMissing = true; }
            catch (Exception) { }
            return false;
        }

        private bool SayJaws(string text)
        {
            if (jawsMissing) return false;
            try
            {
                if (jaws == null)
                {
                    Type t = Type.GetTypeFromProgID("FreedomSci.JawsApi", false);
                    if (t == null) { jawsMissing = true; return false; }
                    jaws = Activator.CreateInstance(t);
                }
                object r = jaws.GetType().InvokeMember("SayString", BindingFlags.InvokeMethod, null, jaws, new object[] { text, false });
                return r is bool && (bool)r;
            }
            catch (Exception) { jawsMissing = true; jaws = null; }
            return false;
        }

        private bool SayUia(Control source, string text)
        {
            if (uiaMissing || source == null || source.IsDisposed || !source.IsHandleCreated) return false;
            try
            {
                AccessibleObject acc = source.AccessibilityObject;
                MethodInfo m = null;
                foreach (MethodInfo cand in acc.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance))
                    if (cand.Name == "RaiseAutomationNotification" && cand.GetParameters().Length == 3) { m = cand; break; }
                if (m == null) { uiaMissing = true; return false; }
                ParameterInfo[] p = m.GetParameters();
                object kind = Enum.Parse(p[0].ParameterType, "Other");
                object proc = Enum.Parse(p[1].ParameterType, "ImportantMostRecent");
                object r = m.Invoke(acc, new object[] { kind, proc, text });
                return r is bool && (bool)r;
            }
            catch (Exception) { uiaMissing = true; }
            return false;
        }
    }
}
