using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// Card-populated forward-only timeline as a full-width bottom scrubber (video-editor style).
    /// Draggable NOW playhead jumps forward on drop; Mara week reports are clickable audio marks.
    /// </summary>
    public class MainGameTimelineUI : MonoBehaviour
    {
        RectTransform root;
        RectTransform weekRow;
        RectTransform jobRow;
        RectTransform playheadRt;
        Image playheadStem;
        Image playheadHead;
        Image playheadHit;
        TextMeshProUGUI playheadLabel;
        TextMeshProUGUI jobLabel;
        readonly List<MainGameTimeline.Mark> marks = new(16);
        readonly Dictionary<string, Button> jobButtons = new();
        readonly List<string> stale = new(8);
        string lastJobFingerprint = "";
        double spanStart;
        double spanEnd;
        MainGameColony cachedColony;
        MainGameTimeLapse cachedClock;
        bool scrubbing;
        float scrub01;

        public static MainGameTimelineUI Build(Transform hudRoot)
        {
            var go = new GameObject("ColonyTimeline");
            go.transform.SetParent(hudRoot, false);
            var ui = go.AddComponent<MainGameTimelineUI>();
            ui.BuildInternal();
            return ui;
        }

        void BuildInternal()
        {
            root = gameObject.AddComponent<RectTransform>();
            root.anchorMin = new Vector2(0f, 0f);
            root.anchorMax = new Vector2(1f, 0f);
            root.pivot = new Vector2(0.5f, 0f);
            root.anchoredPosition = Vector2.zero;
            root.sizeDelta = new Vector2(0f, MainGameUiLayout.TimelineStripHeight);
            root.offsetMin = new Vector2(8f, root.offsetMin.y);
            root.offsetMax = new Vector2(-8f, root.offsetMax.y);

            var chrome = gameObject.AddComponent<Image>();
            chrome.color = new Color(0.04f, 0.06f, 0.09f, 0.94f);
            chrome.raycastTarget = false;

            weekRow = MakeRow("WeekRow", 4f, 10f, new Color(0.08f, 0.12f, 0.16f, 0.95f));
            jobRow = MakeRow("JobRow", 16f, 28f, new Color(0.06f, 0.09f, 0.12f, 0.96f));
            WireScrubSurface(weekRow.gameObject);
            WireScrubSurface(jobRow.gameObject);

            BuildPlayhead();

            var labelGo = new GameObject("JobHint");
            labelGo.transform.SetParent(root, false);
            jobLabel = labelGo.AddComponent<TextMeshProUGUI>();
            jobLabel.fontSize = 12f;
            jobLabel.color = new Color(0.75f, 0.82f, 0.9f, 1f);
            jobLabel.raycastTarget = false;
            jobLabel.alignment = TextAlignmentOptions.Left;
            jobLabel.text = MainGameUiText.SanitizeForTmp("Drag the playhead forward, or play a card");
            var lrt = jobLabel.rectTransform;
            lrt.anchorMin = new Vector2(0f, 1f);
            lrt.anchorMax = new Vector2(1f, 1f);
            lrt.pivot = new Vector2(0f, 1f);
            lrt.anchoredPosition = new Vector2(8f, -2f);
            lrt.sizeDelta = new Vector2(-16f, 14f);
        }

        void BuildPlayhead()
        {
            var phGo = new GameObject("Playhead");
            phGo.transform.SetParent(root, false);
            playheadRt = phGo.AddComponent<RectTransform>();
            playheadRt.anchorMin = new Vector2(0f, 0f);
            playheadRt.anchorMax = new Vector2(0f, 1f);
            playheadRt.pivot = new Vector2(0.5f, 0.5f);
            playheadRt.sizeDelta = new Vector2(28f, -2f);
            playheadRt.anchoredPosition = Vector2.zero;

            playheadHit = phGo.AddComponent<Image>();
            playheadHit.color = new Color(1f, 1f, 1f, 0.01f);
            playheadHit.raycastTarget = true;

            var stemGo = new GameObject("Stem");
            stemGo.transform.SetParent(phGo.transform, false);
            playheadStem = stemGo.AddComponent<Image>();
            playheadStem.color = new Color(1f, 0.82f, 0.2f, 1f);
            playheadStem.raycastTarget = false;
            var stemRt = playheadStem.rectTransform;
            stemRt.anchorMin = new Vector2(0.5f, 0f);
            stemRt.anchorMax = new Vector2(0.5f, 1f);
            stemRt.pivot = new Vector2(0.5f, 0.5f);
            stemRt.sizeDelta = new Vector2(3f, -10f);
            stemRt.anchoredPosition = new Vector2(0f, -2f);

            var headGo = new GameObject("Head");
            headGo.transform.SetParent(phGo.transform, false);
            playheadHead = headGo.AddComponent<Image>();
            playheadHead.color = new Color(1f, 0.88f, 0.25f, 1f);
            playheadHead.raycastTarget = false;
            var headRt = playheadHead.rectTransform;
            headRt.anchorMin = new Vector2(0.5f, 1f);
            headRt.anchorMax = new Vector2(0.5f, 1f);
            headRt.pivot = new Vector2(0.5f, 1f);
            headRt.anchoredPosition = new Vector2(0f, -1f);
            headRt.sizeDelta = new Vector2(12f, 10f);
            headGo.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);

            var nowGo = new GameObject("NowLabel");
            nowGo.transform.SetParent(phGo.transform, false);
            playheadLabel = nowGo.AddComponent<TextMeshProUGUI>();
            playheadLabel.fontSize = 11f;
            playheadLabel.fontStyle = FontStyles.Bold;
            playheadLabel.color = new Color(1f, 0.92f, 0.45f, 1f);
            playheadLabel.alignment = TextAlignmentOptions.Center;
            playheadLabel.raycastTarget = false;
            playheadLabel.text = MainGameUiText.SanitizeForTmp("NOW");
            var nrt = playheadLabel.rectTransform;
            nrt.anchorMin = new Vector2(0.5f, 1f);
            nrt.anchorMax = new Vector2(0.5f, 1f);
            nrt.pivot = new Vector2(0.5f, 0f);
            nrt.anchoredPosition = new Vector2(0f, 2f);
            nrt.sizeDelta = new Vector2(64f, 14f);

            WireScrubSurface(phGo);
        }

        void WireScrubSurface(GameObject go)
        {
            var et = go.GetComponent<EventTrigger>() ?? go.AddComponent<EventTrigger>();
            void Add(EventTriggerType type, System.Action<BaseEventData> action)
            {
                var entry = new EventTrigger.Entry { eventID = type };
                entry.callback.AddListener(ed => action(ed));
                et.triggers.Add(entry);
            }
            Add(EventTriggerType.BeginDrag, BeginScrub);
            Add(EventTriggerType.Drag, DragScrub);
            Add(EventTriggerType.EndDrag, EndScrub);
            Add(EventTriggerType.PointerDown, ed =>
            {
                if (ed is PointerEventData pe && pe.button == PointerEventData.InputButton.Left)
                    BeginScrub(ed);
            });
            Add(EventTriggerType.PointerUp, ed =>
            {
                if (scrubbing) EndScrub(ed);
            });
        }

        void BeginScrub(BaseEventData ed)
        {
            scrubbing = true;
            UpdateScrubFromPointer(ed);
            if (jobLabel != null)
                jobLabel.text = MainGameUiText.SanitizeForTmp("Drag forward to jump…");
        }

        void DragScrub(BaseEventData ed)
        {
            if (!scrubbing) return;
            UpdateScrubFromPointer(ed);
        }

        void EndScrub(BaseEventData ed)
        {
            if (!scrubbing) return;
            UpdateScrubFromPointer(ed);
            scrubbing = false;
            var clock = cachedClock ?? MainGameTimeLapse.Instance;
            if (clock == null || spanEnd <= spanStart + 1) return;
            double target = spanStart + scrub01 * (spanEnd - spanStart);
            double now = MainGameTimeline.AbsoluteNow(cachedColony, clock);
            if (target > now + 0.5)
            {
                if (!clock.TryBeginJumpTo(target) && jobLabel != null)
                    jobLabel.text = MainGameUiText.SanitizeForTmp("Cannot jump (past or blocked)");
                else if (jobLabel != null)
                    jobLabel.text = MainGameUiText.SanitizeForTmp("Jumping…");
            }
            else
            {
                UpdatePlayheadPosition(clock);
                if (jobLabel != null)
                    jobLabel.text = MainGameUiText.SanitizeForTmp("Forward only — drag ahead of NOW");
            }
        }

        void UpdateScrubFromPointer(BaseEventData ed)
        {
            if (root == null || !(ed is PointerEventData pe)) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    root, pe.position, pe.pressEventCamera, out var local))
                return;
            float w = root.rect.width;
            if (w < 1f) return;
            float x01 = (local.x - root.rect.xMin) / w;
            scrub01 = Mathf.Clamp01(x01);
            if (playheadRt != null)
                playheadRt.anchorMin = playheadRt.anchorMax = new Vector2(scrub01, 0.5f);
            if (playheadLabel != null)
            {
                double abs = spanStart + scrub01 * (spanEnd - spanStart);
                double intoWeek = abs - System.Math.Floor(abs / MainGameTimeLapse.SecondsPerWeekNormal)
                    * MainGameTimeLapse.SecondsPerWeekNormal;
                int day = Mathf.Clamp((int)(intoWeek / MainGameTimeLapse.SecondsPerDay), 0, 6);
                float hour = (float)((intoWeek - day * (double)MainGameTimeLapse.SecondsPerDay)
                    / MainGameTimeLapse.SecondsPerHour);
                playheadLabel.text = MainGameUiText.SanitizeForTmp($"D{day + 1} {MainGameWorkday.ClockText(hour)}");
                playheadLabel.color = new Color(0.55f, 0.9f, 1f, 1f);
            }
            if (playheadStem != null)
                playheadStem.color = new Color(0.45f, 0.85f, 1f, 1f);
        }

        RectTransform MakeRow(string name, float yFromBottom, float h, Color bg)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            var img = go.AddComponent<Image>();
            img.color = bg;
            img.raycastTarget = true;
            var rt = img.rectTransform;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, yFromBottom);
            rt.sizeDelta = new Vector2(-16f, h);
            return rt;
        }

        void LateUpdate()
        {
            if (scrubbing || cachedClock == null || playheadRt == null) return;
            UpdatePlayheadPosition(cachedClock);
        }

        public void Refresh(MainGameColony colony, MainGameTimeLapse clock)
        {
            cachedColony = colony;
            cachedClock = clock;
            if (root == null || clock == null) return;
            MainGameTimeline.Collect(colony, clock, marks);

            double now = MainGameTimeline.AbsoluteNow(colony, clock);
            int week = colony != null ? colony.Week : 0;
            spanStart = week * (double)MainGameTimeLapse.SecondsPerWeekNormal;
            spanEnd = spanStart + MainGameTimeLapse.SecondsPerWeekNormal;
            for (int i = 0; i < marks.Count; i++)
            {
                var kind = marks[i].Kind;
                if (kind != MainGameTimeline.MarkKind.CardJob && kind != MainGameTimeline.MarkKind.Comms)
                    continue;
                if (marks[i].AbsoluteSeconds > spanEnd)
                    spanEnd = marks[i].AbsoluteSeconds + MainGameTimeLapse.SecondsPerHour;
                if (kind == MainGameTimeline.MarkKind.Comms && marks[i].AbsoluteSeconds < spanStart
                    && marks[i].AbsoluteSeconds > spanStart - MainGameTimeLapse.SecondsPerDay)
                    spanStart = marks[i].AbsoluteSeconds;
            }
            if (spanEnd <= spanStart + 1) spanEnd = spanStart + MainGameTimeLapse.SecondsPerWeekNormal;

            if (!scrubbing) UpdatePlayheadPosition(clock);

            var fp = new System.Text.StringBuilder(128);
            stale.Clear();
            foreach (var kv in jobButtons) stale.Add(kv.Key);

            string nearest = null;
            double nearestDelta = double.MaxValue;
            for (int i = 0; i < marks.Count; i++)
            {
                var m = marks[i];
                if (m.Kind != MainGameTimeline.MarkKind.CardJob && m.Kind != MainGameTimeline.MarkKind.Comms)
                    continue;
                fp.Append(m.Id).Append('@').Append((long)m.AbsoluteSeconds).Append(';');
                stale.Remove(m.Id);
                EnsureJobButton(m, now);
                double d = m.AbsoluteSeconds - now;
                if (d >= 0 && d < nearestDelta) { nearestDelta = d; nearest = m.Label; }
            }
            for (int i = 0; i < stale.Count; i++)
            {
                if (jobButtons.TryGetValue(stale[i], out var btn) && btn != null)
                    Destroy(btn.gameObject);
                jobButtons.Remove(stale[i]);
            }

            string nextFp = fp.ToString();
            if (nextFp != lastJobFingerprint || jobLabel != null)
            {
                lastJobFingerprint = nextFp;
                if (jobLabel != null && !scrubbing && !clock.JumpActive)
                {
                    string hint = nearest != null
                        ? $"Click: {nearest}"
                        : "Drag the playhead forward, or play a card";
                    jobLabel.text = MainGameUiText.SanitizeForTmp(hint);
                }
            }
        }

        void UpdatePlayheadPosition(MainGameTimeLapse clock)
        {
            if (playheadRt == null || clock == null || spanEnd <= spanStart + 1) return;
            double now = MainGameTimeline.AbsoluteNow(cachedColony, clock);
            float play01 = Mathf.Clamp01((float)((now - spanStart) / (spanEnd - spanStart)));
            playheadRt.anchorMin = playheadRt.anchorMax = new Vector2(play01, 0.5f);

            if (playheadLabel != null)
            {
                string stamp = $"D{clock.DayIndex + 1} {MainGameWorkday.ClockText(clock.HourOfDay)}";
                playheadLabel.text = MainGameUiText.SanitizeForTmp(stamp);
                playheadLabel.color = clock.JogActive || !clock.IsPaused
                    ? new Color(1f, 0.95f, 0.55f, 1f)
                    : new Color(1f, 0.82f, 0.35f, 0.95f);
            }
            if (playheadStem != null)
                playheadStem.color = clock.JogActive || !clock.IsPaused
                    ? new Color(1f, 0.95f, 0.35f, 1f)
                    : new Color(1f, 0.75f, 0.2f, 1f);
        }

        void EnsureJobButton(MainGameTimeline.Mark m, double now)
        {
            float t01 = Mathf.Clamp01((float)((m.AbsoluteSeconds - spanStart) / (spanEnd - spanStart)));
            bool comms = m.Kind == MainGameTimeline.MarkKind.Comms;
            if (!jobButtons.TryGetValue(m.Id, out var btn) || btn == null)
            {
                var go = new GameObject("Mark_" + m.Id);
                go.transform.SetParent(jobRow, false);
                btn = go.AddComponent<Button>();
                var img = go.AddComponent<Image>();
                img.color = MarkColor(m, true);
                var rt = img.rectTransform;
                rt.anchorMin = new Vector2(t01, 0.15f);
                rt.anchorMax = new Vector2(t01, 0.85f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(comms ? 72f : 88f, 0f);

                var textGo = new GameObject("Label");
                textGo.transform.SetParent(go.transform, false);
                var tmp = textGo.AddComponent<TextMeshProUGUI>();
                tmp.fontSize = 11f;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.color = Color.white;
                tmp.raycastTarget = false;
                tmp.text = MainGameUiText.SanitizeForTmp(ShortLabel(m.Label));
                var trt = tmp.rectTransform;
                trt.anchorMin = Vector2.zero;
                trt.anchorMax = Vector2.one;
                trt.offsetMin = new Vector2(2f, 0f);
                trt.offsetMax = new Vector2(-2f, 0f);

                string id = m.Id;
                double target = m.AbsoluteSeconds;
                var kind = m.Kind;
                btn.onClick.AddListener(() => OnClickMark(id, target, kind));
                jobButtons[m.Id] = btn;
            }
            else
            {
                var rt = btn.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(t01, 0.15f);
                rt.anchorMax = new Vector2(t01, 0.85f);
                btn.interactable = m.Clickable && (comms || m.AbsoluteSeconds > now + 0.5);
                var img = btn.GetComponent<Image>();
                if (img != null) img.color = MarkColor(m, btn.interactable);
            }
        }

        static Color MarkColor(MainGameTimeline.Mark m, bool active)
        {
            if (m.Kind == MainGameTimeline.MarkKind.Comms)
                return active
                    ? new Color(0.55f, 0.35f, 0.75f, 0.95f)
                    : new Color(0.28f, 0.22f, 0.35f, 0.85f);
            return active
                ? new Color(0.22f, 0.55f, 0.85f, 0.95f)
                : new Color(0.25f, 0.28f, 0.32f, 0.85f);
        }

        static string ShortLabel(string label)
        {
            if (string.IsNullOrEmpty(label)) return "?";
            if (label.Length <= 12) return label;
            return label.Substring(0, 11) + ".";
        }

        void OnClickMark(string id, double absoluteSeconds, MainGameTimeline.MarkKind kind)
        {
            if (kind == MainGameTimeline.MarkKind.Comms)
            {
                if (MainGameTimeline.TryGetComms(id, out var speaker, out var role, out var speech))
                {
                    MainGameRadioChatter.OnMaraReport(
                        new MainGameWeekBriefing(speaker, role, speech, MainGameBriefingTone.Progress), id);
                    if (jobLabel != null)
                        jobLabel.text = MainGameUiText.SanitizeForTmp("Playing: " + speaker);
                }
                return;
            }

            var clock = MainGameTimeLapse.Instance;
            if (clock == null) return;
            if (!clock.TryBeginJumpTo(absoluteSeconds))
            {
                if (jobLabel != null)
                    jobLabel.text = MainGameUiText.SanitizeForTmp("Cannot jump (past or blocked)");
                return;
            }
            if (jobLabel != null)
                jobLabel.text = MainGameUiText.SanitizeForTmp("Jumping…");
        }
    }
}
