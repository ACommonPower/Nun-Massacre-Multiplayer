using System.Collections.Generic;
using System.Linq;
using NunMP.Sync;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace NunMP.UI
{
    [DefaultExecutionOrder(1000)]
    public class Hud : MonoBehaviour
    {
        public static readonly Color Ink = new Color32(0xEE, 0xD8, 0xFF, 0xFF), Blue = new Color32(0xAB, 0xEA, 0xFF, 0xFF), Red = new Color(1, 0.1f, 0.1f);
        public const float W = 800f;
        public static float H => W * Screen.height / Screen.width;
        public static float PerPixel => W / Screen.width;

        static Canvas canvas; static readonly List<Text> texts = new List<Text>(); static readonly List<Image> bars = new List<Image>();
        static int usedT, usedB;
        static Font vcr;
        public static Font Vcr => vcr ? vcr : vcr = Resources.FindObjectsOfTypeAll<Font>().FirstOrDefault(f => f.name == "VCR_OSD_MONO");

        void Awake() => SceneManager.sceneLoaded += (s, _) => { canvas = null; texts.Clear(); bars.Clear(); usedT = usedB = 0; };

        void LateUpdate()
        {
            for (int i = 0; i < texts.Count; i++) if (texts[i]) texts[i].gameObject.SetActive(i < usedT);
            for (int i = 0; i < bars.Count; i++) if (bars[i]) bars[i].gameObject.SetActive(i < usedB);
            usedT = usedB = 0;
        }

        static readonly List<(string s, float at)> feed = new List<(string, float)>();
        const float Stay = 6f, Fade = 1.5f;
        public static void Feed(string s) { Plugin.Log.LogInfo("feed: " + s); feed.Add((s, Time.unscaledTime)); if (feed.Count > 5) feed.RemoveAt(0); }
        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            feed.RemoveAll(f => Time.unscaledTime - f.at > Stay + Fade);
            for (int i = 0; i < feed.Count; i++)
            {
                var c = Ink; c.a = 0.85f * Mathf.Clamp01((Stay + Fade - (Time.unscaledTime - feed[i].at)) / Fade);
                Text(feed[i].s, W - 34, LobbyMenu.ShowsPlayers ? H - 40 - (feed.Count - 1 - i) * 20 : 24 + i * 20, TextAnchor.UpperRight, 16, c);
            }
        }

        static bool Ready()
        {
            if (Event.current != null && Event.current.type != EventType.Repaint) return false;
            if (canvas) return true;
            var menu = LobbyMenu.GameCanvas();
            if (!menu || !menu.worldCamera || !Vcr) return false;
            var go = new GameObject("NunMP Hud", typeof(Canvas), typeof(CanvasScaler)) { layer = menu.gameObject.layer };
            canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = menu.worldCamera; canvas.planeDistance = menu.planeDistance; canvas.sortingOrder = 98;
            var sc = go.GetComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(800, 600); sc.matchWidthOrHeight = 0;
            return true;
        }

        static void At(RectTransform r, float x, float y, Vector2 pivot, Vector2 size)
        {
            r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = pivot; r.sizeDelta = size; r.anchoredPosition = new Vector2(x, -y);
        }

        public static void Text(string s, float x, float y, TextAnchor align = TextAnchor.UpperLeft, int size = 16, Color? color = null)
        {
            if (string.IsNullOrEmpty(s) || !Ready()) return;
            if (usedT == texts.Count)
            {
                var n = new GameObject("text", typeof(Text), typeof(Outline)) { layer = canvas.gameObject.layer }.GetComponent<Text>();
                n.transform.SetParent(canvas.transform, false);
                n.font = Vcr; n.raycastTarget = false; n.horizontalOverflow = HorizontalWrapMode.Overflow; n.verticalOverflow = VerticalWrapMode.Overflow;
                LobbyMenu.CopyOutline(n.GetComponent<Outline>());
                texts.Add(n);
            }
            var t = texts[usedT++];
            t.text = s.ToUpperInvariant(); t.fontSize = size; t.color = color ?? Ink; t.alignment = align;
            At(t.rectTransform, x, y, new Vector2(((int)align % 3) * 0.5f, 1 - ((int)align / 3) * 0.5f), new Vector2(10, 10));
        }
        public static void Center(string s, float y, bool large) => Text(s, W / 2, y, TextAnchor.UpperCenter, large ? 24 : 16);

        public static void Fill(float x, float y, float w, float h, Color c)
        {
            if (!Ready()) return;
            if (usedB == bars.Count)
            {
                var n = new GameObject("bar", typeof(Image)) { layer = canvas.gameObject.layer }.GetComponent<Image>();
                n.transform.SetParent(canvas.transform, false); n.transform.SetAsFirstSibling(); n.raycastTarget = false;
                bars.Add(n);
            }
            var b = bars[usedB++]; b.color = c;
            At(b.rectTransform, x, y, new Vector2(0, 1), new Vector2(w, h));
        }
        public static string Meter(float v, int n) { int k = Mathf.Clamp(Mathf.RoundToInt(v * n), 0, n); return "[" + new string('=', k) + new string('-', n - k) + "]"; }
    }
}
