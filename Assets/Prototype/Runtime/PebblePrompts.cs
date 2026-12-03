using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace Pebble.Prototype
{
    /// <summary>
    /// The prompt bank. It lives in a Google Sheet published to the web as CSV (File ▸ Share ▸ Publish to web ▸ the
    /// prompts sheet ▸ Comma-separated values), one prompt per row in a column headed "prompt" (or the first column
    /// when no column has that header). Each launch the phone downloads the sheet and saves a copy on the phone; when it
    /// can't (offline, a 5-second timeout, the sheet unpublished) it uses the last copy, and before any download the
    /// list built into the app (Resources/prompts.csv, the same format). The slate never downloads it: the phone sends
    /// the picked prompt over with the other variables.
    /// Each day the four pebbles on pick a prompt hide four different prompts, taken in turn from a fixed shuffle of the
    /// bank, so a prompt comes back only once the whole bank has been used.
    /// </summary>
    public static class PebblePrompts
    {
        /// <summary>The sheet's published CSV link. Empty: the app uses the built-in list only.</summary>
        public const string SheetUrl =
            "https://docs.google.com/spreadsheets/d/e/2PACX-1vTgxv28NHpgFEEmMhOWED6ET0Y-fBXPWQ9aXji-FGzcnh0pQBcELVegVhTi6V0fQqrkwu7xHwoYRSmx/pub?gid=0&single=true&output=csv";
        /// <summary>Used when the bank is empty.</summary>
        public const string FallbackPrompt = "draw a muscular butterfly";
        const string BuiltIn = "prompts";
        const string CacheFile = "prompts.csv";
        const int TimeoutSeconds = 5;
        const int ShuffleSeed = 147;
        static readonly DateTime FirstDay = new DateTime(2026, 1, 1);

        static List<string> bank;
        static int[] order;
        static bool fetched;

        /// <summary>Where the prompts in use came from: "sheet", "saved copy", "built in" or "test".</summary>
        public static string Source { get; private set; } = "built in";

        /// <summary>For the wizard: how many prompts and where they came from.</summary>
        public static string Status => $"{Bank.Count} prompt{(Bank.Count == 1 ? string.Empty : "s")} ({Source})";

        public static IReadOnlyList<string> Bank
        {
            get
            {
                if (bank == null) LoadLocal();
                return bank;
            }
        }

        static string CachePath => Path.Combine(Application.persistentDataPath, CacheFile);

        // Fresh each Play session, even with domain reload off.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            bank = null;
            order = null;
            fetched = false;
            Source = "built in";
        }

        /// <summary>Use the copy saved from the last download, else the built-in list.</summary>
        public static void LoadLocal()
        {
            try
            {
                if (File.Exists(CachePath))
                {
                    var saved = Parse(File.ReadAllText(CachePath));
                    if (saved.Count > 0)
                    {
                        Use(saved, "saved copy");
                        return;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[pebble] prompts: couldn't read the saved copy ({e.Message}).");
            }
            var asset = Resources.Load<TextAsset>(BuiltIn);
            Use(asset != null ? Parse(asset.text) : new List<string>(), "built in");
        }

        /// <summary>Tests: put this list in use.</summary>
        public static void Use(IList<string> prompts, string source)
        {
            bank = new List<string>(prompts);
            order = null;
            Source = source;
        }

        /// <summary>Phone, once per launch: download the sheet; on success use it and save a copy for next time.</summary>
        public static void FetchOnce()
        {
            if (fetched) return;
            fetched = true;
            if (bank == null) LoadLocal();
            if (string.IsNullOrWhiteSpace(SheetUrl))
            {
                Debug.Log($"[pebble] prompts: no sheet link set; using {Status}.");
                return;
            }
            var request = UnityWebRequest.Get(SheetUrl);
            request.timeout = TimeoutSeconds;
            request.SendWebRequest().completed += _ =>
            {
                try
                {
                    if (request.result != UnityWebRequest.Result.Success)
                    {
                        Debug.Log($"[pebble] prompts: sheet not reached ({request.error}); using {Status}.");
                        return;
                    }
                    var text = request.downloadHandler.text;
                    var prompts = Parse(text);
                    if (prompts.Count == 0)
                    {
                        Debug.LogWarning($"[pebble] prompts: the sheet has no prompts (is it published as CSV?); using {Status}.");
                        return;
                    }
                    File.WriteAllText(CachePath, text);
                    // The self-test's stand-in bank stays in place until the test puts the real one back.
                    if (Source == "test") return;
                    Use(prompts, "sheet");
                    Debug.Log($"[pebble] prompts: {Status}.");
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[pebble] prompts: {e.Message}; using {Status}.");
                }
                finally
                {
                    request.Dispose();
                }
            };
        }

        /// <summary>The prompt hidden in pebble <paramref name="pebble"/> (0-3) on <paramref name="day"/>.</summary>
        public static string ForPebble(int pebble, DateTime day)
        {
            var prompts = Bank;
            if (prompts.Count == 0) return FallbackPrompt;
            if (order == null || order.Length != prompts.Count) order = Shuffle(prompts.Count);
            var slot = ((long)(day.Date - FirstDay).Days * 4 + pebble) % prompts.Count;
            if (slot < 0) slot += prompts.Count;
            return prompts[order[slot]];
        }

        static int[] Shuffle(int count)
        {
            var o = new int[count];
            for (var i = 0; i < count; i++) o[i] = i;
            var random = new System.Random(ShuffleSeed);
            for (var i = count - 1; i > 0; i--)
            {
                var j = random.Next(i + 1);
                (o[i], o[j]) = (o[j], o[i]);
            }
            return o;
        }

        /// <summary>
        /// The prompts in a CSV: the column headed "prompt" (header row skipped), else the first column. Blank cells and
        /// repeats are dropped, and the first letter is lowercased to match the app ("Draw a cat" reads "draw a cat"). An
        /// HTML page (Google's sign-in page for an unpublished sheet) gives none.
        /// </summary>
        public static List<string> Parse(string csv)
        {
            var prompts = new List<string>();
            if (string.IsNullOrEmpty(csv)) return prompts;
            csv = csv.TrimStart('﻿');
            if (csv.TrimStart().StartsWith("<", StringComparison.Ordinal)) return prompts;
            var rows = Rows(csv);
            if (rows.Count == 0) return prompts;
            var column = rows[0].FindIndex(c => c.Trim().Equals("prompt", StringComparison.OrdinalIgnoreCase)
                                                 || c.Trim().Equals("prompts", StringComparison.OrdinalIgnoreCase));
            var first = column >= 0 ? 1 : 0;
            if (column < 0) column = 0;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var r = first; r < rows.Count; r++)
            {
                if (column >= rows[r].Count) continue;
                var p = rows[r][column].Trim();
                if (p.Length > 0) p = char.ToLowerInvariant(p[0]) + p.Substring(1);
                if (p.Length > 0 && seen.Add(p)) prompts.Add(p);
            }
            return prompts;
        }

        /// <summary>RFC 4180 rows: quoted fields may hold commas, line breaks and doubled quotes.</summary>
        static List<List<string>> Rows(string csv)
        {
            var rows = new List<List<string>>();
            var row = new List<string>();
            var field = new StringBuilder();
            var quoted = false;
            for (var i = 0; i < csv.Length; i++)
            {
                var c = csv[i];
                if (quoted)
                {
                    if (c != '"') field.Append(c);
                    else if (i + 1 < csv.Length && csv[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else quoted = false;
                }
                else if (c == '"') quoted = true;
                else if (c == ',')
                {
                    row.Add(field.ToString());
                    field.Clear();
                }
                else if (c == '\r' || c == '\n')
                {
                    if (c == '\r' && i + 1 < csv.Length && csv[i + 1] == '\n') i++;
                    row.Add(field.ToString());
                    field.Clear();
                    rows.Add(row);
                    row = new List<string>();
                }
                else field.Append(c);
            }
            if (field.Length > 0 || row.Count > 0)
            {
                row.Add(field.ToString());
                rows.Add(row);
            }
            return rows;
        }
    }
}
