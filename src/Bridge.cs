using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GrannyClone;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace NunMP
{
    public class Bridge : MonoBehaviour
    {
        string cmdFile, outFile;
        float next;
        static float pressUntil;

        [HarmonyLib.HarmonyPatch(typeof(NodeCanvas.Tasks.Conditions.CheckKeyboardInput), "OnCheck")]
        static class PressPatch
        {
            static void Postfix(ref bool __result) { if (Time.unscaledTime < pressUntil) __result = true; }
        }

        static string RadarDot() { var rd = Object.FindObjectOfType<GrannyClone.Radar>(); if (!rd) return "none"; var im = rd.blip.GetComponent<UnityEngine.UI.Image>(); return (im.enabled ? "on" : "off") + "@" + rd.blip.localPosition.ToString("F0").Replace(" ", ""); }
        System.Collections.IEnumerator Row(string arg)
        {
            var a = arg.Split('|'); int was = Sync.Grip.Throws; float end = Time.time + 6f; while (Sync.Grip.Throws == was && Time.time < end) yield return null;
            for (int i = 0; i < 6; i++) { yield return new WaitForEndOfFrame(); Run("film " + a[0] + i + ".png|" + a[1]); yield return null; if (i > 2) yield return new WaitForSeconds(0.06f); }
        }
        static bool fleeing; static float[] ghost;
        static System.Collections.IEnumerator Ghost()
        {
            while (ghost != null)
            {
                var m = new MemoryStream(); var w = new BinaryWriter(m); w.Write(Time.unscaledTime); for (int i = 0; i < 4; i++) w.Write(ghost[i]); w.Write(ghost.Length > 6 ? ghost[6] : 0f); w.Write((ushort)ghost[4]); w.Write((byte)(ghost[5] * 100)); w.Write((byte)0); w.Write((byte)0);
                Net.Session.Hear(Net.Msg.Player, 1, m.ToArray()); yield return new WaitForSecondsRealtime(0.05f);
            }
        }
        static System.Collections.IEnumerator Flee(float speed)
        {
            yield return null; fleeing = true; var me = Sync.PlayerSync.Local; var path = new UnityEngine.AI.NavMeshPath(); int mask = Sync.Pace.HerWays;
            while (fleeing && me)
            {
                var at = me.transform.position; UnityEngine.AI.NavMeshHit h = default; bool ok = false; var her = Sync.NunSync.Killer.transform.position;
                for (int i = 0; i < 60 && !ok; i++) { var c = Random.insideUnitCircle * 35f; ok = UnityEngine.AI.NavMesh.SamplePosition(at + new Vector3(c.x, 0, c.y), out h, 1f, mask) && Vector3.Distance(h.position, at) > 10f && Vector3.Distance(h.position, her) > Vector3.Distance(at, her) && UnityEngine.AI.NavMesh.SamplePosition(at, out var h0, 2f, mask) && UnityEngine.AI.NavMesh.CalculatePath(h0.position, h.position, mask, path) && path.status == UnityEngine.AI.NavMeshPathStatus.PathComplete; }
                if (!ok) { yield return new WaitForSeconds(0.2f); continue; }
                foreach (var c in path.corners)
                    while (fleeing && me && new Vector2(me.transform.position.x - c.x, me.transform.position.z - c.z).magnitude > 0.15f)
                    {
                        var cc = me.characterController; if (cc) cc.enabled = false; me.transform.position = Vector3.MoveTowards(me.transform.position, new Vector3(c.x, Mathf.Max(c.y + 1.05f, me.transform.position.y), c.z), speed * Time.deltaTime); if (cc) cc.enabled = true; yield return null;
                    }
            }
        }
        static System.Collections.IEnumerator PaceLog(float secs)
        {
            var lines = new System.Collections.Generic.List<string>(); var k = Sync.NunSync.Killer; var was = k.transform.position; float t0 = Time.time, last = Time.time;
            while (Time.time - t0 < secs && k)
            {
                yield return new WaitForSeconds(0.25f);
                var nav = k.GetComponent<UnityEngine.AI.NavMeshAgent>(); var an = k.GetComponent<Animator>(); var g = Sync.NunSync.Fsm ? Sync.NunSync.Fsm.graph as NodeCanvas.StateMachines.FSM : null;
                int n = g != null && g.currentState != null ? g.allNodes.IndexOf(g.currentState) : -1; var sp = k.GetComponent<NodeCanvas.Framework.Blackboard>().GetVariable("Speed");
                float v = Vector3.Distance(k.transform.position, was) / Mathf.Max(0.01f, Time.time - last); was = k.transform.position; last = Time.time;
                lines.Add($"{Time.time - t0:0.0}s step={n} want={sp?.value} moved={v:0.00} nav={(nav && nav.enabled ? nav.speed : -1):0.00} fwd={an.GetFloat("Forward"):0.00} anim={an.speed:0.00} crouch={an.GetBool("Crouch")} gap={(Sync.PlayerSync.Local ? Vector3.Distance(k.transform.position, Sync.PlayerSync.Local.transform.position) : 0):0.0} yaw={k.transform.eulerAngles.y:0} at={k.transform.position:F1} fps={1 / Time.smoothDeltaTime:0} tgt={Sync.Targets.Current} eng={Sync.Targets.Engaged} seen={Sync.Targets.SeenAgo:0.0} {(nav && nav.enabled && nav.isOnNavMesh ? $"stop={nav.isStopped} path={nav.hasPath}/{nav.pathStatus} pend={nav.pathPending} left={nav.remainingDistance:0.0} des={nav.desiredVelocity.magnitude:0.00} vel={nav.velocity.magnitude:0.00} next={Vector3.Distance(nav.nextPosition, k.transform.position):0.00} goal={nav.destination:F1}".Replace(", ", ",") : "")} atk={an.GetBool("Attack")} clip={(an.GetCurrentAnimatorClipInfo(0).Length > 0 ? an.GetCurrentAnimatorClipInfo(0)[0].clip.name : "-")}/{(an.layerCount > 1 && an.GetCurrentAnimatorClipInfo(1).Length > 0 ? an.GetCurrentAnimatorClipInfo(1)[0].clip.name : "-")} stride=[{Sync.Stride.Debug}] radar={RadarDot()} bells={Sync.NunAudio.Debug}");
            }
            File.WriteAllLines(Path.Combine(BepInEx.Paths.BepInExRootPath, "pace.txt"), lines);
        }

        void Awake()
        {
            var pid = System.Diagnostics.Process.GetCurrentProcess().Id;
            cmdFile = Path.Combine(BepInEx.Paths.BepInExRootPath, $"nunmp_cmd_{pid}.txt");
            outFile = Path.Combine(BepInEx.Paths.BepInExRootPath, $"nunmp_out_{pid}.txt");
            if (Silent) AudioListener.volume = Lab.Hush;
            File.WriteAllText(outFile, "");
        }

        static readonly bool Silent = System.Environment.GetEnvironmentVariable("NUNMP_SOUND") != "1"; float nextVideo;
        void LateUpdate() { WatchView(); Late(); }
        void Late()
        {
            if (!Silent) return;
            AudioListener.volume = Lab.Hush;
            if (Time.unscaledTime < nextVideo) return; nextVideo = Time.unscaledTime + 0.1f;
            foreach (var a in FindObjectsOfType<AudioSource>()) if (a.ignoreListenerVolume) a.ignoreListenerVolume = false;
            foreach (var v in FindObjectsOfType<UnityEngine.Video.VideoPlayer>()) for (ushort i = 0; i < v.audioTrackCount; i++) v.SetDirectAudioMute(i, true);
        }
        static float worstUp = 1, longest, since;
        void WatchView()
        {
            var p = Sync.GameFlow.InGame ? Sync.PlayerSync.Local : null; if (!p || !p.camera || !p.firstPersonController.canMouseLook) { since = 0; return; }
            float up = p.camera.transform.up.y; worstUp = Mathf.Min(worstUp, up); since = up < 0 ? since + Time.deltaTime : 0; longest = Mathf.Max(longest, since);
        }

        void Update()
        {
            if (Time.unscaledTime < next || !File.Exists(cmdFile)) return;
            next = Time.unscaledTime + 0.25f;
            var lines = File.ReadAllLines(cmdFile);
            var sb = new StringBuilder();
            foreach (var l in lines.Where(l => l.Trim().Length > 0))
            {
                sb.AppendLine("> " + l);
                try { sb.AppendLine(Run(l.Trim())); } catch (System.Exception e) { sb.AppendLine("ERR " + e); }
            }
            File.AppendAllText(outFile, sb.ToString());
            File.Delete(cmdFile);
        }

        System.Collections.IEnumerator Walk(float secs, float speed)
        {
            var pl = GameObject.FindGameObjectWithTag("Player");
            var cc = pl.GetComponent<CharacterController>();
            for (float t = 0; t < secs; t += Time.deltaTime)
            {
                cc.Move((pl.transform.forward * speed + Vector3.down * 2f) * Time.deltaTime);
                yield return null;
            }
        }

        System.Collections.IEnumerator Swing(Transform door, float deg)
        {
            var rb = door.GetComponent<Rigidbody>();
            for (int i = 0; i < 30; i++)
            {
                var r = Quaternion.Euler(0, deg / 30f, 0) * door.rotation;
                if (rb) rb.MoveRotation(r); else door.rotation = r;
                yield return new WaitForFixedUpdate();
            }
        }

        static Vector3 Teleport(Vector3 to)
        {
            var pl = GameObject.FindGameObjectWithTag("Player");
            var cc = pl.GetComponent<CharacterController>();
            if (Physics.Raycast(to + Vector3.up * 1.5f, Vector3.down, out var fl, 6f, ~(1 << LayerMask.NameToLayer("Player")), QueryTriggerInteraction.Ignore))
                to = fl.point + Vector3.up * (cc.height * 0.5f - cc.center.y + 0.05f);
            cc.enabled = false; pl.transform.position = to; cc.enabled = true;
            return pl.transform.position;
        }

        static readonly System.Collections.Generic.List<string> roam = new System.Collections.Generic.List<string>();
        static string Perches()
        {
            int mask = LayerMask.GetMask("Ground", "Wall", "Door", "Furniture", "ScenarioCollision", "Default"); var o = new System.Collections.Generic.List<Vector3>(); var bed = LivesSystem.instance.respawnLocation.position; int all = 0;
            for (float x = 150; x < 246; x += 0.4f) for (float z = 8; z < 72; z += 0.4f)
                foreach (var h in Physics.RaycastAll(new Vector3(x, 32, z), Vector3.down, 40, mask, QueryTriggerInteraction.Ignore))
                {
                    if (h.normal.y < 0.75f || Physics.CheckCapsule(h.point + Vector3.up * 0.35f, h.point + Vector3.up * 1.0f, 0.25f, mask, QueryTriggerInteraction.Ignore)) continue;
                    if (UnityEngine.AI.NavMesh.SamplePosition(h.point, out _, 0.4f, -1)) continue;
                    all++;
                    if (!UnityEngine.AI.NavMesh.SamplePosition(h.point, out var n, 2.2f, -1)) continue;
                    float up = h.point.y - n.position.y, flat = Vector2.Distance(new Vector2(h.point.x, h.point.z), new Vector2(n.position.x, n.position.z));
                    if (up < 0.4f || up > 1.4f || flat < 1.3f) continue;
                    if (!Sync.Pace.SheCan(bed, n.position) || Physics.Linecast(n.position + Vector3.up * 1.5f, h.point + Vector3.up * 0.8f, mask)) continue;
                    if (o.All(q => Vector3.Distance(q, h.point) > 1.5f)) o.Add(h.point);
                }
            return $"{all} off her floor, {o.Count} groups: " + string.Join(" | ", o.Take(60).Select(q => q.ToString("F1")));
        }
        static string Ray(string arg)
        {
            var v = arg.Split(' ').Select(float.Parse).ToArray(); var a = new Vector3(v[0], v[1], v[2]); var b = new Vector3(v[3], v[4], v[5]); var o = "her masks " + Sync.SensePatches.Masks + "\n";
            foreach (var (f, t, n) in new[] { (a, b, "there"), (b, a, "back") }) o += n + ":\n" + string.Join("\n", Physics.RaycastAll(f, t - f, Vector3.Distance(f, t), ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance).Take(12).Select(h => $" {h.distance:0.0} {h.collider.name} layer={LayerMask.LayerToName(h.collider.gameObject.layer)} {h.collider.GetType().Name}")) + "\n";
            return o;
        }
        System.Collections.IEnumerator WalkTo(Vector3 to, float speed)
        {
            var me = Sync.PlayerSync.Local; var cc = me.characterController; var path = new UnityEngine.AI.NavMeshPath(); int low = 1 << UnityEngine.AI.NavMesh.GetAreaFromName("Crouch");
            UnityEngine.AI.NavMesh.SamplePosition(me.transform.position, out var a, 2f, -1); UnityEngine.AI.NavMesh.SamplePosition(to, out var b, 1.5f, -1);
            UnityEngine.AI.NavMesh.CalculatePath(a.position, b.position, -1, path); Plugin.Log.LogInfo($"walkto: {path.status}, {path.corners.Length} corners");
            cc.enabled = false;
            foreach (var c in path.corners)
                while (Vector3.Distance(me.transform.position, c) > 0.05f)
                {
                    me.transform.position = Vector3.MoveTowards(me.transform.position, c, speed * Time.deltaTime);
                    bool l = UnityEngine.AI.NavMesh.SamplePosition(me.transform.position, out var h, 0.6f, -1) && h.mask == low;
                    if (l != me.firstPersonController.IsCrouching && !me.firstPersonController.middleOfCrouch) { if (l) me.firstPersonController.Crouch(); else me.firstPersonController.Stand(); }
                    yield return null;
                }
            cc.enabled = true; Plugin.Log.LogInfo("walkto: there");
        }
        System.Collections.IEnumerator Roam(float secs)
        {
            for (float t = 0; t < secs; t += 0.25f) { var k = Sync.NunSync.Killer; if (k) { var g = Sync.NunSync.Fsm.graph as NodeCanvas.StateMachines.FSM; roam.Add($"{k.transform.position.x:0.0},{k.transform.position.y:0.0},{k.transform.position.z:0.0},{k.transform.eulerAngles.y:0},{(g?.currentState != null ? g.allNodes.IndexOf(g.currentState) : -1)}"); } yield return new WaitForSeconds(0.25f); }
        }
        string Run(string l)
        {
            var sp = l.IndexOf(' ');
            var cmd = sp < 0 ? l : l.Substring(0, sp);
            var arg = sp < 0 ? "" : l.Substring(sp + 1);
            switch (cmd)
            {
                case "buttons":
                    return string.Join("\n", FindObjectsOfType<Button>().Where(b => b.isActiveAndEnabled)
                        .Select(b => $"{Plugin.Path_(b.transform)} | {b.GetComponentInChildren<Text>()?.text}"));
                case "click":
                    var btn = FindObjectsOfType<Button>().FirstOrDefault(b => b.isActiveAndEnabled &&
                        (Plugin.Path_(b.transform).EndsWith(arg) || b.GetComponentInChildren<Text>()?.text == arg));
                    if (!btn) return "no button " + arg;
                    btn.onClick.Invoke();
                    return "clicked " + Plugin.Path_(btn.transform);
                case "scene": SceneManager.LoadScene(arg); return "loading " + arg;
                case "state":
                    var p = GameObject.FindGameObjectWithTag("Player");
                    return $"scene={SceneManager.GetActiveScene().name} timeScale={Time.timeScale} player={(p ? p.transform.position.ToString() : "none")} nun={(Sync.NunSync.Killer ? Sync.NunSync.Killer.transform.position.ToString() + " " + Sync.NunSync.HostState : "-")} {Sync.Targets.Debug}";
                case "layout":
                    var items = FindObjectsOfType<GrannyClone.Interactable>().Select(i => Plugin.Path_(i.transform) + i.transform.position.ToString("F0")).OrderBy(s => s).ToList();
                    File.WriteAllLines(Path.Combine(Plugin.DumpDir, $"layout_{System.Diagnostics.Process.GetCurrentProcess().Id}.txt"), items);
                    return $"seed={Sync.GameFlow.Seed} {items.Count} interactables hash={string.Join("|", items).GetHashCode():X8}";
                case "ui":
                {
                    var rt = Resources.FindObjectsOfTypeAll<RectTransform>().FirstOrDefault(x => x.gameObject.scene.IsValid() && Plugin.Path_(x).EndsWith(arg));
                    if (!rt) return "not found";
                    var sbu = new System.Text.StringBuilder();
                    foreach (var r in rt.GetComponentsInChildren<RectTransform>(true))
                    {
                        sbu.Append($"{Plugin.Path_(r).Substring(Plugin.Path_(rt).Length)} [{(r.gameObject.activeSelf ? "on" : "off")}] pos={r.anchoredPosition} size={r.rect.size} anc={r.anchorMin}-{r.anchorMax} piv={r.pivot} sc={r.localScale.x:0.##} rot={r.localEulerAngles.z:0}");
                        foreach (var uc in r.GetComponents<Component>())
                        {
                            if (uc is UnityEngine.UI.Text t) sbu.Append($" TEXT '{t.text.Replace("\n", "/")}' font={(t.font ? t.font.name : "-")} {t.fontSize} {t.fontStyle} col={ColorUtility.ToHtmlStringRGBA(t.color)} al={t.alignment} fit={t.resizeTextForBestFit} hov={t.horizontalOverflow} mat={t.material.name}");
                            else if (uc is UnityEngine.UI.Image im) sbu.Append($" IMG {(im.sprite ? im.sprite.name : "-")} col={ColorUtility.ToHtmlStringRGBA(im.color)} {im.type}");
                            else if (uc is UnityEngine.UI.HorizontalOrVerticalLayoutGroup g) sbu.Append($" {g.GetType().Name} sp={g.spacing} pad={g.padding} al={g.childAlignment} ctl={g.childControlWidth}/{g.childControlHeight} exp={g.childForceExpandWidth}/{g.childForceExpandHeight}");
                            else if (uc is UnityEngine.UI.Selectable se) sbu.Append($" {uc.GetType().Name} tr={se.transition} n={ColorUtility.ToHtmlStringRGBA(se.colors.normalColor)} h={ColorUtility.ToHtmlStringRGBA(se.colors.highlightedColor)} s={ColorUtility.ToHtmlStringRGBA(se.colors.selectedColor)} tg={(se.targetGraphic ? se.targetGraphic.name : "-")} nav={se.navigation.mode}");
                            else if (uc is Canvas cv) sbu.Append($" CANVAS {cv.renderMode} cam={(cv.worldCamera ? Plugin.Path_(cv.worldCamera.transform) : "-")} order={cv.sortingOrder} dist={cv.planeDistance} sf={cv.scaleFactor}");
                            else if (uc is UnityEngine.UI.CanvasScaler cs) sbu.Append($" SCALER {cs.uiScaleMode} ref={cs.referenceResolution} match={cs.matchWidthOrHeight} {cs.screenMatchMode}");
                            else if (!(uc is Transform) && !(uc is CanvasRenderer)) sbu.Append(" +" + uc.GetType().Name);
                        }
                        sbu.AppendLine();
                    }
                    return sbu.ToString();
                }
                case "cams": return string.Join("\n", Camera.allCameras.OrderBy(c => c.depth).Select(c => $"{Plugin.Path_(c.transform)} depth={c.depth} mask={c.cullingMask:x} clear={c.clearFlags} target={(c.targetTexture ? c.targetTexture.name + c.targetTexture.width : "-")} fx={string.Join(",", c.GetComponents<MonoBehaviour>().Where(m => m && m.enabled).Select(m => m.GetType().Name))}"));
                case "canvases": return string.Join("\n", Resources.FindObjectsOfTypeAll<Canvas>().Where(c => c.gameObject.scene.IsValid() && c.isRootCanvas).Select(c => $"{Plugin.Path_(c.transform)} on={c.gameObject.activeInHierarchy} {c.renderMode} cam={(c.worldCamera ? c.worldCamera.name : "-")} layer={LayerMask.LayerToName(c.gameObject.layer)} order={c.sortingOrder} sf={c.scaleFactor}"));
                case "skipboot": if (SceneManager.GetActiveScene().name == "LanguageScene") { SceneManager.LoadScene(Sync.GameFlow.MenuScene); return "loading menu"; } return "skipped=" + Sync.GameFlow.SkipIntro();
                case "inv": return Sync.Items.Debug;
                case "drop": { var iv = Sync.PlayerSync.Local.inventory; if (!iv.EquippedItem) return "empty hands"; var nm = iv.EquippedItem.name; iv.EquippedItem.transform.position = iv.itemDropPt.position; iv.EquippedItem.Throw(iv.r.camera.transform.forward); iv.ClearEquippedItem(); return "dropped " + nm; }
                case "item":
                    return string.Join("\n", Resources.FindObjectsOfTypeAll<GrannyClone.ItemInteractable>().Where(i => i.gameObject.scene.IsValid() && i.name.Contains(arg)).Select(i => $"{i.name} active={i.gameObject.activeInHierarchy} pos={i.transform.position} col={i.GetComponent<Collider>()?.enabled} cant={i.CantPickUp} id={Sync.WorldSync.Id(i)}"));
                case "items": return string.Join(", ", FindObjectsOfType<GrannyClone.ItemInteractable>().Where(i => !i.CantPickUp).Select(i => i.name));
                case "events": if (arg != "") goto case "unityevents"; return $"log={Sync.Events.LogCount} catching={Sync.Events.CatchingUp} digest={Sync.WorldSync.Digest} net out={Net.UdpTransport.BytesOut}B/{Net.UdpTransport.PacketsOut}pk largest={Net.UdpTransport.Largest}";
                case "lag": { var lv = arg.Split(' ').Select(double.Parse).ToArray(); Net.Wire.Bad.Lag = lv[0] / 1000; Net.Wire.Bad.Jitter = lv[1] / 1000; Net.Wire.Bad.Loss = lv[2] / 100; Net.Wire.Bad.Twice = lv.Length > 3 ? lv[3] / 100 : 0; Net.Wire.Bad.SpikeEvery = lv.Length > 4 ? lv[4] : 0; Net.Wire.Bad.SpikeLen = lv.Length > 5 ? lv[5] : 0; return "lag " + arg; }
                case "hostnet": UI.LobbyMenu.HostDirect(); return "hosting";
                case "mycode": return "code=" + (Net.Session.T?.Code ?? "-");
                case "joinnet": UI.LobbyMenu.JoinDirect(arg); return "joining";
                case "enums": { var eg = (NodeCanvas.StateMachines.FSM)Sync.NunSync.Fsm.graph; return string.Join("\n", eg.allNodes.SelectMany((nd, ni) => ParadoxNotion.Serialization.JSONSerializer.Serialize(typeof(NodeCanvas.Framework.Node), nd).Contains("SetEnum") ? new[] { $"[{ni}] {nd.name} " + string.Join(" ; ", System.Text.RegularExpressions.Regex.Matches(ParadoxNotion.Serialization.JSONSerializer.Serialize(typeof(NodeCanvas.Framework.Node), nd), "WaitRandom|SetEnum|\"(Walk|Run|RunQuick|Crawling)\"|\"_value\":\\{[^}]*\\}").Cast<System.Text.RegularExpressions.Match>().Select(m => m.Value)) } : new string[0])); }
                case "setrace":
                    {
                        float want = float.Parse(arg); var hp = Sync.PlayerSync.Local.transform.position; float got = 0; var bestP = hp; int mk = Sync.Pace.HerWays;
                        for (int i = 0; i < 1500; i++)
                        {
                            var c2 = Random.insideUnitCircle * want; if (!UnityEngine.AI.NavMesh.SamplePosition(hp + new Vector3(c2.x, 0, c2.y), out var nh, 0.6f, mk)) continue;
                            float dd = Vector3.Distance(nh.position, hp); if (dd <= got || !Sync.Pace.SheCan(nh.position, hp)) continue;
                            if (Physics.Linecast(nh.position + Vector3.up * 1.5f, hp + Vector3.up * 1f, ~(1 << LayerMask.NameToLayer("Player")), QueryTriggerInteraction.Ignore)) continue;
                            got = dd; bestP = nh.position;
                        }
                        if (got > 0) Sync.NunSync.Killer.GetComponent<UnityEngine.AI.NavMeshAgent>().Warp(bestP); return $"nun {got:0.0} m away at {bestP:F1}, me {hp:F1}";
                    }
                case "flee": fleeing = false; if (arg != "off") StartCoroutine(Flee(float.Parse(arg))); return "flee " + arg;
                case "pacelog": StartCoroutine(PaceLog(float.Parse(arg))); return "logging";
                case "toss": { var te = Sync.PlayerSync.Local.inventory.EquippedItem; if (!te) return "empty hands"; te.Throw(Sync.PlayerSync.Local.camera.transform.forward); return "threw " + te.name; }
                case "row": StartCoroutine(Row(arg)); return "filming";
                case "film":
                    {
                        var fa = arg.Split('|'); var v = fa[1].Split(' ').Select(float.Parse).ToArray(); if (!Sync.PlayerSync.Puppets.TryGetValue((byte)v[0], out var who)) return "nobody"; int W = 900, H = 700;
                        var rig = new GameObject("film"); var fc = rig.AddComponent<Camera>(); fc.CopyFrom(Camera.main); fc.enabled = false; fc.fieldOfView = 40; fc.nearClipPlane = 0.05f; fc.cullingMask = ~(1 << LayerMask.NameToLayer("UI"));
                        var mid = who.transform.position + Vector3.up * v[3]; rig.transform.position = mid + who.transform.rotation * Quaternion.Euler(0, v[1], 0) * Vector3.forward * v[2]; rig.transform.LookAt(mid);
                        var li = rig.AddComponent<Light>(); li.type = LightType.Point; li.range = 12; li.intensity = 1.6f; var amb = RenderSettings.ambientLight; RenderSettings.ambientLight = Color.gray; bool fog = RenderSettings.fog; RenderSettings.fog = false;
                        var rt = new RenderTexture(W, H, 24); fc.targetTexture = rt; fc.Render(); RenderSettings.ambientLight = amb; RenderSettings.fog = fog; var was = RenderTexture.active; RenderTexture.active = rt; var o2 = new Texture2D(W, H, TextureFormat.RGB24, false); o2.ReadPixels(new Rect(0, 0, W, H), 0, 0); RenderTexture.active = was;
                        File.WriteAllBytes(fa[0], o2.EncodeToPNG()); Destroy(rig); rt.Release(); return who.Hand.Debug;
                    }
                case "vents": return Sync.Vents.Debug;
                case "grip": return string.Join("\n", Sync.PlayerSync.Puppets.Select(x => x.Key + ": " + x.Value.Hand.Debug)) + $"\nroom={Sync.Items.Space} throws={Sync.Grip.Throws}";
                case "room": Sync.Rules.Space = byte.Parse(arg); if (Net.Session.IsHost) Net.Session.SendRoster(); return "room " + arg;
                case "whistle": return Sync.Whistle.Blow() + $" blown={Sync.Whistle.Blown} heard={Sync.Whistle.Heard} | {Sync.Acoustics.Debug}";
                case "acou": return Sync.Acoustics.Debug + $" steps={Sync.Puppet.Trodden}";
                case "beds": { var l0 = Resources.FindObjectsOfTypeAll<GrannyClone.HideBedInteractable>().Where(b => b.gameObject.scene.IsValid()).ToArray(); return string.Join("\n", l0.Select((b, i) => $"{i} {b.name} {b.hidePt.position:F1} flipped={b.flipped}")); }
                case "hide": { var l1 = Resources.FindObjectsOfTypeAll<GrannyClone.HideBedInteractable>().Where(b => b.gameObject.scene.IsValid()).ToArray(); l1[int.Parse(arg)].Interact(); return "hiding " + arg; }
                case "bedstate": return Sync.Beds.Debug + $" state={Sync.PlayerSync.Local.playerStates.StateCheck()} at={Sync.PlayerSync.Local.transform.position:F2} | " + string.Join(" | ", Sync.PlayerSync.Puppets.Values.Where(x => x).Select(x => $"p{x.Slot} {x.transform.position:F2} flags={x.Flags} shown={x.GetComponentInChildren<SkinnedMeshRenderer>()}"));
                case "flip": { var fv = arg.Split(' '); var fb2 = Resources.FindObjectsOfTypeAll<GrannyClone.HideBedInteractable>().Where(b => b.gameObject.scene.IsValid()).ToArray()[int.Parse(fv[0])]; byte prey = byte.Parse(fv[1]); var fid = Sync.WorldSync.Id(fb2); Net.Session.Broadcast(Net.Msg.Event, w => { w.Write((byte)Sync.Ev.FlipBed); w.Write(fid); w.Write(0.5f); w.Write(0.6f); w.Write(prey); }, true); Sync.Beds.Flipped(fb2, prey, 0.5f); GrannyClone.MessagesGranny.FlipBedEvent?.Invoke(fb2.transform, 0.5f, 0.6f); return "flip " + fid; }
                case "truth": { var tl = Sync.WorldSync.Truth().ToList(); tl.Add($"lives pool {Sync.LivesSync.Pool} out {string.Join(",", Sync.LivesSync.Out.OrderBy(x => x))} ended {Sync.LivesSync.Ended}"); System.IO.File.WriteAllLines(arg, tl); return tl.Count + " lines"; }
                case "evlist": return Sync.Events.List;
                case "doorturn": { var tv = arg.Split(' ').Select(float.Parse).ToArray(); var td = Sync.WorldSync.Doors[(int)tv[0]]; td.transform.Rotate(0, tv[1], 0); return $"turned {td.name} of {Sync.WorldSync.Doors.Length}"; }
                case "nunwarp": { var nv = arg.Split(' ').Select(float.Parse).ToArray(); return "warp " + Sync.NunSync.Killer.GetComponent<UnityEngine.AI.NavMeshAgent>().Warp(new Vector3(nv[0], nv[1], nv[2])); }
                case "itemevents": return string.Join("\n", Resources.FindObjectsOfTypeAll<ItemInteractable>().Where(i => i.gameObject.scene.IsValid()).SelectMany(i => new[] { ("equip", i.onEquipEvent), ("unequip", i.onUnequipEvent), ("inv", i.onInventoryEvent), ("drop", i.onDropEvent), ("use", i.onUseEvent) }.SelectMany(e => Enumerable.Range(0, e.Item2.GetPersistentEventCount()).Select(k => $"{Plugin.Path_(i.transform)} {e.Item1}: {e.Item2.GetPersistentTarget(k)} {e.Item2.GetPersistentMethodName(k)}"))).Concat(Resources.FindObjectsOfTypeAll<GrannyClone.PickupSendEvent>().Where(x => x.gameObject.scene.IsValid()).Select(x => "PickupSendEvent " + Plugin.Path_(x.transform))));
                case "rested": return "rested " + Sync.Items.Rested;
                case "nunis": return $"nun {Sync.NunSync.Killer.transform.position:F1} state={(Sync.NunSync.Fsm ? Sync.NunSync.Fsm.currentRootStateName : "?")} target={Sync.Targets.Current} seen {Sync.Targets.SeenAgo:0.0}s ago";
                case "door": { var dv = Sync.WorldSync.Doors.Where(x => x && Plugin.Path_(x.transform).Contains(arg)); return string.Join("\n", dv.Select(x => { var hj = x.GetComponent<HingeJoint>(); var rb = x.GetComponent<Rigidbody>(); return $"{Quaternion.Angle(Quaternion.identity, x.transform.rotation):0.0} {x.transform.position:F2} moving={x.ismoving} can={x.CanMove} {Sync.DoorSync.Describe(x)} hinge={(hj ? $"{hj.angle:0} lim={hj.useLimits} {hj.limits.min:0}..{hj.limits.max:0} spring={hj.useSpring}" : "-")} kin={(rb ? rb.isKinematic.ToString() : "-")} v={(rb ? rb.angularVelocity.magnitude : 0):0.00} active={x.gameObject.activeInHierarchy} freeze={x.freezeIfNotDragging}"; })); }
                case "cut": Net.Wire.Bad.CutUntil = Net.Wire.Bad.Now + double.Parse(arg); return "cut " + arg;
                case "netstat": return $"doors mended={Sync.DoorSync.Mended} sent={Net.Wire.Bad.Sent} lost={Net.Wire.Bad.Lost} " + string.Join(" | ", Sync.PlayerSync.Puppets.Values.Where(x => x).Select(x => $"p{x.Slot} delay={x.Interp.Delay * 1000:0}ms froze={x.Interp.Froze} guessed={x.Interp.Guessed} jumps={x.Interp.Jumps} worst={x.Interp.Worst:0.00}m"));
                case "leave": Net.Session.Stop(); return "left";
                case "rejoin": Net.Session.AskRejoin(); return "asked";
                case "menu": SceneManager.LoadScene(Sync.GameFlow.MenuScene); return "to menu";
                case "diff": DifficultyController.CurrentDifficulty = (DifficultyLevel)System.Enum.Parse(typeof(DifficultyLevel), arg); return arg;
                case "mp": if (arg == "") return UI.LobbyMenu.Debug; if (arg == "show") { UI.LobbyMenu.Show(); return "shown"; } return UI.LobbyMenu.TestClick(arg);
                case "code": { Net.SteamLobby.Lobby = new Steamworks.CSteamID(ulong.Parse(arg)); var lc = Net.SteamLobby.Code; Net.SteamLobby.Lobby = Steamworks.CSteamID.Nil; var ok = Net.SteamLobby.TryCode(lc.ToLower(), out var back); return $"{lc} -> {ok} {back}"; }
                case "keys": return string.Join(" ", Rewired.ReInput.players.GetPlayer(0).controllers.maps.GetAllMaps().SelectMany(m => m.AllMaps).Select(m => m.elementIdentifierName + "=" + Rewired.ReInput.mapping.GetAction(m.actionId)?.name).Distinct());
                case "press":pressUntil = Time.unscaledTime + 0.3f; return "pressing Mouse0 for FSM conditions";
                case "host":Net.Session.StartHost(new Net.UdpTransport(true), "host"); return Net.Session.Status;
                case "join": Net.Session.StartClient(arg == "" ? new Net.UdpTransport(false) : new Net.UdpTransport(false) { HostId = ulong.Parse(arg) }, "client"); return Net.Session.Status;
                case "pickup": { var it = FindObjectsOfType<GrannyClone.ItemInteractable>().Where(i => i.name.Contains(arg)).OrderBy(i => Vector3.Distance(i.transform.position, Sync.PlayerSync.Local.transform.position)).FirstOrDefault(); if (!it) return "none"; it.Interact(); return "took " + it.name; }
                case "ghost": if (arg == "off") { ghost = null; return "gone"; } { var gs = arg.Split(' ').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); bool had = ghost != null; ghost = gs; if (!had) { if (!Net.Session.Peers.ContainsKey(1)) Net.Session.Peers[1] = new Net.Peer { Id = 1, Slot = 1, Order = 91, LastHeard = 1e9f, Name = "Ghost" }; Net.Session.Peers[1].Playing = true; StartCoroutine(Ghost()); } return "ghost " + arg; }
                case "ghostuse": { var gu = arg.Split('|'); var si = Resources.FindObjectsOfTypeAll<StateInteractable>().FirstOrDefault(x => x.gameObject.scene.IsValid() && Plugin.Path_(x.transform).EndsWith(gu[0])); if (!si) return "none"; var gm = new MemoryStream(); var gw = new BinaryWriter(gm); gw.Write((byte)Sync.WEv.StateChange); gw.Write(Sync.WorldSync.Id(si)); gw.Write(int.Parse(gu[1])); var gi = gu.Length > 2 ? Resources.FindObjectsOfTypeAll<ItemInteractable>().Where(i => i.gameObject.scene.IsValid() && i.name == gu[2]).OrderBy(i => i.gameObject.activeInHierarchy ? 0 : 1).FirstOrDefault() : null; gw.Write(gi ? Sync.WorldSync.Id(gi) ?? "" : ""); Sync.Events.Incoming(1, 0, gm.ToArray()); return "used " + Sync.WorldSync.Id(si) + " at " + si.transform.position.ToString("F2"); }
                case "ghostturn": { var gu = arg.Split('|'); var si = Resources.FindObjectsOfTypeAll<StateInteractable>().First(x => x.gameObject.scene.IsValid() && Plugin.Path_(x.transform).EndsWith(gu[0])); var gm = new MemoryStream(); var gw = new BinaryWriter(gm); gw.Write((byte)64); gw.Write(Sync.WorldSync.Id(si)); gw.Write(int.Parse(gu[1])); gw.Write(float.Parse(gu[2], System.Globalization.CultureInfo.InvariantCulture)); Net.Session.DispatchEvent(1, gm.ToArray()); return "turned"; }
                case "look3":
                    {
                        var sa = arg.Split('|'); Vector3 V(string s) { var q = s.Split(' ').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); return new Vector3(q[0], q[1], q[2]); }
                        var rig = new GameObject("shot"); var fc = rig.AddComponent<Camera>(); fc.CopyFrom(Camera.main); fc.enabled = false; fc.nearClipPlane = 0.03f; fc.fieldOfView = 60; fc.cullingMask = ~(1 << LayerMask.NameToLayer("UI")); rig.transform.position = V(sa[1]); rig.transform.LookAt(V(sa[2])); float am = sa.Length > 3 ? float.Parse(sa[3], System.Globalization.CultureInfo.InvariantCulture) : 0;
                        var amb = RenderSettings.ambientLight; if (am > 0) { RenderSettings.ambientLight = Color.white * am; var li = rig.AddComponent<Light>(); li.type = LightType.Point; li.range = 9; li.intensity = am * 2; }
                        var rt = new RenderTexture(900, 640, 24); fc.targetTexture = rt; fc.Render(); RenderSettings.ambientLight = amb; var was = RenderTexture.active; RenderTexture.active = rt; var o2 = new Texture2D(900, 640, TextureFormat.RGB24, false); o2.ReadPixels(new Rect(0, 0, 900, 640), 0, 0); RenderTexture.active = was;
                        File.WriteAllBytes(sa[0], o2.EncodeToPNG()); Destroy(rig); rt.Release(); Destroy(o2); return "shot";
                    }
                case "sizes": return string.Join("\n", Resources.FindObjectsOfTypeAll<ItemInteractable>().Where(i => i.gameObject.scene.IsValid()).OrderBy(i => Plugin.Path_(i.transform)).Select(i => $"{Plugin.Path_(i.transform)}|on={i.gameObject.activeInHierarchy}|size={Sync.Items.Size(i):F4}|now={i.transform.localScale:F4}|world={i.transform.lossyScale:F4}|noted={i.InitialScale:F4}|set={i.InitialScale_Override:F4}"));
                case "scenarios": return Sync.Scenarios.Debug + " saves=" + Application.persistentDataPath;
                case "unlock": { var ua = arg.Split(' '); if (!Application.persistentDataPath.Contains("test")) return "only in a test copy"; MyPlayerPrefs.SetBool(ua[0] + "_unlocked", ua[1] == "on"); return arg; }
                case "eyes": { var ec = Camera.main; var rt = new RenderTexture(800, 600, 24); var old = ec.targetTexture; ec.targetTexture = rt; ec.Render(); ec.targetTexture = old; var was = RenderTexture.active; RenderTexture.active = rt; var o2 = new Texture2D(800, 600, TextureFormat.RGB24, false); o2.ReadPixels(new Rect(0, 0, 800, 600), 0, 0); RenderTexture.active = was; File.WriteAllBytes(arg, o2.EncodeToPNG()); float sum = 0; var px = o2.GetPixels32(); foreach (var q in px) sum += q.r + q.g + q.b; rt.Release(); Destroy(o2); return $"seen brightness={sum / px.Length / 3:0.0} spectating={Sync.LivesSync.Spectating} ambient={RenderSettings.ambientLight}"; }
                case "nunloud": if (arg == "test") { StartCoroutine(Lab.Nun()); return "measuring"; } return Sync.Louder.Debug + " " + Lab.Result;
                case "busy": return Sync.Busy.Debug;
                case "scenario": TextureSwapper.CurrentID = (TextureSwapID)int.Parse(arg); return "scenario " + TextureSwapper.CurrentID;
                case "random": RandomizeItemLocationsMode.RandomModeEnabled = arg == "on"; return "random " + arg;
                case "start": Sync.GameFlow.HostStart(); return "starting";
                case "pace": if (arg == "full") Sync.Pace.TestStrain(1); if (arg == "lost") Sync.Pace.TestLost(); return Sync.Pace.Debug;
                case "bright": RenderSettings.ambientLight = Color.white * float.Parse(arg); return arg;
                case "navs": { var v = arg.Split(' ').Select(float.Parse).ToArray(); return Sync.Pace.Reach(Sync.NunSync.Killer.transform.position, new Vector3(v[0], v[1], v[2])).ToString(); }
                case "cols": return string.Join("\n", Resources.FindObjectsOfTypeAll<Collider>().Where(cx => cx.gameObject.activeInHierarchy && Plugin.Path_(cx.transform).Contains(arg)).Select(cx => $"{Plugin.Path_(cx.transform)} {cx.GetType().Name} trig={cx.isTrigger} on={cx.enabled} tag={cx.tag} {cx.bounds.min} .. {cx.bounds.max}"));
                case "pitch": Sync.HandFixes.TestPitch = float.Parse(arg); return arg;
                case "tilt": { var tv = arg.Split(' ').Select(float.Parse).ToArray(); Sync.PlayerSync.Local.camera.transform.localRotation = Quaternion.Euler(tv[0], tv[1], tv[2]); return "tilted"; }
                case "behind": { var fb = Sync.PlayerSync.Local.firstPersonController; if (arg == "on") fb.LookBehindPressed(default); else fb.LookBehindReleased(default); return arg; }
                case "lab": { var la = arg.Split(' '); if (la[0] == "speeds") return Lab.Speeds(); if (la[0] == "beds") return Lab.Beds(); if (la[0] == "ears") { if (la.Length > 3) { Sync.Acoustics.Scale = float.Parse(la[3]); Sync.Acoustics.Air = float.Parse(la[4]); } return Lab.Hearing(int.Parse(la[1]), int.Parse(la[2])); } if (la[0] == "lag") return Lab.Lag(); if (la[0] == "film") return Lab.Film(int.Parse(la[1]), la[2], la[3], float.Parse(la[4]), float.Parse(la[5]), la.Length > 6 ? float.Parse(la[6]) : 0); if (la[0] == "walks") return Lab.Walks(la.Length > 1 ? int.Parse(la[1]) : 0, la.Length > 2 && la[2] == "old", la.Length > 3 ? float.Parse(la[3]) : 60); if (la[0] == "search") { StartCoroutine(Lab.Search(int.Parse(la[1]), float.Parse(la[2]))); return "searching"; } if (la[0] == "result") return Lab.Result; if (la[0] == "tune") { Sync.Gait.Now[System.Array.FindIndex(Sync.Gait.Tune.Range, x => x.n == la[1])] = float.Parse(la[2]); return arg; } return Lab.Gait(la.Length > 1 ? int.Parse(la[1]) : 0); }
                case "worst": { var o9 = $"worst up={worstUp:0.00} longest upside down={longest:0.00}s"; if (arg == "reset") { worstUp = 1; longest = 0; } return o9; }
                case "view": { var pr = Sync.PlayerSync.Local; var ml = pr.firstPersonController.mouseLook; var ct = pr.camera.transform;
                    return $"limits {ml.VerticalAxisRange.Min}..{ml.VerticalAxisRange.Max} on={ml.ClampVerticalRotation} smooth={ml.isSmooth}/{ml.SmoothTime} sens={ml.YSensitivity} | up={ct.up.y:0.00} look={ct.forward.y:0.00} head={pr.head.localEulerAngles:F0} cam={ct.localEulerAngles:F0} body={pr.transform.eulerAngles:F0} state={pr.playerStates.StateCheck()} can={pr.firstPersonController.canMouseLook}"; }
                case "patches": return string.Join("\n", HarmonyLib.Harmony.GetAllPatchedMethods().Where(m => HarmonyLib.Harmony.GetPatchInfo(m).Owners.Contains("sargo.nunmp")).Select(m => { var i = HarmonyLib.Harmony.GetPatchInfo(m); return $"{m.DeclaringType}.{m.Name} {i.Prefixes.Count}/{i.Postfixes.Count}/{i.Transpilers.Count}"; }).OrderBy(x => x));
                case "grab": Sync.HandFixes.TestHold = arg == "on"; return arg;
                case "where": return string.Join("\n", Resources.FindObjectsOfTypeAll<Transform>().Where(t => t.gameObject.activeInHierarchy && Plugin.Path_(t).Contains(arg)).Take(12).Select(t => $"{Plugin.Path_(t)} {t.position:F2} rot={t.eulerAngles:F0} {(t.GetComponent<Rigidbody>() ? "RB kin=" + t.GetComponent<Rigidbody>().isKinematic : "")}"));
                case "types": return string.Join("\n", Resources.FindObjectsOfTypeAll<MonoBehaviour>().Where(mx => mx.gameObject.scene.IsValid() && mx.GetType().Name == arg).Select(mx => $"{Plugin.Path_(mx.transform)} active={mx.gameObject.activeInHierarchy} {mx.transform.position}"));
                case "axis": { var ax = arg.Split(' '); if (ax[0] == "look") Sync.HandFixes.TestLook = float.Parse(ax[1]); else Sync.HandFixes.TestMove = float.Parse(ax[1]); return arg; }
                case "fps": QualitySettings.vSyncCount = 0; Application.targetFrameRate = int.Parse(arg); return arg;
                case "clips+": GrannyClone.LockpickItem.lockpickCount += int.Parse(arg); return GrannyClone.LockpickItem.lockpickCount.ToString();
                case "clear9": foreach (var lx in Object.FindObjectsOfType<GrannyClone.LockpickItem>()) lx.Interact(); GrannyClone.LockpickItem.lockpickCount = 1; return "one left";
                case "picklock": { var pk = Object.FindObjectsOfType<GrannyClone.PickLock>().OrderBy(x => Vector3.Distance(x.transform.position, Sync.PlayerSync.Local.transform.position)).FirstOrDefault(); if (!pk) return "none"; if (arg == "start") pk.StartLockPicking(); if (arg == "aim") pk.lockpick.localEulerAngles = new Vector3(0, 0, pk.solveAngle); if (arg == "miss") pk.lockpick.localEulerAngles = new Vector3(0, 0, pk.solveAngle + 90);
                    return $"{Plugin.Path_(pk.transform)} pick={pk.lockpick.localEulerAngles.z:0.0} solve={pk.solveAngle}+-{pk.solveRange} cyl={pk.lockCylinder.localEulerAngles.z:0} health={pk.lockpickHealth:0.00} clips={GrannyClone.LockpickItem.lockpickCount} fps={1 / Time.smoothDeltaTime:0}"; }
                case "rends": return string.Join("\n", Resources.FindObjectsOfTypeAll<Renderer>().Where(rx => rx.gameObject.scene.IsValid() && Plugin.Path_(rx.transform).Contains(arg)).Take(25).Select(rx => $"{Plugin.Path_(rx.transform)} {rx.GetType().Name} on={rx.enabled} act={rx.gameObject.activeInHierarchy} vis={rx.isVisible} layer={rx.gameObject.layer} b={rx.bounds.center}/{rx.bounds.size} scale={rx.transform.lossyScale} mats={string.Join(",", rx.sharedMaterials.Select(mm => mm ? mm.name + ":" + mm.shader.name + ":" + (mm.mainTexture ? mm.mainTexture.name + " " + mm.mainTexture.width : "notex") : "null"))} mesh={((rx as SkinnedMeshRenderer)?.sharedMesh ? ((SkinnedMeshRenderer)rx).sharedMesh.name + " v" + ((SkinnedMeshRenderer)rx).sharedMesh.vertexCount + " bones" + ((SkinnedMeshRenderer)rx).bones.Count(bb => bb) : "-")}"));
                case "savetex": { var rx = Resources.FindObjectsOfTypeAll<Renderer>().First(q => q.gameObject.scene.IsValid() && Plugin.Path_(q.transform).EndsWith(arg.Split('|')[0])); var tx = rx.sharedMaterial.mainTexture; var rt = RenderTexture.GetTemporary(tx.width, tx.height, 0); Graphics.Blit(tx, rt); var pa = RenderTexture.active; RenderTexture.active = rt; var t2 = new Texture2D(tx.width, tx.height); t2.ReadPixels(new Rect(0, 0, tx.width, tx.height), 0, 0); RenderTexture.active = pa; System.IO.File.WriteAllBytes(arg.Split('|')[1], t2.EncodeToPNG()); return tx.name + " " + tx.width + "x" + tx.height; }
                case "scales": return string.Join("\n", Resources.FindObjectsOfTypeAll<Transform>().Where(t => t.gameObject.scene.IsValid() && Plugin.Path_(t).Contains(arg)).Take(14).Select(t => $"{t.name} local={t.localScale:F3} lossy={t.lossyScale:F3} lpos={t.localPosition:F2} pos={t.position:F2}"));
                case "clipsall": return string.Join("\n", Resources.FindObjectsOfTypeAll<AudioClip>().Where(cx => cx.name.ToLower().Contains(arg)).Select(cx => cx.name + " " + cx.length.ToString("0.0") + "s").Distinct().OrderBy(x => x));
                case "wanted": return string.Join("\n", Object.FindObjectsOfType<GrannyClone.StateInteractable>().Where(sx => sx.states != null && sx.stateIndexCurrent >= 0 && sx.stateIndexCurrent < sx.states.Length && sx.states[sx.stateIndexCurrent]?.ItemRequired).Select(sx => sx.name + " <- " + sx.states[sx.stateIndexCurrent].ItemRequired.name));
                case "route": {
                    var v = arg.Split(' ').Select(float.Parse).ToArray(); float g = 0.25f, rad = 0.2f; int mask = ~((1 << LayerMask.NameToLayer("Player")) | (1 << 2));
                    var from = new System.Collections.Generic.Dictionary<(int, int, int), (int, int, int)>(); var posn = new System.Collections.Generic.Dictionary<(int, int, int), Vector3>(); var qu = new System.Collections.Generic.Queue<(int, int, int)>();
                    (int, int, int) K(Vector3 p) => (Mathf.RoundToInt(p.x / g), Mathf.RoundToInt(p.y / 0.4f), Mathf.RoundToInt(p.z / g));
                    var s0 = new Vector3(v[0], v[1], v[2]); if (Physics.Raycast(s0 + Vector3.up * 0.3f, Vector3.down, out var h0, 2f, mask, QueryTriggerInteraction.Ignore)) s0 = h0.point;
                    qu.Enqueue(K(s0)); posn[K(s0)] = s0; from[K(s0)] = K(s0); int seen = 0; float lo = 99, hi = -99;
                    while (qu.Count > 0 && seen++ < 60000)
                    {
                        var k0 = qu.Dequeue(); var p0 = posn[k0]; lo = Mathf.Min(lo, p0.y); hi = Mathf.Max(hi, p0.y);
                        if (seen > 3 && UnityEngine.AI.NavMesh.SamplePosition(p0, out var nh, 0.35f, -1) && Mathf.Abs(nh.position.y - p0.y) < 0.3f && Sync.Pace.SheCan(Sync.NunSync.Killer.transform.position, p0))
                        { var outp = new System.Collections.Generic.List<string>(); var kk = k0; while (true) { outp.Add($"{posn[kk].x:0.00} {posn[kk].y:0.00} {posn[kk].z:0.00}"); if (from[kk].Equals(kk)) break; kk = from[kk]; } return string.Join("\n", outp); }
                        foreach (var d in new[] { Vector3.left, Vector3.right, Vector3.forward, Vector3.back }) {
                            var q0 = p0 + d * g; if (!Physics.Raycast(q0 + Vector3.up * 0.75f, Vector3.down, out var hh, 7f, mask, QueryTriggerInteraction.Ignore)) { if (!Physics.Raycast(q0 + Vector3.up * 0.4f, Vector3.down, out hh, 2.6f, mask, QueryTriggerInteraction.Ignore)) continue; }
                            var q1 = hh.point; if (q1.y - p0.y > (v.Length > 3 ? v[3] : 1.1f) || posn.ContainsKey(K(q1)) || Physics.CheckSphere(q1 + Vector3.up * (rad + 0.12f), rad, mask, QueryTriggerInteraction.Ignore) || Physics.CheckSphere(q1 + Vector3.up * 0.5f, rad, mask, QueryTriggerInteraction.Ignore)) continue;
                            if (Physics.Linecast(new Vector3(p0.x, Mathf.Max(p0.y, q1.y) + 0.4f, p0.z), new Vector3(q1.x, Mathf.Max(p0.y, q1.y) + 0.4f, q1.z), mask, QueryTriggerInteraction.Ignore)) continue;
                            posn[K(q1)] = q1; from[K(q1)] = k0; qu.Enqueue(K(q1)); }
                    }
                    return $"no way ({seen} spots, y {lo:0.0}..{hi:0.0}, x {posn.Values.Min(p => p.x):0}..{posn.Values.Max(p => p.x):0}, z {posn.Values.Min(p => p.z):0}..{posn.Values.Max(p => p.z):0})"; }
                case "areas": { var ag = Sync.NunSync.Killer.GetComponent<UnityEngine.AI.NavMeshAgent>(); var v = arg.Split(' ').Select(float.Parse).ToArray(); var pt = new Vector3(v[0], v[1], v[2]); return $"her mask={System.Convert.ToString(ag.areaMask, 2)} type={ag.agentTypeID} " + string.Join(" ", Enumerable.Range(0, 32).Where(ix => UnityEngine.AI.NavMesh.SamplePosition(pt, out var hx, 1f, 1 << ix)).Select(ix => { UnityEngine.AI.NavMesh.SamplePosition(pt, out var hx, 1f, 1 << ix); return $"area{ix}@{hx.position}"; })) + $" all={Sync.Pace.Reach(ag.transform.position, pt)} she={Sync.Pace.SheCan(ag.transform.position, pt)} kitchen?"; }
                case "nunstate": ((NodeCanvas.StateMachines.FSM)Sync.NunSync.Fsm.graph).TriggerState(arg); return arg;
                case "stalk": return arg.StartsWith("go") ? Sync.Stalk.Begin(arg.Length > 3 ? int.Parse(arg.Substring(3)) : -1) : Sync.Stalk.Debug;
                case "odds": Sync.Memory.Odds = float.Parse(arg); return arg;
                case "hunt": Sync.Targets.Spotted(new System.Collections.Generic.List<byte> { arg == "" ? (byte)255 : byte.Parse(arg) }); Sync.NunSync.Fsm.SendEvent("SightAlert"); return "hunting";
                case "bed": return LivesSystem.instance.respawnLocation.position.ToString("F2");
                case "wire": return Sync.WireTrap.Debug;
                case "fresh": { var fb = Sync.NunSync.Killer.GetComponent<NodeCanvas.Framework.Blackboard>(); foreach (var v in new[] { "IgnoreHearing", "IgnoreSight", "IgnoreVentSight", "IgnoreAlarm", "CanAttack" }) fb.SetValue(v, false); Sync.Memory.Clear(); Sync.Ears.Drop(); if (Sync.LivesSync.Pool >= 0) Sync.LivesSync.Pool = 9; (Sync.NunSync.Fsm.graph as NodeCanvas.StateMachines.FSM).TriggerState(arg == "" ? "Normal Search" : arg); return "fresh"; }
                case "mercy": return $"breather left={Sync.Mercy.Left:0.0}";
                case "links": if (arg == "deaf") Net.Session.TestDeaf = true; else if (arg == "ok") Net.Session.TestDeaf = false; return Net.Session.Links;
                case "roam": {
                    if (arg == "get") return string.Join(";", roam); roam.Clear(); StartCoroutine(Roam(float.Parse(arg))); return "recording"; }
                case "patrol": Sync.Patrol.Off = arg == "off"; return "patrol " + (Sync.Patrol.Off ? "original" : "new");
                case "ray": return Ray(arg);
                case "perches": return Perches();
                case "heights": {
                    var hv = arg.Split(' ').Select(float.Parse).ToArray(); var sbh = new StringBuilder(); int hm = ~((1 << LayerMask.NameToLayer("Player")) | (1 << 2)); for (float z = hv[1] + hv[3]; z >= hv[1] - hv[3]; z -= hv[4]) { sbh.Append(z.ToString("0.0") + ": "); for (float x = hv[0] - hv[3]; x <= hv[0] + hv[3]; x += hv[4]) sbh.Append(Physics.Raycast(new Vector3(x, hv[2], z), Vector3.down, out var hh, 6f, hm, QueryTriggerInteraction.Ignore) ? hh.point.y.ToString("0.0") + (hh.collider.name.StartsWith("Wooden") ? "*" : hh.collider.name.StartsWith("Fake") ? "f" : " ") : "--- "); sbh.AppendLine(); } return sbh.ToString(); }
                case "bot": { var bt = arg.Split(' '); if (arg == "") return Bot.Report(); if (bt[0] == "stop") return Bot.End(); if (bt[0] == "diary") return string.Join("\n", Bot.Diary); if (bt[0] == "reach") return Bot.Reach(); if (bt[0] == "trace") { Bot.Trace = true; return "ok"; } if (bt[0] == "walls") return Bot.Walls(bt.Skip(1).ToArray()); return Bot.Begin(bt[0], bt.Length > 1 ? float.Parse(bt[1]) : 1f); }
                case "loot": return string.Join("\n", Resources.FindObjectsOfTypeAll<ItemInteractable>().Where(i => i.gameObject.scene.IsValid() && Plugin.Path_(i.transform).StartsWith("Scripted Main")).OrderBy(i => i.name).Select(i => $"{i.name} on={i.gameObject.activeInHierarchy} fixed={i.CantPickUp} at={i.transform.position:F1} in {Plugin.Path_(i.transform).Replace("Scripted Main Game OFF/", "")}"));
                case "use": {
                    var a7 = arg.Split('|'); var si7 = Resources.FindObjectsOfTypeAll<StateInteractable>().Where(x => x.gameObject.scene.IsValid() && x.gameObject.activeInHierarchy && Plugin.Path_(x.transform).EndsWith(a7[0])).OrderBy(x => (x.transform.position - Sync.PlayerSync.Local.transform.position).sqrMagnitude).FirstOrDefault();
                    if (!si7) return "NOT THERE (missing or switched off): " + a7[0];
                    var fl7 = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic; int now7() => (int)typeof(StateInteractable).GetField("stateIndexCurrent", fl7).GetValue(si7);
                    var st7 = (StateInteractable.InteractionState[])typeof(StateInteractable).GetField("states", fl7).GetValue(si7); int was7 = now7(); var need7 = st7[was7].ItemRequired; string held7 = "";
                    if (need7)
                    {
                        ItemInteractable h7 = null; MessagesGranny.ItemPlayerIsHoldingCallbackEvent?.Invoke(i => h7 = i);
                        var want7 = a7.Length > 1 ? a7[1] : need7.name;
                        if (!h7 || h7.name != want7)
                        {
                            var it7 = Resources.FindObjectsOfTypeAll<ItemInteractable>().Where(i => i.gameObject.scene.IsValid() && i.name == want7 && i.gameObject.activeInHierarchy && !i.CantPickUp).OrderBy(i => (i.transform.position - si7.transform.position).sqrMagnitude).FirstOrDefault();
                            if (!it7) return $"NO ITEM '{want7}' in reach for {a7[0]}";
                            it7.Interact(); MessagesGranny.ItemPlayerIsHoldingCallbackEvent?.Invoke(i => h7 = i);
                        }
                        held7 = " holding " + (h7 ? h7.name : "nothing");
                    }
                    si7.Interact(); return $"{a7[0]}: {was7} -> {now7()}{held7}"; }
                case "setstate": { var a9 = arg.Split('|'); var si9 = Resources.FindObjectsOfTypeAll<StateInteractable>().FirstOrDefault(x => x.gameObject.scene.IsValid() && Plugin.Path_(x.transform).EndsWith(a9[0])); if (!si9) return "none"; si9.StateSetNoEvent(int.Parse(a9[1])); return "now " + si9.stateIndexCurrent; }
                case "handpos": { var t10 = Resources.FindObjectsOfTypeAll<Transform>().Where(t => t.gameObject.scene.IsValid() && Plugin.Path_(t).StartsWith(arg + "/") && t.parent.name == "clock"); return string.Join(" ", t10.Select(t => $"{t.name}={t.localEulerAngles.z:0}")); }
                case "wallrot": { var w10 = Resources.FindObjectsOfTypeAll<NodeCanvas.Framework.GraphOwner>().FirstOrDefault(o => o.gameObject.scene.IsValid() && Plugin.Path_(o.transform) == arg)?.blackboard?.GetVariable("Fake Wall")?.value as Transform; return w10 ? $"{w10.eulerAngles.y:0}" : "none"; }
                case "show": { var i11 = Resources.FindObjectsOfTypeAll<GrannyClone.ItemInteractable>().Where(i => i.gameObject.scene.IsValid() && i.name == arg).OrderBy(i => Plugin.Path_(i.transform).StartsWith("Scripted") ? 0 : 1).First(); for (var u11 = i11.transform; u11; u11 = u11.parent) u11.gameObject.SetActive(true); return Plugin.Path_(i11.transform); }
                case "god": Sync.Down.God = arg == "on"; return "god " + arg;
                case "legs": { var lg = Sync.NunSync.Killer.GetComponent<UnityEngine.AI.NavMeshAgent>(); var lb = Sync.NunSync.Killer.GetComponent<NodeCanvas.Framework.Blackboard>(); var lt = lb.GetVariable<Transform>("Target")?.value; var la = Sync.NunSync.Anim; object lv(string n) => lb.variables.TryGetValue(n, out var x) ? x.value : "?"; return $"at={lg.transform.position:F1} v={lg.velocity.magnitude:0.0}/{lg.speed:0.0} want={lg.desiredVelocity.magnitude:0.0} stop={lg.isStopped} path={lg.hasPath}/{lg.pathStatus} left={lg.remainingDistance:0.0} to={lg.destination:F1} mark={(lt ? lt.position.ToString("F1") : "-")} root={la.applyRootMotion} attack={la.GetBool("Attack")} clip={(la.GetCurrentAnimatorClipInfo(0).Length > 0 ? la.GetCurrentAnimatorClipInfo(0)[0].clip.name : "-")} canAttack={lv("CanAttack")} ignore={lv("IgnoreSight")} {Sync.Vents.Debug}"; }
                case "autopick": Sync.Rules.AutoPick = arg == "on"; if (Net.Session.IsHost) Net.Session.SendRoster(); return "locks pick themselves: " + arg;
                case "hands": if (arg == "out") Sync.Hands.LeaveAll(); return Sync.Hands.Debug;
                case "hold": Sync.HandFixes.TestHold = arg == "on"; return arg;
                case "at": { var si8 = Resources.FindObjectsOfTypeAll<StateInteractable>().FirstOrDefault(x => x.gameObject.scene.IsValid() && Plugin.Path_(x.transform).EndsWith(arg)); return si8 ? $"on={si8.gameObject.activeInHierarchy} now={typeof(StateInteractable).GetField("stateIndexCurrent", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(si8)}" : "none"; }
                case "puzzles": {
                    var sb6 = new StringBuilder(); var fl = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
                    foreach (var si in Resources.FindObjectsOfTypeAll<StateInteractable>().Where(x => x.gameObject.scene.IsValid()))
                    {
                        var pt = Plugin.Path_(si.transform); if (arg.Length > 0 && pt.IndexOf(arg, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                        var st = (StateInteractable.InteractionState[])typeof(StateInteractable).GetField("states", fl).GetValue(si); var cur = typeof(StateInteractable).GetField("stateIndexCurrent", fl).GetValue(si);
                        sb6.AppendLine($"{pt} on={si.gameObject.activeInHierarchy} col={(si.GetComponent<Collider>() is Collider sc && sc.enabled)} now={cur} at={si.CenterPt:F1}");
                        for (int i = 0; i < st.Length; i++)
                        {
                            var ev = st[i].OnStartEvent; var calls = new List<string>();
                            for (int k = 0; ev != null && k < ev.GetPersistentEventCount(); k++) { var tg = ev.GetPersistentTarget(k); calls.Add((tg ? tg.name + ":" + tg.GetType().Name : "null") + "." + ev.GetPersistentMethodName(k)); }
                            sb6.AppendLine($"   {i}: '{st[i].InteractionString}' needs={(st[i].ItemRequired ? st[i].ItemRequired.name : "-")} next={st[i].NextState} -> {string.Join(", ", calls)}");
                        }
                    }
                    return sb6.ToString(); }
                case "graphs": {
                    var re2 = new System.Text.RegularExpressions.Regex(arg, System.Text.RegularExpressions.RegexOptions.IgnoreCase); var sb4 = new StringBuilder();
                    foreach (var o4 in Resources.FindObjectsOfTypeAll<NodeCanvas.Framework.GraphOwner>().Where(x => x.gameObject.scene.IsValid()))
                    {
                        string js; try { js = o4.graph ? (o4.graph.Serialize(false, new List<UnityEngine.Object>()) ?? "") : ""; } catch { js = ""; }
                        var hits = re2.Matches(js); if (hits.Count == 0) continue;
                        sb4.AppendLine($"{Plugin.Path_(o4.transform)} on={o4.gameObject.activeInHierarchy} at={o4.transform.position:F1} : " + string.Join(" || ", hits.Cast<System.Text.RegularExpressions.Match>().Select(m => js.Substring(System.Math.Max(0, m.Index - 60), System.Math.Min(200, js.Length - System.Math.Max(0, m.Index - 60)))).Distinct().Take(4)));
                    }
                    return sb4.ToString(); }
                case "graph": { var o5 = Resources.FindObjectsOfTypeAll<NodeCanvas.Framework.GraphOwner>().First(x => x.gameObject.scene.IsValid() && Plugin.Path_(x.transform).EndsWith(arg)); var rf = new List<UnityEngine.Object>(); var js5 = o5.graph.Serialize(false, rf); return js5 + "\nREFS " + string.Join(" ; ", rf.Select((x, i) => i + "=" + (x is GameObject g5 ? Plugin.Path_(g5.transform) : x is Component c5 && c5 ? Plugin.Path_(c5.transform) + ":" + c5.GetType().Name : x ? x.name : "null"))); }
                case "name": Net.Session.SetName(arg); return "ok";
                case "crowd":
                    for (byte k = 7; k >= 1; k--) if (Net.Session.Peers.TryGetValue(k, out var cp) && cp.Id < 10) Net.Session.Peers.Remove(k);
                    for (byte k = 1; k < 8 && Net.Session.Peers.Count < int.Parse(arg); k++) if (!Net.Session.Peers.ContainsKey(k)) Net.Session.Peers[k] = new Net.Peer { Id = k, Slot = k, Order = 90 + k, Ping = 17 * k, LastHeard = 1e9f, Name = new[] { "", "Final Girl", "Night Shift", "Camp Counselor", "Last One Left", "Wwwwwwwwwwwwwwwwwwww", "Dead Meat", "Altar Boy" }[k] };
                    Net.Session.SendRoster(); return Net.Session.Peers.Count.ToString();
                case "names": return string.Join(" | ", Net.Session.Peers.Values.OrderBy(x => x.Slot).Select(x => x.Slot + ":" + x.Name + ":" + x.Look));
                case "matprops": return string.Join("\n", Resources.FindObjectsOfTypeAll<Material>().Where(x => x.name.StartsWith(arg)).Select(x => { var sh = x.shader; var l = new List<string>(); for (int i = 0; i < sh.GetPropertyCount(); i++) { var n = sh.GetPropertyName(i); var ty = sh.GetPropertyType(i); l.Add(n + "=" + (ty == UnityEngine.Rendering.ShaderPropertyType.Color ? x.GetColor(n).ToString() : ty == UnityEngine.Rendering.ShaderPropertyType.Texture ? x.GetTexture(n)?.name : ty == UnityEngine.Rendering.ShaderPropertyType.Vector ? x.GetVector(n).ToString() : x.GetFloat(n).ToString())); } return x.name + " [" + sh.name + "] " + string.Join(" ", l); }).Distinct());
                case "near": { var nv = arg.Split(' ').Select(float.Parse).ToArray(); var at = new Vector3(nv[0], nv[1], nv[2]);
                    return string.Join("\n", FindObjectsOfType<Light>().Where(x => x.enabled && Vector3.Distance(x.transform.position, at) < nv[3] + 2).Select(x => $"light {Plugin.Path_(x.transform)} {x.type} r={x.range} i={x.intensity} {x.color} d={Vector3.Distance(x.transform.position, at):0.00} at={x.transform.position:F2}")
                        .Concat(FindObjectsOfType<Renderer>().Where(x => x.enabled && Vector3.Distance(x.bounds.center, at) < nv[3] && x.bounds.size.magnitude < 3).Select(x => $"{x.GetType().Name} {Plugin.Path_(x.transform)} size={x.bounds.size:F2} at={x.bounds.center:F2} mat={x.sharedMaterial?.name}"))); }
                case "meshdump": {
                    var sm = Resources.FindObjectsOfTypeAll<SkinnedMeshRenderer>().First(x => x.sharedMesh && x.sharedMesh.name == arg && x.gameObject.scene.IsValid()); var me2 = sm.sharedMesh; var inv = System.Globalization.CultureInfo.InvariantCulture; string N(float f) => f.ToString("0.####", inv);
                    var sb3 = new System.Text.StringBuilder(); sb3.AppendLine($"readable {me2.isReadable} sub {me2.subMeshCount}"); var bw = me2.boneWeights; var vs = me2.vertices; var uv = me2.uv;
                    for (int i = 0; i < vs.Length; i++) sb3.AppendLine($"v {N(vs[i].x)} {N(vs[i].y)} {N(vs[i].z)} {N(uv[i].x)} {N(uv[i].y)} {sm.bones[bw[i].boneIndex0].name.Replace(' ', '_')}");
                    var tr = me2.triangles; for (int i = 0; i < tr.Length; i += 3) sb3.AppendLine($"t {tr[i]} {tr[i + 1]} {tr[i + 2]}");
                    System.IO.File.WriteAllText(System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "mesh_" + arg.Replace(' ', '_') + ".txt"), sb3.ToString()); return $"{vs.Length} v {tr.Length / 3} t"; }
                case "volume": return $"listener={AudioListener.volume} loud={FindObjectsOfType<AudioSource>().Count(x => x.isPlaying && x.ignoreListenerVolume)}";
                case "tex": { var tx = Resources.FindObjectsOfTypeAll<Texture2D>().FirstOrDefault(x => x.name == arg); if (!tx) return "none"; var rt = RenderTexture.GetTemporary(tx.width, tx.height); Graphics.Blit(tx, rt); var was = RenderTexture.active; RenderTexture.active = rt; var o2 = new Texture2D(tx.width, tx.height, TextureFormat.RGB24, false); o2.ReadPixels(new Rect(0, 0, tx.width, tx.height), 0, 0); o2.Apply(); RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt); System.IO.File.WriteAllBytes(System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "tex_" + arg.Replace(' ', '_') + ".png"), o2.EncodeToPNG()); return $"{tx.width}x{tx.height}"; }
                case "texes": return string.Join("\n", Resources.FindObjectsOfTypeAll<Texture2D>().Where(x => x.name.ToLower().Contains(arg.ToLower())).Select(x => $"{x.name} {x.width}x{x.height}").Distinct());
                case "meshlike": return string.Join("\n", Resources.FindObjectsOfTypeAll<Mesh>().Where(x => x.name.ToLower().Contains(arg.ToLower())).Select(x => $"{x.name} v={x.vertexCount} size={x.bounds.size:F2} readable={x.isReadable}").Distinct());
                case "smrs": return string.Join("\n", Resources.FindObjectsOfTypeAll<SkinnedMeshRenderer>().Select(r => { var an = r.GetComponentInParent<Animator>(); return $"{(r.gameObject.scene.IsValid() ? "" : "(asset) ")}{Plugin.Path_(r.transform)} mesh={r.sharedMesh?.name} v={r.sharedMesh?.vertexCount} bones={r.bones.Length} h={r.bounds.size.y:0.0} mat={r.sharedMaterial?.name} tex={r.sharedMaterial?.mainTexture?.name} human={(an && an.avatar ? an.avatar.isHuman.ToString() : "-")} ctrl={(an && an.runtimeAnimatorController ? an.runtimeAnimatorController.name : "-")}"; }).Distinct().OrderBy(x => x));
                case "walkto": { var v = arg.Split(' ').Select(float.Parse).ToArray(); StartCoroutine(WalkTo(new Vector3(v[0], v[1], v[2]), v.Length > 3 ? v[3] : 3f)); return "walking"; }
                case "memory": return Sync.Memory.Debug;
                case "safety": return Sync.Safety.Debug;
                case "see": { var v = arg.Split(' ').Select(float.Parse).ToArray(); Sync.Memory.See((byte)v[0], new Vector3(v[1], v[2], v[3])); return "seen"; }
                case "itemto": { var a5 = arg.Split('|'); var it5 = Resources.FindObjectsOfTypeAll<GrannyClone.ItemInteractable>().First(i => i.gameObject.activeInHierarchy && i.name.StartsWith(a5[0])); var v = a5[1].Split(' ').Select(float.Parse).ToArray(); it5.transform.position = new Vector3(v[0], v[1], v[2]); return it5.name; }
                case "ears": return Sync.Ears.Debug;
                case "noise": { var v = arg.Split(' ').Select(float.Parse).ToArray(); Message.Detectable.NoiseMadeEvent?.Invoke(new Vector3(v[0], v[1], v[2]), v[3]); return "noise"; }
                case "crouch": { var fp = Sync.PlayerSync.Local.firstPersonController; if (fp.IsCrouching) fp.Stand(); else fp.Crouch(); return "crouching " + fp.IsCrouching; }
                case "mood": Sync.Mood.Test(float.Parse(arg.Split(' ')[0]), float.Parse(arg.Split(' ')[1])); return arg;
                case "sendnun": Sync.NunSync.Fsm.SendEvent(arg); return arg;
                case "bbget": { var bv = Sync.NunSync.Killer.GetComponent<NodeCanvas.Framework.Blackboard>().GetVariable(arg); return bv == null ? "none" : arg + "=" + bv.value; }
                case "refby": {
                    var hits = new System.Collections.Generic.List<string>();
                    foreach (var mbx in Resources.FindObjectsOfTypeAll<MonoBehaviour>()) { if (!mbx.gameObject.scene.IsValid()) continue;
                        for (var ty = mbx.GetType(); ty != null && ty != typeof(MonoBehaviour); ty = ty.BaseType) foreach (var fi in ty.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.DeclaredOnly)) {
                            object val; try { val = fi.GetValue(mbx); } catch { continue; }
                            if (val is UnityEngine.Events.UnityEventBase ue) { for (int q = 0; q < ue.GetPersistentEventCount(); q++) { var tg = ue.GetPersistentTarget(q); var tt = tg is Component tc ? tc.transform : tg is GameObject tgo ? tgo.transform : null; if (tt && Plugin.Path_(tt).EndsWith(arg)) hits.Add($"{Plugin.Path_(mbx.transform)} {mbx.GetType().Name}.{fi.Name} -> {ue.GetPersistentMethodName(q)}"); } }
                            else if (val is System.Collections.Generic.List<UnityEngine.Object> rl) foreach (var ro in rl) { var tt = ro is Component tc ? tc.transform : ro is GameObject tgo ? tgo.transform : null; if (tt && Plugin.Path_(tt).EndsWith(arg)) hits.Add($"{Plugin.Path_(mbx.transform)} graph"); } } }
                    return hits.Count == 0 ? "nobody" : string.Join("\n", hits.Distinct()); }
                case "refs": {
                    var gow = Resources.FindObjectsOfTypeAll<NodeCanvas.Framework.GraphOwner>().FirstOrDefault(o => o.gameObject.scene.IsValid() && Plugin.Path_(o.transform).EndsWith(arg));
                    if (!gow) return "none";
                    var lines = new System.Collections.Generic.List<string>();
                    foreach (var (o, nm) in new[] { ((object)gow, "owner"), ((object)gow.graph, "graph") }) for (var ty = o?.GetType(); ty != null; ty = ty.BaseType)
                        foreach (var fi in ty.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.DeclaredOnly))
                            if (fi.GetValue(o) is System.Collections.Generic.List<UnityEngine.Object> refl) for (int q = 0; q < refl.Count; q++) lines.Add($"{nm}.{fi.Name}[{q}] {(refl[q] is Component rc ? rc.GetType().Name + " " + Plugin.Path_(rc.transform) : refl[q] is GameObject rg ? "GO " + Plugin.Path_(rg.transform) : refl[q] ? refl[q].name : "null")}");
                    return string.Join("\n", lines.Distinct()); }
                case "crawl": if (arg == "all") { Sync.Crawl.TestAllTheWay = true; return "whole way"; } return arg == "go" ? Sync.Crawl.Begin(Sync.Targets.Current) : Sync.Crawl.Debug;
                case "rule": { var fi = typeof(Sync.Rules).GetField(arg.Split(' ')[0]); var to = arg.Split(' ')[1]; fi.SetValue(null, fi.FieldType.IsEnum ? System.Enum.Parse(fi.FieldType, to) : System.Convert.ChangeType(to, fi.FieldType)); return fi.Name + "=" + fi.GetValue(null); }
                case "look": Net.Session.SetLook(byte.Parse(arg)); return "look " + arg;
                case "clips": return string.Join("\n", Resources.FindObjectsOfTypeAll<AudioSource>().Where(a => a.clip && Plugin.Path_(a.transform).Contains(arg)).Select(a => a.clip.name + " " + a.clip.length.ToString("0.0") + "s").Distinct());
                case "down": if (arg != "") Sync.Down.TestHold = arg == "hold"; return Sync.Down.Debug;
                case "hurt": Sync.PlayerSync.Local.health.Damage(float.Parse(arg)); return "hp " + Sync.PlayerSync.Local.health.HealthMeter;
                case "esc": { var ps = Sync.PlayerSync.Local ? Sync.PlayerSync.Local.playerStates : FindObjectOfType<GrannyClone.PlayerStates>(); if (Sync.NunMode.IAmNun || Sync.LivesSync.Spectating || Sync.Down.Active) Sync.MenuPlay.OpenAside(); else ps.ChangeState(ps.StateCheck() == GrannyClone.PlayerStates.States.Menu ? GrannyClone.PlayerStates.States.Normal : GrannyClone.PlayerStates.States.Menu); return ps.StateCheck().ToString() + " canMove=" + Sync.PlayerSync.Local.firstPersonController.canMove + " walking=" + Sync.MenuPlay.Walking; }
                case "feed": UI.Hud.Feed(arg); return "ok";
                case "session":
                    return Net.Session.Status + "\n" + string.Join("\n", Net.Session.Peers.Values.Select(x => $"slot {x.Slot} {x.Name} {x.Id}"));
                case "dump": GetComponent<Plugin>().SendMessage("Dump"); return "dumped";
                case "animators":
                    return string.Join("\n", Resources.FindObjectsOfTypeAll<Animator>().Where(a => a.gameObject.scene.IsValid())
                        .Select(a => $"{Plugin.Path_(a.transform)} human={a.isHuman} avatar={a.avatar?.name} ctrl={a.runtimeAnimatorController?.name} active={a.gameObject.activeInHierarchy} smr={a.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length}"));
                case "params":
                    var an = Resources.FindObjectsOfTypeAll<Animator>().FirstOrDefault(x => x.gameObject.scene.IsValid() && Plugin.Path_(x.transform).EndsWith(arg));
                    if (!an) return "no animator";
                    var ac = an.runtimeAnimatorController;
                    return $"ctrl={ac?.name} clips={string.Join(",", ac ? ac.animationClips.Select(c => c.name).Distinct() : new string[0])}\n" +
                        (an.isActiveAndEnabled ? string.Join(",", an.parameters.Select(p => $"{p.name}:{p.type}")) : "(inactive, params need active animator)");
                case "shot":
                    ScreenCapture.CaptureScreenshot(arg); return "shot " + arg;
                case "tp":
                    {
                        var pl = GameObject.FindGameObjectWithTag("Player");
                        Vector3 to;
                        if (arg == "nun") to = Sync.NunSync.Killer.transform.position + Sync.NunSync.Killer.transform.forward * 2.2f + Vector3.up * 1.5f;
                        else if (byte.TryParse(arg, out var s) && Sync.PlayerSync.Puppets.TryGetValue(s, out var pp)) to = pp.transform.position + pp.transform.forward * 2 + Vector3.up;
                        else { var v = arg.Split(' ').Select(float.Parse).ToArray(); to = new Vector3(v[0], v[1], v[2]); }
                        return "at " + Teleport(to);
                    }
                case "tpraw":
                    {
                        var v = arg.Split(' ').Select(float.Parse).ToArray();
                        var pl = GameObject.FindGameObjectWithTag("Player");
                        var cc = pl.GetComponent<CharacterController>(); cc.enabled = false; pl.transform.position = new Vector3(v[0], v[1], v[2]); cc.enabled = true;
                        return "at " + pl.transform.position;
                    }
                case "walk":
                    {
                        var v = arg.Split(' ');
                        StartCoroutine(Walk(float.Parse(v[0]), v.Length > 1 ? float.Parse(v[1]) : 2f));
                        return "walking";
                    }
                case "dooropener":
                    {
                        var k = Sync.NunSync.Killer; var d = k ? k.GetComponent<GrannyClone.DoorOpener>() : null;
                        if (!d) return "no DoorOpener";
                        var t = k.transform;
                        var hitOk = Physics.SphereCast(t.position + t.TransformDirection(d.offset), d.radius, t.forward, out var hi, d.castDist, d.layerMask);
                        var mask = string.Join("|", Enumerable.Range(0, 32).Where(i => (d.layerMask.value & (1 << i)) != 0).Select(LayerMask.LayerToName));
                        return $"enabled={d.enabled} active={d.isActiveAndEnabled} offset={d.offset} r={d.radius} dist={d.castDist} force={d.force} mask={mask} hit={(hitOk ? Plugin.Path_(hi.collider.transform) + " kin=" + hi.collider.attachedRigidbody?.isKinematic + " canMove=" + hi.collider.GetComponent<GrannyClone.MoveInteractable>()?.CanMove + " door=" + (hi.collider.GetComponent<GrannyClone.Door>() != null) + " " + Sync.DoorSync.Describe(hi.collider.GetComponent<GrannyClone.MoveInteractable>()) : "none")} listeners={GrannyClone.MessagesGranny.DoorOpenEvent?.GetInvocationList().Length}";
                    }
                case "lookat":
                    {
                        var v = arg.Split(' ').Select(float.Parse).ToArray(); var tgt = new Vector3(v[0], v[1], v[2]);
                        var pl = GameObject.FindGameObjectWithTag("Player"); var cam = pl.GetComponent<GrannyClone.pReferences>().camera.transform;
                        var d = tgt - cam.position; var flat = new Vector3(d.x, 0, d.z);
                        pl.transform.rotation = Quaternion.LookRotation(flat);
                        cam.localRotation = Quaternion.Euler(-Mathf.Atan2(d.y, flat.magnitude) * Mathf.Rad2Deg, 0, 0);
                        return "looking";
                    }
                case "facenun":
                    {
                        var pl = GameObject.FindGameObjectWithTag("Player");
                        var dir = Sync.NunSync.Killer.transform.position - pl.transform.position; dir.y = 0;
                        pl.transform.rotation = Quaternion.LookRotation(dir);
                        pl.GetComponent<GrannyClone.pReferences>().camera.transform.localRotation = Quaternion.identity;
                        return "facing the nun";
                    }
                case "face":
                    {
                        var pl = GameObject.FindGameObjectWithTag("Player");
                        if (!byte.TryParse(arg, out var s) || !Sync.PlayerSync.Puppets.TryGetValue(s, out var pp)) return "no puppet";
                        var dir = pp.transform.position - pl.transform.position; dir.y = 0;
                        pl.transform.rotation = Quaternion.LookRotation(dir);
                        var cam = pl.GetComponent<GrannyClone.pReferences>().camera.transform;
                        cam.localRotation = Quaternion.identity;
                        return "facing " + pp.transform.position;
                    }
                case "rules":
                    {
                        var v = arg.Split(' ');
                        Sync.Rules.Lives = int.Parse(v[0]);
                        Sync.Rules.Mode = v[1] == "each" ? Sync.Rules.LivesMode.PerPlayer : Sync.Rules.LivesMode.Shared;
                        Sync.Rules.Out = v[2] == "gameover" ? Sync.Rules.OutMode.GameOverAll : Sync.Rules.OutMode.Spectate;
                        if (Net.Session.IsHost) Net.Session.SendRoster();
                        return Sync.Rules.Describe;
                    }
                case "die":Sync.PlayerSync.Local.health.Damage(500f); return "ouch";
                case "dtype": return UI.LobbyMenu.TestType(arg);
                case "droute":
                    {
                        Net.Router.Search = new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, int.Parse(arg)); Net.Router.TestGateways = new List<System.Net.IPAddress> { System.Net.IPAddress.Loopback };
                        var ro = new Net.Router(27963, 0); var got = ro.Open(); got.Wait(9000); ro.Close(); Net.Router.Closing.Wait(4000); return "router gave " + (got.IsCompleted ? got.Result.ToString() : "nothing in time");
                    }
                case "dmirrors":
                    {
                        var wi = new Net.Wire(); var ms = wi.Mirrors(); ms.Wait(9000); foreach (var q in ms.Result) wi.Send(q, new byte[] { 0, 1, 0, 0, 0x21, 0x12, 0xA4, 0x42, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 });
                        int n = 0; for (int i = 0; i < 40; i++) { System.Threading.Thread.Sleep(50); while (wi.Receive(out _, out _)) n++; }
                        var lo = wi.Locals.Count; wi.Close(); return $"{ms.Result.Length} servers found, {n} answers, {lo} own addresses";
                    }
                case "dtone": for (int i = 0; i < 25; i++) Sync.Voice.SendTone(); return "sent";
                case "dhost": UI.LobbyMenu.HostDirect(); return "hosting directly";
                case "djoin": UI.LobbyMenu.JoinDirect(arg); return "joining directly";
                case "dinvite": return ((Net.DirectTransport)Net.Session.T).Invite(arg) ? "invited" : "wrong code";
                case "dstat": return Net.Session.T is Net.DirectTransport dt ? dt.Debug : "no direct connection";
                case "dfake": { Net.Codes.TryLobby(Net.Session.T.Code, out var fe, out var fk); return Net.Codes.Pretty(Net.Codes.MakeLobby(new Net.Ep(fe.Ip, 9), fk)); }
                case "steamhost": Net.SteamLobby.Create(Net.Session.Mode); return "creating lobby";
                case "steamstatus": return $"ready={Net.SteamLobby.Ready} err='{Net.SteamLobby.Error}' lobby={Net.SteamLobby.Lobby.m_SteamID} members={Net.SteamLobby.Members.Count} session='{Net.Session.Status}' {Net.SteamLobby.Debug}";
                case "lives":
                    return $"pool={Sync.LivesSync.Pool} local={(LivesSystem.instance ? LivesSystem.instance.currentLives : -9)} spectating={Sync.LivesSync.Spectating} hp={Sync.PlayerSync.Local?.health?.HealthMeter} scene={SceneManager.GetActiveScene().name}";
                case "turn":
                    { var pl = GameObject.FindGameObjectWithTag("Player"); pl.transform.Rotate(0, float.Parse(arg), 0); return "yaw " + pl.transform.eulerAngles.y; }
                case "inspect":
                    {
                        var t0 = Resources.FindObjectsOfTypeAll<Transform>().FirstOrDefault(t => t.gameObject.scene.IsValid() && Plugin.Path_(t).EndsWith(arg));
                        if (!t0) return "no object";
                        var sb2 = new StringBuilder($"queriesHitTriggers={Physics.queriesHitTriggers}\n");
                        foreach (var t in t0.GetComponentsInChildren<Transform>(true))
                        {
                            var cols = string.Join(",", t.GetComponents<Collider>().Select(c => $"{c.GetType().Name}{(c.isTrigger ? "(T)" : "")}"));
                            sb2.AppendLine($"{Plugin.Path_(t).Substring(Plugin.Path_(t0).Length)} layer={LayerMask.LayerToName(t.gameObject.layer)} local={t.localPosition} {cols}");
                        }
                        foreach (var rd in Resources.FindObjectsOfTypeAll<GrannyClone.RaycastDamage>().Where(x => x.gameObject.scene.IsValid()))
                        {
                            var m = (LayerMask)typeof(GrannyClone.RaycastDamage).GetField("layers", (System.Reflection.BindingFlags)~0).GetValue(rd);
                            sb2.AppendLine($"RaycastDamage {Plugin.Path_(rd.gameObject.transform)} active={rd.gameObject.activeInHierarchy} layers=" + string.Join("|", Enumerable.Range(0, 32).Where(i => (m.value & (1 << i)) != 0).Select(LayerMask.LayerToName)));
                        }
                        return sb2.ToString();
                    }
                case "colliders":
                    {
                        var t0 = Resources.FindObjectsOfTypeAll<Transform>().FirstOrDefault(t => t.gameObject.scene.IsValid() && Plugin.Path_(t).EndsWith(arg));
                        if (!t0) return "no object";
                        return string.Join("\n", t0.GetComponentsInChildren<Collider>(true).Select(c => $"{Plugin.Path_(c.transform)} trig={c.isTrigger} center={c.bounds.center} size={c.bounds.size} on={c.enabled && c.gameObject.activeInHierarchy}"));
                    }
                case "event":
                    {
                        var sp2 = arg.LastIndexOf(' ');
                        var own = FindObjectsOfType<NodeCanvas.Framework.GraphOwner>().FirstOrDefault(o => Plugin.Path_(o.transform).EndsWith(arg.Substring(0, sp2)));
                        if (!own) return "no owner";
                        own.SendEvent(arg.Substring(sp2 + 1));
                        return "sent";
                    }
                case "fsm":
                case "trigger":
                    {
                        var parts = arg.Split('|');
                        var own = FindObjectsOfType<NodeCanvas.StateMachines.FSMOwner>().FirstOrDefault(o => Plugin.Path_(o.transform).EndsWith(parts[0]));
                        if (!own) return "no fsm";
                        var f = (NodeCanvas.StateMachines.FSM)own.graph;
                        if (cmd == "trigger") f.TriggerState(parts[1]);
                        var cur = f.currentState;
                        return $"running={own.isRunning} paused={own.isPaused} state#{(cur == null ? -1 : f.allNodes.IndexOf(cur))} '{cur?.name}'";
                    }
                case "faststart":
                    {
                        var k = GameObject.Find("Characters/Killer Stuff new/Killer").GetComponent<NodeCanvas.Framework.GraphOwner>();
                        k.blackboard.SetValue("StartDelay", new Vector2(3, 5));
                        k.SendEvent("StartDelay");
                        return "nun starts in ~4s";
                    }
                case "objrefs":
                    {
                        var own = Resources.FindObjectsOfTypeAll<NodeCanvas.Framework.GraphOwner>().FirstOrDefault(o => o.gameObject.scene.IsValid() && Plugin.Path_(o.transform).EndsWith(arg));
                        var refs = own?.graph?._objectReferences;
                        if (refs == null) return "no refs";
                        return string.Join("\n", refs.Select((o, i) =>
                        {
                            var s = $"[{i}] {o?.GetType().Name} {(o is Component c ? Plugin.Path_(c.transform) : o is GameObject g ? Plugin.Path_(g.transform) : o?.name)}";
                            var au = o is AudioSource a0 ? a0 : o is GameObject g2 ? g2.GetComponent<AudioSource>() : o is Component c2 ? c2.GetComponent<AudioSource>() : null;
                            if (au) s += $"  audio clip={au.clip?.name} 3d={au.spatialBlend:0.#} loop={au.loop}";
                            return s;
                        }));
                    }
                case "mode": Net.Session.Mode = arg; if (Net.Session.IsHost) Net.Session.SendRoster(); return "mode " + arg;
                case "nunslot": Sync.Rules.NunSlot = byte.Parse(arg); if (Net.Session.IsHost) Net.Session.SendRoster(); return Sync.Rules.Describe;
                case "nunwalk": { var v = arg.Split(' ').Select(float.Parse).ToArray(); Sync.NunPlayer.TestMove = new Vector3(v[0], 0, v[1]); Sync.NunPlayer.TestUntil = Time.time + v[2]; return "walking"; }
                case "nunkey": Sync.NunPlayer.TestKey = (KeyCode)System.Enum.Parse(typeof(KeyCode), arg); return "pressed " + arg;
                case "nunplace": { var v = arg.Split(' ').Select(float.Parse).ToArray(); Sync.NunPlayer.TestPlace(new Vector3(v[0], v[1], v[2]), v[3], v[4]); return "placed"; }
                case "nunlean": Sync.NunPlayer.TestLean = float.Parse(arg); Sync.NunPlayer.TestMove = Vector3.zero; Sync.NunPlayer.TestUntil = Time.time + 4; return "leaning";
                case "nuncrouch": Sync.NunPlayer.TestCrouch = arg == "1"; return "crouch " + arg;
                case "tape": { var t = Resources.FindObjectsOfTypeAll<Transform>().FirstOrDefault(x => x.gameObject.scene.IsValid() && Plugin.Path_(x) == "Global/Video_Cameras/Vhs Damage Cam Fsm/Tape Damage"); return "tape=" + (t ? t.gameObject.activeSelf.ToString() : "?"); }
                case "aiwarp": { var v = arg.Split(' ').Select(float.Parse).ToArray(); var ag = Sync.NunSync.Killer.GetComponent<UnityEngine.AI.NavMeshAgent>(); return ag.Warp(new Vector3(v[0], v[1], v[2])) ? "warped" : "warp failed"; }
                case "nunsprint": Sync.NunPlayer.TestSprint = arg == "1"; return "sprint " + arg;
                case "nun": return $"iAmNun={Sync.NunMode.IAmNun} active={Sync.NunMode.Active} aim={Sync.NunPlayer.AimSlot} stamina={Sync.NunPlayer.Stamina:0.00} sprinting={Sync.NunMode.Sprinting} sneak={Sync.NunMode.Sneaking} lurk={Sync.NunPlayer.Lurking} seenAgo={Sync.NunPlayer.SeenAgo:0} pings={Sync.NunPlayer.PingsOn} shot={Sync.NunPlayer.ShotLeft:0} fov={(Camera.main ? Camera.main.fieldOfView : 0):0} nunpos={(Sync.NunSync.Killer ? Sync.NunSync.Killer.transform.position.ToString() : "-")} {Sync.NunMode.SeeDebug}";
                case "pref": Net.Session.SendPref(byte.Parse(arg)); if (Net.Session.IsHost) { Sync.Rules.NunSkin = byte.Parse(arg); Net.Session.SendRoster(); } return "pref " + arg;
                case "skin": return $"current={SkinSwapper.CurrentID} rule={Sync.Rules.NunSkin} model={(Sync.NunSync.Killer ? string.Join(",", Sync.NunSync.Killer.transform.Find("Model").Cast<Transform>().Where(t => t.gameObject.activeSelf).Select(t => t.name)) : "-")}";
                case "mictest": Sync.Voice.MicTest = arg == "1"; return "mictest " + arg;
                case "micstatus": return $"status={Sync.Voice.Status} level={Sync.Voice.MyLevel:0.000} tx={Sync.Voice.Transmitting} result={Sync.Voice.LastResult} decode={Sync.Voice.LastDecode} pkt={Sync.Voice.LastPacket}B pcm={Sync.Voice.LastPcm}B peak={Sync.Voice.Peak}";
                case "mics": return string.Join(" | ", Microphone.devices) + " -> using " + Sync.DirectMic.Device + " direct=" + Sync.DirectMic.UseDirect + " boost=" + Sync.DirectMic.Boost;
                case "testptt": Sync.Voice.TestPTT = arg == "1"; return "ptt " + arg;
                case "f2": if (UI.LobbyMenu.Open) UI.LobbyMenu.Close(); else UI.LobbyMenu.Show(); return "toggled";
                case "cursor": return $"lock={Cursor.lockState} visible={Cursor.visible} canMouseLook={Sync.PlayerSync.Local?.firstPersonController?.canMouseLook} panel={UI.LobbyMenu.Open}";
                case "notice": { Sync.NunPlayer.PlayNotice(); var n = GameObject.Find("NunMP Notice")?.GetComponent<AudioSource>(); return n ? $"clip={n.clip?.name} vol={n.volume} playing={n.isPlaying} mixer={(n.outputAudioMixerGroup ? n.outputAudioMixerGroup.name : "none")}" : "no notice source"; }
                case "echo": return Lab.Echo(arg);
                case "mic": return Lab.Mic();
                case "ear": return Lab.Ear();
                case "rooms": return Lab.Rooms();
                case "digits": return string.Join("\n", Rewired.ReInput.players.GetPlayer(0).controllers.maps.GetAllMaps(Rewired.ControllerType.Keyboard).SelectMany(m => m.AllMaps.Select(e => $"{e.elementIdentifierName} = {Rewired.ReInput.mapping.GetAction(e.actionId)?.name} on={m.enabled}")).Distinct());
                case "tone": Sync.Voice.ToneTest(float.Parse(arg)); return "tone for " + arg + "s";
                case "shootnun":
                    {
                        var k = Sync.NunSync.Killer; var col = k ? k.GetComponentsInChildren<Collider>().FirstOrDefault(c => !c.isTrigger) : null;
                        if (!col) return "no nun collider";
                        GrannyClone.MessagesGranny.GunDamageEvent?.Invoke(col, 0f, col.bounds.center); return "shot " + Plugin.Path_(col.transform);
                    }
                case "opustone": Sync.DirectMic.ToneUntil = Time.unscaledTime + float.Parse(arg); return "opus tone for " + arg + "s";
                case "chase": return $"{Sync.Stride.Debug} | {Sync.Targets.Debug} | scares={Sync.NunSync.Scares} radar={Sync.NunSync.OnRadar} tape={Sync.Tape.Debug} vents={Sync.Vents.Times} thawed={Sync.DoorSync.Thawed}";
                case "nunsounds": return Sync.NunAudio.Debug;
                case "spots": return Sync.LivesSync.Spots(arg == "bed" ? LivesSystem.instance.respawnLocation.position : Sync.PlayerSync.Local.transform.position);
                case "locked": return string.Join("\n", Sync.WorldSync.Doors.Select((m, i) => (m, i)).Where(x => x.m && (arg == "" ? !x.m.CanMove : Plugin.Path_(x.m.transform).Contains(arg))).Select(x => $"{x.i} {Plugin.Path_(x.m.transform)} can={x.m.CanMove} kin={x.m.GetComponent<Rigidbody>()?.isKinematic} limit={x.m.moveLimit} rot={x.m.transform.eulerAngles:F0}"));
                case "doorrace": { var dm = Sync.WorldSync.Doors[int.Parse(arg)]; Sync.DoorSync.Remote(dm, dm.transform.position, dm.transform.rotation); dm.CanMove = true; return $"moved by a teammate, then unlocked: kin={dm.GetComponent<Rigidbody>().isKinematic}"; }
                case "rects": return string.Join("\n", Resources.FindObjectsOfTypeAll<RectTransform>().Where(x => x.gameObject.activeInHierarchy && Plugin.Path_(x).Contains(arg)).Take(14).Select(x => { var c = new Vector3[4]; x.GetWorldCorners(c); var cv = x.GetComponentInParent<Canvas>().transform; var tx = x.GetComponent<Text>(); return $"{Plugin.Path_(x)} x {cv.InverseTransformPoint(c[0]).x:0}..{cv.InverseTransformPoint(c[2]).x:0} anch {x.anchorMin.x:0.00}-{x.anchorMax.x:0.00} pos {x.anchoredPosition.x:0} size {x.sizeDelta.x:0} pivot {x.pivot.x} scale {x.localScale.x} {(tx ? $"text='{tx.text}' {tx.alignment} {tx.preferredWidth:0}" : "")}"; }));
                case "ownvol": Sync.Volumes.Own = float.Parse(arg); return "own " + Sync.Volumes.Own;
                case "dots": return $"nun={RadarDot()} friends={Sync.RadarFriends.Debug}";
                case "stage": return UI.Stage.Debug;
                case "voice": return $"sent={Sync.Voice.SentBytes}B/{Sync.Voice.SentTo}pk tx={Sync.Voice.Transmitting} level={Sync.Voice.MyLevel:0.00} ptt={Sync.Voice.PushToTalk} | {Sync.Voice.Debug}";
                case "audio":
                    {
                        var root = GameObject.Find("Characters/Killer Stuff new/Audio Follow Killer");
                        return root ? string.Join(" | ", root.GetComponentsInChildren<AudioSource>(true).Where(a => a.isPlaying).Select(a => $"{a.name}{(a.mute ? "(muted)" : "")} v={a.volume:0.##}")) : "no root";
                    }
                case "srcinfo":
                    {
                        var src0 = Resources.FindObjectsOfTypeAll<AudioSource>().FirstOrDefault(x => x.gameObject.scene.IsValid() && Plugin.Path_(x.transform).EndsWith(arg));
                        if (!src0) return "no source";
                        return $"{Plugin.Path_(src0.transform)} out={src0.outputAudioMixerGroup?.name}/{src0.outputAudioMixerGroup?.audioMixer?.name} spatialize={src0.spatialize} blend={src0.spatialBlend} rolloff={src0.rolloffMode} min={src0.minDistance} max={src0.maxDistance} reverbZoneMix={src0.reverbZoneMix} comps={string.Join(",", src0.GetComponents<Component>().Select(c => c.GetType().Name))}";
                    }
                case "which":
                    return string.Join("\n", Resources.FindObjectsOfTypeAll<Component>().Where(c => c && c.gameObject.scene.IsValid() && c.GetType().Name == arg).Take(20).Select(c => Plugin.Path_(c.transform)));
                case "unityevents":
                    {
                        var a4 = arg.Split('|');
                        var tr = Resources.FindObjectsOfTypeAll<Transform>().FirstOrDefault(t => t.gameObject.scene.IsValid() && Plugin.Path_(t).EndsWith(a4[0]));
                        var comp = tr ? tr.GetComponents<Component>().FirstOrDefault(x => x && x.GetType().Name == a4[1]) : null;
                        if (!comp) return "no component";
                        UnityEngine.Events.UnityEventBase ev;
                        if (a4[2].StartsWith("state:")) ev = ((GrannyClone.StateInteractable)comp).states[int.Parse(a4[2].Substring(6))].OnStartEvent;
                        else ev = comp.GetType().GetField(a4[2], (System.Reflection.BindingFlags)~0)?.GetValue(comp) as UnityEngine.Events.UnityEventBase;
                        if (ev == null) return "no event";
                        return string.Join("\n", Enumerable.Range(0, ev.GetPersistentEventCount()).Select(i =>
                        {
                            var tg = ev.GetPersistentTarget(i);
                            var tp = tg is Component tc ? Plugin.Path_(tc.transform) : tg is GameObject tgo ? Plugin.Path_(tgo.transform) : tg?.name;
                            return $"{tg?.GetType().Name} {tp} .{ev.GetPersistentMethodName(i)}";
                        }));
                    }
                case "get":
                    {
                        var a3 = arg.Split('|');
                        var tr = Resources.FindObjectsOfTypeAll<Transform>().FirstOrDefault(t => t.gameObject.scene.IsValid() && Plugin.Path_(t).EndsWith(a3[0]));
                        if (!tr) return "no object";
                        if (a3[1] == "bb") return tr.GetComponent<NodeCanvas.Framework.GraphOwner>()?.blackboard?.GetVariable(a3[2])?.value?.ToString() ?? "null";
                        var comp = tr.GetComponents<Component>().FirstOrDefault(x => x && x.GetType().Name == a3[1]);
                        if (!comp) return "no component";
                        var fi = comp.GetType().GetField(a3[2], (System.Reflection.BindingFlags)~0);
                        var val = fi?.GetValue(comp); return fi == null ? "no field" : val is System.Array arr ? string.Join(", ", arr.Cast<object>().Select(o => o is Component cc2 && cc2 ? Plugin.Path_(cc2.transform) + " layer=" + LayerMask.LayerToName(cc2.gameObject.layer) + " cols=" + string.Join(",", cc2.GetComponents<Collider>().Select(x => x.GetType().Name + (x.isTrigger ? "(T)" : ""))) : o?.ToString())) : $"{val}";
                    }
                case "interact":
                    {
                        var it = FindObjectsOfType<GrannyClone.Interactable>().FirstOrDefault(x => Plugin.Path_(x.transform).EndsWith(arg));
                        if (!it) return "no interactable";
                        it.Interact();
                        return $"interacted {it.GetType().Name} {Plugin.Path_(it.transform)}";
                    }
                case "push":
                    {
                        var pa = arg.Split('|');
                        var door = FindObjectsOfType<GrannyClone.MoveInteractable>().FirstOrDefault(x => Plugin.Path_(x.transform).EndsWith(pa[0]));
                        if (!door) return "no door";
                        var pl = GameObject.FindGameObjectWithTag("Player");
                        Teleport(door.transform.position + door.transform.forward * 1.5f + Vector3.up);
                        StartCoroutine(Swing(door.transform, float.Parse(pa[1])));
                        return "pushing " + Plugin.Path_(door.transform);
                    }
                case "interactables":
                    return string.Join("\n", FindObjectsOfType<GrannyClone.Interactable>().Where(x => Plugin.Path_(x.transform).ToLower().Contains(arg.ToLower()))
                        .Take(30).Select(x => $"{x.GetType().Name} {Plugin.Path_(x.transform)} @ {x.transform.position} yaw={x.transform.eulerAngles.y:0}"));
                case "meshes":
                    return string.Join("\n", Resources.FindObjectsOfTypeAll<SkinnedMeshRenderer>()
                        .Select(s => $"{(s.gameObject.scene.IsValid() ? Plugin.Path_(s.transform) : "[asset] " + s.name)} mesh={s.sharedMesh?.name} bones={s.bones.Length} mat={s.sharedMaterial?.name}")
                        .Where(x => !x.Contains("Ghost child") && !x.Contains("Corpse")).Distinct().Take(120));
                case "comps": { var ct = Resources.FindObjectsOfTypeAll<Transform>().FirstOrDefault(t => t.gameObject.scene.IsValid() && Plugin.Path_(t).EndsWith(arg)); return !ct ? "none" : string.Join("\n", ct.GetComponentsInChildren<Component>(true).Where(x => x).Take(80).Select(x => Plugin.Path_(x.transform).Substring(Plugin.Path_(ct).Length) + " " + x.GetType().Name + (x is SkinnedMeshRenderer sk ? $" mesh={(sk.sharedMesh ? sk.sharedMesh.name : "-")} bones={sk.bones.Length} mats={string.Join(",", sk.sharedMaterials.Select(m => m ? m.name : "-"))}" : x is Animator an ? $" avatar={(an.avatar ? an.avatar.name + " human=" + an.avatar.isHuman : "-")} ctrl={(an.runtimeAnimatorController ? an.runtimeAnimatorController.name : "-")}" : "") + (x.gameObject.activeSelf ? "" : " [off]"))); }
                case "humans": return string.Join("\n", Resources.FindObjectsOfTypeAll<Animator>().Where(x => x.avatar && x.avatar.isHuman).Select(x => $"{(x.gameObject.scene.IsValid() ? "" : "(asset) ")}{Plugin.Path_(x.transform)} avatar={x.avatar.name} smr={string.Join(",", x.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(k => k.name + "/" + (k.sharedMesh ? k.sharedMesh.vertexCount : 0)))}")) + "\nSKINNED\n" + string.Join("\n", Resources.FindObjectsOfTypeAll<SkinnedMeshRenderer>().Where(x => x.bones.Length > 15).Select(x => $"{(x.gameObject.scene.IsValid() ? "" : "(asset) ")}{Plugin.Path_(x.transform)} bones={x.bones.Length} mesh={(x.sharedMesh ? x.sharedMesh.name : "-")} h={x.bounds.size.y:0.0}").Distinct());
                case "find":
                    return string.Join("\n", Resources.FindObjectsOfTypeAll<Transform>().Where(t => t.gameObject.scene.IsValid() && t.name.ToLower().Contains(arg.ToLower()))
                        .Take(40).Select(t => $"{Plugin.Path_(t)} active={t.gameObject.activeInHierarchy} pos={t.position} yaw={t.eulerAngles.y:0}"));
                case "call":
                    var a = arg.Split('|');
                    var go = Resources.FindObjectsOfTypeAll<Transform>().FirstOrDefault(t => t.gameObject.scene.IsValid() && Plugin.Path_(t).EndsWith(a[0]));
                    if (!go) return "no object";
                    if (!go.gameObject.activeSelf) go.gameObject.SetActive(true);
                    var c = go.GetComponents<Component>().FirstOrDefault(x => x && x.GetType().Name == a[1]);
                    if (!c) return "no component";
                    c.GetType().GetMethod(a[2], (System.Reflection.BindingFlags)~0, null, System.Type.EmptyTypes, null).Invoke(c, null);
                    return "called";
            }
            return "unknown " + cmd;
        }
    }
}
