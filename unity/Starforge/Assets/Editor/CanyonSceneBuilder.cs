using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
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
        CreateLitMaterial("Mat_Floor", new Color(0.22f, 0.2f, 0.18f));
        CreateLitMaterial("Mat_RockDark", new Color(0.12f, 0.11f, 0.14f));
        CreateLitMaterial("Mat_RockMid", new Color(0.35f, 0.22f, 0.16f));
        CreateLitMaterial("Mat_RockLight", new Color(0.55f, 0.38f, 0.26f));
        CreateLitMaterial("Mat_RockRust", new Color(0.45f, 0.18f, 0.12f));
        CreateLitMaterial("Mat_Accent", new Color(0.08f, 0.12f, 0.22f));
        AssetDatabase.SaveAssets();
    }

    static Material CreateLitMaterial(string name, Color baseColor)
    {
        var path = $"{MaterialsFolder}/{name}.mat";
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null)
            return existing;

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
        RenderSettings.fogColor = new Color(0.42f, 0.38f, 0.45f);
        RenderSettings.fogDensity = 0.012f;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.35f, 0.42f, 0.55f);
        RenderSettings.ambientEquatorColor = new Color(0.25f, 0.22f, 0.28f);
        RenderSettings.ambientGroundColor = new Color(0.08f, 0.07f, 0.09f);

        var sun = Object.FindAnyObjectByType<Light>();
        if (sun != null && sun.type == LightType.Directional)
        {
            sun.color = new Color(1f, 0.92f, 0.82f);
            sun.intensity = 1.35f;
            sun.transform.rotation = Quaternion.Euler(42f, -28f, 0f);
        }
    }

    static void ConfigurePreviewCamera()
    {
        var camGo = GameObject.FindGameObjectWithTag("MainCamera");
        if (camGo == null)
            return;

        camGo.transform.position = new Vector3(0f, 38f, -30f);
        camGo.transform.rotation = Quaternion.Euler(48f, 0f, 0f);
        var cam = camGo.GetComponent<Camera>();
        if (cam != null)
        {
            cam.farClipPlane = 800f;
            cam.fieldOfView = 55f;
        }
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