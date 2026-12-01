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
    /// The daily nudge: a real iOS notification ("pebble." · today's prompt is waiting) every day at the nudge time,
    /// moved to the end of quiet hours when it falls inside them, and cancelled when the nudge is off. Settings live in
    /// the flow variables (so settings 22 shows them) and in PlayerPrefs (so they survive a restart). The phone owns them.
    /// In the Editor, "nudge in 5 s" (wizard) shows a notification banner on the phone view instead.
    /// </summary>
    public static class PebbleNudge
    {
        public const int DefaultHour = 19, DefaultQuietFrom = 22, DefaultQuietTo = 8;
        public const string Title = "pebble.";
        public const string Body = "a few minutes is plenty. today's prompt is waiting.";
        const string DailyId = "pebble.nudge.daily";
        const string TestId = "pebble.nudge.test";
        const string PrefPrefix = "pebble.settings.";
        static readonly string[] Saved = { "nudge_off", "nudge_hour", "quiet_hours_off", "quiet_from", "quiet_to" };

        static string scheduled;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => scheduled = null;
#if UNITY_IOS && !UNITY_EDITOR
        static bool authorized;
#endif

        public static int HourOf(IFlow f, string variable, int fallback) =>
            int.TryParse(f.S(variable), NumberStyles.Integer, CultureInfo.InvariantCulture, out var h) ? (h % 24 + 24) % 24 : fallback;

        public static int NudgeHour(IFlow f) => HourOf(f, "nudge_hour", DefaultHour);
        public static int QuietFrom(IFlow f) => HourOf(f, "quiet_from", DefaultQuietFrom);
        public static int QuietTo(IFlow f) => HourOf(f, "quiet_to", DefaultQuietTo);

        /// <summary>"7pm", "12am", "10am".</summary>
        public static string Clock(int hour)
        {
            hour = (hour % 24 + 24) % 24;
            return hour == 0 ? "12am" : hour < 12 ? hour + "am" : hour == 12 ? "12pm" : (hour - 12) + "pm";
        }

        /// <summary>Whether an hour falls in quiet hours that run from <paramref name="from"/> to <paramref name="to"/> (across midnight too).</summary>
        public static bool InQuiet(int hour, int from, int to) =>
            from != to && (from < to ? hour >= from && hour < to : hour >= from || hour < to);

        /// <summary>When the nudge goes off: its hour, or the end of quiet hours if they are on and it falls inside them.</summary>
        public static int FireHour(int hour, bool quietOn, int from, int to) => quietOn && InQuiet(hour, from, to) ? to : hour;

        public static int FireHour(IFlow f) => FireHour(NudgeHour(f), !f.B("quiet_hours_off"), QuietFrom(f), QuietTo(f));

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
            var hour = FireHour(f);
            var want = on ? hour.ToString(CultureInfo.InvariantCulture) : "off";
            if (want == scheduled) return;
            scheduled = want;
#if UNITY_IOS && !UNITY_EDITOR
            iOSNotificationCenter.RemoveScheduledNotification(DailyId);
            if (on) host.StartCoroutine(Authorized(() => iOSNotificationCenter.ScheduleNotification(Make(DailyId,
                new iOSNotificationCalendarTrigger { Hour = hour, Minute = 0, Second = 0, Repeats = true }))));
#endif
            Debug.Log(on ? $"[pebble] daily nudge scheduled for {Clock(hour)} every day." : "[pebble] daily nudge off.");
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

        /// <summary>Asks once for permission to show notifications, then runs <paramref name="then"/> if allowed.</summary>
        static IEnumerator Authorized(Action then)
        {
            if (!authorized)
            {
                using (var req = new AuthorizationRequest(AuthorizationOption.Alert | AuthorizationOption.Badge | AuthorizationOption.Sound, false))
                {
                    while (!req.IsFinished) yield return null;
                    authorized = req.Granted;
                    if (!authorized) Debug.LogWarning($"[pebble] notifications not allowed ({req.Error}).");
                }
            }
            if (authorized) then();
        }
#endif
    }
}
