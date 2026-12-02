// Zeiterfassung - Programmstart
using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Zeiterfassung - Arbeitszeit und Todos")]
[assembly: AssemblyProduct("timeTracker")]
[assembly: AssemblyVersion("2.6.3.0")]
[assembly: AssemblyFileVersion("2.6.3.0")]
// Sorgt dafür, dass die neueren Barrierefreiheits-Funktionen von Windows Forms aktiv sind.
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace Zeiterfassung
{
    public static class Program
    {
        public const string Version = "2.6.3";

        /// <summary>
        /// Aufruf: Zeiterfassung.exe [--data-dir Ordner] [--hidden]
        /// Ohne Angabe liegen die Daten im Ordner der Programmdatei - wie bei zeiterfassung.ps1.
        /// </summary>
        [STAThread]
        public static int Main(string[] args)
        {
            bool created;
            // Eine Instanz je Computer und Anmeldung. Auf anderen Computern darf das Programm gleichzeitig laufen.
            using (Mutex mutex = new Mutex(true, "Local\\Zeiterfassung_SingleInstance", out created))
            {
                string dataDir = AppDomain.CurrentDomain.BaseDirectory;
                bool hidden = false;
                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i] == "--data-dir" && i + 1 < args.Length) dataDir = Path.GetFullPath(args[++i]);
                    else if (args[i] == "--hidden") hidden = true;
                }
                string settingsDir = Environment.GetEnvironmentVariable("ZEITERFASSUNG_SETTINGS_DIR");
                if (string.IsNullOrEmpty(settingsDir))
                    settingsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Zeiterfassung");
                Log.Dir = settingsDir;
                Store store = new Store(dataDir, settingsDir);
                store.ApplyLanguage();

                if (!created)
                {
                    MessageBox.Show(L.T("cs.alreadyRunning"), L.T("app.title"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 1;
                }
                try
                {
                    // Neue Barrierefreiheits-Funktionen von Windows Forms einschalten (u. a. Ansagen per UI Automation)
                    AppContext.SetSwitch("Switch.UseLegacyAccessibilityFeatures", false);
                    AppContext.SetSwitch("Switch.UseLegacyAccessibilityFeatures.2", false);
                    AppContext.SetSwitch("Switch.UseLegacyAccessibilityFeatures.3", false);
                    AppContext.SetSwitch("Switch.UseLegacyAccessibilityFeatures.4", false);
                }
                catch (Exception) { }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
                {
                    Log.Error("Unbehandelter Fehler: " + e.Exception);
                };
                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
                {
                    Log.Error("Schwerer Fehler: " + e.ExceptionObject);
                };

                try { Directory.CreateDirectory(store.TasksDir); }
                catch (Exception ex)
                {
                    MessageBox.Show(L.T("cs.dataDirError", dataDir) + "\r\n\r\n" + ex.Message, L.T("app.title"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 2;
                }
                // Zeilen reparieren, die eine sehr alte Fassung zusammengeklebt hat (mit Backup)
                try { store.RepairAllWorklogs(); } catch (Exception ex) { Log.Error("Reparatur: " + ex.Message); }

                UiSettings uiCfg = UiSettings.Load(Path.Combine(settingsDir, "ui-csharp.json"));
                MainForm main = new MainForm(store, uiCfg);
                main.StartBackground(!hidden);
                Application.Run();
                GC.KeepAlive(mutex);
                return 0;
            }
        }
    }
}
