// Zeiterfassung - Prüfprogramm für die Datenlogik (ohne Oberfläche).
// Wird nicht mit ausgeliefert; dient dem Abgleich mit der PowerShell- und der Python-Variante.
// Bauen (Mono):  mcs -langversion:5 -out:CoreTest.exe src/Util.cs src/Core.cs src/Strings.cs tests/CoreTest.cs
// Aufruf:        CoreTest.exe <Datenordner> <Einstellungsordner> <Sprache> <Befehl> [Argumente]
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Zeiterfassung
{
    public static class CoreTest
    {
        public static int Main(string[] a)
        {
            Console.OutputEncoding = new System.Text.UTF8Encoding(false);
            Store st = new Store(a[0], a[1]);
            Directory.CreateDirectory(st.TasksDir);
            Log.Dir = a[1];
            L.Lang = a[2];
            string cmd = a[3];
            if (cmd == "settings")
            {
                Settings s = new Settings();
                s.UserName = a[4]; s.ExportPath = a[5]; s.Language = a[2];
                st.SaveSettings(s);
            }
            else if (cmd == "entry")
            {
                Dictionary<string, string> extras = new Dictionary<string, string>();
                for (int i = 9; i < a.Length; i++) { int p = a[i].IndexOf('='); extras[a[i].Substring(0, p)] = a[i].Substring(p + 1); }
                st.WriteTaskEntry(DateTime.Parse(a[4], CultureInfo.InvariantCulture), a[5], a[6], a[7], int.Parse(a[8]), extras);
            }
            else if (cmd == "export")
            {
                foreach (string f in st.ExportReports(DateTime.Parse(a[4], CultureInfo.InvariantCulture), a[5], a[6])) Console.WriteLine("CS export: " + f);
            }
            else if (cmd == "addtodo")
            {
                List<Todo> todos = st.LoadTodos();
                Todo t = new Todo();
                t.Id = a[4]; t.Scope = a[5]; t.Category = a[6]; t.Subcategory = a[7]; t.Task = a[8]; t.Description = a[9].Replace("\\n", "\n");
                t.Created = DateTime.Parse(a[10], CultureInfo.InvariantCulture);
                for (int i = 11; i < a.Length; i++) { int p = a[i].IndexOf('='); t.Extra[a[i].Substring(0, p)] = a[i].Substring(p + 1); }
                todos.Add(t);
                st.SaveTodos(todos);
            }
            else if (cmd == "donetodo")
            {
                bool ok = st.UpdateTodo(a[4], delegate(Todo x) { x.Done = true; x.DoneMinutes = int.Parse(a[5]); x.DoneDate = DateTime.Now; });
                Console.WriteLine("CS donetodo: " + ok);
            }
            else if (cmd == "addcat")
            {
                CategoryData d = st.LoadCategories();
                if (!d.Cats.ContainsKey(a[4])) d.Cats[a[4]] = new List<string>();
                if (!d.Cats[a[4]].Contains(a[5])) d.Cats[a[4]].Add(a[5]);
                st.SaveCategories(d);
            }
            else if (cmd == "addtask") st.AddTaskToCatalog(a[4], a[5]);
            else if (cmd == "show")
            {
                CategoryData d = st.LoadCategories();
                foreach (string c in Store.SortAlpha(d.Cats.Keys)) Console.WriteLine("CS cat: " + c + " = " + string.Join("/", Store.SortAlpha(d.Cats[c]).ToArray()));
                foreach (KeyValuePair<string, List<string>> kv in st.LoadTaskCatalog()) Console.WriteLine("CS tasks: " + kv.Key + " = " + string.Join(",", kv.Value.ToArray()));
                foreach (Todo t in st.LoadTodos())
                    Console.WriteLine("CS todo: " + t.Id + " " + t.Scope + " done=" + t.Done + " min=" + t.DoneMinutes + " created=" + (t.Created.HasValue ? t.Created.Value.ToString("yyyy-MM-dd HH:mm") : "-")
                        + " desc=" + t.Description.Replace("\n", "\\n") + " extra=" + string.Join(",", new List<string>(t.Extra.Keys).ConvertAll(delegate(string k) { return k + ":" + t.Extra[k]; }).ToArray()));
                List<string> act = new List<string>(), off = new List<string>();
                foreach (ColumnDef c in st.LoadColumnsAll().Worklog) (c.Active ? act : off).Add(c.Field);
                Console.WriteLine("CS cols aktiv: " + string.Join(",", act.ToArray()));
                Console.WriteLine("CS cols aus: " + string.Join(",", off.ToArray()));
                Console.WriteLine("CS heute: " + st.TodayTotal());
                Console.WriteLine("CS wochen: " + string.Join(" | ", st.ListWeeks().ConvertAll(delegate(DateTime w) { return Dates.WeekLabel(w); }).ToArray()));
                Console.WriteLine("CS sort: " + string.Join(",", Store.SortAlpha(new[] { "zebra", "Äpfel", "apfel", "Büro", "Bad", "Öl", "Ost" }).ToArray()));
                Console.WriteLine("CS kw: " + Dates.IsoWeek(new DateTime(2024, 12, 30)) + " " + Dates.IsoWeek(new DateTime(2027, 1, 3)));
            }
            else if (cmd == "repair") Console.WriteLine("CS repariert: " + st.RepairAllWorklogs());
            else { Console.WriteLine("unbekannter Befehl"); return 1; }
            return 0;
        }
    }
}
