// Builds the project from nothing, one step per start of Unity:
//   Unity.exe -batchmode -quit -projectPath . -executeMethod Make.Pipeline | Make.Scenes | Make.Bake | Make.Player
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

public static class Make
{
    static readonly string[] Lights = { "day", "night" };
    static string Scene(string n) => $"Assets/{n}.unity";

    public static void Pipeline()
    {
        Directory.CreateDirectory("Assets/Settings"); PlayerSettings.colorSpace = ColorSpace.Linear; PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false); PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D12 });
        PlayerSettings.runInBackground = true; PlayerSettings.productName = "Hall"; PlayerSettings.companyName = "Truth"; PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
        var asset = ScriptableObject.CreateInstance<HDRenderPipelineAsset>(); AssetDatabase.CreateAsset(asset, "Assets/Settings/HDRP.asset"); var s = asset.currentPlatformRenderPipelineSettings;
        s.supportSSGI = s.supportSSR = s.supportSSAO = s.supportMotionVectors = s.supportRayTracing = true; s.supportedRayTracingMode = RenderPipelineSettings.SupportedRayTracingMode.Both; s.colorBufferFormat = RenderPipelineSettings.ColorBufferFormat.R16G16B16A16;
        s.supportedLitShaderMode = RenderPipelineSettings.SupportedLitShaderMode.DeferredOnly; s.lightProbeSystem = RenderPipelineSettings.LightProbeSystem.AdaptiveProbeVolumes;
        s.supportWater = s.supportDecals = s.supportVolumetrics = s.supportVolumetricClouds = s.supportSubsurfaceScattering = s.supportDistortion = false; // not in this picture; the player builds faster without them
        s.hdShadowInitParams.directionalShadowFilteringQuality = s.hdShadowInitParams.punctualShadowFilteringQuality = HDShadowFilteringQuality.High; s.hdShadowInitParams.supportContactShadows = true;
        asset.currentPlatformRenderPipelineSettings = s; EditorUtility.SetDirty(asset); GraphicsSettings.defaultRenderPipeline = asset; for (int i = 0; i < QualitySettings.names.Length; i++) { QualitySettings.SetQualityLevel(i, false); QualitySettings.renderPipeline = null; }
        typeof(HDRenderPipelineAsset).Assembly.GetType("UnityEngine.Rendering.HighDefinition.HDRenderPipelineGlobalSettings", true).GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).First(m => m.Name == "Ensure").Invoke(null, new object[] { true });
        GraphicsSettings.lightsUseLinearIntensity = true; AssetDatabase.SaveAssets(); Debug.Log("MAKE pipeline ok");
    }

    static Cubemap Sky()
    {
        const string path = "Assets/Settings/Sky.asset"; const int n = 512; var cube = new Cubemap(n, TextureFormat.RGBAHalf, true); var bytes = File.ReadAllBytes("sky.bin"); int face = n * n * 8;
        for (int f = 0; f < 6; f++) cube.SetPixelData(bytes, 0, (CubemapFace)f, f * face); cube.Apply(true, false); AssetDatabase.CreateAsset(cube, path); return cube;
    }

    public static void Scenes()
    {
        AssetDatabase.ImportAsset("Assets/hall.glb", ImportAssetOptions.ForceSynchronousImport); var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/hall.glb") ?? throw new Exception("hall.glb was not imported");
        var file = JsonUtility.FromJson<HallFile>(File.ReadAllText("Assets/hall.json")); var cube = Sky();
        foreach (var light in Lights)
        {
            bool day = light == "day"; var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); var hall = (GameObject)PrefabUtility.InstantiatePrefab(model);
            foreach (var r in hall.GetComponentsInChildren<MeshRenderer>())
            {
                // What is large lights the room; statues and small things are only lit
                bool gives = r.GetComponent<MeshFilter>().sharedMesh is { } m && Enumerable.Range(0, m.subMeshCount).Sum(i => (long)m.GetIndexCount(i)) < 600000 && r.bounds.size.magnitude > .4f;
                GameObjectUtility.SetStaticEditorFlags(r.gameObject, gives ? StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic : StaticEditorFlags.ReflectionProbeStatic); r.receiveGI = ReceiveGI.LightProbes; r.lightProbeUsage = LightProbeUsage.BlendProbes;
            }
            if (day)
            {
                var hd = new GameObject("sun").AddHDLight(LightType.Directional); var l = hd.GetComponent<Light>(); l.transform.rotation = Quaternion.LookRotation(-HallRun.V(file.sun.towards)); l.lightUnit = LightUnit.Lux; l.intensity = file.sun.lux; Paint(l, file.sun.colour);
                hd.angularDiameter = file.sun.angle; hd.EnableShadows(true); hd.SetShadowResolutionOverride(true); hd.SetShadowResolution(2048); hd.useContactShadow.useOverride = true; hd.useContactShadow.@override = true; l.lightmapBakeType = LightmapBakeType.Mixed; RenderSettings.sun = l;
            }
            else foreach (var k in file.lamps)
            {
                var hd = new GameObject("lamp").AddHDLight(LightType.Point); var l = hd.GetComponent<Light>(); l.transform.position = HallRun.V(k.at); l.range = 40; l.shapeRadius = k.radius; l.lightUnit = LightUnit.Candela; l.intensity = k.lumen / (4 * Mathf.PI); Paint(l, k.colour);
                hd.EnableShadows(true); hd.SetShadowResolutionOverride(true); hd.SetShadowResolution(1024); hd.useContactShadow.useOverride = true; hd.useContactShadow.@override = true; l.lightmapBakeType = LightmapBakeType.Mixed;
            }
            var profile = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(profile, $"Assets/Settings/{light}.asset");
            var around = profile.Add<VisualEnvironment>(); around.skyType.Override((int)SkyType.HDRI); around.cloudType.Override(0); around.skyAmbientMode.Override(SkyAmbientMode.Dynamic);
            var sky = profile.Add<HDRISky>(); sky.hdriSky.Override(cube); sky.upperHemisphereOnly.Override(false); sky.rotation.Override(0); sky.skyIntensityMode.Override(SkyIntensityMode.Multiplier); sky.multiplier.Override(day ? file.sky.nits : file.sky.night);
            var fog = profile.Add<Fog>(); fog.enabled.Override(false); foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile); EditorUtility.SetDirty(profile);
            var volume = new GameObject("sky").AddComponent<Volume>(); volume.isGlobal = true; volume.sharedProfile = profile;
            var still = new GameObject("still sky").AddComponent<StaticLightingSky>(); still.profile = profile; still.staticLightingSkyUniqueID = (int)SkyType.HDRI;
            // One reflection probe the size of the room. The player draws it once, when the baked light is there: the editor bakes it before that, and it showed a room as bright as the garden
            var place = new GameObject("reflections"); place.transform.position = new Vector3(-6, 2.3f, -4); place.AddComponent<ReflectionProbe>(); var probe = place.AddComponent<HDAdditionalReflectionData>();
            probe.mode = ProbeSettings.Mode.Realtime; probe.realtimeMode = ProbeSettings.RealtimeMode.OnDemand; probe.influenceVolume.shape = InfluenceShape.Box; probe.influenceVolume.boxSize = new Vector3(12.7f, 5.3f, 8.7f); /* the walls lie inside of where it fades out */ probe.influenceVolume.boxBlendDistancePositive = probe.influenceVolume.boxBlendDistanceNegative = Vector3.one * .3f; probe.settingsRaw.proxySettings.useInfluenceVolumeAsProxyVolume = true;
            EditorSceneManager.SaveScene(scene, Scene(light));
        }
        var boot = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); new GameObject("run").AddComponent<HallRun>().numbers = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/hall.json"); EditorSceneManager.SaveScene(boot, Scene("boot"));
        AssetDatabase.SaveAssets(); Debug.Log("MAKE scenes ok");
    }
    static void Paint(Light l, float[] c) { l.useColorTemperature = false; l.color = new Color(c[0], c[1], c[2]).gamma; }

    /// Light probes for what comes after the first bounce, baked per light
    public static void Bake()
    {
        foreach (var light in Lights)
        {
            var scene = EditorSceneManager.OpenScene(Scene(light)); if (GameObject.Find("probes") is { } old) UnityEngine.Object.DestroyImmediate(old);
            var volume = new GameObject("probes").AddComponent<ProbeVolume>(); volume.mode = ProbeVolume.Mode.Local; volume.size = new Vector3(30, 7, 24); volume.transform.position = new Vector3(-12, 2.5f, -2);
            string path = $"Assets/Settings/Probes-{light}.asset"; AssetDatabase.DeleteAsset(path); var set = ScriptableObject.CreateInstance<ProbeVolumeBakingSet>(); var hidden = BindingFlags.NonPublic | BindingFlags.Instance;
            typeof(ProbeVolumeBakingSet).GetMethod("SetDefaults", hidden).Invoke(set, null); set.minDistanceBetweenProbes = .5f; AssetDatabase.CreateAsset(set, path); string id = AssetDatabase.AssetPathToGUID(scene.path);
            typeof(ProbeVolumeBakingSet).GetMethod("AddScene", hidden).Invoke(set, new object[] { id, null }); set.SetSceneBaking(id, true); ProbeReferenceVolume.instance.SetActiveBakingSet(set);
            Lightmapping.lightingSettings = new LightingSettings { bakedGI = true, realtimeGI = false, mixedBakeMode = MixedLightingMode.IndirectOnly, lightmapper = LightingSettings.Lightmapper.ProgressiveGPU, lightmapResolution = 4, indirectSampleCount = 256, environmentSampleCount = 256, maxBounces = 6, lightmapMaxSize = 512 };
            EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            // HDRP bakes with a black sky unless it has drawn a picture before, with the sky set to "static"
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>($"Assets/Settings/{light}.asset"); profile.TryGet(out VisualEnvironment around); around.skyAmbientMode.value = SkyAmbientMode.Static;
            var eye = new GameObject("eye").AddComponent<Camera>(); eye.gameObject.AddComponent<HDAdditionalCameraData>(); eye.targetTexture = new RenderTexture(64, 64, 24); for (int i = 0; i < 4; i++) eye.Render();
            bool ok = Lightmapping.Bake(); UnityEngine.Object.DestroyImmediate(eye.gameObject); around.skyAmbientMode.value = SkyAmbientMode.Dynamic; EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets(); Debug.Log($"MAKE bake {light} {ok}");
        }
    }

    public static void Player()
    {
        // The baked light goes into the player itself, not into files beside it, which it did not find
        var probes = typeof(ProbeReferenceVolume).Assembly.GetType("UnityEngine.Rendering.ProbeVolumeGlobalSettings", true); var get = typeof(GraphicsSettings).GetMethods().First(m => m.Name == "GetRenderPipelineSettings" && m.GetParameters().Length == 0);
        probes.GetProperty("probeVolumeDisableStreamingAssets").SetValue(get.MakeGenericMethod(probes).Invoke(null, null), true); AssetDatabase.SaveAssets();
        var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { Scene("boot"), Scene("day"), Scene("night") }, locationPathName = "Player/Hall.exe", target = BuildTarget.StandaloneWindows64 });
        Debug.Log($"MAKE player {r.summary.result} {r.summary.totalTime}"); if (r.summary.result != BuildResult.Succeeded) EditorApplication.Exit(3);
    }
}
