using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace StudySpace
{
    public sealed class StudySpacePanel : MonoBehaviour
    {
        private static readonly Color Ink = new Color(0.10f, 0.22f, 0.18f);
        private static readonly Color Muted = new Color(0.39f, 0.48f, 0.43f);
        private static readonly Color Gold = new Color(0.96f, 0.76f, 0.36f);
        private Font font;
        private Transform panel;
        private Text resultTitle;
        private Text resultCriteria;
        private Text journey;
        private Text mapCounts;
        private Text sceneEvent;
        private Button timedDemoButton;
        private Button quietPowerPreset;
        private Button threePoweredPreset;
        private Button confirmSeats;
        private Button continueWaiting;
        private Button editRequest;
        private Button cancelSearch;
        private Button leaveGroup;
        private Button autoGuideToggle;
        private Button nextGroup;
        private Button switchGroup;
        private Text leftTitle;
        private Text rightTitle;
        private Text leftBody;
        private Text rightBody;
        private Image leftCard;
        private Image rightCard;
        private Text selectedLabel;
        private Text traceHeader;
        private Button previous;
        private Button next;
        private Button copy;
        private Button detailsToggle;
        private ScrollRect detailScroll;
        private GameObject detailOverlay;
        private Text detailTitle;
        private Action<int> navigateHistory;
        private UnityAction copyHistory;
        private readonly List<Text> detailBlocks = new List<Text>();
        private bool expanded;
        private Text modeLabel;
        private Text emptyTrace;
        private GameObject settingsPanel;
        private Button settingsButton;
        private Button offlineButton;
        private Button liveButton;
        public bool OfflineMode { get; private set; } = true;
        private int leftIndex;
        private int rightIndex;

        public InputField Request { get; private set; }
        public InputField ApiKey { get; private set; }
        public Text Status { get; private set; }
        public Button Send { get; private set; }
        public Button Occupy { get; private set; }

        public void Build(UnityAction submit, UnityAction occupy, UnityAction timedDemo, UnityAction reset,
            UnityAction confirm, UnityAction continueWait, UnityAction edit, UnityAction cancel, UnityAction leave, UnityAction toggleAuto,
            Action<int> navigate, Action<int> select, UnityAction copyTrace)
        {
            navigateHistory = navigate;
            copyHistory = copyTrace;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (FindObjectOfType<EventSystem>() == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            Canvas canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600, 900);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            gameObject.AddComponent<GraphicRaycaster>();
            panel = Box("Assistant panel", transform, new Color(0.97f, 0.96f, 0.91f)).transform;
            var rect = (RectTransform)panel;
            rect.anchorMin = new Vector2(0.70f, 0);
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;

            Label("LIBRARY GUIDE", panel, 12, Muted, 24, 24, 270, 22);
            settingsButton = Button("Settings", panel, 354, 18, 102, 30, ToggleSettings, new Color(0.88f, 0.90f, 0.85f));
            Label("Find your study spot", panel, 27, Ink, 24, 60, 432, 40);
            modeLabel = Label("OFFLINE DEMO  /  local replies", panel, 12, new Color(0.21f, 0.45f, 0.33f), 24, 108, 280, 24);
            Label("What do you need?", panel, 14, Ink, 24, 147, 432, 24);
            Request = CreateInput("Study Requirements", panel, "Describe your ideal seat...", 174, 64, false);
            Request.onEndEdit.AddListener(value =>
            {
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) submit();
            });
            quietPowerPreset = Button("Quiet + power", panel, 24, 250, 145, 28,
                () => Request.text = "I need a quiet seat with power.", new Color(0.87f, 0.91f, 0.85f));
            threePoweredPreset = Button("3 seats + power", panel, 178, 250, 145, 28,
                () => Request.text = "Group of 3. Power is required. Quiet is preferred.", new Color(0.87f, 0.91f, 0.85f));
            autoGuideToggle = Button("Auto-guide: off", panel, 332, 250, 124, 28, toggleAuto, new Color(0.87f, 0.91f, 0.85f));
            Send = Button("Find a seat", panel, 24, 296, 280, 44, submit, new Color(0.10f, 0.34f, 0.26f));
            Send.GetComponentInChildren<Text>().color = Color.white;
            Button("Reset", panel, 316, 296, 140, 44, reset, new Color(0.88f, 0.90f, 0.85f));
            Occupy = Button("Occupy & replan", panel, 24, 352, 208, 34, occupy, new Color(0.91f, 0.90f, 0.84f));
            Occupy.GetComponentInChildren<Text>().text = "Simulate occupied seat";
            timedDemoButton = Button("Timed seat demo", panel, 244, 352, 212, 34,
                timedDemo, new Color(0.83f, 0.89f, 0.80f));

            Image result = Box("Current recommendation", panel, new Color(0.085f, 0.25f, 0.19f));
            Place(result.rectTransform, 24, 397, 432, 123);
            resultTitle = Label("Ready to help", result.transform, 25, Gold, 16, 10, 400, 34);
            resultCriteria = Label("", result.transform, 12, new Color(0.69f, 0.82f, 0.72f), 16, 46, 400, 20);
            Status = Label("Tell me what you need.", result.transform, 14, new Color(0.94f, 0.96f, 0.89f), 16, 73, 400, 43);
            Color action = new Color(0.84f, 0.89f, 0.81f);
            confirmSeats = Button("Guide us", panel, 24, 529, 168, 31, confirm, new Color(0.94f, 0.78f, 0.44f));
            continueWaiting = Button("Continue waiting", panel, 24, 529, 168, 31, continueWait, action);
            leaveGroup = Button("Leave seats", panel, 24, 529, 168, 31, leave, action);
            editRequest = Button("Edit request", panel, 203, 529, 122, 31, edit, action);
            cancelSearch = Button("Cancel", panel, 336, 529, 120, 31, cancel, new Color(0.92f, 0.89f, 0.82f));
            journey = Label("", panel, 14, Ink, 24, 568, 432, 24);
            Image notice = Box("Seat change notice", panel, new Color(0.88f, 0.91f, 0.82f));
            Place(notice.rectTransform, 24, 594, 432, 27);
            sceneEvent = Label("", notice.transform, 12, Ink, 10, 5, 412, 20);
            notice.gameObject.SetActive(false);
            traceHeader = Label("DECISION HISTORY", panel, 12, Muted, 24, 625, 432, 22);
            emptyTrace = Label("Your recommendations and scene changes will appear here.", panel, 15, Muted, 24, 657, 432, 60);
            leftCard = TraceCard("First recommendation", 24, out leftTitle, out leftBody);
            rightCard = TraceCard("Replan after occupancy", 246, out rightTitle, out rightBody);
            var leftSelect = leftCard.gameObject.AddComponent<Button>();
            leftSelect.onClick.AddListener(() => select(leftIndex));
            var rightSelect = rightCard.gameObject.AddComponent<Button>();
            rightSelect.onClick.AddListener(() => select(rightIndex));
            selectedLabel = Label("", panel, 11, Muted, 24, 835, 432, 20);
            previous = Button("Earlier", panel, 24, 862, 66, 27, () => navigate(-1), new Color(0.88f, 0.90f, 0.85f));
            next = Button("Later", panel, 98, 862, 66, 27, () => navigate(1), new Color(0.88f, 0.90f, 0.85f));
            copy = Button("Copy turn", panel, 172, 862, 100, 27, copyTrace, new Color(0.88f, 0.90f, 0.85f));
            detailsToggle = Button("Full trace", panel, 280, 862, 176, 27, ToggleDetails, new Color(0.88f, 0.90f, 0.85f));
            BuildDetails();
            BuildSettings();

            Label("StudySpace", transform, 32, Ink, 34, 28, 600, 45);
            mapCounts = Label("", transform, 15,
                Muted, 36, 78, 1020, 25);
            Legend("Quiet", 36, new Color(0.18f, 0.62f, 0.48f));
            Legend("Available", 129, new Color(0.32f, 0.52f, 0.68f));
            Legend("Noisy", 236, new Color(0.90f, 0.48f, 0.18f));
            Legend("Suggested", 322, new Color(0.46f, 0.53f, 0.74f));
            Legend("Held", 439, Gold);
            Legend("Occupied", 518, new Color(0.62f, 0.28f, 0.22f));
            Legend("Your group", 625, new Color(0.70f, 0.42f, 0.13f));
            Legend("Leaving", 749, new Color(0.47f, 0.44f, 0.50f));
            EventSystem.current.SetSelectedGameObject(Request.gameObject);
        }

        public void UseOfflineDemo(bool offline)
        {
            OfflineMode = offline;
            modeLabel.text = offline ? "OFFLINE DEMO  /  local replies" : "DEEPSEEK  /  live API";
            settingsPanel.SetActive(false);
        }

        public void BuildReceptionControls(UnityAction next, UnityAction cycle)
        {
            switchGroup = Button("Select group", panel, 174, 18, 168, 30, cycle, new Color(0.88f, 0.90f, 0.85f));
            nextGroup = Button("Next group", panel, 316, 104, 140, 30, next, new Color(0.94f, 0.78f, 0.44f));
        }

        public void SetReceptionControls(int id, int index, int count, bool canNext, bool canSwitch)
        {
            nextGroup.interactable = canNext;
            switchGroup.interactable = canSwitch;
            switchGroup.GetComponentInChildren<Text>().text = $"Group {id} ({index}/{count}) >";
        }

        public void SetBusy(bool busy, bool canSearch)
        {
            settingsButton.interactable = !busy;
            offlineButton.interactable = !busy;
            liveButton.interactable = !busy;
            quietPowerPreset.interactable = canSearch;
            threePoweredPreset.interactable = canSearch;
        }

        public void SetSeatActions(bool canConfirm, bool canContinue, bool canEdit, bool canCancel, bool canLeave, bool groupHasSeated,
            bool autoGuide, bool canToggleAuto)
        {
            confirmSeats.gameObject.SetActive(canConfirm);
            continueWaiting.gameObject.SetActive(canContinue);
            editRequest.gameObject.SetActive(canEdit);
            cancelSearch.gameObject.SetActive(canCancel);
            // These three actions share the primary slot. A new recommendation or
            // wait renewal must remain clickable even when the group owns seats.
            leaveGroup.gameObject.SetActive(canLeave && !canConfirm && !canContinue);
            leaveGroup.GetComponentInChildren<Text>().text = groupHasSeated ? "Leave seats" : "Cancel guidance";
            autoGuideToggle.interactable = canToggleAuto;
            autoGuideToggle.GetComponentInChildren<Text>().text = autoGuide ? "Auto-guide: on" : "Auto-guide: off";
        }

        public void FocusRequest()
        {
            EventSystem.current.SetSelectedGameObject(Request.gameObject);
            Request.ActivateInputField();
        }

        private void Legend(string text, float x, Color color)
        {
            var swatch = Box(text + " seat colour", transform, color);
            swatch.raycastTarget = false;
            Place(swatch.rectTransform, x, 859, 12, 12);
            Label(text, transform, 14, Ink, x + 18, 855, 105, 24);
        }

        private void ToggleSettings() => settingsPanel.SetActive(!settingsPanel.activeSelf);

        private void BuildSettings()
        {
            Image card = Box("Connection settings", panel, new Color(0.86f, 0.90f, 0.84f));
            Place(card.rectTransform, 16, 136, 448, 214);
            settingsPanel = card.gameObject;
            Label("Reply source", card.transform, 17, Ink, 12, 12, 420, 28);
            offlineButton = Button("Offline demo", card.transform, 12, 52, 202, 35,
                () => UseOfflineDemo(true), new Color(0.76f, 0.83f, 0.74f));
            liveButton = Button("DeepSeek API", card.transform, 226, 52, 210, 35,
                () => UseOfflineDemo(false), new Color(0.76f, 0.83f, 0.74f));
            ApiKey = CreateInput("DeepSeek API Key", card.transform, "DeepSeek API key", 102, 39, true);
            ApiKey.GetComponent<RectTransform>().anchoredPosition = new Vector2(12, -102);
            ApiKey.GetComponent<RectTransform>().sizeDelta = new Vector2(424, 39);
            Label("API mode uses the key entered in this Play session.", card.transform, 12, Muted, 12, 153, 424, 39);
            settingsPanel.SetActive(false);
        }

        public void ShowResult(string title, string criteria, string state)
        {
            resultTitle.text = title;
            resultCriteria.text = criteria;
            journey.text = state;
        }

        public void SetJourney(string state) => journey.text = state;

        public void SetSceneEvent(string message)
        {
            sceneEvent.text = message;
            sceneEvent.transform.parent.gameObject.SetActive(!string.IsNullOrEmpty(message));
        }

        public void SetMapCounts(int openSeats, int emptyTables, int totalSeats)
        {
            string room = emptyTables == 1 ? "empty table" : "empty tables";
            string seats = openSeats == 1 ? "open seat" : "open seats";
            mapCounts.text = $"{openSeats} {seats}    ·    {emptyTables} {room}    ·    {totalSeats} seats total";
        }

        public void SetTimedDemoState(bool running, bool available)
        {
            timedDemoButton.interactable = available;
            timedDemoButton.GetComponentInChildren<Text>().text = running ? "Timed demo running…" : "Timed seat demo";
        }

        public void Render(InteractionTrace trace, bool scrollToTop)
        {
            leftIndex = trace.SelectedIndex > 0 ? trace.SelectedIndex - 1 : 0;
            rightIndex = leftIndex + 1;
            leftCard.gameObject.SetActive(!expanded && trace.Count > 0);
            rightCard.gameObject.SetActive(!expanded && trace.Count > 1);
            emptyTrace.gameObject.SetActive(!expanded && trace.Count == 0);
            RenderCard(trace, leftIndex, leftTitle, leftBody, leftCard);
            RenderCard(trace, rightIndex, rightTitle, rightBody, rightCard);
            TraceTurn selected = trace.Selected;
            detailTitle.text = selected == null ? "Full trace" : "Full trace  /  Turn " + selected.Number;
            selectedLabel.text = selected == null ? ""
                : $"Turn {selected.Number}  /  {selected.Constraints}  /  {(selected.ResponseSource?.StartsWith("LOCAL") == true ? "local" : selected.ResponseSource?.StartsWith("OFFLINE") == true ? "offline" : "live")}";
            previous.interactable = trace.SelectedIndex > 0;
            next.interactable = trace.SelectedIndex >= 0 && trace.SelectedIndex < trace.Count - 1;
            copy.interactable = selected != null;
            detailsToggle.interactable = selected != null;
            string details = selected?.Details() ?? string.Empty;
            int block = 0;
            for (int offset = 0; offset < details.Length;)
            {
                int length = Math.Min(2200, details.Length - offset);
                if (offset + length < details.Length)
                {
                    int newline = details.LastIndexOf('\n', offset + length - 1, length);
                    if (newline > offset) length = newline - offset + 1;
                }
                if (block == detailBlocks.Count)
                {
                    Text text = Label("", detailScroll.content, 13, Ink, 0, 0, 398, 0);
                    text.verticalOverflow = VerticalWrapMode.Overflow;
                    detailBlocks.Add(text);
                }
                detailBlocks[block].gameObject.SetActive(true);
                detailBlocks[block++].text = details.Substring(offset, length).TrimEnd('\n');
                offset += length;
            }
            for (int index = block; index < detailBlocks.Count; index++)
                detailBlocks[index].gameObject.SetActive(false);
            if (selected == null && expanded) ToggleDetails();
            if (scrollToTop)
            {
                Canvas.ForceUpdateCanvases();
                detailScroll.verticalNormalizedPosition = 1;
            }
        }

        private void RenderCard(InteractionTrace trace, int index, Text title, Text body, Image card)
        {
            if (index < 0 || index >= trace.Count)
            {
                title.text = index == 0 ? "First recommendation" : "Replan after occupancy";
                body.text = index == 0 ? "Send your requirements to capture the first model decision."
                    : "Occupy the target seat to capture a new decision and scene change.";
                card.color = new Color(0.90f, 0.92f, 0.87f);
                return;
            }
            TraceTurn turn = trace.Turns[index];
            title.text = $"Turn {turn.Number}  ·  {(turn.EventLabel ?? "Request")}";
            string input = Shorten(turn.Request, 76);
            string output = string.IsNullOrEmpty(turn.DecisionAction) ? "Awaiting response" : turn.DecisionAction + "  " + turn.TargetSeat;
            string validation = turn.Validation ?? "";
            string check = validation.StartsWith("PASS") ? "PASS" : validation.StartsWith("REJECT") ? "REJECT" :
                validation.StartsWith("CANCELLED") ? "Cancelled" : "Pending";
            string progress = turn.DecisionAction == "WAIT" ? "Waiting for a suitable opening" :
                turn.Action?.Contains("Awaiting confirmation") == true ? "Awaiting confirmation" : "Guide stationary";
            if (turn.State?.Contains("Arrived beside") == true) progress = "Arrived beside " + turn.TargetSeat;
            else if (turn.State?.Contains("Waiting time ended") == true) progress = "Waiting time ended";
            else if (turn.State?.Contains("Guide stopped") == true) progress = "Stopped for replanning";
            else if (turn.State?.Contains("In transit") == true) progress = "Walking to " + turn.TargetSeat;
            body.text = $"{input}\n\n{output}\n{check}  /  {turn.Constraints}\n\n{progress}";
            card.color = index == trace.SelectedIndex ? new Color(0.83f, 0.89f, 0.81f) : new Color(0.90f, 0.92f, 0.87f);
        }

        private void ToggleDetails()
        {
            expanded = !expanded;
            detailOverlay.SetActive(expanded);
            leftCard.gameObject.SetActive(!expanded && leftTitle.text.StartsWith("Turn"));
            rightCard.gameObject.SetActive(!expanded && rightTitle.text.StartsWith("Turn"));
            emptyTrace.gameObject.SetActive(!expanded && !leftTitle.text.StartsWith("Turn"));
        }

        private void BuildDetails()
        {
            Image overlay = Box("Full trace overlay", panel, new Color(0.95f, 0.96f, 0.91f));
            detailOverlay = overlay.gameObject;
            var overlayRect = overlay.rectTransform;
            overlayRect.anchorMin = Vector2.zero;
            overlayRect.anchorMax = Vector2.one;
            overlayRect.offsetMin = new Vector2(16, 12);
            overlayRect.offsetMax = new Vector2(-16, -140);
            detailTitle = Label("Full trace", overlay.transform, 18, Ink, 12, 12, 300, 30);
            Button("Close trace", overlay.transform, 330, 10, 94, 30, ToggleDetails, new Color(0.85f, 0.89f, 0.82f));
            Button("Trace earlier", overlay.transform, 12, 56, 125, 30, () => navigateHistory(-1), new Color(0.85f, 0.89f, 0.82f));
            Button("Trace later", overlay.transform, 149, 56, 120, 30, () => navigateHistory(1), new Color(0.85f, 0.89f, 0.82f));
            Button("Copy full trace", overlay.transform, 281, 56, 143, 30, copyHistory, new Color(0.85f, 0.89f, 0.82f));
            Image viewport = Box("Full model trace", overlay.transform, new Color(0.90f, 0.92f, 0.87f));
            var rect = viewport.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(12, 12);
            rect.offsetMax = new Vector2(-12, -100);
            viewport.gameObject.AddComponent<RectMask2D>();
            detailScroll = viewport.gameObject.AddComponent<ScrollRect>();
            detailScroll.viewport = rect;
            detailScroll.horizontal = false;
            detailScroll.movementType = ScrollRect.MovementType.Clamped;
            detailScroll.scrollSensitivity = 32;
            var content = new GameObject("Model input and output", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            content.transform.SetParent(viewport.transform, false);
            var contentRect = (RectTransform)content.transform;
            contentRect.anchorMin = new Vector2(0, 1);
            contentRect.anchorMax = Vector2.one;
            contentRect.pivot = new Vector2(0.5f, 1);
            contentRect.sizeDelta = Vector2.zero;
            var group = content.GetComponent<VerticalLayoutGroup>();
            group.padding = new RectOffset(12, 16, 12, 12);
            group.childControlWidth = group.childControlHeight = true;
            group.childForceExpandHeight = false;
            content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            detailScroll.content = contentRect;
            detailOverlay.SetActive(false);
        }

        private Image TraceCard(string name, float x, out Text title, out Text body)
        {
            Image card = Box(name, panel, new Color(0.90f, 0.92f, 0.87f));
            Place(card.rectTransform, x, 650, 210, 174);
            title = Label(name, card.transform, 13, Ink, 10, 10, 190, 20);
            body = Label("", card.transform, 12, Ink, 10, 37, 190, 130);
            return card;
        }

        private InputField CreateInput(string name, Transform parent, string hint, float y, float height, bool password)
        {
            Image background = Box(name, parent, new Color(0.91f, 0.92f, 0.87f));
            Place(background.rectTransform, 24, y, 432, height);
            var input = background.gameObject.AddComponent<InputField>();
            Text value = Label("", input.transform, password ? 15 : 18, Ink, 12, 0, 408, height);
            value.alignment = TextAnchor.MiddleLeft;
            Text placeholder = Label(hint, input.transform, 15, Muted, 12, 0, 408, height);
            placeholder.alignment = TextAnchor.MiddleLeft;
            input.textComponent = value;
            input.placeholder = placeholder;
            input.targetGraphic = background;
            input.characterLimit = password ? 200 : 500;
            input.contentType = password ? InputField.ContentType.Password : InputField.ContentType.Standard;
            if (!password) input.lineType = InputField.LineType.MultiLineSubmit;
            input.asteriskChar = '●';
            return input;
        }

        private Button Button(string name, Transform parent, float x, float y, float width, float height,
            UnityAction action, Color color)
        {
            Image background = Box(name, parent, color);
            Place(background.rectTransform, x, y, width, height);
            var button = background.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            button.onClick.AddListener(action);
            Text text = Label(name, background.transform, 14, Ink, 0, 0, width, height);
            text.alignment = TextAnchor.MiddleCenter;
            return button;
        }

        private Text Label(string value, Transform parent, int size, Color color, float x, float y, float width, float height)
        {
            var go = new GameObject("Label", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.color = color;
            text.text = value;
            text.supportRichText = false;
            text.raycastTarget = false;
            text.alignment = TextAnchor.UpperLeft;
            Place(text.rectTransform, x, y, width, height);
            return text;
        }

        private static Image Box(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.color = color;
            return image;
        }

        private static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
            rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }

        private static string Shorten(string text, int length) => string.IsNullOrEmpty(text) ? "" :
            text.Length <= length ? text : text.Substring(0, length - 3) + "...";
    }
}
