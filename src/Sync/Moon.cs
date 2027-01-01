using UnityEngine;

namespace NunMP.Sync
{
    public static class Moon
    {
        const float Glow = 0.3f, Haze = 0.24f, Reach = 16f;
        static readonly Color blue = new Color(0.8f, 0.86f, 1f, 0f);
        static Light lamp; static Camera eye; static Color was; static bool raised;

        public static void Over(Camera cam)
        {
            if (!lamp)
            {
                lamp = new GameObject("NunMP moon").AddComponent<Light>(); lamp.type = LightType.Point; lamp.shadows = LightShadows.None; lamp.renderMode = LightRenderMode.ForcePixel; lamp.color = blue;
            }
            if (ReferenceEquals(eye, null)) { Camera.onPreCull += Raise; Camera.onPostRender += Lower; }
            eye = cam; lamp.enabled = true; lamp.range = Reach; lamp.intensity = Glow; lamp.transform.position = cam.transform.position;
        }
        public static void Off()
        {
            if (lamp) lamp.enabled = false; if (ReferenceEquals(eye, null)) return;
            Camera.onPreCull -= Raise; Camera.onPostRender -= Lower; eye = null; if (raised) { RenderSettings.ambientLight = was; raised = false; }
        }
        static void Raise(Camera c) { if (raised || !eye || c != eye) return; was = RenderSettings.ambientLight; raised = true; RenderSettings.ambientLight = was + blue * Haze; }
        static void Lower(Camera c) { if (!raised || c != eye) return; RenderSettings.ambientLight = was; raised = false; }
    }
}
