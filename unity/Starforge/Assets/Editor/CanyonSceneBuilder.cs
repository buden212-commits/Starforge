using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds the Starforge asteroid canyon in the active scene (batchmode entry: Build).
/// </summary>
public static class CanyonSceneBuilder
{
    const string ScenePath = "Assets/Scenes/SampleScene.unity";
    const string MaterialsFolder = "Assets/Materials/Canyon";

    public static void Build()
    {
        Directory.CreateDirectory(Path.Combine(Application.dataPath, "Materials/Canyon"));
        EnsureMaterials();

        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        ClearCanyonGeometry();

        var root = new GameObject("Canyon");
        BuildFloor(root.transform);
        BuildWalls(root.transform, isLeft: true);
        BuildWalls(root.transform, isLeft: false);
        BuildEndCap(root.transform, atStart: true);
        BuildEndCap(root.transform, atStart: false);

        ConfigureEnvironment();
        ConfigurePreviewCamera();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        var screenshotPath = System.Environment.GetEnvironmentVariable("STARFORGE_CANYON_SCREENSHOT");
        if (!string.IsNullOrEmpty(screenshotPath))
            CapturePreview(screenshotPath);

        Debug.Log($"CanyonSceneBuilder: scene saved with {CountMeshes(root.transform)} mesh renderers under Canyon.");
    }

    /// <summary>Updates lighting, fog, and Main Camera without rebuilding canyon meshes.</summary>
    public static void RefreshPresentation()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        BrightenMaterials();
        ConfigureEnvironment();
        ConfigurePreviewCamera();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("CanyonSceneBuilder.RefreshPresentation: saved scene lighting and camera.");
    }

    public static void Verify()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var canyon = GameObject.Find("Canyon");
        if (canyon == null)
        {
            Debug.LogError("CanyonSceneBuilder.Verify: missing Canyon root object.");
            EditorApplication.Exit(1);
            return;
        }

        var meshes = CountMeshes(canyon.transform);
        var fog = RenderSettings.fog;
        Debug.Log($"CanyonSceneBuilder.Verify: meshes={meshes}, fog={fog}, fogDensity={RenderSettings.fogDensity}");
        if (meshes < 20 || !fog)
        {
            Debug.LogError("CanyonSceneBuilder.Verify: canyon incomplete.");
            EditorApplication.Exit(1);
            return;
        }

        EditorApplication.Exit(0);
    }

    static int CountMeshes(Transform root)
    {
        var count = 0;
        foreach (var mf in root.GetComponentsInChildren<MeshRenderer>(true))
            count++;
        return count;
    }

    static void ClearCanyonGeometry()
    {
        var existing = GameObject.Find("Canyon");
        if (existing != null)
            Object.DestroyImmediate(existing);
    }

    static void EnsureMaterials()
    {
        CreateLitMaterial("Mat_Floor", new Color(0.32f, 0.29f, 0.26f));
        CreateLitMaterial("Mat_RockDark", new Color(0.2f, 0.18f, 0.22f));
        CreateLitMaterial("Mat_RockMid", new Color(0.48f, 0.32f, 0.24f));
        CreateLitMaterial("Mat_RockLight", new Color(0.68f, 0.48f, 0.34f));
        CreateLitMaterial("Mat_RockRust", new Color(0.58f, 0.28f, 0.2f));
        CreateLitMaterial("Mat_Accent", new Color(0.14f, 0.2f, 0.32f));
        AssetDatabase.SaveAssets();
    }

    static void BrightenMaterials()
    {
        EnsureMaterials();
        SetMatColor("Mat_Floor", new Color(0.32f, 0.29f, 0.26f));
        SetMatColor("Mat_RockDark", new Color(0.2f, 0.18f, 0.22f));
        SetMatColor("Mat_RockMid", new Color(0.48f, 0.32f, 0.24f));
        SetMatColor("Mat_RockLight", new Color(0.68f, 0.48f, 0.34f));
        SetMatColor("Mat_RockRust", new Color(0.58f, 0.28f, 0.2f));
        SetMatColor("Mat_Accent", new Color(0.14f, 0.2f, 0.32f));
        AssetDatabase.SaveAssets();
    }

    static void SetMatColor(string name, Color baseColor)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/{name}.mat");
        if (mat == null) return;
        mat.SetColor("_BaseColor", baseColor);
        EditorUtility.SetDirty(mat);
    }

    static Material CreateLitMaterial(string name, Color baseColor)
    {
        var path = $"{MaterialsFolder}/{name}.mat";
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null)
        {
            existing.SetColor("_BaseColor", baseColor);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        var shader = Shader.Find("Universal Render Pipeline/Lit");
        var mat = new Material(shader) { name = name };
        mat.SetColor("_BaseColor", baseColor);
        mat.SetFloat("_Smoothness", 0.15f);
        mat.SetFloat("_Metallic", 0.05f);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    static Material GetMat(string name) =>
        AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/{name}.mat");

    static void BuildFloor(Transform parent)
    {
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "Floor";
        floor.transform.SetParent(parent, false);
        floor.transform.localScale = new Vector3(42f, 1f, 280f);
        floor.transform.localPosition = new Vector3(0f, -0.5f, 120f);
        ApplyMaterial(floor, GetMat("Mat_Floor"));

        // Lower trench with height variation
        for (var i = 0; i < 6; i++)
        {
            var pit = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pit.name = $"FloorDepression_{i}";
            pit.transform.SetParent(parent, false);
            var z = 20f + i * 45f;
            pit.transform.localScale = new Vector3(18f + (i % 2) * 4f, 0.4f, 22f);
            pit.transform.localPosition = new Vector3((i % 3 - 1) * 6f, -0.9f, z);
            ApplyMaterial(pit, i % 2 == 0 ? GetMat("Mat_RockDark") : GetMat("Mat_RockMid"));
        }
    }

    static void BuildWalls(Transform parent, bool isLeft)
    {
        var side = isLeft ? -1 : 1;
        var wallRoot = new GameObject(isLeft ? "Wall_Left" : "Wall_Right");
        wallRoot.transform.SetParent(parent, false);

        var materials = new[]
        {
            GetMat("Mat_RockDark"), GetMat("Mat_RockMid"), GetMat("Mat_RockLight"),
            GetMat("Mat_RockRust"), GetMat("Mat_Accent")
        };

        var corridorHalfWidth = 18f;
        var segmentLength = 14f;
        var segments = 18;

        for (var s = 0; s < segments; s++)
        {
            var baseZ = s * segmentLength;
            var wallHeight = 28f + Mathf.PerlinNoise(s * 0.31f, side * 0.17f) * 18f;
            var setback = Mathf.PerlinNoise(s * 0.11f, side) * 4f;

            var layers = 5 + (s % 3);
            for (var layer = 0; layer < layers; layer++)
            {
                var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
                block.name = $"Strata_{s}_{layer}";
                block.transform.SetParent(wallRoot.transform, false);

                var layerT = layer / (float)layers;
                var h = wallHeight / layers;
                var width = 8f + layerT * 6f;
                var depth = segmentLength * 0.92f;
                block.transform.localScale = new Vector3(width, h * 0.95f, depth);
                block.transform.localPosition = new Vector3(
                    side * (corridorHalfWidth + width * 0.5f + setback + layer * 0.35f),
                    h * (layer + 0.5f),
                    baseZ + segmentLength * 0.5f);

                ApplyMaterial(block, materials[(s + layer) % materials.Length]);
            }

            // Overhang pillars
            if (s % 4 == 2)
            {
                var pillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pillar.name = $"Overhang_{s}";
                pillar.transform.SetParent(wallRoot.transform, false);
                pillar.transform.localScale = new Vector3(5f, 12f, segmentLength * 0.6f);
                pillar.transform.localPosition = new Vector3(
                    side * (corridorHalfWidth + 2f),
                    wallHeight + 6f,
                    baseZ + segmentLength * 0.5f);
                ApplyMaterial(pillar, GetMat("Mat_RockRust"));
            }
        }
    }

    static void BuildEndCap(Transform parent, bool atStart)
    {
        var cap = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cap.name = atStart ? "Cliff_Start" : "Cliff_End";
        cap.transform.SetParent(parent, false);
        cap.transform.localScale = new Vector3(52f, 40f, 8f);
        cap.transform.localPosition = new Vector3(0f, 18f, atStart ? -4f : 252f);
        ApplyMaterial(cap, atStart ? GetMat("Mat_RockDark") : GetMat("Mat_RockMid"));
    }

    static void ApplyMaterial(GameObject go, Material mat)
    {
        var col = go.GetComponent<Collider>();
        if (col != null)
            Object.DestroyImmediate(col);

        var renderer = go.GetComponent<MeshRenderer>();
        if (renderer != null && mat != null)
            renderer.sharedMaterial = mat;
    }

    static void ConfigureEnvironment()
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogColor = new Color(0.62f, 0.56f, 0.68f);
        RenderSettings.fogDensity = 0.0045f;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.55f, 0.58f, 0.72f);
        RenderSettings.ambientEquatorColor = new Color(0.38f, 0.34f, 0.4f);
        RenderSettings.ambientGroundColor = new Color(0.18f, 0.16f, 0.14f);

        var sun = Object.FindAnyObjectByType<Light>();
        if (sun != null && sun.type == LightType.Directional)
        {
            sun.color = new Color(1f, 0.95f, 0.88f);
            sun.intensity = 2.4f;
            sun.transform.rotation = Quaternion.Euler(38f, -22f, 0f);
        }

        EnsureCorridorFillLight();
    }

    static void EnsureCorridorFillLight()
    {
        const string lightName = "CanyonFillLight";
        var go = GameObject.Find(lightName);
        if (go != null && go.GetComponent<Light>() == null)
        {
            Object.DestroyImmediate(go);
            go = null;
        }

        if (go == null)
            go = new GameObject(lightName);

        var light = go.GetComponent<Light>();
        if (light == null)
            light = go.AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = new Color(0.75f, 0.8f, 0.95f);
        light.intensity = 0.85f;
        light.shadows = LightShadows.None;
        go.transform.rotation = Quaternion.Euler(12f, 158f, 0f);
    }

    static void ConfigurePreviewCamera()
    {
        var camGo = GameObject.FindGameObjectWithTag("MainCamera");
        if (camGo == null)
            return;

        // Inside the flight corridor, looking down +Z with both walls in frame.
        camGo.transform.position = new Vector3(0f, 14f, 22f);
        camGo.transform.rotation = Quaternion.Euler(6f, 0f, 0f);
        var cam = camGo.GetComponent<Camera>();
        if (cam != null)
        {
            cam.nearClipPlane = 0.5f;
            cam.farClipPlane = 600f;
            cam.fieldOfView = 72f;
            cam.backgroundColor = new Color(0.55f, 0.58f, 0.68f);
        }

        var urp = camGo.GetComponent<UniversalAdditionalCameraData>();
        if (urp != null)
            urp.renderPostProcessing = false;
    }

    static void CapturePreview(string outputPath)
    {
        var camGo = GameObject.FindGameObjectWithTag("MainCamera");
        if (camGo == null)
            return;

        var cam = camGo.GetComponent<Camera>();
        if (cam == null)
            return;

        Directory.CreateDirectory(Path.GetDirectoryName(outputPath) ?? ".");
        const int w = 1280;
        const int h = 720;
        var rt = new RenderTexture(w, h, 24);
        var prev = cam.targetTexture;
        cam.targetTexture = rt;
        cam.Render();

        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        cam.targetTexture = prev;
        RenderTexture.active = null;
        rt.Release();
        Object.DestroyImmediate(rt);

        File.WriteAllBytes(outputPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        Debug.Log($"CanyonSceneBuilder: screenshot saved to {outputPath}");
    }
}