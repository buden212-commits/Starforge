using System.IO;
using Unity.Cinemachine;
using Unity.Cinemachine.TargetTracking;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Adds the flyable player ship, Cinemachine follow camera, and presentation polish to SampleScene.
/// Batch entry points: Build, Verify.
/// </summary>
public static class ShipSceneBuilder
{
    const string ScenePath = "Assets/Scenes/SampleScene.unity";
    const string ShipMaterialsFolder = "Assets/Materials/Ship";
    const string EnvMaterialsFolder = "Assets/Materials/Environment";

    const float SpawnZ = 42f;

    public static void Build()
    {
        Directory.CreateDirectory(Path.Combine(Application.dataPath, "Materials/Ship"));
        Directory.CreateDirectory(Path.Combine(Application.dataPath, "Materials/Environment"));
        EnsureMaterials();

        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        ClearExistingGameplay();

        var ship = BuildShip();
        ConfigureCinemachine(ship.transform);
        ConfigureMainCamera();
        ConfigurePresentation();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("ShipSceneBuilder.Build: ship, camera, and lighting saved.");
    }

    public static void Verify()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var ship = GameObject.Find("PlayerShip");
        var vcam = Object.FindAnyObjectByType<CinemachineCamera>();
        var brain = Object.FindAnyObjectByType<CinemachineBrain>();
        var sun = RenderSettings.sun;

        var ok = ship != null && vcam != null && brain != null && sun != null && RenderSettings.fog;
        Debug.Log($"ShipSceneBuilder.Verify: ship={ship != null}, vcam={vcam != null}, brain={brain != null}, sun={sun != null}, fog={RenderSettings.fog}");
        EditorApplication.Exit(ok ? 0 : 1);
    }

    static void ClearExistingGameplay()
    {
        DestroyIfExists("PlayerShip");
        DestroyIfExists("ShipFollowCamera");
    }

    static void DestroyIfExists(string name)
    {
        var go = GameObject.Find(name);
        if (go != null)
            Object.DestroyImmediate(go);
    }

    static void EnsureMaterials()
    {
        CreateLitMaterial(ShipMaterialsFolder, "Mat_ShipHull",
            new Color(0.09f, 0.13f, 0.26f), smoothness: 0.55f, metallic: 0.35f);
        CreateLitMaterial(ShipMaterialsFolder, "Mat_ShipAccent",
            new Color(0.82f, 0.42f, 0.18f), smoothness: 0.4f, metallic: 0.2f);
        CreateLitMaterial(ShipMaterialsFolder, "Mat_ShipGlass",
            new Color(0.35f, 0.55f, 0.78f, 0.65f), smoothness: 0.92f, metallic: 0.1f);
        CreateGlowMaterial(ShipMaterialsFolder, "Mat_EngineGlow", new Color(0.2f, 0.85f, 1f));

        var sky = CreateSkyMaterial(EnvMaterialsFolder, "Mat_ProceduralSky");
        if (sky != null)
            RenderSettings.skybox = sky;

        AssetDatabase.SaveAssets();
    }

    static Material GetMat(string folder, string name) =>
        AssetDatabase.LoadAssetAtPath<Material>($"{folder}/{name}.mat");

    static Material CreateLitMaterial(string folder, string name, Color baseColor, float smoothness, float metallic)
    {
        var path = $"{folder}/{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            mat = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(mat, path);
        }

        mat.SetColor("_BaseColor", baseColor);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Metallic", metallic);
        if (baseColor.a < 1f)
        {
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
        }

        EditorUtility.SetDirty(mat);
        return mat;
    }

    static void CreateGlowMaterial(string folder, string name, Color emission)
    {
        var path = $"{folder}/{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            mat = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(mat, path);
        }

        mat.SetColor("_BaseColor", emission * 0.35f);
        mat.SetColor("_EmissionColor", emission);
        mat.EnableKeyword("_EMISSION");
        mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        mat.SetFloat("_Smoothness", 0.85f);
        mat.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(mat);
    }

    static Material CreateSkyMaterial(string folder, string name)
    {
        var path = $"{folder}/{name}.mat";
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null)
            return existing;

        var shader = Shader.Find("Skybox/Procedural");
        if (shader == null)
            return null;

        var mat = new Material(shader) { name = name };
        mat.SetFloat("_SunSize", 0.045f);
        mat.SetFloat("_SunSizeConvergence", 5f);
        mat.SetFloat("_AtmosphereThickness", 1.15f);
        mat.SetColor("_SkyTint", new Color(0.52f, 0.58f, 0.78f));
        mat.SetColor("_GroundColor", new Color(0.32f, 0.3f, 0.34f));
        mat.SetFloat("_Exposure", 1.35f);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    static GameObject BuildShip()
    {
        var root = new GameObject("PlayerShip");
        root.transform.position = new Vector3(CanyonPath.CenterX(SpawnZ), 10f, SpawnZ);
        root.transform.rotation = Quaternion.Euler(8f, CanyonPath.HeadingDegrees(SpawnZ), 0f);
        root.AddComponent<ShipFlightController>();

        var hullMat = GetMat(ShipMaterialsFolder, "Mat_ShipHull");
        var accentMat = GetMat(ShipMaterialsFolder, "Mat_ShipAccent");
        var glassMat = GetMat(ShipMaterialsFolder, "Mat_ShipGlass");
        var glowMat = GetMat(ShipMaterialsFolder, "Mat_EngineGlow");

        var fuselage = CreatePart(root.transform, "Fuselage", PrimitiveType.Cube,
            new Vector3(0f, 0f, 0.3f), new Vector3(2.6f, 0.7f, 5.2f), hullMat);
        CreatePart(root.transform, "Nose", PrimitiveType.Cube,
            new Vector3(0f, 0.05f, 3.1f), new Vector3(1.4f, 0.55f, 1.8f), accentMat);
        CreatePart(root.transform, "Cockpit", PrimitiveType.Cube,
            new Vector3(0f, 0.35f, 0.6f), new Vector3(1.1f, 0.45f, 2f), glassMat);
        CreatePart(root.transform, "Wing_L", PrimitiveType.Cube,
            new Vector3(-2.1f, -0.05f, -0.4f), new Vector3(2.4f, 0.12f, 3.4f), hullMat);
        CreatePart(root.transform, "Wing_R", PrimitiveType.Cube,
            new Vector3(2.1f, -0.05f, -0.4f), new Vector3(2.4f, 0.12f, 3.4f), hullMat);
        CreatePart(root.transform, "Fin", PrimitiveType.Cube,
            new Vector3(0f, 0.65f, -2f), new Vector3(0.35f, 1.1f, 1.6f), accentMat);

        var engineL = CreatePart(root.transform, "EngineGlow_L", PrimitiveType.Sphere,
            new Vector3(-1.1f, 0f, -2.6f), new Vector3(0.9f, 0.9f, 1.4f), glowMat);
        var engineR = CreatePart(root.transform, "EngineGlow_R", PrimitiveType.Sphere,
            new Vector3(1.1f, 0f, -2.6f), new Vector3(0.9f, 0.9f, 1.4f), glowMat);
        engineL.AddComponent<ShipEngineGlow>();
        engineR.AddComponent<ShipEngineGlow>();

        AddEngineLight(root.transform, new Vector3(-1.1f, 0f, -2.5f));
        AddEngineLight(root.transform, new Vector3(1.1f, 0f, -2.5f));

        // Slight bank on wings for silhouette
        root.transform.Find("Wing_L").localRotation = Quaternion.Euler(0f, 0f, 8f);
        root.transform.Find("Wing_R").localRotation = Quaternion.Euler(0f, 0f, -8f);
        fuselage.transform.localRotation = Quaternion.Euler(-4f, 0f, 0f);

        return root;
    }

    static GameObject CreatePart(Transform parent, string name, PrimitiveType type, Vector3 localPos, Vector3 scale, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        var r = go.GetComponent<MeshRenderer>();
        if (r != null && mat != null)
            r.sharedMaterial = mat;
        return go;
    }

    static void AddEngineLight(Transform parent, Vector3 localPos)
    {
        var lightGo = new GameObject("EngineLight");
        lightGo.transform.SetParent(parent, false);
        lightGo.transform.localPosition = localPos;
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(0.35f, 0.85f, 1f);
        light.intensity = 2.5f;
        light.range = 8f;
        light.shadows = LightShadows.None;
    }

    static void ConfigureCinemachine(Transform ship)
    {
        var camGo = new GameObject("ShipFollowCamera");
        var cm = camGo.AddComponent<CinemachineCamera>();
        cm.Priority = 10;
        cm.Target.TrackingTarget = ship;
        cm.Target.LookAtTarget = ship;
        cm.Target.CustomLookAtTarget = true;
        cm.Lens.FieldOfView = 62f;

        var follow = camGo.AddComponent<CinemachineFollow>();
        follow.FollowOffset = new Vector3(0f, 18f, -28f);
        follow.TrackerSettings.BindingMode = BindingMode.LockToTargetWithWorldUp;
        follow.TrackerSettings.PositionDamping = new Vector3(1.1f, 1.1f, 1.1f);

        camGo.AddComponent<CinemachineHardLookAt>();
    }

    static void ConfigureMainCamera()
    {
        var camGo = GameObject.FindGameObjectWithTag("MainCamera");
        if (camGo == null)
            return;

        if (camGo.GetComponent<CinemachineBrain>() == null)
            camGo.AddComponent<CinemachineBrain>();

        var cam = camGo.GetComponent<Camera>();
        if (cam != null)
        {
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 500f;
            cam.fieldOfView = 62f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.4f, 0.36f, 0.46f);
        }

        var urp = camGo.GetComponent<UniversalAdditionalCameraData>();
        if (urp != null)
            urp.renderPostProcessing = true;
    }

    static void ConfigurePresentation()
    {
        var sky = GetMat(EnvMaterialsFolder, "Mat_ProceduralSky");
        if (sky != null)
            RenderSettings.skybox = sky;

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.48f, 0.44f, 0.54f);
        RenderSettings.fogStartDistance = CanyonSceneBuilder.FogStart;
        RenderSettings.fogEndDistance = CanyonSceneBuilder.FogEnd;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.52f, 0.54f, 0.66f);
        RenderSettings.ambientEquatorColor = new Color(0.4f, 0.36f, 0.38f);
        RenderSettings.ambientGroundColor = new Color(0.26f, 0.22f, 0.2f);

        Light sunLight = null;
        foreach (var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (light.type == LightType.Directional && light.gameObject.name == "Directional Light")
            {
                sunLight = light;
                break;
            }
        }

        if (sunLight == null)
            sunLight = Object.FindAnyObjectByType<Light>();

        if (sunLight != null && sunLight.type == LightType.Directional)
        {
            sunLight.color = new Color(1f, 0.95f, 0.88f);
            sunLight.intensity = 1.95f;
            sunLight.shadows = LightShadows.Soft;
            sunLight.shadowStrength = 0.38f;
            sunLight.transform.rotation = Quaternion.Euler(38f, -6f, 0f);
            RenderSettings.sun = sunLight;
        }

        TuneFill("CanyonFillLight", 0.58f, new Color(0.74f, 0.8f, 0.96f));
        TuneFill("CanyonWallLight_Right", 0.52f, new Color(1f, 0.92f, 0.82f));
        TuneFill("CanyonWallLight_Left", 0.48f, new Color(0.95f, 0.9f, 0.98f));
    }

    static void TuneFill(string name, float intensity, Color color)
    {
        var fill = GameObject.Find(name);
        if (fill == null)
            return;
        var fillLight = fill.GetComponent<Light>();
        if (fillLight == null)
            return;
        fillLight.intensity = intensity;
        fillLight.color = color;
    }
}