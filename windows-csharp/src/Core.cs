// Zeiterfassung - Datenlogik (ohne Oberfläche)
//
// Verhalten und Dateiformate sind 1:1 dieselben wie in windows/zeiterfassung.ps1 und linux/zeiterfassung.py.
// Alle drei Varianten können deshalb gleichzeitig auf demselben (Nextcloud-)Ordner arbeiten:
//   <Datenordner>\categories.json, tasks.json, todo.json, columns.json
//   <Datenordner>\worklogs\<Montag yyyy-MM-dd>_worklog.csv
// Grundsatz: Vor jeder Anzeige und vor jeder Änderung wird frisch aus der Datei gelesen, die Änderung
// angewendet und sofort gespeichert. Im Arbeitsspeicher wird nichts zwischengehalten.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Zeiterfassung
{
    /// <summary>Übersetzungen (Texte stehen in Strings.cs, erzeugt aus derselben Quelle wie die anderen Varianten).</summary>
    public static class L
    {
        public static string Lang = "de";

        public static string T(string key, params object[] args)
        {
            Dictionary<string, string> tab;
            if (!Strings.Table.TryGetValue(Lang, out tab)) tab = Strings.Table["de"];
            string s;
            if (!tab.TryGetValue(key, out s) && !Strings.Table["de"].TryGetValue(key, out s)) s = key;
            if (args == null || args.Length == 0) return s;
            try { return string.Format(CultureInfo.InvariantCulture, s, args); }
            catch (FormatException) { return s; }
        }

        public static string DefaultLanguage()
        {
            try { return CultureInfo.CurrentCulture.TwoLetterISOLanguageName == "de" ? "de" : "en"; }
            catch (Exception) { return "de"; }
        }

        /// <summary>Anzeigename einer Zielgruppe; gespeichert bleibt immer der deutsche Wert.</summary>
        public static string Scope(string scope)
        {
            return Array.IndexOf(Store.Scopes, scope) >= 0 ? T("scope." + scope) : (scope ?? "");
        }

        public static string[] Weekdays { get { return T("weekdays").Split(','); } }
    }

    public static class Dates
    {
        public static DateTime WeekMonday(DateTime d)
        {
            int dow = (int)d.DayOfWeek;   // 0 = Sonntag
            return d.Date.AddDays(dow == 0 ? -6 : 1 - dow);
        }

        /// <summary>ISO-8601-Kalenderwoche: maßgeblich ist der Donnerstag der Woche.</summary>
        public static int IsoWeek(DateTime d)
        {
            return CultureInfo.InvariantCulture.Calendar.GetWeekOfYear(WeekMonday(d).AddDays(3), CalendarWeekRule.FirstFourDayWeek, DayOfWeek.Monday);
        }

        public static int IsoWeekYear(DateTime d) { return WeekMonday(d).AddDays(3).Year; }

        /// <summary>Anzeige in Dialogen: zuerst KW, dann Zeitraum.</summary>
        public static string WeekLabel(DateTime monday)
        {
            return L.T("week.label", IsoWeek(monday).ToString("00", CultureInfo.InvariantCulture), IsoWeekYear(monday),
                Ymd(monday), Ymd(monday.AddDays(6)));
        }

        public static string Ymd(DateTime d) { return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }

        public static string ToHhMm(int mins)
        {
            return (mins / 60).ToString(CultureInfo.InvariantCulture) + ":" + (mins % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>"8:05" -> 485 Minuten, sonst null.</summary>
        public static int? ParseHhMm(string s)
        {
            Match m = Regex.Match(s ?? "", @"^\s*(\d{1,3}):(\d{2})\s*$");
            if (!m.Success) return null;
            int mm = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            if (mm > 59) return null;
            return int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * 60 + mm;
        }

        /// <summary>"8:30" -> "08:30", sonst null.</summary>
        public static string ParseClock(string s)
        {
            Match m = Regex.Match(s ?? "", @"^\s*(\d{1,2}):(\d{2})\s*$");
            if (!m.Success) return null;
            int hh = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            int mm = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            if (hh > 23 || mm > 59) return null;
            return hh.ToString("00", CultureInfo.InvariantCulture) + ":" + mm.ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>Datum aus JSON lesen (ISO mit oder ohne Zeitzone); Ergebnis ist Ortszeit.</summary>
        public static DateTime? ParseDate(object v)
        {
            if (v == null) return null;
            if (v is DateTime) return (DateTime)v;
            string s = Convert.ToString(v, CultureInfo.InvariantCulture);
            if (s == null || s.Trim().Length == 0) return null;
            DateTime d;
            if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return d;
            if (DateTime.TryParse(s, CultureInfo.CurrentCulture, DateTimeStyles.None, out d)) return d;
            return null;
        }

        /// <summary>Ortszeit mit Zeitzonen-Abstand, wie ToString("o") in PowerShell.</summary>
        public static string ToIso(DateTime? d)
        {
            if (!d.HasValue) return null;
            DateTime x = d.Value;
            if (x.Kind == DateTimeKind.Unspecified) x = DateTime.SpecifyKind(x, DateTimeKind.Local);
            else if (x.Kind == DateTimeKind.Utc) x = x.ToLocalTime();
            return x.ToString("o", CultureInfo.InvariantCulture);
        }
    }

    public sealed class Settings
    {
        public string UserName = "";
        public string ExportPath = "";
        public string Language = "de";

        public bool Complete
        {
            get { return UserName.Trim().Length > 0 && ExportPath.Trim().Length > 0 && Directory.Exists(ExportPath); }
        }
    }

    /// <summary>Eine Spalte der Worklog-CSV (Header, Active) bzw. des Todo-Reports (Format).</summary>
    public sealed class ColumnDef
    {
        public string Field = "";
        public string Header = "";
        public string Format = "{value}";
        public bool Active = true;

        public ColumnDef Clone()
        {
            ColumnDef c = new ColumnDef();
            c.Field = Field; c.Header = Header; c.Format = Format; c.Active = Active;
            return c;
        }

        public bool IsCustom { get { return Columns.IsCustom(Field); } }
    }

    public sealed class Columns
    {
        public static readonly string[] WlFields = { "Date", "Weekday", "StartTime", "EndTime", "Project", "Category", "Description", "Minutes", "Hours", "User" };
        public static readonly string[] WlDefault = { "Date", "Project", "Category", "Description", "Minutes" };
        public static readonly string[] TodoFields = { "Path", "TodoCategory", "Subcategory", "Task", "TodoDescription", "Scope", "Created", "Id" };
        private static readonly string[][] TodoDefault = { new[] { "Path", "{value}" }, new[] { "Task", "{value}" }, new[] { "Created", "({value})" } };
        private static readonly Dictionary<string, Dictionary<string, string>> WlHeaders = BuildHeaders();

        /// <summary>Alle Worklog-Spalten in Reihenfolge, auch die abgewählten.</summary>
        public List<ColumnDef> Worklog = new List<ColumnDef>();
        public List<ColumnDef> Todo = new List<ColumnDef>();

        public List<ColumnDef> ActiveWorklog()
        {
            List<ColumnDef> r = new List<ColumnDef>();
            foreach (ColumnDef c in Worklog) if (c.Active) r.Add(c);
            return r;
        }

        private static Dictionary<string, Dictionary<string, string>> BuildHeaders()
        {
            Dictionary<string, Dictionary<string, string>> h = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
            string[] de = { "Datum", "Wochentag", "Uhrzeit", "Endzeit", "Projekt oder IT-Service", "Tätigkeitskategorie", "kurze Tätigkeitsbeschreibung", "Aufwand bzw. Dauer", "Dauer (h:mm)", "Benutzer" };
            string[] en = { "Date", "Weekday", "Time", "End time", "Project or IT service", "Activity category", "Short activity description", "Effort / duration", "Duration (h:mm)", "User" };
            h["de"] = new Dictionary<string, string>(StringComparer.Ordinal);
            h["en"] = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < WlFields.Length; i++) { h["de"][WlFields[i]] = de[i]; h["en"][WlFields[i]] = en[i]; }
            return h;
        }

        public static Dictionary<string, string> HeaderTable(string lang)
        {
            Dictionary<string, string> t;
            return WlHeaders.TryGetValue(lang ?? "", out t) ? t : WlHeaders["de"];
        }

        public static bool IsCustom(string field) { return field != null && field.StartsWith("Custom:", StringComparison.Ordinal); }
        public static string CustomName(string field) { return field.Substring(7); }

        public static string FieldDisplay(string field)
        {
            return IsCustom(field) ? L.T("field.Custom", CustomName(field)) : L.T("field." + field);
        }

        public static string DefaultHeader(string field)
        {
            return IsCustom(field) ? CustomName(field) : HeaderTable(L.Lang)[field];
        }

        public static bool ValidField(string f, bool worklog)
        {
            if (string.IsNullOrEmpty(f)) return false;
            if (IsCustom(f)) return CustomName(f).Trim().Length > 0;
            return Array.IndexOf(worklog ? WlFields : TodoFields, f) >= 0;
        }

        /// <summary>Standard: die 5 Spalten des Originalformats aktiv, alle übrigen Standardfelder abgewählt.</summary>
        public static Columns Default()
        {
            Columns c = new Columns();
            Dictionary<string, string> h = HeaderTable(L.Lang);
            foreach (string f in WlDefault) c.Worklog.Add(Make(f, h[f], true));
            foreach (string f in WlFields) if (Array.IndexOf(WlDefault, f) < 0) c.Worklog.Add(Make(f, h[f], false));
            foreach (string[] p in TodoDefault)
            {
                ColumnDef d = new ColumnDef();
                d.Field = p[0]; d.Format = p[1];
                c.Todo.Add(d);
            }
            return c;
        }

        private static ColumnDef Make(string field, string header, bool active)
        {
            ColumnDef d = new ColumnDef();
            d.Field = field; d.Header = header; d.Active = active;
            return d;
        }
    }

    public sealed class WorkRow
    {
        public DateTime Date;
        public string StartTime = "";
        public string EndTime = "";
        public string Project = "";
        public string Category = "";
        public string Description = "";
        public string User = "";
        public int Minutes;
        /// <summary>Eigene Felder, Schlüssel "Custom:Name".</summary>
        public Dictionary<string, string> Custom = new Dictionary<string, string>(StringComparer.Ordinal);

        public WorkRow Clone()
        {
            WorkRow r = (WorkRow)MemberwiseClone();
            r.Custom = new Dictionary<string, string>(Custom, StringComparer.Ordinal);
            return r;
        }
    }

    public sealed class Todo
    {
        public string Id = "";
        public string Scope = "";
        public string Category = "";
        public string Subcategory = "";
        public string Task = "";
        public string Description = "";
        public DateTime? Created;
        public bool Done;
        public int? DoneMinutes;
        public DateTime? DoneDate;
        /// <summary>Werte eigener Felder, Schlüssel = Feldname.</summary>
        public Dictionary<string, string> Extra = new Dictionary<string, string>(StringComparer.Ordinal);

        public string FirstLine
        {
            get
            {
                string[] parts = Regex.Split(Description ?? "", "\r?\n");
                return parts.Length > 0 ? parts[0] : "";
            }
        }
    }

    public sealed class CategoryData
    {
        public Dictionary<string, List<string>> Cats = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        /// <summary>Wird unverändert mitgeführt (stammt aus der PowerShell-Variante).</summary>
        public Dictionary<string, object> Focus = new Dictionary<string, object>(StringComparer.Ordinal);
    }

    public sealed class WeekReport
    {
        public List<string> Lines = new List<string>();
        public int Minutes;
        public bool HasEntries;
        public bool FileExists;
    }

    public sealed class Store
    {
        /// <summary>Gespeicherte Werte der Zielgruppen (unabhängig von der Sprache).</summary>
        public static readonly string[] Scopes = { "Woche", "Monat", "Jahr", "Sonstiges" };
        public static readonly string[][] Languages = { new[] { "de", "Deutsch" }, new[] { "en", "English" } };
        /// <summary>So viele Wochen kann rückwirkend eingetragen werden.</summary>
        public const int EntryWeeksBack = 52;

        public readonly string DataDir, TasksDir, CatsFile, TaskCatalogFile, TodosFile, ColumnsFile, SettingsDir, SettingsFile;

        public Store(string dataDir, string settingsDir)
        {
            DataDir = dataDir;
            TasksDir = Path.Combine(dataDir, "worklogs");
            CatsFile = Path.Combine(dataDir, "categories.json");
            TaskCatalogFile = Path.Combine(dataDir, "tasks.json");
            TodosFile = Path.Combine(dataDir, "todo.json");
            ColumnsFile = Path.Combine(dataDir, "columns.json");
            SettingsDir = settingsDir;
            SettingsFile = Path.Combine(settingsDir, "settings.json");
        }

        // ------------------------------------------------------------------ JSON-Dateien

        /// <summary>null, wenn die Datei fehlt. Wirft LoadException bei Lese- oder Formatfehlern.</summary>
        private static Dictionary<string, object> ReadJson(string path)
        {
            string raw = Files.ReadText(path, false);
            if (raw == null) return null;
            try
            {
                Dictionary<string, object> d = Json.ParseObject(raw);
                if (d == null) throw new FormatException("Kein JSON-Objekt.");
                return d;
            }
            catch (FormatException ex)
            {
                Log.Error("JSON-Fehler in " + path + ": " + ex.Message);
                throw new LoadException(path);
            }
        }

        private static void WriteJson(string path, object obj)
        {
            Files.WriteLines(path, new[] { Json.Write(obj, true) });
        }

        private static Dictionary<string, object> Dict(object o) { return o as Dictionary<string, object>; }

        /// <summary>Liste aus JSON; ein einzelnes Objekt zählt als Liste mit einem Element (so schreibt es PowerShell).</summary>
        private static List<object> ListOf(object o)
        {
            List<object> l = o as List<object>;
            if (l != null) return l;
            l = new List<object>();
            if (o != null) l.Add(o);
            return l;
        }

        private static string Text(object o)
        {
            if (o == null) return "";
            string s = o as string;
            if (s != null) return s;
            if (o is bool) return (bool)o ? "True" : "False";
            return Convert.ToString(o, CultureInfo.InvariantCulture);
        }

        private static List<string> StringList(object o)
        {
            List<string> r = new List<string>();
            foreach (object x in ListOf(o)) if (x != null) r.Add(Text(x));
            return r;
        }

        // ------------------------------------------------------------------ Einstellungen (lokal je Computer)

        public Settings LoadSettings()
        {
            Settings s = new Settings();
            try { s.UserName = Environment.UserName ?? ""; } catch (Exception) { }
            s.Language = L.DefaultLanguage();
            try
            {
                Dictionary<string, object> d = ReadJson(SettingsFile);
                if (d != null)
                {
                    object o;
                    if (d.TryGetValue("UserName", out o) && o != null) s.UserName = Text(o);
                    if (d.TryGetValue("ExportPath", out o) && o != null) s.ExportPath = Text(o);
                    if (d.TryGetValue("Language", out o) && o != null) s.Language = Text(o);
                }
            }
            catch (LoadException) { }
            if (!Strings.Table.ContainsKey(s.Language)) s.Language = "de";
            return s;
        }

        public void SaveSettings(Settings s)
        {
            Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.Ordinal);
            d["UserName"] = s.UserName;
            d["ExportPath"] = s.ExportPath;
            d["Language"] = s.Language;
            WriteJson(SettingsFile, d);
        }

        public void ApplyLanguage() { L.Lang = LoadSettings().Language; }

        // ------------------------------------------------------------------ Spalten (columns.json, für alle Computer)

        /// <summary>Vollständig, inklusive abgewählter Spalten. Fehlende Standardfelder werden abgewählt ergänzt.</summary>
        public Columns LoadColumnsAll()
        {
            Columns def = Columns.Default();
            Dictionary<string, object> obj = null;
            try { obj = ReadJson(ColumnsFile); } catch (LoadException) { }
            Columns res = new Columns();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            if (obj != null)
            {
                object o;
                if (obj.TryGetValue("Worklog", out o))
                {
                    foreach (object item in ListOf(o))
                    {
                        Dictionary<string, object> c = Dict(item);
                        if (c == null) continue;
                        string f = Json.Str(c, "Field");
                        if (!Columns.ValidField(f, true) || seen.Contains(f)) continue;
                        ColumnDef cd = new ColumnDef();
                        cd.Field = f;
                        cd.Header = Json.Str(c, "Header");
                        if (cd.Header.Length == 0) cd.Header = Columns.DefaultHeader(f);
                        object a;
                        cd.Active = !(c.TryGetValue("Active", out a) && a is bool && !(bool)a);
                        res.Worklog.Add(cd);
                        seen.Add(f);
                    }
                }
                if (obj.TryGetValue("Todo", out o))
                {
                    foreach (object item in ListOf(o))
                    {
                        Dictionary<string, object> c = Dict(item);
                        if (c == null) continue;
                        string f = Json.Str(c, "Field");
                        if (!Columns.ValidField(f, false)) continue;
                        ColumnDef cd = new ColumnDef();
                        cd.Field = f;
                        cd.Format = Json.Str(c, "Format");
                        if (cd.Format.Length == 0) cd.Format = "{value}";
                        res.Todo.Add(cd);
                    }
                }
            }
            bool anyActive = false;
            foreach (ColumnDef c in res.Worklog) if (c.Active) anyActive = true;
            if (!anyActive) { res.Worklog.Clear(); seen.Clear(); }
            bool hadAny = seen.Count > 0;
            foreach (ColumnDef c in def.Worklog)
            {
                if (seen.Contains(c.Field)) continue;
                ColumnDef cd = c.Clone();
                cd.Active = c.Active && !hadAny;
                res.Worklog.Add(cd);
            }
            if (res.Todo.Count == 0) res.Todo = def.Todo;
            return res;
        }

        /// <summary>Frisch laden, nur einen Teil ersetzen, speichern.</summary>
        public void SaveColumnsPart(bool worklog, List<ColumnDef> cols)
        {
            Columns cur = LoadColumnsAll();
            if (worklog) cur.Worklog = cols; else cur.Todo = cols;
            List<object> wl = new List<object>();
            foreach (ColumnDef c in cur.Worklog)
            {
                Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.Ordinal);
                d["Field"] = c.Field; d["Header"] = c.Header; d["Active"] = c.Active;
                wl.Add(d);
            }
            List<object> td = new List<object>();
            foreach (ColumnDef c in cur.Todo)
            {
                Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.Ordinal);
                d["Field"] = c.Field; d["Format"] = c.Format;
                td.Add(d);
            }
            Dictionary<string, object> root = new Dictionary<string, object>(StringComparer.Ordinal);
            root["Worklog"] = wl;
            root["Todo"] = td;
            WriteJson(ColumnsFile, root);
        }

        // ------------------------------------------------------------------ Kategorien und Task-Katalog

        public CategoryData LoadCategories()
        {
            CategoryData data = new CategoryData();
            Dictionary<string, object> obj = ReadJson(CatsFile);
            if (obj == null) return data;
            object o;
            Dictionary<string, object> cats = obj.TryGetValue("Categories", out o) ? Dict(o) : null;
            if (cats != null)
                foreach (KeyValuePair<string, object> kv in cats) data.Cats[kv.Key] = StringList(kv.Value);
            Dictionary<string, object> focus = obj.TryGetValue("Focus", out o) ? Dict(o) : null;
            if (focus != null) data.Focus = focus;
            return data;
        }

        public void SaveCategories(CategoryData data)
        {
            Dictionary<string, object> cats = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, List<string>> kv in data.Cats) cats[kv.Key] = kv.Value;
            Dictionary<string, object> root = new Dictionary<string, object>(StringComparer.Ordinal);
            root["Categories"] = cats;
            root["Focus"] = data.Focus;
            WriteJson(CatsFile, root);
        }

        public Dictionary<string, List<string>> LoadTaskCatalog()
        {
            Dictionary<string, List<string>> res = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            Dictionary<string, object> obj = ReadJson(TaskCatalogFile);
            if (obj == null) return res;
            object o;
            Dictionary<string, object> tasks = obj.TryGetValue("Tasks", out o) ? Dict(o) : null;
            if (tasks != null)
                foreach (KeyValuePair<string, object> kv in tasks) res[kv.Key] = StringList(kv.Value);
            return res;
        }

        public void SaveTaskCatalog(Dictionary<string, List<string>> catalog)
        {
            Dictionary<string, object> tasks = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, List<string>> kv in catalog) tasks[kv.Key] = kv.Value;
            Dictionary<string, object> root = new Dictionary<string, object>(StringComparer.Ordinal);
            root["Tasks"] = tasks;
            WriteJson(TaskCatalogFile, root);
        }

        public static string TaskKey(string category, string subcategory) { return category + "::" + subcategory; }

        public void AddTaskToCatalog(string key, string task)
        {
            Dictionary<string, List<string>> cat = LoadTaskCatalog();
            List<string> list;
            if (!cat.TryGetValue(key, out list)) { list = new List<string>(); cat[key] = list; }
            if (list.Contains(task)) return;
            list.Add(task);
            SaveTaskCatalog(cat);
        }

        /// <summary>Alphabetisch, ohne Groß/Klein, Umlaute beim Grundbuchstaben (Ä bei A).</summary>
        public static string SortKey(string s)
        {
            if (s == null) return "";
            StringBuilder sb = new StringBuilder(s.Length);
            foreach (char ch in s.Normalize(NormalizationForm.FormKD))
                if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch);
            return sb.ToString().ToLowerInvariant();
        }

        public static List<string> SortAlpha(IEnumerable<string> items)
        {
            List<string> l = new List<string>();
            foreach (string s in items) if (s != null && !l.Contains(s)) l.Add(s);
            l.Sort(delegate(string a, string b)
            {
                int c = string.CompareOrdinal(SortKey(a), SortKey(b));
                return c != 0 ? c : string.CompareOrdinal(a, b);
            });
            return l;
        }

        // ------------------------------------------------------------------ Todos

        public List<Todo> LoadTodos()
        {
            List<Todo> list = new List<Todo>();
            Dictionary<string, object> obj = ReadJson(TodosFile);
            if (obj == null) return list;
            object o;
            if (!obj.TryGetValue("Todos", out o)) return list;
            foreach (object item in ListOf(o))
            {
                // je Eintrag robust: ein fehlerhafter Eintrag darf nicht alle anderen verwerfen
                try
                {
                    Dictionary<string, object> x = Dict(item);
                    if (x == null) continue;
                    Todo t = new Todo();
                    t.Id = Json.Str(x, "Id");
                    t.Scope = Json.Str(x, "Scope");
                    t.Category = Json.Str(x, "Category");
                    t.Subcategory = Json.Str(x, "Subcategory");
                    t.Task = Json.Str(x, "Task");
                    t.Description = Json.Str(x, "Description");
                    object v;
                    t.Created = x.TryGetValue("Created", out v) ? Dates.ParseDate(v) : null;
                    t.Done = Json.Bool(x, "Done", false);
                    if (x.TryGetValue("DoneMinutes", out v) && v != null) t.DoneMinutes = (int)Json.Long(x, "DoneMinutes", 0);
                    t.DoneDate = x.TryGetValue("DoneDate", out v) ? Dates.ParseDate(v) : null;
                    Dictionary<string, object> extra = x.TryGetValue("Extra", out v) ? Dict(v) : null;
                    if (extra != null)
                        foreach (KeyValuePair<string, object> kv in extra) t.Extra[kv.Key] = Text(kv.Value);
                    list.Add(t);
                }
                catch (Exception ex) { Log.Error("Todo-Eintrag fehlerhaft: " + ex.Message); }
            }
            return list;
        }

        public void SaveTodos(List<Todo> todos)
        {
            List<object> outList = new List<object>();
            foreach (Todo t in todos)
            {
                Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.Ordinal);
                d["Id"] = t.Id;
                d["Scope"] = t.Scope;
                d["Category"] = t.Category;
                d["Subcategory"] = t.Subcategory;
                d["Task"] = t.Task;
                d["Description"] = t.Description;
                d["Created"] = Dates.ToIso(t.Created);
                d["Done"] = t.Done;
                d["DoneMinutes"] = t.DoneMinutes.HasValue ? (object)(long)t.DoneMinutes.Value : null;
                d["DoneDate"] = Dates.ToIso(t.DoneDate);
                Dictionary<string, object> extra = new Dictionary<string, object>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, string> kv in t.Extra) extra[kv.Key] = kv.Value;
                d["Extra"] = extra;
                outList.Add(d);
            }
            Dictionary<string, object> root = new Dictionary<string, object>(StringComparer.Ordinal);
            root["Todos"] = outList;
            WriteJson(TodosFile, root);
        }

        /// <summary>Frisch laden, per Kennung ändern, speichern. false = Todo nicht (mehr) vorhanden.</summary>
        public bool UpdateTodo(string id, Action<Todo> change)
        {
            List<Todo> todos = LoadTodos();
            foreach (Todo t in todos)
            {
                if (t.Id != id) continue;
                change(t);
                SaveTodos(todos);
                return true;
            }
            return false;
        }

        public static Todo Find(List<Todo> todos, string id)
        {
            foreach (Todo t in todos) if (t.Id == id) return t;
            return null;
        }

        /// <summary>Offene Todos einer Zielgruppe, älteste zuerst (ohne Datum ganz vorne).</summary>
        public static List<Todo> OpenTodos(List<Todo> todos, string scope)
        {
            return todos.Where(delegate(Todo t) { return t.Scope == scope && !t.Done; })
                .OrderBy(delegate(Todo t) { return t.Created.HasValue; })
                .ThenBy(delegate(Todo t) { return t.Created ?? DateTime.MinValue; })
                .ToList();
        }

        // ------------------------------------------------------------------ Worklog-CSV

        public string WeekFile(DateTime d)
        {
            return Path.Combine(TasksDir, Dates.Ymd(Dates.WeekMonday(d)) + "_worklog.csv");
        }

        /// <summary>Trennt Zeilen, die eine sehr alte Fassung (bis 2.1.21) zusammengeklebt hat.</summary>
        private static List<string> SplitGlued(IEnumerable<string> lines)
        {
            List<string> res = new List<string>();
            foreach (string ln in lines)
            {
                if (ln == null) continue;
                res.AddRange(Regex.Split(ln, @"(?<=\d|Dauer)(?=\d{4}-\d{2}-\d{2};)"));
            }
            return res;
        }

        private static List<string> NonEmpty(IEnumerable<string> lines)
        {
            List<string> res = new List<string>();
            foreach (string l in lines) if (l.Trim().Length > 0) res.Add(l);
            return res;
        }

        private static List<string> ReadWorklogLines(string path)
        {
            string content = Files.ReadText(path, true);
            if (string.IsNullOrEmpty(content)) return new List<string>();
            return NonEmpty(SplitGlued(Regex.Split(content, "\r?\n")));
        }

        /// <summary>Kopfzeilen-Text (klein) zu Feld: aus der aktuellen Konfiguration und den Standardtexten DE/EN.</summary>
        private static Dictionary<string, string> HeaderFieldMap(List<ColumnDef> cols)
        {
            Dictionary<string, string> m = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string lang in new[] { "en", "de" })
                foreach (KeyValuePair<string, string> kv in Columns.HeaderTable(lang)) m[kv.Value.ToLowerInvariant()] = kv.Key;
            foreach (string f in Columns.WlFields) m[f.ToLowerInvariant()] = f;
            m["startzeit"] = "StartTime";    // Überschriften aus Version 2.4
            m["start time"] = "StartTime";
            foreach (ColumnDef c in cols) m[c.Header.Trim().ToLowerInvariant()] = c.Field;
            return m;
        }

        /// <summary>Liest die Einträge einer Wochendatei. Die Spalten werden an der Kopfzeile erkannt.</summary>
        public List<WorkRow> ParseWorklog(string path, List<ColumnDef> cols)
        {
            List<WorkRow> rows = new List<WorkRow>();
            List<string> lines = ReadWorklogLines(path);
            if (lines.Count == 0) return rows;
            string[] first = lines[0].Split(';');
            List<string> fields = new List<string>();
            int start = 1;
            if (Regex.IsMatch(first[0], @"^\s*\d{4}-\d{2}-\d{2}\s*$"))
            {
                fields.AddRange(Columns.WlDefault);   // Datei ohne Kopfzeile: Standardlayout
                start = 0;
            }
            else
            {
                Dictionary<string, string> map = HeaderFieldMap(cols);
                foreach (string h in first)
                {
                    string key = h.Trim();
                    string f;
                    if (map.TryGetValue(key.ToLowerInvariant(), out f)) fields.Add(f);
                    else fields.Add(key.Length > 0 ? "Custom:" + key : "");
                }
            }
            for (int li = start; li < lines.Count; li++)
            {
                string[] cells = lines[li].Split(';');
                Dictionary<string, string> raw = new Dictionary<string, string>(StringComparer.Ordinal);
                for (int i = 0; i < fields.Count; i++)
                    if (fields[i].Length > 0 && i < cells.Length) raw[fields[i]] = cells[i].Trim();
                DateTime date;
                string ds = Get(raw, "Date");
                if (!DateTime.TryParseExact(ds, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
                {
                    DateTime? alt = ds.Length > 0 ? Dates.ParseDate(ds) : null;
                    if (!alt.HasValue) continue;
                    date = alt.Value;
                }
                int? mins = null;
                int mi;
                if (Get(raw, "Minutes").Length > 0 && int.TryParse(Get(raw, "Minutes"), NumberStyles.Integer, CultureInfo.InvariantCulture, out mi)) mins = mi;
                if (!mins.HasValue && Get(raw, "Hours").Length > 0) mins = Dates.ParseHhMm(Get(raw, "Hours"));
                WorkRow row = new WorkRow();
                row.Date = date.Date;
                row.StartTime = Dates.ParseClock(Get(raw, "StartTime")) ?? "";
                row.EndTime = Dates.ParseClock(Get(raw, "EndTime")) ?? "";
                row.Project = Get(raw, "Project");
                row.Category = Get(raw, "Category");
                row.Description = Get(raw, "Description");
                row.User = Get(raw, "User");
                row.Minutes = mins ?? 0;
                foreach (KeyValuePair<string, string> kv in raw)
                    if (Columns.IsCustom(kv.Key)) row.Custom[kv.Key] = kv.Value;
                rows.Add(row);
            }
            return rows;
        }

        private static string Get(Dictionary<string, string> d, string key)
        {
            string v;
            return d.TryGetValue(key, out v) && v != null ? v : "";
        }

        private static string EndTime(WorkRow row)
        {
            if (row.EndTime.Length > 0) return row.EndTime;
            if (row.StartTime.Length > 0)
            {
                string[] p = row.StartTime.Split(':');
                int tot = (int.Parse(p[0], CultureInfo.InvariantCulture) * 60 + int.Parse(p[1], CultureInfo.InvariantCulture) + row.Minutes) % 1440;
                return (tot / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (tot % 60).ToString("00", CultureInfo.InvariantCulture);
            }
            return "";
        }

        public static string WlValue(WorkRow row, string field)
        {
            switch (field)
            {
                case "Date": return Dates.Ymd(row.Date);
                case "Weekday": return L.Weekdays[((int)row.Date.DayOfWeek + 6) % 7];
                case "StartTime": return row.StartTime;
                case "EndTime": return EndTime(row);
                case "Project": return row.Project;
                case "Category": return row.Category;
                case "Description": return row.Description;
                case "Minutes": return row.Minutes.ToString(CultureInfo.InvariantCulture);
                case "Hours": return Dates.ToHhMm(row.Minutes);
                case "User": return row.User;
            }
            return Get(row.Custom, field);
        }

        public static string CleanField(string s)
        {
            return Regex.Replace(s ?? "", "[;\r\n]+", ",").Trim();
        }

        private static string RenderHeader(List<ColumnDef> cols)
        {
            return string.Join(";", cols.Select(delegate(ColumnDef c) { return CleanField(c.Header); }).ToArray());
        }

        private static string RenderRow(WorkRow row, List<ColumnDef> cols)
        {
            return string.Join(";", cols.Select(delegate(ColumnDef c) { return CleanField(WlValue(row, c.Field)); }).ToArray());
        }

        /// <summary>
        /// Eintrag anhängen: frisch lesen, Zeile ergänzen, Datei im aktuellen Spaltenlayout schreiben.
        /// extras: "StartTime" und eigene Felder ("Custom:Name").
        /// </summary>
        public void WriteTaskEntry(DateTime when, string project, string category, string desc, int minutes, Dictionary<string, string> extras)
        {
            List<ColumnDef> cols = LoadColumnsAll().ActiveWorklog();
            string f = WeekFile(when);
            List<WorkRow> rows = ParseWorklog(f, cols);
            WorkRow row = new WorkRow();
            row.Date = when.Date;
            row.Project = project ?? "";
            row.Category = category ?? "";
            row.Description = desc ?? "";
            row.Minutes = minutes;
            row.User = LoadSettings().UserName;
            if (extras != null)
            {
                foreach (KeyValuePair<string, string> kv in extras)
                {
                    if (kv.Key == "StartTime") row.StartTime = kv.Value ?? "";
                    else if (Columns.IsCustom(kv.Key)) row.Custom[kv.Key] = kv.Value ?? "";
                }
            }
            rows.Add(row);
            List<string> lines = new List<string>();
            lines.Add(RenderHeader(cols));
            foreach (WorkRow r in rows) lines.Add(RenderRow(r, cols));
            Files.WriteLines(f, lines);
        }

        /// <summary>Repariert Dateien mit zusammengeklebten Zeilen; geschrieben wird nur, wenn nötig.</summary>
        public int RepairAllWorklogs()
        {
            int fixedCount = 0;
            if (!Directory.Exists(TasksDir)) return 0;
            foreach (string p in Directory.GetFiles(TasksDir, "*_worklog.csv"))
            {
                string content;
                try { content = Files.ReadText(p, true); } catch (LoadException) { continue; }
                if (string.IsNullOrEmpty(content)) continue;
                List<string> raw = NonEmpty(Regex.Split(content, "\r?\n"));
                List<string> split = NonEmpty(SplitGlued(raw));
                if (split.Count == raw.Count) continue;
                try { Files.WriteLines(p, split); fixedCount++; } catch (SaveException) { }
            }
            return fixedCount;
        }

        public int TodayTotal()
        {
            DateTime today = DateTime.Today;
            int sum = 0;
            try
            {
                foreach (WorkRow r in ParseWorklog(WeekFile(today), LoadColumnsAll().ActiveWorklog()))
                    if (r.Date == today) sum += r.Minutes;
            }
            catch (LoadException) { }
            return sum;
        }

        /// <summary>Wochen-Report im konfigurierten Layout: Zeilen mit gleichen Werten (außer der Dauer) werden summiert.</summary>
        public WeekReport GetWeekReport(DateTime monday)
        {
            List<ColumnDef> cols = LoadColumnsAll().ActiveWorklog();
            string f = WeekFile(monday);
            List<WorkRow> rows = ParseWorklog(f, cols);
            List<string> keyFields = new List<string>();
            foreach (ColumnDef c in cols) if (c.Field != "Minutes" && c.Field != "Hours") keyFields.Add(c.Field);
            List<string> sortFields = new List<string>();
            sortFields.Add("Date");
            if (keyFields.Contains("StartTime")) sortFields.Add("StartTime");
            foreach (string k in keyFields) if (k != "Date" && k != "StartTime") sortFields.Add(k);

            WeekReport rep = new WeekReport();
            Dictionary<string, WorkRow> acc = new Dictionary<string, WorkRow>(StringComparer.Ordinal);
            List<string> order = new List<string>();
            foreach (WorkRow r in rows)
            {
                string k = string.Join("\u001f", keyFields.Select(delegate(string fld) { return WlValue(r, fld); }).ToArray());
                WorkRow b;
                if (!acc.TryGetValue(k, out b))
                {
                    b = r.Clone();
                    b.Minutes = 0;
                    acc[k] = b;
                    order.Add(k);
                }
                b.Minutes += r.Minutes;
                rep.Minutes += r.Minutes;
            }
            List<KeyValuePair<string, string>> items = new List<KeyValuePair<string, string>>();
            for (int i = 0; i < order.Count; i++)
            {
                WorkRow b = acc[order[i]];
                if (!keyFields.Contains("EndTime")) b.EndTime = "";
                string sk = string.Join("\u001f", sortFields.Select(delegate(string fld) { return WlValue(b, fld); }).ToArray()).ToUpperInvariant()
                    + "\u001e" + i.ToString("000000", CultureInfo.InvariantCulture);
                items.Add(new KeyValuePair<string, string>(sk, RenderRow(b, cols)));
            }
            items.Sort(delegate(KeyValuePair<string, string> a, KeyValuePair<string, string> b) { return string.CompareOrdinal(a.Key, b.Key); });
            rep.Lines.Add(RenderHeader(cols));
            foreach (KeyValuePair<string, string> kv in items) rep.Lines.Add(kv.Value);
            rep.HasEntries = rows.Count > 0;
            rep.FileExists = File.Exists(f);
            return rep;
        }

        /// <summary>Vorhandene Wochen (Montage), aufsteigend.</summary>
        public List<DateTime> ListWeeks()
        {
            List<DateTime> res = new List<DateTime>();
            if (!Directory.Exists(TasksDir)) return res;
            List<string> names = new List<string>();
            foreach (string p in Directory.GetFiles(TasksDir, "*_worklog.csv")) names.Add(Path.GetFileName(p));
            names.Sort(StringComparer.Ordinal);
            foreach (string name in names)
            {
                Match m = Regex.Match(name, @"^(\d{4}-\d{2}-\d{2})_worklog\.csv$");
                DateTime d;
                if (m.Success && DateTime.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d))
                    res.Add(d);
            }
            return res;
        }

        // ------------------------------------------------------------------ Todo-Report und Export

        public static string TodoValue(Todo t, string field)
        {
            switch (field)
            {
                case "Path": return t.Category + "->" + t.Subcategory;
                case "TodoCategory": return t.Category;
                case "Subcategory": return t.Subcategory;
                case "Task": return t.Task;
                case "TodoDescription": return t.FirstLine;
                case "Scope": return L.Scope(t.Scope);
                case "Created": return t.Created.HasValue ? Dates.Ymd(t.Created.Value) : "";
                case "Id": return t.Id;
            }
            if (Columns.IsCustom(field)) return Get(t.Extra, Columns.CustomName(field));
            return "";
        }

        private static string TodoLine(Todo t, List<ColumnDef> cols)
        {
            return "* " + string.Join(" | ", cols.Select(delegate(ColumnDef c) { return c.Format.Replace("{value}", TodoValue(t, c.Field)); }).ToArray());
        }

        /// <summary>Todo-Report (Markdown) - nur Woche, Monat und Jahr.</summary>
        public List<string> TodoReportLines(List<Todo> todos, DateTime refDate)
        {
            List<ColumnDef> cols = LoadColumnsAll().Todo;
            List<string> lines = new List<string>();
            lines.Add(L.T("todoReport.kw", Dates.IsoWeek(refDate)));
            string[][] sections =
            {
                new[] { "Woche", L.T("todoReport.week"), L.T("todoReport.emptyWeek") },
                new[] { "Monat", L.T("todoReport.month", refDate.ToString("yyyy-MM", CultureInfo.InvariantCulture)), L.T("todoReport.emptyMonth") },
                new[] { "Jahr", L.T("todoReport.year", refDate.ToString("yyyy", CultureInfo.InvariantCulture)), L.T("todoReport.emptyYear") }
            };
            foreach (string[] s in sections)
            {
                lines.Add("");
                lines.Add(s[1]);
                List<Todo> items = OpenTodos(todos, s[0]);
                if (items.Count == 0) lines.Add(s[2]);
                foreach (Todo t in items) lines.Add(TodoLine(t, cols));
            }
            return lines;
        }

        public static string SafeFileName(string s)
        {
            if (s == null) return "";
            StringBuilder sb = new StringBuilder(s.Length);
            char[] invalid = Path.GetInvalidFileNameChars();
            foreach (char c in s)
                sb.Append(c < ' ' || "<>:\"/\\|?*".IndexOf(c) >= 0 || Array.IndexOf(invalid, c) >= 0 ? '_' : c);
            return sb.ToString().Trim();
        }

        /// <summary>
        /// Schreibt &lt;Name&gt;_KW&lt;nn&gt;_&lt;Jahr&gt;_Arbeitszeit.csv und ..._Todos.md in den Export-Ordner.
        /// Liefert die Dateinamen. Wirft IOException/UnauthorizedAccessException, wenn der Ordner nicht beschreibbar ist.
        /// </summary>
        public List<string> ExportReports(DateTime monday, string user, string exportPath)
        {
            string prefix = SafeFileName(user) + "_" + L.T("export.kw") + Dates.IsoWeek(monday).ToString("00", CultureInfo.InvariantCulture)
                + "_" + Dates.IsoWeekYear(monday).ToString(CultureInfo.InvariantCulture);
            List<string> files = new List<string>();
            WeekReport rep = GetWeekReport(monday);
            string csvPath = Path.Combine(exportPath, prefix + "_" + L.T("export.fileWork") + ".csv");
            File.WriteAllText(csvPath, string.Join("\r\n", rep.Lines.ToArray()) + "\r\n", new UTF8Encoding(true));
            files.Add(Path.GetFileName(csvPath));
            List<Todo> todos = LoadTodos();
            DateTime refDate = Dates.WeekMonday(DateTime.Now) == monday ? DateTime.Now : monday.AddDays(3);
            string mdPath = Path.Combine(exportPath, prefix + "_" + L.T("export.fileTodos") + ".md");
            File.WriteAllText(mdPath, string.Join("\r\n", TodoReportLines(todos, refDate).ToArray()) + "\r\n", new UTF8Encoding(false));
            files.Add(Path.GetFileName(mdPath));
            return files;
        }
    }
}
