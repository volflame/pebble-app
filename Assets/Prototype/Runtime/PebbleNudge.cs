using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
#if UNITY_IOS && !UNITY_EDITOR
using Unity.Notifications.iOS;
#endif

namespace Pebble.Prototype
{
    /// <summary>
    /// The daily nudge: a real iOS notification ("pebble." · "pick up your pebble today!") every day at the nudge time,
    /// moved past quiet hours (sleep and work, every day) when it falls inside them, and cancelled when the nudge is off. Settings live in
    /// the flow variables (so settings 22 shows them) and in PlayerPrefs (so they survive a restart). The phone owns them.
    /// The nudge and quiet hours start off; times are hours and minutes.
    /// In the Editor, "nudge in 5 s" (wizard) shows a notification banner on the phone view instead.
    /// </summary>
    public static class PebbleNudge
    {
        public const int DefaultHour = 19, DefaultQuietFrom = 22, DefaultQuietTo = 8, DefaultWorkFrom = 9, DefaultWorkTo = 17;
        public const string Title = "pebble.";
        public const string Body = "pick up your pebble today!";
        const string DailyId = "pebble.nudge.daily";
        const string TestId = "pebble.nudge.test";
        const string PrefPrefix = "pebble.settings.";
        static readonly string[] Saved =
        {
            "nudge_off", "nudge_hour", "nudge_minute", "quiet_hours_off", "quiet_from", "quiet_from_minute", "quiet_to", "quiet_to_minute",
            "work_from", "work_from_minute", "work_to", "work_to_minute"
        };

        /// <summary>The settings PebbleNudge keeps between launches (PlayerPrefs "pebble.settings." + key).</summary>
        public static IReadOnlyList<string> SavedKeys => Saved;

        static string scheduled;
        /// <summary>Bumped whenever the wanted schedule changes, so a schedule still waiting on permission is dropped
        /// once a newer one (or "off") replaces it.</summary>
        static int generation;
#if UNITY_IOS && !UNITY_EDITOR
        /// <summary>null until iOS has answered; asked once at a time.</summary>
        static bool? authorized;
        static bool asking;
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            scheduled = null;
            generation = 0;
#if UNITY_IOS && !UNITY_EDITOR
            authorized = null;
            asking = false;
#endif
        }

        /// <summary>
        /// The app is back in front: if notifications weren't allowed, ask iOS again (it doesn't prompt twice, it just
        /// says whether they were turned on in Settings meanwhile) and schedule the nudge if they now are.
        /// </summary>
        public static void Resume()
        {
#if UNITY_IOS && !UNITY_EDITOR
            if (authorized == true || asking) return;
            authorized = null;
            scheduled = null;
#endif
        }

        public static int HourOf(IFlow f, string variable, int fallback) =>
            int.TryParse(f.S(variable), NumberStyles.Integer, CultureInfo.InvariantCulture, out var h) ? (h % 24 + 24) % 24 : fallback;

        public static int NudgeHour(IFlow f) => HourOf(f, "nudge_hour", DefaultHour);
        public static int QuietFrom(IFlow f) => HourOf(f, "quiet_from", DefaultQuietFrom);
        public static int QuietTo(IFlow f) => HourOf(f, "quiet_to", DefaultQuietTo);
        public static int WorkFrom(IFlow f) => HourOf(f, "work_from", DefaultWorkFrom);
        public static int WorkTo(IFlow f) => HourOf(f, "work_to", DefaultWorkTo);

        /// <summary>A minute variable (0-59); times start on the hour.</summary>
        public static int MinuteOf(IFlow f, string variable) =>
            int.TryParse(f.S(variable), NumberStyles.Integer, CultureInfo.InvariantCulture, out var m) ? Mathf.Clamp(m, 0, 59) : 0;

        /// <summary>"7:00 pm", "12:05 am".</summary>
        public static string Clock(int hour, int minute)
        {
            hour = (hour % 24 + 24) % 24;
            var h = hour % 12 == 0 ? 12 : hour % 12;
            return $"{h}:{minute:00} {(hour < 12 ? "am" : "pm")}";
        }

        /// <summary>"7pm", "12am", "10am".</summary>
        public static string Clock(int hour)
        {
            hour = (hour % 24 + 24) % 24;
            return hour == 0 ? "12am" : hour < 12 ? hour + "am" : hour == 12 ? "12pm" : (hour - 12) + "pm";
        }

        /// <summary>
        /// Whether a time falls in quiet hours that run from <paramref name="from"/> to <paramref name="to"/> (across midnight
        /// too). Hours, or minutes after midnight, as long as all three are the same.
        /// </summary>
        public static bool InQuiet(int hour, int from, int to) =>
            from != to && (from < to ? hour >= from && hour < to : hour >= from || hour < to);

        /// <summary>When the nudge goes off: its time, or the end of quiet hours if they are on and it falls inside them (same units as InQuiet).</summary>
        public static int FireHour(int hour, bool quietOn, int from, int to) => quietOn && InQuiet(hour, from, to) ? to : hour;

        /// <summary>
        /// When the nudge goes off, given several quiet ranges (same units throughout): its time, moved to the end of any
        /// range it falls in, again until it is clear of all of them (if they cover the whole day, the last move wins).
        /// </summary>
        public static int FireTime(int time, bool quietOn, params (int From, int To)[] ranges)
        {
            if (!quietOn) return time;
            for (var pass = 0; pass <= ranges.Length; pass++)
            {
                var moved = false;
                foreach (var r in ranges)
                {
                    if (!InQuiet(time, r.From, r.To)) continue;
                    time = r.To;
                    moved = true;
                }
                if (!moved) break;
            }
            return time;
        }

        /// <summary>When the nudge goes off, in minutes after midnight: clear of sleep and work quiet hours (both every day).</summary>
        public static int FireTime(IFlow f) => FireTime(NudgeHour(f) * 60 + MinuteOf(f, "nudge_minute"), !f.B("quiet_hours_off"),
            (QuietFrom(f) * 60 + MinuteOf(f, "quiet_from_minute"), QuietTo(f) * 60 + MinuteOf(f, "quiet_to_minute")),
            (WorkFrom(f) * 60 + MinuteOf(f, "work_from_minute"), WorkTo(f) * 60 + MinuteOf(f, "work_to_minute")));

        /// <summary>Puts saved settings into a fresh set of flow variables (the phone, at every restart).</summary>
        public static void Load(Dictionary<string, object> vars)
        {
            foreach (var key in Saved)
            {
                if (!PlayerPrefs.HasKey(PrefPrefix + key)) continue;
                var value = PlayerPrefs.GetString(PrefPrefix + key);
                if (key.EndsWith("_off", StringComparison.Ordinal)) vars[key] = value == "1";
                else vars[key] = value;
            }
        }

        /// <summary>Forgets the saved nudge and quiet-hours settings (the wizard's "erase everything").</summary>
        public static void Forget()
        {
            foreach (var key in Saved) PlayerPrefs.DeleteKey(PrefPrefix + key);
            PlayerPrefs.Save();
            scheduled = null;
            generation++;
        }

        public static void Save(IFlow f)
        {
            foreach (var key in Saved)
                PlayerPrefs.SetString(PrefPrefix + key, key.EndsWith("_off", StringComparison.Ordinal) ? (f.B(key) ? "1" : "0") : f.S(key));
            PlayerPrefs.Save();
        }

        /// <summary>Keeps the scheduled daily notification in step with the settings (cheap to call often).</summary>
        public static void Sync(MonoBehaviour host, IFlow f)
        {
            var on = !f.B("nudge_off");
            var time = FireTime(f);
            var hour = time / 60;
            var minute = time % 60;
            var want = on ? time.ToString(CultureInfo.InvariantCulture) : "off";
            if (want == scheduled) return;
            scheduled = want;
            var gen = ++generation;
#if UNITY_IOS && !UNITY_EDITOR
            iOSNotificationCenter.RemoveScheduledNotification(DailyId);
            // Local time, every day (no year, month or day), replacing any earlier one with the same id.
            if (on) host.StartCoroutine(Authorized(() =>
            {
                if (gen != generation) return;
                iOSNotificationCenter.ScheduleNotification(Make(DailyId,
                    new iOSNotificationCalendarTrigger { Hour = hour, Minute = minute, Second = 0, UtcTime = false, Repeats = true }));
            }));
#endif
            Debug.Log(on ? $"[pebble] daily nudge scheduled for {Clock(hour, minute)} every day." : "[pebble] daily nudge off.");
        }

        /// <summary>Wizard: a nudge in 5 seconds, to try it (lock the phone to see it on the lock screen).</summary>
        public static void SendTest(PebblePrototypePlayer player)
        {
#if UNITY_IOS && !UNITY_EDITOR
            player.StartCoroutine(Authorized(() => iOSNotificationCenter.ScheduleNotification(Make(TestId,
                new iOSNotificationTimeIntervalTrigger { TimeInterval = TimeSpan.FromSeconds(5), Repeats = false }))));
#else
            player.StartCoroutine(EditorBanner(player));
#endif
            Debug.Log("[pebble] test nudge in 5 s.");
        }

        static IEnumerator EditorBanner(PebblePrototypePlayer player)
        {
            yield return new WaitForSecondsRealtime(5f);
            player.ShowNudgeBanner(Title, Body);
        }

#if UNITY_IOS && !UNITY_EDITOR
        static iOSNotification Make(string id, iOSNotificationTrigger trigger) => new iOSNotification
        {
            Identifier = id,
            Title = Title,
            Body = Body,
            ShowInForeground = true,
            ForegroundPresentationOption = PresentationOption.Banner | PresentationOption.List | PresentationOption.Sound,
            CategoryIdentifier = "nudge",
            ThreadIdentifier = "nudge",
            Trigger = trigger
        };

        /// <summary>
        /// Asks for permission to show notifications (iOS prompts the first time only; one request at a time), then runs
        /// <paramref name="then"/> if allowed.
        /// </summary>
        static IEnumerator Authorized(Action then)
        {
            while (asking) yield return null;
            if (authorized == null)
            {
                asking = true;
                using (var req = new AuthorizationRequest(AuthorizationOption.Alert | AuthorizationOption.Badge | AuthorizationOption.Sound, false))
                {
                    while (!req.IsFinished) yield return null;
                    authorized = req.Granted;
                    if (!req.Granted) Debug.LogWarning($"[pebble] notifications not allowed ({req.Error}); turn them on in Settings > pebble.");
                }
                asking = false;
            }
            if (authorized == true) then();
        }
#endif
    }
}
