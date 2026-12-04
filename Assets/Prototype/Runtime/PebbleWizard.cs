using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pebble.Prototype
{
    /// <summary>
    /// Hidden facilitator controls ("wizard" in Wizard-of-Oz). Long-press the top-right corner of either device,
    /// or use the Wizard button in the Editor. Commands go to the phone, which owns the flow.
    /// </summary>
    public sealed class PebbleWizard
    {
        static readonly Color Ink = new Color32(0x2B, 0x2A, 0x28, 0xFF);
        static readonly Color Muted = new Color32(0x8A, 0x87, 0x84, 0xFF);

        readonly PebblePrototypePlayer player;
        public readonly VisualElement Root;
        readonly Label status;
        readonly Label milestoneStatus;
        readonly Toggle shortTimers;
        readonly Toggle paired;
        readonly VisualElement hostRow;
        readonly Button nudge;
        readonly Button erase;
        bool eraseArmed;
        readonly TextField hostField;
        readonly ScrollView jumpList;
        PebbleNode node;

        public bool IsOpen { get; private set; }

        public PebbleWizard(PebblePrototypePlayer player)
        {
            this.player = player;
            Root = new VisualElement();
            Root.style.position = Position.Absolute;
            Root.style.left = 0f;
            Root.style.top = 0f;
            Root.style.right = 0f;
            Root.style.bottom = 0f;
            Root.style.backgroundColor = new Color(0f, 0f, 0f, 0.45f);
            Root.style.alignItems = Align.Center;
            Root.style.justifyContent = Justify.Center;
            Root.style.display = DisplayStyle.None;
            Root.RegisterCallback<ClickEvent>(e =>
            {
                e.StopPropagation();
                if (e.target == Root) Close();
            });

            var card = new VisualElement();
            card.style.width = new Length(92f, LengthUnit.Percent);
            card.style.maxWidth = 560f;
            card.style.maxHeight = new Length(92f, LengthUnit.Percent);
            card.style.backgroundColor = Color.white;
            card.style.paddingLeft = 18f;
            card.style.paddingRight = 18f;
            card.style.paddingTop = 16f;
            card.style.paddingBottom = 16f;
            card.style.borderTopLeftRadius = 18f;
            card.style.borderTopRightRadius = 18f;
            card.style.borderBottomLeftRadius = 18f;
            card.style.borderBottomRightRadius = 18f;
            player.SetUiFont(card);
            Root.Add(card);

            var head = Row();
            var title = new Label("wizard");
            title.style.fontSize = 24f;
            title.style.color = Ink;
            title.style.flexGrow = 1f;
            player.SetHeadingFont(title);
            head.Add(title);
            head.Add(new Button(Close) { text = "close" });
            card.Add(head);

            status = new Label();
            status.style.whiteSpace = WhiteSpace.Normal;
            status.style.color = Muted;
            status.style.fontSize = 13f;
            status.style.marginBottom = 10f;
            card.Add(status);

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.style.flexShrink = 1f;
            card.Add(scroll);

            scroll.Add(Section("flow"));
            var flow = Row();
            flow.Add(new Button(() => Send("restart")) { text = "restart" });
            flow.Add(new Button(() => Send("timer end")) { text = "end timer" });
            flow.Add(new Button(() => Send("timer add 1")) { text = "+1 min" });
            // The daily nudge, right now: a real notification on the iPhone in 5 s (lock it to see it there), a
            // banner on the phone view in the Editor.
            nudge = new Button(() =>
            {
                PebbleNudge.SendTest(player);
                Close();
            }) { text = "nudge in 5 s" };
            flow.Add(nudge);
            // The first-time tutorial, again (it shows over home).
            flow.Add(new Button(() =>
            {
                PlayerPrefs.DeleteKey(PebbleHifi.WelcomedKey);
                Send("set welcome_step 1");
                Send("jump " + (node != null && node.B("paired") ? "04-home" : "01-home--not-connected"));
                Close();
            }) { text = "show the welcome again" });
            var days = Row();
            // "Tomorrow" dates new drawings a day later (the garden shows them as yesterday, etc.); "start over"
            // empties the cairn and the garden.
            days.Add(new Button(() => Send("day next")) { text = "pretend it's tomorrow" });
            days.Add(new Button(() => Send("day clear")) { text = "start over" });
            // Pairing: forget every slate this phone paired with, as if it were new.
            days.Add(new Button(() => Send("slates forget")) { text = "forget my slates" });
            // Back to a new install: every drawing, the garden, the cairn, my slates, the nudge and quiet-hours
            // settings, and the tutorial shows again. Asks for a second tap first.
            erase = new Button { text = "erase everything" };
            erase.clicked += () =>
            {
                if (!eraseArmed)
                {
                    eraseArmed = true;
                    erase.text = "tap again to erase everything";
                    erase.schedule.Execute(() =>
                    {
                        eraseArmed = false;
                        erase.text = "erase everything";
                    }).ExecuteLater(3000);
                    return;
                }
                eraseArmed = false;
                erase.text = "erase everything";
                Send("erase everything");
                Close();
            };
            days.Add(erase);
            scroll.Add(flow);
            scroll.Add(days);

            // Milestones: how many drawings are on the cairn (to see the dashed lines at each milestone reached),
            // reach a milestone now, or forget them all. Taking drawings away drops milestones they no longer reach.
            scroll.Add(Section("milestones"));
            milestoneStatus = new Label();
            milestoneStatus.style.whiteSpace = WhiteSpace.Normal;
            milestoneStatus.style.marginBottom = 4f;
            scroll.Add(milestoneStatus);
            var drawings = Row();
            drawings.Add(new Button(() => Send("drawings remove 1")) { text = "−1 drawing" });
            drawings.Add(new Button(() => Send("drawings add 1")) { text = "+1 drawing" });
            drawings.Add(new Button(() => Send("drawings add 5")) { text = "+5 drawings" });
            scroll.Add(drawings);
            var reach = Row();
            reach.Add(new Button(() => Send("milestone reach")) { text = "reach a milestone" });
            reach.Add(new Button(() => Send("milestones clear")) { text = "forget milestones" });
            scroll.Add(reach);

            shortTimers = new Toggle("short timers (3 min becomes 30 s)");
            shortTimers.RegisterValueChangedCallback(e => Send("set short_timers " + (e.newValue ? "true" : "false")));
            scroll.Add(shortTimers);
            paired = new Toggle("slate paired");
            paired.RegisterValueChangedCallback(e => Send("set paired " + (e.newValue ? "true" : "false")));
            scroll.Add(paired);

            hostRow = new VisualElement();
            hostRow.Add(Section("phone address (on the iPhone's hotspot it is 172.20.10.1)"));
            var hostLine = Row();
            hostField = new TextField { value = PebblePrototypePlayer.SavedHost };
            hostField.style.flexGrow = 1f;
            hostLine.Add(hostField);
            hostLine.Add(new Button(() =>
            {
                PebblePrototypePlayer.SavedHost = hostField.value;
                player.Rebuild();
            }) { text = "connect" });
            hostRow.Add(hostLine);
            scroll.Add(hostRow);

            scroll.Add(Section("this device is the"));
            var roles = Row();
            roles.style.flexWrap = Wrap.Wrap;
            foreach (PebbleRole r in Enum.GetValues(typeof(PebbleRole)))
            {
                if (Application.isMobilePlatform && (r == PebbleRole.Both || r == PebbleRole.BothNetwork)) continue;
                var role = r;
                roles.Add(new Button(() =>
                {
                    PebblePrototypePlayer.SavedRole = role;
                    player.Rebuild();
                }) { text = RoleName(role) });
            }
            scroll.Add(roles);

            scroll.Add(Section("jump to screen"));
            jumpList = new ScrollView(ScrollViewMode.Vertical);
            jumpList.style.height = 200f;
            scroll.Add(jumpList);
        }

        static string RoleName(PebbleRole r)
        {
            switch (r)
            {
                case PebbleRole.Auto: return "auto";
                case PebbleRole.Phone: return "phone";
                case PebbleRole.Slate: return "slate";
                case PebbleRole.Both: return "both";
                default: return "both, networked";
            }
        }

        public void Open(PebbleNode target, VisualElement container)
        {
            node = target;
            if (Root.parent != container) container.Add(Root);
            else Root.BringToFront();
            Refresh();
            jumpList.Clear();
            foreach (var b in node.AllBoards.OrderBy(b => b.Title, StringComparer.Ordinal))
            {
                var key = b.Key;
                var button = new Button(() =>
                {
                    Send("jump " + key);
                    Close();
                }) { text = b.Title };
                button.style.unityTextAlign = TextAnchor.MiddleLeft;
                jumpList.Add(button);
            }
            Root.style.display = DisplayStyle.Flex;
            IsOpen = true;
        }

        public void Close()
        {
            Root.style.display = DisplayStyle.None;
            IsOpen = false;
        }

        public void Refresh()
        {
            if (node == null) return;
            status.text = player.Describe(node) + (player.Role == PebbleRole.Slate ? string.Empty : $"\nprompts: {PebblePrompts.Status}");
            shortTimers.SetValueWithoutNotify(node.B("short_timers"));
            paired.SetValueWithoutNotify(node.B("paired"));
            milestoneStatus.text = $"drawings: {node.S("days")} · milestones: {PebbleHifi.MilestoneSummary(node)}";
            hostRow.style.display = node.Mode == PebbleNode.Kind.Client && player.Role == PebbleRole.Slate ? DisplayStyle.Flex : DisplayStyle.None;
            nudge.style.display = player.Role == PebbleRole.Slate ? DisplayStyle.None : DisplayStyle.Flex;
        }

        void Send(string command) => node?.Command(command);

        static VisualElement Row()
        {
            var r = new VisualElement();
            r.style.flexDirection = FlexDirection.Row;
            r.style.alignItems = Align.Center;
            r.style.marginBottom = 6f;
            return r;
        }

        static Label Section(string text)
        {
            var l = new Label(text);
            l.style.color = Muted;
            l.style.fontSize = 13f;
            l.style.marginTop = 10f;
            l.style.marginBottom = 4f;
            l.style.whiteSpace = WhiteSpace.Normal;
            return l;
        }
    }
}
