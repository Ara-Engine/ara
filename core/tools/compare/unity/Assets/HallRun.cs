// The hall of ../../hall.py in Unity's HDRP. The player goes through both lights, both ways of lighting and all five views by itself:
// for each a linear picture (1 = 1000 cd/m2, as in the truth) and the time the graphics card takes at the measured size.
//   Hall.exe -out FOLDER -width 2560 -height 1440 [-only pv,ss]
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;
using RayTracingMode = UnityEngine.Rendering.HighDefinition.RayTracingMode;

[Serializable] public class HallView { public float[] eye, target; public float fov; }
[Serializable] public class HallViews { public HallView hall, statue, table, court, lion; }
[Serializable] public class HallLamp { public float[] at, colour; public float lumen, radius; }
[Serializable] public class HallSun { public float[] towards, colour; public float lux, angle; }
[Serializable] public class HallSky { public float nits, night; }
[Serializable] public class HallFile { public HallViews views; public HallSun sun; public HallLamp[] lamps; public HallSky sky; }

public sealed class HallRun : MonoBehaviour
{
    public TextAsset numbers;
    /// The camera's exposure at which 1 in the picture is 1000 cd/m2; at night the picture is taken 9 stops brighter and brought back afterwards.
    public static readonly float Day = Mathf.Log(1000f / 1.2f, 2), Night = Day - 9;
    public static Vector3 V(float[] p) => new Vector3(-p[0], p[1], p[2]);  // glTFast mirrors x
    static string Arg(string key, string other) { var a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, key); return i >= 0 && i + 1 < a.Length ? a[i + 1] : other; }

    IEnumerator Start()
    {
        DontDestroyOnLoad(gameObject);
        var file = JsonUtility.FromJson<HallFile>(numbers.text); string folder = Arg("-out", "."), ways = Arg("-ways", "pv,ss,rt"); bool measure = Arg("-measure", "1") == "1"; Directory.CreateDirectory(folder);
        int width = int.Parse(Arg("-width", "2560")), height = int.Parse(Arg("-height", "1440"));
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; Application.runInBackground = true; Screen.SetResolution(640, 360, FullScreenMode.Windowed);
        var views = new (string name, HallView view)[] { ("hall", file.views.hall), ("statue", file.views.statue), ("table", file.views.table), ("court", file.views.court), ("lion", file.views.lion) };
        var rows = new List<string> { "light,way,view,width,height,ms" };
        var picture = new RenderTexture(1280, 720, 0, GraphicsFormat.R16G16B16A16_SFloat); var measured = new RenderTexture(width, height, 0, GraphicsFormat.R16G16B16A16_SFloat); picture.Create(); measured.Create();
        File.WriteAllText(Path.Combine(folder, "device.txt"), $"{SystemInfo.graphicsDeviceName}\n{SystemInfo.graphicsDeviceType}\nUnity {Application.unityVersion}\nray tracing {SystemInfo.supportsRayTracing}\n");
        foreach (var light in new[] { "day", "night" })
        {
            yield return SceneManager.LoadSceneAsync(light);
            ProbeReferenceVolume.instance.SetActiveScene(SceneManager.GetSceneByName(light)); for (int i = 0; i < 60; i++) yield return null;
            foreach (var probe in FindObjectsByType<HDAdditionalReflectionData>()) for (int n = 0; n < 2; n++) { probe.RequestRenderNextUpdate(); for (int i = 0; i < 30; i++) yield return null; }
            File.AppendAllText(Path.Combine(folder, "device.txt"), $"{light}: {Probes()}\n");
            var camera = Lens(light == "day"); var volume = new GameObject("way").AddComponent<Volume>(); volume.isGlobal = true; volume.priority = 50;
            foreach (var way in ways.Split(","))
            {
                volume.profile = Way(way, light == "day");
                foreach (var (name, view) in views)
                {
                    camera.transform.position = V(view.eye); camera.transform.LookAt(V(view.target)); camera.fieldOfView = view.fov;
                    camera.targetTexture = picture; for (int i = 0; i < 260; i++) yield return null;
                    Write(picture, Path.Combine(folder, $"{light}-{name}-hdrp-{way}.npy"), light == "day" ? 1 : 1 / 512f);
                    if (!measure) continue;
                    camera.targetTexture = measured; for (int i = 0; i < 120; i++) yield return null;
                    // The pace of many pictures in a row, from an empty queue to an empty queue: the time of the graphics card as long as it has more to do than the processor. The quickest of ten
                    // rows counts, since other programs on the desktop take their share of the card now and then
                    double pace = 1e9; for (int row = 0; row < 10; row++) { Empty(measured); var watch = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 40; i++) yield return null; Empty(measured); pace = Math.Min(pace, watch.Elapsed.TotalMilliseconds / 40); }
                    rows.Add(string.Join(",", light, way, name, width, height, pace.ToString("0.000", CultureInfo.InvariantCulture)));
                    File.WriteAllLines(Path.Combine(folder, "times.csv"), rows);
                }
            }
        }
        File.WriteAllText(Path.Combine(folder, "done.txt"), "done"); Application.Quit();
    }

    /// Whether the baked light probes have arrived: without them HDRP lights the room with the plain sky and says nothing
    static string Probes()
    {
        const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public; var v = ProbeReferenceVolume.instance;
        object Of(string name) => v.GetType().GetProperty(name, all)?.GetValue(v) ?? v.GetType().GetField(name, all)?.GetValue(v); int Many(string name) => (Of(name) as ICollection)?.Count ?? -1;
        return $"probes ready {v.isInitialized}, set {(Of("currentBakingSet") as UnityEngine.Object)?.name ?? "NONE"}, scenes with probes {Many("perSceneDataList")}, cells {Many("cells")}, from files {Of("m_UseStreamingAssets")}";
    }

    static void Empty(RenderTexture t) => AsyncGPUReadback.Request(t, 0, 0, 1, 0, 1, 0, 1).WaitForCompletion();

    static Camera Lens(bool day)
    {
        var camera = new GameObject("lens").AddComponent<Camera>(); camera.tag = "MainCamera"; camera.nearClipPlane = .02f; camera.farClipPlane = 500; var more = camera.gameObject.AddComponent<HDAdditionalCameraData>();
        more.antialiasing = HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing; more.TAAQuality = HDAdditionalCameraData.TAAQualityLevel.High; more.clearColorMode = HDAdditionalCameraData.ClearColorMode.Sky;
        more.customRenderingSettings = true;
        void Set(FrameSettingsField field, bool on) { more.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)field] = true; more.renderingPathCustomFrameSettings.SetEnabled(field, on); }
        foreach (var f in new[] { FrameSettingsField.SSR, FrameSettingsField.SSGI, FrameSettingsField.SSAO, FrameSettingsField.ContactShadows, FrameSettingsField.RayTracing, FrameSettingsField.AdaptiveProbeVolume, FrameSettingsField.Antialiasing, FrameSettingsField.Postprocess }) Set(f, true);
        // The picture stays linear: no curve, no grading, nothing of a lens
        foreach (var f in new[] { FrameSettingsField.Tonemapping, FrameSettingsField.ColorGrading, FrameSettingsField.Bloom, FrameSettingsField.Vignette, FrameSettingsField.FilmGrain, FrameSettingsField.Dithering, FrameSettingsField.MotionBlur, FrameSettingsField.LensDistortion, FrameSettingsField.ChromaticAberration, FrameSettingsField.DepthOfField, FrameSettingsField.Volumetrics }) Set(f, false);
        return camera;
    }

    /// Unity's ways to light a room in HDRP, each at quality "High" and with its baked probes: from the probes alone (pv), with bounced light found in screen space (ss), and with rays in the mode Unity calls
    /// "Performance", the one meant for games (rt). What such a ray hits gets the plain sky instead of the probes, as if there were no walls: rt3 lets three tenths of it through. Other choices came out worse:
    /// "Quality" gave no bounced light in the player, and occlusion is multiplied with traced light once more. The traced occlusion looks 20 m far at "High", so in a room it leaves nothing.
    const float BestSky = .3f;
    static VolumeProfile Way(string way, bool day)
    {
        bool gather = way != "pv", rays = way.StartsWith("rt"); float sky = way.Length > 2 ? int.Parse(way.Substring(2)) / 10f : BestSky; const RayTracingMode mode = RayTracingMode.Performance;
        var p = ScriptableObject.CreateInstance<VolumeProfile>();
        void High(VolumeComponentWithQuality c) { c.quality.overrideState = true; c.quality.levelAndOverride = (2, false); }
        var exposure = p.Add<Exposure>(); exposure.mode.Override(ExposureMode.Fixed); exposure.fixedExposure.Override(day ? Day : Night); exposure.compensation.Override(0);
        var gi = p.Add<GlobalIllumination>(); High(gi); gi.enable.Override(gather); gi.tracing.Override(rays ? RayCastingMode.RayTracing : RayCastingMode.RayMarching); gi.mode.Override(mode); gi.ambientProbeDimmer.Override(sky);
        var ssr = p.Add<ScreenSpaceReflection>(); High(ssr); ssr.enabled.Override(true); ssr.tracing.Override(rays ? RayCastingMode.RayTracing : RayCastingMode.RayMarching); ssr.mode.Override(mode); ssr.usedAlgorithm.Override(ScreenSpaceReflectionAlgorithm.PBRAccumulation);
        var ao = p.Add<ScreenSpaceAmbientOcclusion>(); High(ao); ao.intensity.Override(rays ? 0 : 1); ao.rayTracing.Override(false);
        var contact = p.Add<ContactShadows>(); High(contact); contact.enable.Override(true);
        var shadows = p.Add<HDShadowSettings>(); shadows.maxShadowDistance.Override(60);
        return p;
    }

    static void Write(RenderTexture t, string path, float scale)
    {
        var r = AsyncGPUReadback.Request(t, 0, TextureFormat.RGBAFloat); r.WaitForCompletion(); var data = r.GetData<float>().ToArray(); var bytes = new byte[t.width * t.height * 6];
        for (int i = 0, k = 0; i < data.Length; i++) if ((i & 3) != 3) { ushort h = Mathf.FloatToHalf(data[i] * scale); bytes[k++] = (byte)h; bytes[k++] = (byte)(h >> 8); }
        string head = $"{{'descr': '<f2', 'fortran_order': False, 'shape': ({t.height}, {t.width}, 3), }}"; head = head.PadRight((10 + head.Length + 1 + 63) / 64 * 64 - 11) + "\n";
        using var f = new BinaryWriter(File.Create(path)); f.Write(new byte[] { 0x93, 0x4E, 0x55, 0x4D, 0x50, 0x59, 1, 0 }); f.Write((ushort)head.Length); f.Write(Encoding.ASCII.GetBytes(head)); f.Write(bytes);
    }
}
