using System.Collections.Generic;
using System.Linq;
using GrannyClone;
using NunMP.Sync;
using UnityEngine;
using UnityEngine.UI;

namespace NunMP.UI
{
    class Stage : MonoBehaviour
    {
        static readonly Vector3 Place = new Vector3(0, -900f, 0);
        class Doll { public GameObject go; public float from, to, t = 1; public Transform chest, lArm, rArm; public Quaternion chest0; }
        readonly Dictionary<int, Doll> dolls = new Dictionary<int, Doll>();
        static Stage me; Camera cam; RenderTexture view; RawImage screen; int shown = -1; float turn; SkinnedMeshRenderer like; Renderer[] near;

        public static string Debug => me ? $"shown={me.shown} dolls={me.dolls.Count} on={me.gameObject.activeSelf} like={(me.like ? me.like.sharedMaterial?.shader?.name : "-")}" : "none";

        public static void Show(Transform page, int who)
        {
            if (!me) me = new GameObject("NunMP Stage").AddComponent<Stage>();
            if (!me.Ready(page)) return;
            me.gameObject.SetActive(true); me.screen.gameObject.SetActive(true); me.Pick(who);
        }
        public static void Hide() { if (!me) return; if (me.screen) me.screen.gameObject.SetActive(false); me.gameObject.SetActive(false); me.shown = -1; foreach (var d in me.dolls.Values) if (d.go) { d.go.SetActive(false); d.t = 1; } }

        bool Ready(Transform page)
        {
            if (!like)
            {
                near = Resources.FindObjectsOfTypeAll<SkinUI>().Where(s => s.gameObject.scene.IsValid()).OrderBy(s => s.transform.GetSiblingIndex()).SelectMany(s => s.GetComponentsInChildren<Renderer>(true)).ToArray();
                like = near.OfType<SkinnedMeshRenderer>().FirstOrDefault(r => r.sharedMaterial && r.sharedMaterial.shader.name.StartsWith("psx")) ?? near.OfType<SkinnedMeshRenderer>().FirstOrDefault(r => r.sharedMaterial);
                if (!like) return false;
            }
            if (!cam)
            {
                transform.position = Place;
                view = new RenderTexture(300, 250, 24, SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float) ? RenderTextureFormat.RGB111110Float : RenderTextureFormat.Default) { filterMode = FilterMode.Point };
                cam = new GameObject("cam").AddComponent<Camera>(); cam.transform.SetParent(transform, false); cam.transform.localPosition = new Vector3(0, 1.0f, 3.1f); cam.transform.localRotation = Quaternion.Euler(1.5f, 180f, 0);
                cam.fieldOfView = 44; cam.nearClipPlane = 0.1f; cam.farClipPlane = 12f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black; cam.targetTexture = view; cam.allowHDR = false; cam.depth = -50;
                Lamp(new Vector3(0.9f, 2.6f, 2.2f), 3.2f, new Color(1f, 0.93f, 0.82f)); Lamp(new Vector3(-1.6f, 1.2f, 1.4f), 1.1f, new Color(0.6f, 0.7f, 1f));
            }
            if (!screen)
            {
                screen = new GameObject("NunMP Preview", typeof(RectTransform), typeof(RawImage)) { layer = page.gameObject.layer }.GetComponent<RawImage>();
                screen.transform.SetParent(page, false); screen.transform.SetAsFirstSibling(); screen.raycastTarget = false; screen.texture = view;
                var r = screen.rectTransform; r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f); r.sizeDelta = new Vector2(300, 250); r.anchoredPosition = new Vector2(0, 58);
            }
            return true;
        }
        void Lamp(Vector3 at, float power, Color c)
        {
            var l = new GameObject("lamp").AddComponent<Light>(); l.transform.SetParent(transform, false); l.transform.localPosition = at;
            l.type = LightType.Point; l.range = 7f; l.intensity = power; l.color = c; l.renderMode = LightRenderMode.ForcePixel;
        }

        void Pick(int who)
        {
            if (who == shown) return;
            if (dolls.TryGetValue(shown, out var old) && old.go) Move(old, -3f);
            shown = who; turn = 0;
            if (!dolls.TryGetValue(who, out var d) || !d.go)
            {
                var go = People.Figure(Characters.All[who].file, like, near); if (!go) return;
                go.transform.SetParent(transform, false); d = dolls[who] = new Doll { go = go };
                Transform Find(string n) => go.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == n);
                d.chest = Find("spine_02"); d.lArm = Find("upperarm_l"); d.rArm = Find("upperarm_r"); if (d.chest) d.chest0 = d.chest.localRotation;
                go.transform.localPosition = new Vector3(0, -3f, 0);
            }
            d.go.SetActive(true); Move(d, 0);
        }
        static void Move(Doll d, float to) { d.from = d.go.transform.localPosition.y; d.to = to; d.t = 0; }

        void Update()
        {
            if (!screen || !screen.isActiveAndEnabled) { Hide(); return; }
            float dt = Time.unscaledDeltaTime; turn += dt * 40f;
            foreach (var k in dolls)
            {
                var d = k.Value; if (!d.go || !d.go.activeSelf) continue;
                if (d.t < 1) { d.t = Mathf.Min(1, d.t + dt * 3f); d.go.transform.localPosition = new Vector3(0, Mathf.Lerp(d.from, d.to, d.t), 0); if (d.t >= 1 && d.to < 0) { d.go.SetActive(false); continue; } }
                if (k.Key == shown) d.go.transform.localRotation = Quaternion.Euler(0, Mathf.Sin(turn * Mathf.Deg2Rad) * 55f, 0);
                if (d.chest) d.chest.localRotation = d.chest0 * Quaternion.Euler(Mathf.Sin(Time.unscaledTime * 1.6f) * 1.2f, 0, 0);
            }
        }
        void OnDestroy() { if (view) view.Release(); }
    }
}
