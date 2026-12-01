using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pebble.Prototype
{
    /// <summary>
    /// Settings (22): without a slate, everything below "my slates" is greyed out and doesn't respond; the daily nudge
    /// time and the quiet hours can be set (tap the setting's name); the timer note no longer contradicts itself.
    /// </summary>
    public static partial class PebbleHifi
    {
        const string SettingsKey = "22-slate---timer";
        static readonly int[][] SettingsBelowSlates = { new[] { 0, 0, 7 }, new[] { 0, 0, 9 }, new[] { 0, 0, 11 }, new[] { 0, 0, 13 } };
        static readonly int[] NudgeRow = { 0, 0, 13, 0 }, QuietRow = { 0, 0, 13, 1 };

        /// <summary>The time steppers: tap name, variable, step in hours, default hour.</summary>
        static readonly (string Name, string Variable, int Step, int Default)[] TimeSteppers =
        {
            ("btn: nudge earlier", "nudge_hour", -1, PebbleNudge.DefaultHour),
            ("btn: nudge later", "nudge_hour", 1, PebbleNudge.DefaultHour),
            ("btn: quiet start earlier", "quiet_from", -1, PebbleNudge.DefaultQuietFrom),
            ("btn: quiet start later", "quiet_from", 1, PebbleNudge.DefaultQuietFrom),
            ("btn: quiet end earlier", "quiet_to", -1, PebbleNudge.DefaultQuietTo),
            ("btn: quiet end later", "quiet_to", 1, PebbleNudge.DefaultQuietTo),
        };

        static void ApplySettings(Dictionary<string, Board> boards)
        {
            var settings = boards[SettingsKey];
            foreach (var key in new[] { SettingsKey, "22b-slate-settings--not-connected" })
                boards[key].Decorate(new LabelDecorator("the timer is a hard stop", (n, _) => "when time's up, you can add a minute or two if you need it."));
            settings.Decorate(new LabelDecorator("daily nudge", (n, _) => "daily nudge · " + PebbleNudge.Clock(PebbleNudge.NudgeHour(n))));
            settings.Decorate(new LabelDecorator("quiet hours", (n, _) =>
                $"quiet hours · {PebbleNudge.Clock(PebbleNudge.QuietFrom(n))} – {PebbleNudge.Clock(PebbleNudge.QuietTo(n))}"));

            var times = new SettingsTimesDecorator();
            settings.Decorate(times);
            var part = settings.PhoneParts[0];
            settings.OnTap("btn: nudge time", part, v => times.Element(v, "nudge"), f => f.Set("times_open", f.S("times_open") == "nudge" ? string.Empty : "nudge"));
            settings.OnTap("btn: quiet hours", part, v => times.Element(v, "quiet"), f => f.Set("times_open", f.S("times_open") == "quiet" ? string.Empty : "quiet"));
            foreach (var stepper in TimeSteppers)
            {
                var t = stepper;
                settings.OnTap(t.Name, part, v => times.Element(v, t.Name), f =>
                {
                    f.Set(t.Variable, (((PebbleNudge.HourOf(f, t.Variable, t.Default) + t.Step) % 24 + 24) % 24).ToString());
                    PebbleNudge.Save(f);
                });
            }

            foreach (var tap in settings.Taps)
            {
                var run = tap.Run;
                // The nudge and quiet-hours switches are kept (they schedule the notification).
                if (tap.Name == "switch: daily nudge" || tap.Name == "switch: quiet hours")
                {
                    var toggle = run;
                    run = f =>
                    {
                        toggle(f);
                        PebbleNudge.Save(f);
                    };
                }
                // Without a slate, the timer, switches and times are greyed out and don't respond.
                if (tap.Name.StartsWith("switch: ", System.StringComparison.Ordinal) || tap.Name == "btn: 3 min" || tap.Name == "btn: 5 min"
                    || tap.Name == "btn: 10 min" || tap.Name == "btn: nudge time" || tap.Name == "btn: quiet hours"
                    || System.Array.Exists(TimeSteppers, x => x.Name == tap.Name))
                {
                    var live = run;
                    run = f =>
                    {
                        if (f.B("paired")) live(f);
                    };
                }
                tap.Run = run;
            }
        }

        /// <summary>
        /// Settings 22: the time editors under "daily nudge" and "quiet hours" (open one at a time, "times_open"), and
        /// the greyed-out look without a slate.
        /// </summary>
        sealed class SettingsTimesDecorator : IBoardDecorator
        {
            const float Dimmed = 0.4f;

            sealed class State
            {
                public VisualElement NudgeColumn, QuietColumn, NudgeEditor, QuietEditor;
                public readonly Dictionary<string, VisualElement> Buttons = new Dictionary<string, VisualElement>();
                public readonly Dictionary<string, Label> Values = new Dictionary<string, Label>();
                public readonly List<VisualElement> Dim = new List<VisualElement>();
            }

            public IEnumerable<int[]> Paths
            {
                get
                {
                    yield return Append(NudgeRow, 0);
                    yield return Append(QuietRow, 0);
                    foreach (var p in SettingsBelowSlates) yield return p;
                }
            }

            public VisualElement Element(BoardView v, string which)
            {
                if (!(v.Data.TryGetValue(this, out var o) && o is State st)) return null;
                if (which == "nudge") return st.NudgeColumn;
                if (which == "quiet") return st.QuietColumn;
                return st.Buttons.TryGetValue(which, out var b) ? b : null;
            }

            public void Attach(BoardView v)
            {
                if (!v.IsPhone) return;
                // The settings rows put each switch's name and description in a column; that column is the tap target.
                var st = new State
                {
                    NudgeColumn = (v.Get(Append(NudgeRow, 0)) as VisualElement)?.parent,
                    QuietColumn = (v.Get(Append(QuietRow, 0)) as VisualElement)?.parent
                };
                if (st.NudgeColumn == null || st.QuietColumn == null) return;
                st.NudgeEditor = Editor(st, ("at", "nudge_hour", "btn: nudge earlier", "btn: nudge later"));
                st.QuietEditor = Editor(st, ("from", "quiet_from", "btn: quiet start earlier", "btn: quiet start later"),
                    ("to", "quiet_to", "btn: quiet end earlier", "btn: quiet end later"));
                st.NudgeColumn.Add(st.NudgeEditor);
                st.QuietColumn.Add(st.QuietEditor);
                foreach (var p in SettingsBelowSlates)
                    if (v.Get(p) is VisualElement e) st.Dim.Add(e);
                v.Data[this] = st;
                Refresh(v);
            }

            static VisualElement Editor(State st, params (string Word, string Variable, string Earlier, string Later)[] parts)
            {
                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                row.style.marginTop = 10f;
                row.style.display = DisplayStyle.None;
                for (var i = 0; i < parts.Length; i++)
                {
                    var p = parts[i];
                    var word = Small(p.Word, 15f, false);
                    word.style.marginLeft = i == 0 ? 0f : 18f;
                    word.style.marginRight = 8f;
                    row.Add(word);
                    var earlier = Step("−");
                    var later = Step("+");
                    var value = Small("", 17f, true);
                    value.style.minWidth = 50f;
                    value.style.unityTextAlign = TextAnchor.MiddleCenter;
                    row.Add(earlier);
                    row.Add(value);
                    row.Add(later);
                    st.Buttons[p.Earlier] = earlier;
                    st.Buttons[p.Later] = later;
                    st.Values[p.Variable] = value;
                }
                return row;
            }

            public void Refresh(BoardView v)
            {
                if (!(v.Data.TryGetValue(this, out var o) && o is State st)) return;
                var n = v.Node;
                var paired = n.B("paired");
                var open = paired ? n.S("times_open") : string.Empty;
                st.NudgeEditor.style.display = open == "nudge" ? DisplayStyle.Flex : DisplayStyle.None;
                st.QuietEditor.style.display = open == "quiet" ? DisplayStyle.Flex : DisplayStyle.None;
                foreach (var kv in st.Values)
                {
                    var fallback = kv.Key == "nudge_hour" ? PebbleNudge.DefaultHour : kv.Key == "quiet_from" ? PebbleNudge.DefaultQuietFrom : PebbleNudge.DefaultQuietTo;
                    kv.Value.text = PebbleNudge.Clock(PebbleNudge.HourOf(n, kv.Key, fallback));
                }
                foreach (var e in st.Dim) e.style.opacity = paired ? 1f : Dimmed;
            }

            static Label Small(string text, float size, bool heading)
            {
                var l = new Label(text);
                l.style.fontSize = size;
                l.style.color = InkColor;
                l.style.paddingLeft = 0f;
                l.style.paddingRight = 0f;
                l.style.marginLeft = 0f;
                l.style.marginRight = 0f;
                if (heading) Player?.SetHeadingFont(l);
                else Player?.SetUiFont(l);
                return l;
            }

            static VisualElement Step(string glyph)
            {
                var b = new VisualElement();
                var s = b.style;
                s.width = 32f;
                s.height = 32f;
                s.flexShrink = 0f;
                s.backgroundColor = Color.white;
                s.justifyContent = Justify.Center;
                s.alignItems = Align.Center;
                SetBorder(s, 2f, InkColor, 16f);
                var l = Small(glyph, 20f, true);
                l.style.unityTextAlign = TextAnchor.MiddleCenter;
                b.Add(l);
                return b;
            }
        }
    }
}
