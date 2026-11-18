using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pebble.Prototype
{
    /// <summary>
    /// Maps board keys to the UXML files the Figma connector imported into Assets/Figma/Mid-Fi--Copy.
    /// Filled in by Pebble > Build Prototype Scene.
    /// </summary>
    public sealed class PebbleScreenLibrary : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public string key;
            public VisualTreeAsset uxml;
        }

        [SerializeField] List<Entry> entries = new List<Entry>();
        Dictionary<string, VisualTreeAsset> lookup;

        public int Count => entries.Count;

        public VisualTreeAsset Get(string key)
        {
            if (lookup == null)
            {
                lookup = new Dictionary<string, VisualTreeAsset>();
                foreach (var e in entries)
                    if (e.uxml != null && !string.IsNullOrEmpty(e.key)) lookup[e.key] = e.uxml;
            }
            return lookup.TryGetValue(key, out var v) ? v : null;
        }

        public void SetEntries(IEnumerable<Entry> list)
        {
            entries = new List<Entry>(list);
            lookup = null;
        }

        void OnValidate() => lookup = null;
    }
}
