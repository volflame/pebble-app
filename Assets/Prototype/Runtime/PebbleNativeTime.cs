using System;
#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif
using UnityEngine;

namespace Pebble.Prototype
{
    /// <summary>
    /// iOS's own time wheel (a UIDatePicker in a sheet, Plugins/iOS/PebbleTimePicker.mm), for setting the daily nudge and
    /// quiet hours on the iPhone. It ticks with a haptic click as each hour or minute passes, like the Clock app. The Editor
    /// (and any other platform) uses the hi-fi's own wheels instead: <see cref="Available"/> is false there.
    /// </summary>
    public static class PebbleNativeTime
    {
        static Action<int, int> changed;
        static Action closed;

        /// <summary>Whether the native wheel is there (an iOS build).</summary>
        public static bool Available
        {
            get
            {
#if UNITY_IOS && !UNITY_EDITOR
                return true;
#else
                return false;
#endif
            }
        }

        /// <summary>Whether a native sheet is open.</summary>
        public static bool Showing { get; private set; }

        /// <summary>
        /// Opens the sheet titled <paramref name="title"/> at <paramref name="hour"/> (0-23) : <paramref name="minute"/>.
        /// <paramref name="onChanged"/> gets each time the wheels settle on; <paramref name="onClosed"/> runs once when the
        /// sheet goes ("done", or swiped down). Not called after <see cref="Close"/>.
        /// </summary>
        public static void Show(string title, int hour, int minute, Action<int, int> onChanged, Action onClosed)
        {
            Close();
            changed = onChanged;
            closed = onClosed;
            Showing = true;
#if UNITY_IOS && !UNITY_EDITOR
            PebbleShowTimePicker(title ?? string.Empty, Mathf.Clamp(hour, 0, 23), Mathf.Clamp(minute, 0, 59), ChangedCallback, ClosedCallback);
#endif
        }

        /// <summary>Closes an open sheet without calling its callbacks.</summary>
        public static void Close()
        {
            changed = null;
            closed = null;
            if (!Showing) return;
            Showing = false;
#if UNITY_IOS && !UNITY_EDITOR
            PebbleCloseTimePicker();
#endif
        }

#if UNITY_IOS && !UNITY_EDITOR
        delegate void TimeChanged(int hour, int minute);
        delegate void TimeClosed();

        // Kept in static fields so the delegates handed to native code are never collected.
        static readonly TimeChanged ChangedCallback = OnChanged;
        static readonly TimeClosed ClosedCallback = OnClosed;

        [DllImport("__Internal")]
        static extern void PebbleShowTimePicker(string title, int hour, int minute, TimeChanged onChanged, TimeClosed onClosed);

        [DllImport("__Internal")]
        static extern void PebbleCloseTimePicker();

        // UIKit calls these on the main thread, which is Unity's on iOS.
        [AOT.MonoPInvokeCallback(typeof(TimeChanged))]
        static void OnChanged(int hour, int minute) => changed?.Invoke(hour, minute);

        [AOT.MonoPInvokeCallback(typeof(TimeClosed))]
        static void OnClosed()
        {
            var c = closed;
            changed = null;
            closed = null;
            Showing = false;
            c?.Invoke();
        }
#endif
    }
}
