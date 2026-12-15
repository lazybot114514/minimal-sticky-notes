using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;

namespace MinimalStickyNotes
{
    public static class NoteStorage
    {
        private static readonly object FileLock = new object();

        public static string DataDirectory
        {
            get { return AppDomain.CurrentDomain.BaseDirectory; }
        }

        public static string DataFilePath
        {
            get { return Path.Combine(DataDirectory, "notes.json"); }
        }

        public static NotesStoreFile Load()
        {
            lock (FileLock)
            {
                string path = DataFilePath;
                if (!File.Exists(path))
                {
                    return CreateDefaultStore();
                }

                try
                {
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    if (string.IsNullOrWhiteSpace(json))
                    {
                        return CreateDefaultStore();
                    }

                    JavaScriptSerializer serializer = new JavaScriptSerializer();
                    serializer.MaxJsonLength = 16 * 1024 * 1024;
                    object parsed = serializer.DeserializeObject(json);
                    Dictionary<string, object> root = parsed as Dictionary<string, object>;
                    if (root == null)
                    {
                        return CreateDefaultStore();
                    }

                    NotesStoreFile store = new NotesStoreFile();
                    store.Version = 2;

                    object notesObj;
                    if (root.TryGetValue("notes", out notesObj))
                    {
                        IEnumerable list = notesObj as IEnumerable;
                        if (list != null)
                        {
                            foreach (object item in list)
                            {
                                Dictionary<string, object> dict = item as Dictionary<string, object>;
                                if (dict != null)
                                {
                                    store.Notes.Add(ParseNote(dict));
                                }
                            }
                        }
                    }

                    if (store.Notes.Count == 0)
                    {
                        return CreateDefaultStore();
                    }

                    return store;
                }
                catch
                {
                    try
                    {
                        string backup = path + ".corrupt." + DateTime.Now.ToString("yyyyMMddHHmmss");
                        File.Copy(path, backup, true);
                    }
                    catch { }
                    return CreateDefaultStore();
                }
            }
        }

        public static void Save(NotesStoreFile store)
        {
            if (store == null) return;
            lock (FileLock)
            {
                string path = DataFilePath;
                string tempPath = path + ".tmp";
                store.Version = 2;
                string json = SerializePretty(store);
                byte[] utf8NoBom = new UTF8Encoding(false).GetBytes(json);

                File.WriteAllBytes(tempPath, utf8NoBom);
                if (File.Exists(path))
                {
                    try
                    {
                        File.Replace(tempPath, path, null);
                    }
                    catch
                    {
                        File.Copy(tempPath, path, true);
                        try { File.Delete(tempPath); } catch { }
                    }
                }
                else
                {
                    File.Move(tempPath, path);
                }
            }
        }

        private static NotesStoreFile CreateDefaultStore()
        {
            NotesStoreFile store = new NotesStoreFile();
            NoteData note = new NoteData();
            note.ThemeId = "cream";
            Rect work = SystemParameters.WorkArea;
            note.Height = Math.Max(520, Math.Min(720, work.Height - 90));
            note.Left = Math.Max(work.Left + 32, work.Right - note.Width - 40);
            note.Top = work.Top + Math.Max(20, (work.Height - note.Height) / 2.0);
            store.Notes.Add(note);
            return store;
        }

        private static NoteData ParseNote(Dictionary<string, object> dict)
        {
            NoteData note = new NoteData();
            note.Id = GetString(dict, "id", note.Id);
            note.ThemeId = GetString(dict, "themeId", "cream");
            note.Left = GetDouble(dict, "left", -1);
            note.Top = GetDouble(dict, "top", -1);
            note.Width = Clamp(GetDouble(dict, "width", 312), 236, 1200);
            note.Height = Clamp(GetDouble(dict, "height", 640), 300, 1800);
            note.Opacity = Clamp(GetDouble(dict, "opacity", 0.96), 0.45, 1.0);
            note.FontSize = Clamp(GetDouble(dict, "fontSize", 13.5), 11.0, 22.0);
            note.Topmost = GetBool(dict, "topmost", false);
            note.Hidden = GetBool(dict, "hidden", false);
            note.Collapsed = GetBool(dict, "collapsed", false);
            note.TailTop = GetDouble(dict, "tailTop", -1);
            note.UpdatedAt = GetString(dict, "updatedAt", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));

            object secObj;
            if (dict.TryGetValue("sections", out secObj) && secObj is IEnumerable)
            {
                List<NoteSectionData> parsedSections = new List<NoteSectionData>();
                foreach (object elem in (IEnumerable)secObj)
                {
                    Dictionary<string, object> sDict = elem as Dictionary<string, object>;
                    if (sDict == null) continue;
                    NoteSectionData sec = new NoteSectionData(
                        GetString(sDict, "id", string.Empty),
                        GetString(sDict, "title", "待办"),
                        Clamp(GetDouble(sDict, "weight", 1.0), 0.25, 8.0));

                    object itemsObj;
                    if (sDict.TryGetValue("items", out itemsObj) && itemsObj is IEnumerable)
                    {
                        foreach (object it in (IEnumerable)itemsObj)
                        {
                            Dictionary<string, object> itDict = it as Dictionary<string, object>;
                            if (itDict != null)
                            {
                                sec.Items.Add(new ChecklistItemData(
                                    GetString(itDict, "text", string.Empty),
                                    GetBool(itDict, "done", false)));
                            }
                        }
                    }
                    parsedSections.Add(sec);
                }

                if (parsedSections.Count > 0)
                {
                    note.Sections = parsedSections;
                }
            }
            else
            {
                // Seamless v1 -> v2 migration: preserve existing checklist / text into 长期目标
                note.Sections = NoteData.CreateDefaultSections();
                List<ChecklistItemData> migrated = new List<ChecklistItemData>();

                object clObj;
                if (dict.TryGetValue("checklist", out clObj) && clObj is IEnumerable)
                {
                    foreach (object elem in (IEnumerable)clObj)
                    {
                        Dictionary<string, object> itemDict = elem as Dictionary<string, object>;
                        if (itemDict != null)
                        {
                            string t = GetString(itemDict, "text", string.Empty);
                            bool d = GetBool(itemDict, "done", false);
                            if (!string.IsNullOrWhiteSpace(t))
                            {
                                migrated.Add(new ChecklistItemData(t, d));
                            }
                        }
                    }
                }

                if (migrated.Count == 0)
                {
                    string legacyContent = GetString(dict, "content", string.Empty);
                    if (!string.IsNullOrWhiteSpace(legacyContent))
                    {
                        string[] lines = legacyContent.Replace("\r\n", "\n").Split('\n');
                        for (int i = 0; i < lines.Length; i++)
                        {
                            string line = lines[i].Trim();
                            if (line.Length == 0) continue;
                            bool done = false;
                            if (line.StartsWith("- [x] ", StringComparison.OrdinalIgnoreCase) || line.StartsWith("[x] ", StringComparison.OrdinalIgnoreCase))
                            {
                                done = true;
                                line = line.Substring(line.IndexOf(']') + 1).TrimStart();
                            }
                            else if (line.StartsWith("- [ ] ") || line.StartsWith("[ ] "))
                            {
                                line = line.Substring(line.IndexOf(']') + 1).TrimStart();
                            }
                            migrated.Add(new ChecklistItemData(line, done));
                        }
                    }
                }

                note.Sections[0].Items = migrated;
                // Give migrated single-pane short notes enough height to display all 3 sections comfortably
                if (note.Height < 520)
                {
                    Rect work = SystemParameters.WorkArea;
                    note.Height = Math.Min(Math.Max(560, note.Height), Math.Max(420, work.Height - 60));
                }
            }

            note.EnsureSections();
            return note;
        }

        public static void EnsureOnScreen(NoteData note)
        {
            double vLeft = SystemParameters.VirtualScreenLeft;
            double vTop = SystemParameters.VirtualScreenTop;
            double vWidth = SystemParameters.VirtualScreenWidth;
            double vHeight = SystemParameters.VirtualScreenHeight;
            Rect work = SystemParameters.WorkArea;

            if (double.IsNaN(note.Left) || double.IsNaN(note.Top) || note.Left < vLeft - note.Width + 60 || note.Left > vLeft + vWidth - 60)
            {
                note.Left = Math.Max(work.Left + 32, work.Right - note.Width - 40);
            }
            if (double.IsNaN(note.Top) || note.Top < vTop - 20 || note.Top > vTop + vHeight - 60)
            {
                note.Top = work.Top + Math.Max(16, (work.Height - note.Height) / 2.0);
            }
        }

        private static string SerializePretty(NotesStoreFile store)
        {
            StringBuilder sb = new StringBuilder(1024);
            sb.AppendLine("{");
            sb.Append("  \"version\": ").Append(store.Version).AppendLine(",");
            sb.AppendLine("  \"notes\": [");
            for (int i = 0; i < store.Notes.Count; i++)
            {
                NoteData n = store.Notes[i];
                n.EnsureSections();
                sb.AppendLine("    {");
                AppendProp(sb, 6, "id", n.Id, true);

                sb.AppendLine("      \"sections\": [");
                for (int s = 0; s < n.Sections.Count; s++)
                {
                    NoteSectionData sec = n.Sections[s];
                    sb.AppendLine("        {");
                    AppendProp(sb, 10, "id", sec.Id, true);
                    AppendProp(sb, 10, "title", sec.Title, true);
                    AppendNumberProp(sb, 10, "weight", Math.Round(sec.Weight, 3), true);

                    sb.Append("          \"items\": [");
                    if (sec.Items != null && sec.Items.Count > 0)
                    {
                        sb.AppendLine();
                        for (int j = 0; j < sec.Items.Count; j++)
                        {
                            ChecklistItemData item = sec.Items[j];
                            sb.Append("            { \"text\": ");
                            AppendJsonString(sb, item.Text ?? string.Empty);
                            sb.Append(", \"done\": ").Append(item.Done ? "true" : "false").Append(" }");
                            if (j < sec.Items.Count - 1) sb.Append(",");
                            sb.AppendLine();
                        }
                        sb.Append("          ]");
                    }
                    else
                    {
                        sb.Append("]");
                    }
                    sb.AppendLine();
                    sb.Append("        }");
                    if (s < n.Sections.Count - 1) sb.Append(",");
                    sb.AppendLine();
                }
                sb.AppendLine("      ],");

                AppendProp(sb, 6, "themeId", n.ThemeId ?? "cream", true);
                AppendNumberProp(sb, 6, "left", Math.Round(n.Left, 1), true);
                AppendNumberProp(sb, 6, "top", Math.Round(n.Top, 1), true);
                AppendNumberProp(sb, 6, "width", Math.Round(n.Width, 1), true);
                AppendNumberProp(sb, 6, "height", Math.Round(n.Height, 1), true);
                AppendNumberProp(sb, 6, "opacity", Math.Round(n.Opacity, 2), true);
                AppendNumberProp(sb, 6, "fontSize", Math.Round(n.FontSize, 1), true);
                AppendBoolProp(sb, 6, "topmost", n.Topmost, true);
                AppendBoolProp(sb, 6, "hidden", n.Hidden, true);
                AppendBoolProp(sb, 6, "collapsed", n.Collapsed, true);
                AppendNumberProp(sb, 6, "tailTop", Math.Round(n.TailTop, 1), true);
                AppendProp(sb, 6, "updatedAt", n.UpdatedAt ?? string.Empty, false);

                sb.Append("    }");
                if (i < store.Notes.Count - 1) sb.Append(",");
                sb.AppendLine();
            }
            sb.AppendLine("  ]");
            sb.AppendLine("}");
            return sb.ToString();
        }

        private static void AppendProp(StringBuilder sb, int indent, string name, string val, bool comma)
        {
            sb.Append(new string(' ', indent)).Append('"').Append(name).Append("\": ");
            AppendJsonString(sb, val ?? string.Empty);
            if (comma) sb.Append(",");
            sb.AppendLine();
        }

        private static void AppendBoolProp(StringBuilder sb, int indent, string name, bool val, bool comma)
        {
            sb.Append(new string(' ', indent)).Append('"').Append(name).Append("\": ").Append(val ? "true" : "false");
            if (comma) sb.Append(",");
            sb.AppendLine();
        }

        private static void AppendNumberProp(StringBuilder sb, int indent, string name, double val, bool comma)
        {
            sb.Append(new string(' ', indent)).Append('"').Append(name).Append("\": ")
              .Append(val.ToString(CultureInfo.InvariantCulture));
            if (comma) sb.Append(",");
            sb.AppendLine();
        }

        private static void AppendJsonString(StringBuilder sb, string s)
        {
            sb.Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                        {
                            sb.Append("\\u").Append(((int)c).ToString("x4"));
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            sb.Append('"');
        }

        private static string GetString(Dictionary<string, object> dict, string key, string fallback)
        {
            object v;
            if (dict.TryGetValue(key, out v) && v != null)
            {
                return Convert.ToString(v, CultureInfo.InvariantCulture);
            }
            return fallback;
        }

        private static bool GetBool(Dictionary<string, object> dict, string key, bool fallback)
        {
            object v;
            if (dict.TryGetValue(key, out v) && v != null)
            {
                try { return Convert.ToBoolean(v, CultureInfo.InvariantCulture); }
                catch { return fallback; }
            }
            return fallback;
        }

        private static double GetDouble(Dictionary<string, object> dict, string key, double fallback)
        {
            object v;
            if (dict.TryGetValue(key, out v) && v != null)
            {
                try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); }
                catch { return fallback; }
            }
            return fallback;
        }

        private static double Clamp(double v, double min, double max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }
}
