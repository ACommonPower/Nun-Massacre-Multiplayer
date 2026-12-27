using System;
using System.Collections.Generic;
using System.Linq;
using NunMP.Net;
using NunMP.Sync;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace NunMP.UI
{
    public class LobbyMenu : MonoBehaviour
    {
        enum Kind { Title, Text, Button, Toggle, Slider, Gap, Player, Pair }
        class Spec
        {
            public Kind kind; public string label = "", value = ""; public bool on = true; public Action click;
            public float f, min, max; public Action<float> set; public int height = 25;
        }
        class Row { public Kind kind; public GameObject go; public Text label, value; public Selectable sel; public Image box, tick; public Spec spec; }
        enum Page { Main, Extra, Nun, Name, Sound, Friend, Look, Volume }

        static LobbyMenu me;
        static Page page;
        static bool open;
        public static bool Open => open || (pause && pause.gameObject.activeInHierarchy);
        public static bool ShowsPlayers => open && page == Page.Main && Session.Active;
        static Transform pause;

        Canvas menu; GameObject main, root, mainButton; Transform rowsParent; MenuNavigation nav;
        readonly List<Row> rows = new List<Row>();
        List<Spec> specs = new List<Spec>();
        float nextRefresh, nextFriends, ignoreClicks;
        List<(string name, ulong lobby)> friends = new List<(string, ulong)>();

        void Awake()
        {
            me = this;
            SceneManager.sceneLoaded += (s, _) => { menu = null; root = main = mainButton = null; pause = null; open = false; typing = false; };
        }

        void Start()
        {
            Session.Ended += why => { SteamLobby.Leave(); Notice(why); };
            SteamLobby.OnEntered = owner =>
            {
                var self = Steamworks.SteamUser.GetSteamID().m_SteamID;
                var t = new SteamTransport(owner, SteamLobby.IsMember);
                if (owner == self) Session.StartHost(t, MyName); else Session.StartClient(t, MyName);
                if (InMenu) Show();
            };
        }

        static readonly string[] First = { "Final", "Last", "Dead", "Night", "Lost", "Rusty", "Pale", "Hollow", "Nervous", "Sleepless", "Unlucky", "Barefoot", "Muddy", "Quiet", "Bitter", "Crooked", "Lonely", "Haunted" };
        static readonly string[] Second = { "Girl", "Sinner", "Altar Boy", "Hitchhiker", "Janitor", "Orphan", "Organist", "Pilgrim", "Camper", "Neighbor", "Babysitter", "Prom Queen", "Choir Boy", "Drifter", "Sexton", "Counselor", "Witness", "Stranger" };
        static readonly System.Random dice = new System.Random(System.Guid.NewGuid().GetHashCode());
        static string AnyName()
        {
            for (int i = 0; ; i++) { var n = First[dice.Next(First.Length)] + " " + Second[dice.Next(Second.Length)]; if (n.Length <= Session.MaxName && (i > 99 || !Session.Active || n != Shown && !Session.Taken(n, Session.MySlot))) return n; }
        }
        static string Chosen { get => PlayerPrefs.GetString("nunmp_name", ""); set { PlayerPrefs.SetString("nunmp_name", value); PlayerPrefs.Save(); if (Session.Active) Session.SetName(MyName); } }
        static readonly string given = AnyName();
        static string MyName => Chosen != "" ? Chosen : SteamLobby.Ready ? Steamworks.SteamFriends.GetPersonaName() : given;
        static bool InMenu => SceneManager.GetActiveScene().name == GameFlow.MenuScene;

        public static Canvas GameCanvas()
        {
            if (!me) return null;
            if (me.menu) return me.menu;
            var want = InMenu ? "Main menu/Menu Canvas OFF" : "Global/Menu Canvas";
            return me.menu = Resources.FindObjectsOfTypeAll<Canvas>().FirstOrDefault(c => c.gameObject.scene.IsValid() && Plugin.Path_(c.transform).EndsWith(want));
        }
        Transform Template(string name) => menu.transform.Find("Jitter Parent/Controls/Holder/VideoSettings/" + name);

        static Outline outline;
        public static void CopyOutline(Outline o)
        {
            if (!outline && me && me.menu) outline = me.Template("Back/Text")?.GetComponent<Outline>();
            if (!outline) return;
            o.effectColor = outline.effectColor; o.effectDistance = outline.effectDistance; o.useGraphicAlpha = outline.useGraphicAlpha;
        }

        void AddButton()
        {
            main = menu.transform.Find("Jitter Parent/Main")?.gameObject;
            if (!main) return;
            var src = main.transform.Find(InMenu ? "GoToPlaySettings" : "Resume");
            var settings = main.transform.Cast<Transform>().FirstOrDefault(t => t.name == "Controls" && t.gameObject.activeSelf);
            if (!src || !settings) return;
            mainButton = Instantiate(src.gameObject, main.transform);
            mainButton.name = "Multiplayer";
            var b = mainButton.GetComponent<Button>();
            b.onClick = new Button.ButtonClickedEvent();
            b.onClick.AddListener(Show);
            Clean(mainButton);
            mainButton.GetComponentInChildren<Text>(true).text = "MULTIPLAYER";
            var above = InMenu ? src : settings;
            var below = InMenu ? settings : main.transform.Find("Exit");
            mainButton.transform.SetSiblingIndex(above.GetSiblingIndex() + 1);
            Link(above.GetComponent<Selectable>(), b); Link(b, below.GetComponent<Selectable>());
            var n = main.GetComponent<MenuNavigation>();
            if (n && n._buttons != null && n._buttons.Length > 0)
            {
                var l = n._buttons.ToList(); int at = l.IndexOf(above.GetComponent<Selectable>());
                l.Insert(at < 0 ? l.Count : at + 1, b); n._buttons = l.ToArray();
            }
            if (InMenu)
            {
                var four = new[] { src, mainButton.transform, settings, main.transform.Find("Exit") }; float at = 0.405f, half = 0.045f;
                foreach (var t in four)
                {
                    if (!t) continue;
                    var r = (RectTransform)t; var size = r.rect.size;
                    r.anchorMin = new Vector2(r.anchorMin.x, at - half); r.anchorMax = new Vector2(r.anchorMax.x, at + half);
                    r.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, size.y); r.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, size.x);
                    r.anchoredPosition = new Vector2(((RectTransform)src).anchoredPosition.x, 0); at -= 0.096f;
                }
                return;
            }
            pause = menu.transform;
            var col = new[] { src, main.transform.Find("Video mode"), settings, mainButton.transform, below };
            float top = ((RectTransform)src).anchorMin.y, left = ((RectTransform)src).anchorMin.x, h = ((RectTransform)src).anchorMax.y - top, wide = ((RectTransform)src).anchorMax.x - left;
            for (int i = 0; i < col.Length; i++)
            {
                if (!col[i]) continue;
                var r = (RectTransform)col[i]; float y = top + 0.02f - i * 0.068f;
                r.anchorMin = new Vector2(left, y); r.anchorMax = new Vector2(left + wide, y + h); r.anchoredPosition = ((RectTransform)src).anchoredPosition; r.sizeDelta = ((RectTransform)src).sizeDelta;
            }
        }

        static void Link(Selectable up, Selectable down)
        {
            var u = up.navigation; u.selectOnDown = down; up.navigation = u;
            var d = down.navigation; d.selectOnUp = up; down.navigation = d;
        }
        static void Clean(GameObject go)
        {
            foreach (var c in go.GetComponentsInChildren<MonoBehaviour>(true))
                if (c && !(c is Graphic) && !(c is Selectable) && !(c is Shadow) && !(c is LayoutElement)) DestroyImmediate(c);
        }

        public static void Show() { if (me) me.OpenPage(Page.Main); }
        public static void Close() { if (me) me.Hide(); }

        void OpenPage(Page p)
        {
            if (!GameCanvas()) return;
            page = p; typing = false;
            if (!root)
            {
                root = new GameObject("NunMP Page", typeof(RectTransform), typeof(Image)) { layer = main.layer };
                root.SetActive(false);
                var rt = (RectTransform)root.transform;
                rt.SetParent(main.transform.parent, false); Stretch(rt);
                root.GetComponent<Image>().color = new Color(0, 0, 0, 0.75f);
                var box = new GameObject("Rows", typeof(RectTransform), typeof(VerticalLayoutGroup)) { layer = main.layer };
                box.transform.SetParent(rt, false); Stretch((RectTransform)box.transform);
                var v = box.GetComponent<VerticalLayoutGroup>();
                v.childAlignment = TextAnchor.MiddleCenter; v.spacing = 3; v.childControlHeight = v.childControlWidth = true; v.childForceExpandHeight = v.childForceExpandWidth = false;
                rowsParent = box.transform;
            }
            foreach (var o in Others()) o.SetActive(false);
            Stage.Hide();
            rows.Clear();
            if (nav) { nav.enabled = false; DestroyImmediate(nav); }
            for (int i = rowsParent.childCount - 1; i >= 0; i--) DestroyImmediate(rowsParent.GetChild(i).gameObject);
            main.SetActive(false); open = true;
            Build();
            root.SetActive(true);
        }
        static void Stretch(RectTransform r) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; }

        IEnumerable<GameObject> Others() => main.transform.parent.Cast<Transform>().Select(t => t.gameObject).Where(g => g != root && g.GetComponentInChildren<Selectable>(true));

        void Hide()
        {
            open = false; typing = false; Voice.MicTest = false; Stage.Hide();
            if (root) root.SetActive(false);
            if (main && !Others().Any(o => o.activeSelf)) main.SetActive(true);
        }

        void Update()
        {
            if (SteamLobby.Ready && Time.unscaledTime > nextFriends && open) { nextFriends = Time.unscaledTime + 3f; friends = SteamLobby.FriendLobbies(); }
            if (!mainButton && Time.frameCount % 10 == 0 && GameCanvas()) AddButton();
            if (wanted && InMenu && mainButton && mainButton.activeInHierarchy) { wanted = false; Show(); }
            if (!open) return;
            if (!root || !root.activeInHierarchy) { if (root && !menu.gameObject.activeInHierarchy) Hide(); return; }
            if (Others().Any(o => o.activeSelf)) { Hide(); return; }
            if (typing) Type();
            else if (Input.GetKeyDown(KeyCode.Escape) && InMenu) Back();
            if (page == Page.Look) { if (Input.GetKeyDown(KeyCode.LeftArrow)) Turn(-1); else if (Input.GetKeyDown(KeyCode.RightArrow)) Turn(1); }
            if (Time.unscaledTime >= nextRefresh) { nextRefresh = Time.unscaledTime + (Voice.MicTest || typing ? 0.05f : 0.2f); Build(); }
        }
        void Back() { if (page == Page.Main) Hide(); else OpenPage(page == Page.Nun ? Page.Extra : page == Page.Volume ? Page.Sound : Page.Main); StopTyping(); }

        void Build()
        {
            specs = new List<Spec>();
            if (page == Page.Main) { if (Session.Active) Lobby(); else Offline(); } else if (page == Page.Extra) ExtraPage(); else if (page == Page.Nun) NunPage(); else if (page == Page.Name) NamePage(); else if (page == Page.Friend) FriendPage(); else if (page == Page.Look) LookPage(); else if (page == Page.Volume) VolumePage(); else SoundPage();
            if (page != Page.Look) Stage.Hide(); root.GetComponent<Image>().color = new Color(0, 0, 0, page == Page.Look ? 1f : 0.75f);
            if (Time.unscaledTime < noticeUntil && page == Page.Main) { Gap(6); Line(notice); }
            float tall = specs.Sum(s => s.height), room = 436 - 3 * (specs.Count - 1);
            if (tall > room) foreach (var s in specs) s.height = Mathf.FloorToInt(s.height * room / tall);
            bool same = specs.Count == rows.Count;
            for (int i = 0; same && i < specs.Count; i++) same = specs[i].kind == rows[i].kind && specs[i].on == rows[i].spec.on && (specs[i].click == null && specs[i].set == null) == (rows[i].spec.click == null && rows[i].spec.set == null);
            if (!same)
            {
                int sel = nav ? nav._idx : 0; string was = nav && sel >= 0 && sel < nav._buttons.Length ? rows.FirstOrDefault(r => r.sel == nav._buttons[sel])?.spec.label : null;
                if (nav) DestroyImmediate(nav);
                foreach (var r in rows) DestroyImmediate(r.go);
                rows.Clear();
                foreach (var s in specs) rows.Add(Make(s));
                for (int i = 0; i < rows.Count; i++) Fill(rows[i], specs[i]);
                var usable = rows.Where(r => r.sel && r.spec.on).ToList();
                if (usable.Count > 0)
                {
                    bool act = rowsParent.gameObject.activeSelf; rowsParent.gameObject.SetActive(false);
                    nav = rowsParent.gameObject.AddComponent<MenuNavigation>();
                    nav._buttons = usable.Select(r => r.sel).ToArray();
                    rowsParent.gameObject.SetActive(act);
                    int at = usable.FindIndex(r => r.spec.label == was);
                    if (at > 0) nav.highlight(at);
                }
            }
            else for (int i = 0; i < rows.Count; i++) Fill(rows[i], specs[i]);
        }

        const float Wide = 560;
        Row Make(Spec s)
        {
            var r = new Row { kind = s.kind, spec = s };
            bool act = s.on && (s.click != null || s.set != null), person = s.kind == Kind.Player || s.kind == Kind.Pair;
            if (s.kind == Kind.Gap) { r.go = new GameObject("gap", typeof(RectTransform), typeof(LayoutElement)); r.go.transform.SetParent(rowsParent, false); }
            else
            {
                r.go = Instantiate(Template(s.kind == Kind.Toggle ? "CRT" : s.kind == Kind.Slider ? "NunVolume" : s.kind == Kind.Button || person ? "Video" : "Title").gameObject, rowsParent);
                r.go.name = s.kind.ToString(); r.go.SetActive(true);
                Clean(r.go);
                var arrow = r.go.transform.Find("Arrow") as RectTransform;
                if (arrow) { arrow.anchorMin = arrow.anchorMax = new Vector2(0, 0.5f); arrow.anchoredPosition = new Vector2(14, 0); arrow.sizeDelta = new Vector2(26, 21); arrow.gameObject.SetActive(act); }
                foreach (Transform t in r.go.transform) if (t.name.StartsWith("Label (")) t.gameObject.SetActive(false);
                r.label = r.go.transform.Find("Label").GetComponent<Text>();
                bool full = s.kind == Kind.Title || s.kind == Kind.Text;
                Lay(r.label.rectTransform, full ? 0 : 36 / Wide, full ? 1 : 0.62f);
                Plain(r.label); r.label.alignment = full ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
                if (s.kind == Kind.Text) { r.label.fontSize = 14; r.label.verticalOverflow = VerticalWrapMode.Overflow; }
                if (s.kind == Kind.Title) r.label.fontSize = 22;
                var val = r.go.transform.Find("Selection");
                if (val) { r.value = val.GetComponent<Text>(); Lay(r.value.rectTransform, s.kind == Kind.Pair ? 0.53f : 0.45f, 1); Plain(r.value); r.value.alignment = s.kind == Kind.Pair ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight; }
                if (s.kind == Kind.Pair) { r.label.fontSize = 16; if (r.value) r.value.fontSize = 16; }
                if (full || person) { var tg = r.go.GetComponent<Selectable>(); if (tg) DestroyImmediate(tg); }
                else r.sel = r.go.GetComponent<Selectable>();
                if (s.kind == Kind.Toggle)
                {
                    var tg = (Toggle)r.sel; tg.onValueChanged = new Toggle.ToggleEvent();
                    tg.onValueChanged.AddListener(_ => { if (!filling) r.spec.click?.Invoke(); Soon(); });
                    var bg = (RectTransform)r.go.transform.Find("Background");
                    bg.anchorMin = bg.anchorMax = new Vector2(1, 0.5f); bg.sizeDelta = new Vector2(16, 16); bg.anchoredPosition = new Vector2(-9, 0);
                }
                else if (s.kind == Kind.Slider)
                {
                    var sl = (Slider)r.sel; sl.onValueChanged = new Slider.SliderEvent(); sl.wholeNumbers = false;
                    filling = true; sl.minValue = s.min; sl.maxValue = s.max; filling = false;
                    foreach (var part in new[] { r.go.transform.Find("Background") as RectTransform, sl.handleRect ? sl.handleRect.parent as RectTransform : null })
                        if (part) { part.anchorMin = new Vector2(1, part.anchorMin.y); part.anchorMax = new Vector2(1, part.anchorMax.y); part.sizeDelta = new Vector2(part.name == "Background" ? 146 : 122, part.sizeDelta.y); part.anchoredPosition = new Vector2(-73, part.anchoredPosition.y); }
                    sl.onValueChanged.AddListener(v => { if (!filling) r.spec.set?.Invoke(v); });
                }
                else if (r.sel is Button b)
                {
                    b.onClick = new Button.ButtonClickedEvent();
                    b.onClick.AddListener(() =>
                    {
                        if (Time.unscaledTime < ignoreClicks) return;
                        ignoreClicks = Time.unscaledTime + 0.12f;
                        r.spec.click?.Invoke(); Soon();
                    });
                }
                if (r.sel)
                {
                    var n = r.sel.navigation; n.mode = Navigation.Mode.None; r.sel.navigation = n;
                    r.go.AddComponent<Hover>().On = () => { int i = nav ? Array.IndexOf(nav._buttons, r.sel) : -1; if (i >= 0 && !typing && nav._idx != i) nav.highlight(i); };
                }
            }
            var le = r.go.GetComponent<LayoutElement>() ?? r.go.AddComponent<LayoutElement>();
            le.ignoreLayout = false; le.minWidth = le.preferredWidth = Wide; le.minHeight = le.preferredHeight = s.height; le.flexibleHeight = le.flexibleWidth = 0;
            return r;
        }
        void Soon() => nextRefresh = 0;
        static bool filling;
        static void Lay(RectTransform r, float from, float to) { r.anchorMin = new Vector2(from, 0); r.anchorMax = new Vector2(to, 1); r.offsetMin = r.offsetMax = Vector2.zero; }
        static void Plain(Text t) { t.resizeTextForBestFit = false; t.fontSize = 18; t.horizontalOverflow = HorizontalWrapMode.Overflow; }

        static void Fill(Row r, Spec s)
        {
            r.spec = s;
            if (r.label) r.label.text = s.label.ToUpperInvariant();
            if (r.value) r.value.text = s.value.ToUpperInvariant();
            if (r.sel) r.sel.interactable = s.on;
            if (r.label) { var c = r.label.color; c.a = s.on ? 1 : 0.6f; r.label.color = c; if (r.value) r.value.color = c; }
            filling = true;
            if (r.sel is Toggle t && t.isOn != (s.f > 0.5f)) t.isOn = s.f > 0.5f;
            if (r.sel is Slider sl && Mathf.Abs(sl.value - s.f) > 0.001f) sl.value = s.f;
            filling = false;
        }

        class Hover : MonoBehaviour, IPointerEnterHandler { public Action On; public void OnPointerEnter(PointerEventData e) => On?.Invoke(); }

        void Title(string s) => specs.Add(new Spec { kind = Kind.Title, label = s, height = 34 });
        void Line(string s) => specs.Add(new Spec { kind = Kind.Text, label = s, height = 18 });
        void Gap(int h) => specs.Add(new Spec { kind = Kind.Gap, height = h });
        void Item(string s, Action click, string value = "", bool on = true) => specs.Add(new Spec { kind = Kind.Button, label = s, value = value, click = click, on = on });
        void Tick(string s, bool v, Action flip, bool on = true) => specs.Add(new Spec { kind = Kind.Toggle, label = s, f = v ? 1 : 0, click = flip, on = on });
        void Slide(string s, float v, float min, float max, Action<float> set) => specs.Add(new Spec { kind = Kind.Slider, label = s, f = v, min = min, max = max, set = set });

        static bool typing; string code = "";
        void Type()
        {
            bool paste = (Input.GetKey(KeyCode.LeftCommand) || Input.GetKey(KeyCode.RightCommand) || Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) && Input.GetKeyDown(KeyCode.V);
            if (page == Page.Name)
            {
                if (paste) typed = Fit(typed + GUIUtility.systemCopyBuffer);
                else foreach (var ch in Input.inputString)
                    {
                        if (ch == '\b') { if (typed.Length > 0) typed = typed.Substring(0, typed.Length - 1); }
                        else if (ch == '\n' || ch == '\r') { TakeTyped(); return; }
                        else typed = Fit(typed + ch);
                    }
                if (Input.GetKeyDown(KeyCode.Escape)) StopTyping();
                return;
            }
            if (paste) code = Tidy(GUIUtility.systemCopyBuffer);
            else foreach (var ch in Input.inputString)
                {
                    if (ch == '\b') { if (code.Length > 0) code = code.Substring(0, code.Length - 1); }
                    else if (ch == '\n' || ch == '\r') { TryJoin(); return; }
                    else if (char.IsLetterOrDigit(ch) && code.Length < 20) code += char.ToUpperInvariant(ch);
                }
            if (Input.GetKeyDown(KeyCode.Escape)) StopTyping();
        }
        string typed = "";
        static string Fit(string s) => new string(s.Where(c => c >= ' ' && c < 127 && c != '<' && c != '>').Take(Session.MaxName).ToArray());
        void TakeTyped() { StopTyping(); if (typed.Trim() != "") Chosen = typed.Trim(); typed = ""; }
        static string Shown => Session.Active && Session.Peers.TryGetValue(Session.MySlot, out var p) ? p.Name : MyName;
        void NamePage()
        {
            Title("- YOUR NAME -"); Gap(4);
            Line("Others see you as " + Shown); Gap(4);
            Item("Type a name", () => { if (typing) TakeTyped(); else { typed = ""; StartTyping(); } }, typing ? typed + (Time.unscaledTime % 1 < 0.5f ? "_" : " ") : "");
            Item("Random name", () => { StopTyping(); typed = ""; Chosen = AnyName(); });
            if (typing) Line("Type it, then press Enter");
            if (SteamLobby.Ready) Item("Your Steam name", () => { StopTyping(); Chosen = ""; }, Chosen == "" ? "In use" : "");
            Gap(4); Item("Back", Back);
        }
        static string Tidy(string s)
        {
            var m = System.Text.RegularExpressions.Regex.Match((s ?? "").ToUpperInvariant(), @"\b[2-9A-HJ-NP-Z]{6}(-[2-9A-HJ-NP-Z]{6}){1,2}\b");
            return new string(Codes.Clean(m.Success ? m.Value : s).Take(20).ToArray());
        }
        void StartTyping()
        {
            if (page != Page.Name && code == "")
            {
                var c = Tidy(GUIUtility.systemCopyBuffer);
                if (page == Page.Friend ? Direct != null && Direct.IsAnswer(c) : Codes.TryLobby(c, out _, out _) || SteamLobby.Ready && c.Length == 7 && SteamLobby.TryCode(c, out _)) code = c;
            }
            typing = true;
            if (nav) nav.enabled = false;
            if (EventSystem.current) EventSystem.current.sendNavigationEvents = false;
        }
        void StopTyping()
        {
            typing = false;
            if (nav) nav.enabled = true;
            if (EventSystem.current) EventSystem.current.sendNavigationEvents = true;
            ignoreClicks = Time.unscaledTime + 0.2f;
        }
        void TryJoin()
        {
            StopTyping();
            if (code == "") return;
            if (Session.Active)
            {
                if (Direct == null) return;
                if (Direct.Invite(code)) { code = ""; OpenPage(Page.Main); Notice("Trying to reach your friend"); }
                else Notice(code.Length == Codes.Lobby ? "That is a lobby code - your friend sees another one" : "That code isn't right - it has 12 letters and numbers");
            }
            else if (code.Length == Codes.Lobby)
            {
                if (Codes.TryLobby(code, out _, out _)) { JoinDirect(code); code = ""; }
                else Notice("There is a mistake in that code");
            }
            else if (code.Length == Codes.Answer) Notice("That code is for the host: they type it in their lobby");
            else if (SteamLobby.TryCode(code, out var id)) { if (SteamLobby.Ready) { SteamLobby.Join(id); code = ""; } else Notice("That is a Steam lobby - open Steam first"); }
            else Notice("That code isn't complete - it has 18 letters and numbers");
        }

        static string notice = ""; static float noticeUntil;
        public static void Notice(string s) { if (string.IsNullOrEmpty(s)) return; notice = s; noticeUntil = Time.unscaledTime + 10f; Plugin.Log.LogInfo("notice: " + s); if (!open || page != Page.Main) Hud.Feed(s); }

        static bool wanted;
        void Offline()
        {
            Title("- MULTIPLAYER -"); Gap(8);
            if (!InMenu) { Line("This ends your current game"); Gap(4); Item("Continue", () => { wanted = true; Time.timeScale = 1f; SceneManager.LoadScene(GameFlow.MenuScene); }); Item("Back", Hide); return; }
            Item("Host a game", HostDirect);
            foreach (var f in friends.Take(5)) Item("Join " + Short(f.name, 24), () => SteamLobby.Join(f.lobby));
            Item("Join with a code", () => { if (typing) TryJoin(); else StartTyping(); }, typing ? Typed : code == "" ? "" : Codes.Pretty(code));
            if (typing) Line("Type or paste the code, then press Enter");
            if (SteamLobby.Ready) Item("Host through Steam", () => SteamLobby.Create(Session.Mode));
            if (Plugin.Dev) { Item("Dev: host local", () => Session.StartHost(new UdpTransport(true), MyName)); Item("Dev: join local", () => Session.StartClient(new UdpTransport(false), MyName)); }
            Item("Your name", () => OpenPage(Page.Name), Short(Shown, 20));
            Item("Voice and sound", () => OpenPage(Page.Sound));
            Item("Back", Hide);
            if (SteamLobby.Ready && SteamLobby.Error != "") { Gap(4); Line(SteamLobby.Error); }
            else if (Session.Status != "offline") { Gap(4); Line(Session.Status); }
        }
        static DirectTransport Direct => Session.T as DirectTransport;
        static DirectTransport Connect(string to) => new DirectTransport(new Wire(), () => clock.Elapsed.TotalSeconds, t => Plugin.Log.LogInfo("net: " + t), to);
        static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        public static void HostDirect() { SteamLobby.Error = ""; noticeUntil = 0; me.code = ""; Session.StartHost(Connect(null), MyName); }
        public static void JoinDirect(string to) { SteamLobby.Error = ""; noticeUntil = 0; me.code = ""; Session.StartClient(Connect(to), MyName); }
        string Typed => Codes.Pretty(code) + (Time.unscaledTime % 1 < 0.5f ? "_" : " ");
        void Copy(string label, string what, string shown) => Item(label, () => { GUIUtility.systemCopyBuffer = shown; copied = Time.unscaledTime; }, Time.unscaledTime - copied < 1.5f ? "Copied" : shown, what != null);

        static string Short(string s, int n) => s.Length <= n ? s : s.Substring(0, n - 1) + ".";

        float copied = -9;
        void Lobby()
        {
            bool host = Session.IsHost, waiting = !Session.GameStarted;
            void Code()
            {
                if (Direct != null)
                {
                    var c = Direct.Code; Copy("Lobby code", c, c == null ? "One moment..." : Codes.Pretty(c));
                    if (!host) return;
                    Item("Friend can't get in?", () => { OpenPage(Page.Friend); code = ""; });
                }
                else if (SteamLobby.Lobby != Steamworks.CSteamID.Nil) Copy("Lobby code", SteamLobby.Code, SteamLobby.Code);
            }
            if (!Session.Connected && Direct != null && Direct.Searching)
            {
                Title("- MULTIPLAYER -"); Gap(8);
                var a = Direct.AnswerCode;
                if (a == null) Line("Connecting...");
                else
                {
                    Line("Send the host this code. They type it in their lobby"); Gap(4);
                    Copy("Your code", a, Codes.Pretty(a));
                    if (Direct.SearchTime > 60) { Gap(4); Line("Still nothing? Let somebody else host"); }
                }
                Gap(8); Item("Cancel", Leave); return;
            }
            if (!Session.Connected) { Title("- MULTIPLAYER -"); Code(); Gap(8); Line(Session.Status); Gap(8); Item("Cancel", Leave); return; }
            Players(); Code();
            if (waiting && InMenu)
            {
                {
                    int look = Characters.Mine;
                    Item("Your name", () => OpenPage(Page.Name), Short(Shown, 20));
                    Item("Your character", () => { looking = Characters.Of(Session.MySlot); OpenPage(Page.Look); }, look < Characters.All.Length ? Characters.All[Characters.Of(Session.MySlot)].name : "Any");
                    var sk = Scenarios(); int now = Mathf.Max(0, sk.FindIndex(k => k.textureID == TextureSwapper.CurrentID));
                    if (sk.Count > 0) Item("Scenario", () => { sk[(now + 1) % sk.Count].ChooseSkin(); Session.SendRoster(); }, LanguageManager.get_Localization(sk[now].displayName), host);
                    Item("Difficulty", () => { DifficultyController.CurrentDifficulty = (DifficultyLevel)(((int)DifficultyController.CurrentDifficulty + 1) % 5); Session.SendRoster(); }, LanguageManager.get_Localization("menu_" + DifficultyController.CurrentDifficulty.ToString().ToLowerInvariant()), host);
                }
                Item("Extra options", () => OpenPage(Page.Extra), Rules.Changed || Session.Mode == NunMode.Id || RandomizeItemLocationsMode.RandomModeEnabled ? "In use" : "");
            }
            Item("Voice and sound", () => OpenPage(Page.Sound));
            Gap(4);
            if (host && waiting && InMenu) Item("Start game", () => { Hide(); GameFlow.HostStart(); if (!Session.GameStarted) Show(); });
            else if (!host && waiting && InMenu && Session.HostPlaying && Session.Mode != NunMode.Id) Item("Rejoin the game", Session.AskRejoin);
            else if (!host && waiting && InMenu) Line(Session.HostPlaying ? "They are playing - you're in for the next round" : "Waiting for the host to start");
            Item("Leave the lobby", Leave);
            Item("Back", Hide);
        }

        static int looking;
        void Turn(int by) { looking = (looking + by + Characters.All.Length) % Characters.All.Length; Soon(); }
        void LookPage()
        {
            if (!Session.Active || !Session.Connected || Session.GameStarted || !InMenu) { page = Page.Main; Stage.Hide(); if (Session.Active) Lobby(); else Offline(); return; }
            var by = Session.Peers.Values.FirstOrDefault(p => p.Slot != Session.MySlot && p.Look == looking); bool mine = Characters.Mine == looking;
            Title("- YOUR CHARACTER -"); Gap(244);
            Title(Characters.All[looking].name);
            Item("Next", () => Turn(1)); Item("Previous", () => Turn(-1));
            Item("Select", () => { Session.SetLook((byte)looking); OpenPage(Page.Main); }, by != null ? "Taken by " + Short(by.Name, 14) : mine ? "In use" : "", by == null);
            Item("Back", Back);
            Stage.Show(root.transform, looking);
        }

        void VolumePage()
        {
            Title("- VOLUME -"); Gap(8);
            Slide("Everything", Volumes.All, 0, 1, v => Volumes.Save("all", Volumes.All = v));
            Slide("The nun", Volumes.Nun, 0, 1, v => Volumes.Nun = v);
            Slide("Footsteps", Volumes.Steps, 0, 2, v => Volumes.Save("steps", Volumes.Steps = v));
            Slide("Whistles", Volumes.Whistles, 0, 2, v => Volumes.Save("whistles", Volumes.Whistles = v));
            Slide("Your own voice", Volumes.Own, 0, 1, v => Volumes.Save("own", Volumes.Own = v));
            Slide("All voices", Voice.Volume, 0, 3, v => { Voice.Volume = v; Voice.SaveSettings(); });
            if (Session.Active) foreach (var p in Session.Peers.Values.Where(p => p.Slot != Session.MySlot).OrderBy(p => p.Slot)) { var who = p.Who; Slide("Voice: " + Short(p.Name, 18), Volumes.Of(who), 0, 2, v => Volumes.Set(who, v)); }
            Gap(8); Item("Back", Back);
        }

        void FriendPage()
        {
            if (Direct == null || !Session.IsHost) { page = Page.Main; typing = false; if (Session.Active) Lobby(); else Offline(); return; }
            Title("- FRIEND CAN'T GET IN? -"); Gap(8);
            Line("After a few seconds your friend sees a code. Type it here"); Gap(4);
            Item("Friend's code", () => { if (typing) TryJoin(); else StartTyping(); }, typing ? Typed : Codes.Pretty(code));
            Line(Time.unscaledTime < noticeUntil ? notice : typing ? "Press Enter when it's complete" : " ");
            Gap(4); Item("Back", Back);
        }

        void Players()
        {
            var all = Session.Peers.Values.OrderBy(p => p.Order).ThenBy(p => p.Slot).ToList();
            bool round = Session.GameStarted || Session.HostPlaying, two = all.Count > 4;
            bool Away(Peer p) => round && !p.Playing;
            string Who(Peer p)
            {
                bool me = p.Slot == Session.MySlot, host = p.Slot == Session.HostSlot;
                string tag = me && host ? " (you, host)" : me ? " (you)" : host ? " (host)" : "";
                if (two && Away(p)) tag = " (in menu)";
                return Short(p.Name, two ? 24 - tag.Length : Session.MaxName) + tag;
            }
            string What(Peer p) => (Away(p) ? "In the menu" : LivesSync.Out.Contains(p.Slot) && Session.GameStarted ? "Out" : Characters.All[Characters.Of(p.Slot)].name) + (p.Slot != Session.HostSlot && p.Ping >= 0 ? $"  {p.Ping} ms" : "");
            string No(int i) => i + 1 + " ";
            Title($"- PLAYERS: {all.Count} OF {Session.MaxPlayers} -");
            if (two) for (int i = 0; i < all.Count; i += 2) specs.Add(new Spec { kind = Kind.Pair, label = No(i) + Who(all[i]), value = i + 1 < all.Count ? No(i + 1) + Who(all[i + 1]) : "", height = 20 });
            else for (int i = 0; i < all.Count; i++) specs.Add(new Spec { kind = Kind.Player, label = No(i) + Who(all[i]), value = What(all[i]), height = 22 });
            if (all.Count == 1) Line("Nobody else is here yet");
            Gap(12);
        }

        static void Leave()
        {
            bool playing = Session.GameStarted;
            Session.Stop(); SteamLobby.Leave();
            if (playing) GameFlow.BackToMenu("You left the game");
        }
        static List<SkinUI> Scenarios() => Resources.FindObjectsOfTypeAll<SkinUI>().Where(s => s.gameObject.scene.IsValid() && (s.GetIsUnlocked() || !Session.IsHost)).OrderBy(s => s.transform.GetSiblingIndex()).ToList();

        static readonly byte[] Spaces = { 0, 4, 5, 6, 8 };
        void ExtraPage()
        {
            bool e = Session.IsHost && !Session.GameStarted;
            void Do(Action a) { a(); Session.SendRoster(); }
            bool host = Session.IsHost;
            Title("- EXTRA OPTIONS -"); Gap(4);
            Tick("Randomize item locations", RandomizeItemLocationsMode.RandomModeEnabled, () => { RandomizeItemLocationsMode.RandomModeEnabled = !RandomizeItemLocationsMode.RandomModeEnabled; Session.SendRoster(); }, e);
            Tick("A voice helps when you're lost", Rules.Hints, () => Do(() => Rules.Hints = !Rules.Hints), e);
            Tick("Friends can help you up", Rules.Revive, () => Do(() => Rules.Revive = !Rules.Revive), e);
            Item("Inventory space", () => Do(() => Rules.Space = Spaces[(Array.IndexOf(Spaces, Rules.Space) + 1) % Spaces.Length]), Rules.Space == 0 ? "Original" : Rules.Space + " items", e);
            Item("Lives", () => Do(() => Rules.Lives = (Rules.Lives + 1) % 10), Rules.Lives == 0 ? "Original" : Rules.Lives.ToString(), e);
            Item("Lives belong to", () => Do(() => Rules.Mode = Rules.Mode == Rules.LivesMode.Shared ? Rules.LivesMode.PerPlayer : Rules.LivesMode.Shared), Rules.Mode == Rules.LivesMode.Shared ? "The whole team" : "Each player", e);
            if (Rules.Mode == Rules.LivesMode.PerPlayer) Item("Out of lives", () => Do(() => Rules.Out = Rules.Out == Rules.OutMode.Spectate ? Rules.OutMode.GameOverAll : Rules.OutMode.Spectate), Rules.Out == Rules.OutMode.Spectate ? "Watch the others" : "Game over for all", e);
            Tick("The nun hears you talk", Rules.NunHearsVoice, () => Do(() => Rules.NunHearsVoice = !Rules.NunHearsVoice), e);
            Item("How the nun behaves", () => OpenPage(Page.Nun), Rules.NunChanged ? "In use" : "");
            Tick("One of you plays the nun", Session.Mode == NunMode.Id, () => { Session.Mode = Session.Mode == NunMode.Id ? "coop" : NunMode.Id; Session.SendRoster(); }, e);
            if (Session.Mode == NunMode.Id)
            {
                var slots = new List<byte> { 255 }; slots.AddRange(Session.Peers.Keys.OrderBy(k => k));
                Item("Who is the nun", () => { Rules.NunSlot = slots[(slots.IndexOf(Rules.NunSlot) + 1) % slots.Count]; Session.SendRoster(); }, Session.Peers.TryGetValue(Rules.NunSlot, out var np) ? Short(np.Name, 16) : "Random", e);
                bool pick = Rules.NunSlot == Session.MySlot || (e && Rules.NunSlot == 255);
                int at = Array.FindIndex(Rules.Skins, k => (byte)k.id == Rules.NunSkin);
                Item("Her look", () =>
                {
                    var b = (byte)Rules.Skins[(at + 1) % Rules.Skins.Length].id;
                    if (host) { Rules.NunSkin = b; Session.SendRoster(); } else Session.SendPref(b);
                }, at < 0 ? "Same as scenario" : Rules.Skins[at].label, pick);
            }
            if (!e) { Gap(4); Line("The host sets these"); }
            Gap(6); Item("Back", Back);
        }

        void NunPage()
        {
            bool e = Session.IsHost && !Session.GameStarted;
            void Do(Action a) { a(); Session.SendRoster(); }
            Title("- HOW THE NUN BEHAVES -"); Gap(8);
            Tick("She loses patience (no camping)", Rules.Pacing, () => Do(() => Rules.Pacing = !Rules.Pacing), e);
            Tick("A breather after she got somebody", Rules.Breather, () => Do(() => Rules.Breather = !Rules.Breather), e);
            Tick("She remembers whom else she saw", Rules.Smart, () => Do(() => Rules.Smart = !Rules.Smart), e);
            Tick("She reacts to sounds", Rules.Sounds, () => Do(() => Rules.Sounds = !Rules.Sounds), e);
            Tick("Walls and doors dampen sounds", Rules.RealEars, () => Do(() => Rules.RealEars = !Rules.RealEars), e);
            Tick("Sometimes she stalks you", Rules.Stalks, () => Do(() => Rules.Stalks = !Rules.Stalks), e);
            Tick("Nowhere is safe: she crawls, jumps", Rules.NoSafe, () => Do(() => Rules.NoSafe = !Rules.NoSafe), e);
            if (!e) { Gap(4); Line("The host sets these"); }
            Gap(8); Item("Back", Back);
        }

        static readonly float[] Boosts = { 1, 2, 4, 8, 16, 32 };
        static string[] mics = new string[0]; static float nextMics;
        void SoundPage()
        {
            if (Time.unscaledTime > nextMics) { nextMics = Time.unscaledTime + 3f; mics = Microphone.devices; }
            Title("- VOICE AND SOUND -"); Gap(8);
            Tick("Push to talk (hold V)", Voice.PushToTalk, () => { Voice.PushToTalk = !Voice.PushToTalk; Voice.SaveSettings(); });
            Item("Volume", () => OpenPage(Page.Volume));
            Tick("Rooms echo your own voice", Voice.OwnEcho, () => { Voice.OwnEcho = !Voice.OwnEcho; Voice.SaveSettings(); });
            Item("Microphone", () =>
            {
                if (!DirectMic.InUse) { DirectMic.UseDirect = true; DirectMic.DeviceIndex = 0; }
                else if (DirectMic.DeviceIndex + 1 < mics.Length) DirectMic.DeviceIndex++;
                else if (DirectMic.SteamToo) DirectMic.UseDirect = false;
                else DirectMic.DeviceIndex = 0;
                DirectMic.Save(); DirectMic.Stop();
            }, !DirectMic.InUse ? "Steam's" : mics.Length == 0 ? "None found" : Short(DirectMic.Device ?? "none", 24));
            if (DirectMic.InUse)
                Item("Microphone boost", () =>
                {
                    int i = DirectMic.AutoBoost ? -1 : Array.FindIndex(Boosts, b => b >= DirectMic.Boost - 0.01f);
                    DirectMic.AutoBoost = i == Boosts.Length - 1;
                    if (!DirectMic.AutoBoost) DirectMic.Boost = Boosts[i + 1];
                    DirectMic.Save();
                }, DirectMic.AutoBoost ? "Automatic" : $"{DirectMic.Boost:0}x");
            Tick("Test the microphone", Voice.MicTest, () => Voice.MicTest = !Voice.MicTest);
            Line(Voice.MicTest ? Hud.Meter(Voice.MyLevel * 4, 30) : DirectMic.InUse && DirectMic.Error != "" ? DirectMic.Error : " ");
            if (Session.Mode == NunMode.Id) Slide("Spotted sound (nun)", NunPlayer.NoticeVolume, 0, 1, v => { NunPlayer.NoticeVolume = v; PlayerPrefs.SetFloat("nunmp_noticevol", v); });
            Gap(8); Item("Back", Back);
        }

        public static string Debug => me ? $"open={open} page={page} canvas={me.menu} rows=" + string.Join(" | ", me.rows.Where(r => r.label).Select(r => r.label.text + (r.value ? "=" + r.value.text : "") + (r.sel && !r.sel.interactable ? " (off)" : ""))) : "none";
        public static string TestType(string text) { me.code = Tidy(text); me.TryJoin(); return notice; }
        public static string TestClick(string label)
        {
            var r = me.rows.FirstOrDefault(x => x.sel && x.label.text.StartsWith(label.ToUpperInvariant()));
            if (r == null) return "no row";
            me.ignoreClicks = 0;
            ((IPointerClickHandler)r.sel).OnPointerClick(new PointerEventData(EventSystem.current)); me.nextRefresh = 0;
            return "clicked " + r.label.text;
        }
    }
}
