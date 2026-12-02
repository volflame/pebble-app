using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pebble.Prototype
{
    /// <summary>What an interaction can do: read and write Figma-style variables, navigate, and drive the hi-fi timer and drawing.</summary>
    public interface IFlow
    {
        bool B(string variable);
        string S(string variable);
        void Set(string variable, bool value);
        void Set(string variable, string value);
        void Go(string boardKey, float fadeSeconds);

        void StartTimer();
        void StopTimer();
        /// <summary>Carry on a paused countdown (after "keep drawing").</summary>
        void ResumeTimer();
        void AddTime(float minutes);
        void ClearDrawing();
        /// <summary>Put the current drawing in my garden (sets 'kept').</summary>
        void KeepDrawing();
        /// <summary>Take the kept drawing out of my garden (clears 'kept').</summary>
        void TossKeptDrawing();
        /// <summary>Select (or, if already selected, unselect) one of the slates the phone can see.</summary>
        void SelectSlate(int index);
        /// <summary>Connect screen: ask the selected slate to pair (it confirms on the slate), then go to <paramref name="nextBoard"/>.</summary>
        void PairSelected(string nextBoard);
        /// <summary>Slate settings: ask the slate on row <paramref name="index"/> of "my slates" to pair, if it is nearby.</summary>
        void ChooseSlate(int index);
        /// <summary>Slate settings: stop using the slate in use.</summary>
        void Disconnect();
        /// <summary>A drawing was finished (kept or skipped): it adds a stone to the cairn.</summary>
        void RecordDrawing();
    }

    /// <summary>One tappable layer on a board.</summary>
    public sealed class Tap
    {
        public readonly string Name;
        public readonly int[] Path;
        public Action<IFlow> Run { get; set; }
        /// <summary>For an element the hi-fi adds (not in the Figma UXML); Path then only says which device the tap is on.</summary>
        public Func<BoardView, VisualElement> Element;
        /// <summary>How the screen changes when this tap changes it; unset: a push (back if the name says "back").</summary>
        public ScreenTransition? Transition;

        public Tap(string name, int[] path, Action<IFlow> run)
        {
            Name = name;
            Path = path;
            Run = run;
        }
    }

    /// <summary>Figma auto-layout spacing between children, which the UI Toolkit importer drops.</summary>
    public sealed class LayoutGap
    {
        public readonly int[] Path;
        public readonly bool Horizontal;
        public readonly float Spacing;
        /// <summary>Spacing between wrapped rows (0 when the frame doesn't wrap).</summary>
        public readonly float WrapSpacing;

        public LayoutGap(int[] path, bool horizontal, float spacing, float wrapSpacing)
        {
            Path = path;
            Horizontal = horizontal;
            Spacing = spacing;
            WrapSpacing = wrapSpacing;
        }
    }

    /// <summary>Hi-fi behaviour layered onto a Figma board (a live canvas, a drawing preview, ...).</summary>
    public interface IBoardDecorator
    {
        /// <summary>Paths this decorator reads; resolved before any decorator changes the tree.</summary>
        IEnumerable<int[]> Paths { get; }
        /// <summary>Called once each time the board is shown on a device.</summary>
        void Attach(BoardView view);
        /// <summary>Called whenever shared state changes while the board is showing.</summary>
        void Refresh(BoardView view);
    }

    /// <summary>
    /// One step of the Figma prototype: a 2000x1100 board that holds the phone screen and the slate screen.
    /// Paths are child-index paths into the board's UXML, counted from the TemplateContainer that
    /// VisualTreeAsset.Instantiate() returns, so [0] is the board frame itself.
    /// </summary>
    public sealed class Board
    {
        public static readonly Vector2 Size = new Vector2(2000f, 1100f);
        public static readonly Vector2 SlateOrigin = new Vector2(680f, 133f);
        public static readonly Vector2 PhoneSize = new Vector2(402f, 874f);
        public static readonly Vector2 SlateSize = new Vector2(1194f, 834f);

        public readonly string Key;
        public readonly string Title;
        public readonly Vector2 PhoneOrigin;
        public readonly List<int[]> PhoneParts = new List<int[]>();
        public readonly List<int[]> SlateParts = new List<int[]>();
        public readonly List<KeyValuePair<string, int[]>> VisibleIf = new List<KeyValuePair<string, int[]>>();
        public readonly List<KeyValuePair<string, int[]>> TextFrom = new List<KeyValuePair<string, int[]>>();
        public readonly List<int[]> MadimiLabels = new List<int[]>();
        public readonly List<Tap> Taps = new List<Tap>();
        public readonly List<LayoutGap> Gaps = new List<LayoutGap>();
        /// <summary>Figma text box heights (Figma line heights; UI Toolkit has no line-height).</summary>
        public readonly List<KeyValuePair<int[], float>> TextHeights = new List<KeyValuePair<int[], float>>();
        public readonly List<IBoardDecorator> Decorators = new List<IBoardDecorator>();

        /// <summary>Labels bound to the timer show the live countdown on this board.</summary>
        public bool LiveTimer;

        public float AfterSeconds { get; private set; } = -1f;
        public Action<IFlow> AfterAction { get; private set; }

        public Board(string key, string title, float phoneX, float phoneY)
        {
            Key = key;
            Title = title;
            PhoneOrigin = new Vector2(phoneX, phoneY);
        }

        public Board Phone(params int[] path) { PhoneParts.Add(path); return this; }
        public Board Slate(params int[] path) { SlateParts.Add(path); return this; }

        /// <summary>Show these layers only while the variable is true (Figma "visible" bound to a variable).</summary>
        public Board Visible(string variable, params int[][] paths)
        {
            foreach (var p in paths) VisibleIf.Add(new KeyValuePair<string, int[]>(variable, p));
            return this;
        }

        /// <summary>Label text comes from a string variable (Figma text bound to a variable).</summary>
        public Board Text(string variable, int[] path)
        {
            TextFrom.Add(new KeyValuePair<string, int[]>(variable, path));
            return this;
        }

        /// <summary>Figma auto-layout item spacing on a frame (and row spacing when it wraps).</summary>
        public Board Gap(int[] path, bool horizontal, float spacing, float wrapSpacing)
        {
            Gaps.Add(new LayoutGap(path, horizontal, spacing, wrapSpacing));
            return this;
        }

        /// <summary>Give these labels Figma's text box height, with the text centred in it the way Figma spreads leading.</summary>
        public Board TextHeight(float height, params int[][] paths)
        {
            foreach (var p in paths) TextHeights.Add(new KeyValuePair<int[], float>(p, height));
            return this;
        }

        /// <summary>Labels set in Madimi One. Every other label uses PoetsenOne.</summary>
        public Board Madimi(params int[][] paths) { MadimiLabels.AddRange(paths); return this; }

        public Board OnTap(string name, int[] path, Action<IFlow> run) { Taps.Add(new Tap(name, path, run)); return this; }

        /// <summary>A tap on an element a decorator adds. <paramref name="anchor"/> is a Figma path on the same device.</summary>
        public Board OnTap(string name, int[] anchor, Func<BoardView, VisualElement> element, Action<IFlow> run)
        {
            Taps.Add(new Tap(name, anchor, run) { Element = element });
            return this;
        }

        /// <summary>Figma "After delay" on the board frame.</summary>
        public Board After(float seconds, Action<IFlow> run)
        {
            AfterSeconds = seconds;
            AfterAction = run;
            return this;
        }

        public Board NoAfter()
        {
            AfterSeconds = -1f;
            AfterAction = null;
            return this;
        }

        public Board Decorate(IBoardDecorator decorator) { Decorators.Add(decorator); return this; }

        public IEnumerable<int[]> AllPaths()
        {
            foreach (var p in PhoneParts) yield return p;
            foreach (var p in SlateParts) yield return p;
            foreach (var t in Taps) yield return t.Path;
            foreach (var kv in VisibleIf) yield return kv.Value;
            foreach (var kv in TextFrom) yield return kv.Value;
            foreach (var p in MadimiLabels) yield return p;
            foreach (var g in Gaps) yield return g.Path;
            foreach (var kv in TextHeights) yield return kv.Key;
            foreach (var d in Decorators)
                foreach (var p in d.Paths) yield return p;
        }

        public static VisualElement Resolve(VisualElement root, int[] path)
        {
            var e = root;
            foreach (var i in path)
            {
                if (e == null || i < 0 || i >= e.hierarchy.childCount) return null;
                e = e.hierarchy[i];
            }
            return e;
        }

        public static bool IsUnder(int[] path, int[] prefix)
        {
            if (path.Length < prefix.Length) return false;
            for (var i = 0; i < prefix.Length; i++)
                if (path[i] != prefix[i]) return false;
            return true;
        }
    }

    /// <summary>A board as shown on one device. Element lookups are cached, so decorators may add elements without shifting paths.</summary>
    public sealed class BoardView
    {
        public readonly Board Board;
        public readonly VisualElement Layer;
        public readonly bool IsPhone;
        public readonly PebbleNode Node;
        /// <summary>The board's UXML, for decorators that copy a Figma layer.</summary>
        public VisualTreeAsset Source { get; set; }
        /// <summary>Per-view scratch space for decorators.</summary>
        public readonly Dictionary<object, object> Data = new Dictionary<object, object>();
        readonly Dictionary<string, VisualElement> cache = new Dictionary<string, VisualElement>();

        public BoardView(Board board, VisualElement layer, bool isPhone, PebbleNode node)
        {
            Board = board;
            Layer = layer;
            IsPhone = isPhone;
            Node = node;
        }

        public VisualElement Get(int[] path)
        {
            var key = string.Join(",", path);
            if (!cache.TryGetValue(key, out var e))
            {
                e = Board.Resolve(Layer, path);
                cache[key] = e;
            }
            return e;
        }

        /// <summary>The element a tap listens on.</summary>
        public VisualElement Resolve(Tap tap) => tap.Element != null ? tap.Element(this) : Get(tap.Path);

        public void Prefetch(IEnumerable<int[]> paths)
        {
            foreach (var p in paths) Get(p);
        }

        /// <summary>True when the path belongs to this device's half of the board.</summary>
        public bool IsMine(int[] path)
        {
            foreach (var p in IsPhone ? Board.SlateParts : Board.PhoneParts)
                if (Board.IsUnder(path, p)) return false;
            return true;
        }
    }
}
