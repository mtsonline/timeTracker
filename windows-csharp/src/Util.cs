// Zeiterfassung - Hilfsklassen: Protokoll, JSON, Dateizugriff
// Hinweis: Der gesamte Quelltext ist bewusst C#-5-kompatibel, damit er mit dem
// in Windows enthaltenen Compiler (csc.exe aus .NET Framework 4.x) gebaut werden kann.
// Grundlage (Struktur, Protokoll, JSON): Tappy / Feedy.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Zeiterfassung
{
    /// <summary>Protokollierung. Fehler werden immer geschrieben, Debug nur bei Bedarf.</summary>
    public static class Log
    {
        private static readonly object Gate = new object();
        /// <summary>Ordner für das Protokoll (lokal je Computer: %APPDATA%\Zeiterfassung).</summary>
        public static string Dir = AppDomain.CurrentDomain.BaseDirectory;
        public static bool DebugEnabled;
        private const long MaxBytes = 200 * 1024;

        public static void Debug(string message)
        {
            if (!DebugEnabled) return;
            Write("DEBUG", message);
        }

        public static void Error(string message)
        {
            Write("FEHLER", message);
        }

        private static void Write(string level, string message)
        {
            try
            {
                lock (Gate)
                {
                    Directory.CreateDirectory(Dir);
                    string path = Path.Combine(Dir, "zeiterfassung.log");
                    try
                    {
                        FileInfo fi = new FileInfo(path);
                        if (fi.Exists && fi.Length > MaxBytes)
                        {
                            string old = path + ".old";
                            if (File.Exists(old)) File.Delete(old);
                            File.Move(path, old);
                        }
                    }
                    catch (Exception) { }
                    File.AppendAllText(path,
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " [" + level + "] " + message + Environment.NewLine,
                        new UTF8Encoding(false));
                }
            }
            catch (Exception) { }
        }
    }

    /// <summary>Kleiner, eigenständiger JSON-Parser und -Schreiber (keine Fremdbibliothek).</summary>
    public static class Json
    {
        private const int MaxDepth = 200;

        public static object Parse(string s)
        {
            if (s == null) throw new FormatException("JSON ist leer.");
            int i = 0;
            // BOM tolerieren
            if (s.Length > 0 && s[0] == '\uFEFF') i = 1;
            object v = ParseValue(s, ref i, 0);
            SkipWs(s, ref i);
            if (i != s.Length) throw new FormatException("Unerwartete Zeichen nach JSON-Ende an Position " + i + ".");
            return v;
        }

        public static Dictionary<string, object> ParseObject(string s)
        {
            return Parse(s) as Dictionary<string, object>;
        }

        private static void SkipWs(string s, ref int i)
        {
            while (i < s.Length)
            {
                char c = s[i];
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n') i++; else break;
            }
        }

        private static object ParseValue(string s, ref int i, int depth)
        {
            if (depth > MaxDepth) throw new FormatException("JSON ist zu tief verschachtelt.");
            SkipWs(s, ref i);
            if (i >= s.Length) throw new FormatException("Unerwartetes JSON-Ende.");
            char c = s[i];
            if (c == '{')
            {
                i++;
                Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.Ordinal);
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == '}') { i++; return d; }
                while (true)
                {
                    SkipWs(s, ref i);
                    if (i >= s.Length || s[i] != '"') throw new FormatException("Schlüssel erwartet an Position " + i + ".");
                    string key = ParseString(s, ref i);
                    SkipWs(s, ref i);
                    if (i >= s.Length || s[i] != ':') throw new FormatException("':' erwartet an Position " + i + ".");
                    i++;
                    d[key] = ParseValue(s, ref i, depth + 1);
                    SkipWs(s, ref i);
                    if (i >= s.Length) throw new FormatException("Unerwartetes JSON-Ende.");
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == '}') { i++; return d; }
                    throw new FormatException("',' oder '}' erwartet an Position " + i + ".");
                }
            }
            if (c == '[')
            {
                i++;
                List<object> l = new List<object>();
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ']') { i++; return l; }
                while (true)
                {
                    l.Add(ParseValue(s, ref i, depth + 1));
                    SkipWs(s, ref i);
                    if (i >= s.Length) throw new FormatException("Unerwartetes JSON-Ende.");
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == ']') { i++; return l; }
                    throw new FormatException("',' oder ']' erwartet an Position " + i + ".");
                }
            }
            if (c == '"') return ParseString(s, ref i);
            if (string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
            if (string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
            if (string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return null; }
            return ParseNumber(s, ref i);
        }

        private static object ParseNumber(string s, ref int i)
        {
            int start = i;
            bool isFloat = false;
            while (i < s.Length)
            {
                char c = s[i];
                if ((c >= '0' && c <= '9') || c == '-' || c == '+') { i++; }
                else if (c == '.' || c == 'e' || c == 'E') { isFloat = true; i++; }
                else break;
            }
            if (i == start) throw new FormatException("Ungültiges JSON-Zeichen an Position " + start + ".");
            string num = s.Substring(start, i - start);
            long l;
            if (!isFloat && long.TryParse(num, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out l)) return l;
            double d;
            if (double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
            throw new FormatException("Ungültige Zahl an Position " + start + ".");
        }

        private static string ParseString(string s, ref int i)
        {
            i++; // öffnendes Anführungszeichen
            int start = i;
            // Schneller Pfad ohne Escapes
            while (i < s.Length && s[i] != '"' && s[i] != '\\') i++;
            if (i >= s.Length) throw new FormatException("Nicht abgeschlossene Zeichenkette.");
            if (s[i] == '"')
            {
                string fast = s.Substring(start, i - start);
                i++;
                return fast;
            }
            StringBuilder sb = new StringBuilder(s.Length - start > 256 ? 256 : 32);
            sb.Append(s, start, i - start);
            while (true)
            {
                if (i >= s.Length) throw new FormatException("Nicht abgeschlossene Zeichenkette.");
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) throw new FormatException("Nicht abgeschlossene Escape-Sequenz.");
                char e = s[i++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 > s.Length) throw new FormatException("Ungültige \\u-Sequenz.");
                        int code;
                        if (!int.TryParse(s.Substring(i, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out code))
                            throw new FormatException("Ungültige \\u-Sequenz.");
                        sb.Append((char)code);
                        i += 4;
                        break;
                    default: throw new FormatException("Unbekannte Escape-Sequenz \\" + e + ".");
                }
            }
        }

        public static string Write(object value, bool indent)
        {
            StringBuilder sb = new StringBuilder(256);
            WriteValue(sb, value, indent ? 0 : -1);
            return sb.ToString();
        }

        private static void NewLine(StringBuilder sb, int level)
        {
            if (level < 0) return;
            sb.Append("\r\n");
            sb.Append(' ', level * 2);
        }

        private static void WriteValue(StringBuilder sb, object v, int level)
        {
            if (v == null) { sb.Append("null"); return; }
            string str = v as string;
            if (str != null) { WriteString(sb, str); return; }
            if (v is bool) { sb.Append((bool)v ? "true" : "false"); return; }
            if (v is int || v is long || v is short || v is byte || v is uint || v is ulong || v is ushort || v is sbyte)
            {
                sb.Append(Convert.ToString(v, CultureInfo.InvariantCulture));
                return;
            }
            if (v is double || v is float || v is decimal)
            {
                double d = Convert.ToDouble(v, CultureInfo.InvariantCulture);
                if (double.IsNaN(d) || double.IsInfinity(d)) sb.Append("null");
                else sb.Append(d.ToString("R", CultureInfo.InvariantCulture));
                return;
            }
            IDictionary dict = v as IDictionary;
            if (dict != null)
            {
                sb.Append('{');
                bool first = true;
                int inner = level < 0 ? -1 : level + 1;
                foreach (DictionaryEntry de in dict)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    NewLine(sb, inner);
                    WriteString(sb, Convert.ToString(de.Key, CultureInfo.InvariantCulture));
                    sb.Append(level < 0 ? ":" : ": ");
                    WriteValue(sb, de.Value, inner);
                }
                if (!first) NewLine(sb, level);
                sb.Append('}');
                return;
            }
            IEnumerable en = v as IEnumerable;
            if (en != null)
            {
                sb.Append('[');
                bool first = true;
                int inner = level < 0 ? -1 : level + 1;
                foreach (object o in en)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    NewLine(sb, inner);
                    WriteValue(sb, o, inner);
                }
                if (!first) NewLine(sb, level);
                sb.Append(']');
                return;
            }
            WriteString(sb, Convert.ToString(v, CultureInfo.InvariantCulture));
        }

        private static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            int runStart = 0;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                string esc = null;
                switch (c)
                {
                    case '"': esc = "\\\""; break;
                    case '\\': esc = "\\\\"; break;
                    case '\n': esc = "\\n"; break;
                    case '\r': esc = "\\r"; break;
                    case '\t': esc = "\\t"; break;
                    case '\b': esc = "\\b"; break;
                    case '\f': esc = "\\f"; break;
                    default:
                        if (c < ' ' || c == '\u2028' || c == '\u2029')
                            esc = "\\u" + ((int)c).ToString("x4", CultureInfo.InvariantCulture);
                        break;
                }
                if (esc != null)
                {
                    if (i > runStart) sb.Append(s, runStart, i - runStart);
                    sb.Append(esc);
                    runStart = i + 1;
                }
            }
            if (s.Length > runStart) sb.Append(s, runStart, s.Length - runStart);
            sb.Append('"');
        }

        public static string Str(Dictionary<string, object> d, string key)
        {
            object o;
            if (d == null || !d.TryGetValue(key, out o) || o == null) return "";
            string s = o as string;
            if (s != null) return s;
            if (o is bool) return (bool)o ? "true" : "false";
            if (o is IDictionary || (o is IEnumerable)) return "";
            return Convert.ToString(o, CultureInfo.InvariantCulture);
        }

        public static long Long(Dictionary<string, object> d, string key, long fallback)
        {
            object o;
            if (d == null || !d.TryGetValue(key, out o) || o == null) return fallback;
            if (o is long) return (long)o;
            if (o is double)
            {
                double dv = (double)o;
                if (dv > long.MinValue && dv < long.MaxValue) return (long)dv;
                return fallback;
            }
            string s = o as string;
            long l;
            if (s != null && long.TryParse(s.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out l)) return l;
            return fallback;
        }

        public static bool Bool(Dictionary<string, object> d, string key, bool fallback)
        {
            object o;
            if (d == null || !d.TryGetValue(key, out o) || o == null) return fallback;
            if (o is bool) return (bool)o;
            string s = o as string;
            if (s != null)
            {
                s = s.Trim();
                if (string.Equals(s, "true", StringComparison.OrdinalIgnoreCase) || s == "1") return true;
                if (string.Equals(s, "false", StringComparison.OrdinalIgnoreCase) || s == "0" || s.Length == 0) return false;
                return fallback;
            }
            if (o is long) return (long)o != 0;
            return fallback;
        }
    }

    /// <summary>Datei existiert, konnte aber nicht gelesen oder verstanden werden. Sie darf dann NICHT überschrieben werden.</summary>
    public sealed class LoadException : Exception
    {
        public readonly string FilePath;
        public LoadException(string path) : base(path) { FilePath = path; }
    }

    public sealed class SaveException : Exception
    {
        public readonly string FilePath;
        public SaveException(string path) : base(path) { FilePath = path; }
    }

    /// <summary>
    /// Dateizugriffe, die auch in einem synchronisierten Ordner (Nextcloud) robust sind - Verhalten und
    /// Dateiformat exakt wie in zeiterfassung.ps1 und zeiterfassung.py:
    /// UTF-8 mit BOM, Zeilenende CRLF, rotierende Backups (.0 = jüngstes), atomarer Austausch über "~name.xxx.tmp".
    /// </summary>
    public static class Files
    {
        public static int BackupKeep = 10;
        public static int ReadRetries = 10;
        public static int WriteRetries = 20;
        public static int DelayMs = 300;
        private static readonly UTF8Encoding Utf8Bom = new UTF8Encoding(true);
        private static readonly Random Rnd = new Random();

        /// <summary>Liest eine Textdatei. null = Datei existiert nicht. Wirft LoadException, wenn sie nicht lesbar ist.</summary>
        public static string ReadText(string path, bool allowEmpty)
        {
            for (int attempt = 1; attempt <= ReadRetries; attempt++)
            {
                try
                {
                    if (!File.Exists(path)) return null;
                    string content;
                    // FileShare.ReadWrite: auch lesbar, während der Sync-Client die Datei offen hat
                    using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (StreamReader sr = new StreamReader(fs, Encoding.UTF8, true))
                        content = sr.ReadToEnd();
                    if (!allowEmpty && content.Trim().Length == 0) throw new IOException("Datei ist leer.");
                    return content;
                }
                catch (IOException ex) { Log.Debug("ReadText " + path + " Versuch " + attempt + ": " + ex.Message); }
                catch (UnauthorizedAccessException ex) { Log.Debug("ReadText " + path + " Versuch " + attempt + ": " + ex.Message); }
                if (attempt < ReadRetries) System.Threading.Thread.Sleep(DelayMs);
            }
            Log.Error("Datei konnte nicht gelesen werden: " + path);
            throw new LoadException(path);
        }

        /// <summary>Rotierendes Backup in &lt;Ordner&gt;\backups: &lt;Name&gt;.0 ist der Zustand vor dem Schreiben.</summary>
        private static void BackupRotating(string target)
        {
            try
            {
                if (!File.Exists(target)) return;
                string dir = Path.Combine(Path.GetDirectoryName(target), "backups");
                Directory.CreateDirectory(dir);
                string name = Path.GetFileName(target);
                int keep = Math.Max(1, BackupKeep);
                string oldest = Path.Combine(dir, name + "." + (keep - 1).ToString(CultureInfo.InvariantCulture));
                if (File.Exists(oldest)) File.Delete(oldest);
                for (int i = keep - 2; i >= 0; i--)
                {
                    string src = Path.Combine(dir, name + "." + i.ToString(CultureInfo.InvariantCulture));
                    string dst = Path.Combine(dir, name + "." + (i + 1).ToString(CultureInfo.InvariantCulture));
                    try
                    {
                        if (File.Exists(src))
                        {
                            if (File.Exists(dst)) File.Delete(dst);
                            File.Move(src, dst);
                        }
                    }
                    catch (Exception ex) { Log.Debug("Backup-Rotation: " + ex.Message); }
                }
                File.Copy(target, Path.Combine(dir, name + ".0"), true);
            }
            catch (Exception ex) { Log.Error("Backup fehlgeschlagen (" + target + "): " + ex.Message); }
        }

        private static string RandomTag()
        {
            const string chars = "abcdefghijklmnopqrstuvwxyz0123456789";
            char[] c = new char[8];
            lock (Rnd) { for (int i = 0; i < c.Length; i++) c[i] = chars[Rnd.Next(chars.Length)]; }
            return new string(c);
        }

        /// <summary>Schreibt alle Zeilen (CRLF, abschließender Umbruch, UTF-8 mit BOM). Wirft SaveException.</summary>
        public static void WriteLines(string path, IList<string> lines)
        {
            string text = string.Join("\r\n", lines) + "\r\n";
            string dir = Path.GetDirectoryName(path);
            string name = Path.GetFileName(path);
            try { Directory.CreateDirectory(dir); } catch (Exception) { }
            if (File.Exists(path)) BackupRotating(path);   // genau einmal je Schreibvorgang
            byte[] body = Utf8Bom.GetBytes(text);
            byte[] bom = Utf8Bom.GetPreamble();
            for (int attempt = 1; attempt <= WriteRetries; attempt++)
            {
                // "~*.tmp" synchronisiert Nextcloud nicht
                string tmp = Path.Combine(dir, "~" + name + "." + RandomTag() + ".tmp");
                try
                {
                    using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        fs.Write(bom, 0, bom.Length);
                        fs.Write(body, 0, body.Length);
                        fs.Flush(true);
                    }
                    if (File.Exists(path))
                    {
                        try { File.Replace(tmp, path, null); }
                        catch (PlatformNotSupportedException)
                        {
                            File.Copy(tmp, path, true);
                            File.Delete(tmp);
                        }
                    }
                    else File.Move(tmp, path);
                    return;
                }
                catch (IOException ex) { Log.Debug("WriteLines " + path + " Versuch " + attempt + ": " + ex.Message); }
                catch (UnauthorizedAccessException ex) { Log.Debug("WriteLines " + path + " Versuch " + attempt + ": " + ex.Message); }
                finally
                {
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception) { }
                }
                if (attempt < WriteRetries) System.Threading.Thread.Sleep(DelayMs);
            }
            Log.Error("Datei konnte nicht gespeichert werden: " + path);
            throw new SaveException(path);
        }
    }
}
