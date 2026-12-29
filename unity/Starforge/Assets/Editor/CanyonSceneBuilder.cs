using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Builds the Starforge asteroid canyon in the active scene (batchmode entry: Build).
/// </summary>
public static class CanyonSceneBuilder
{
    const string ScenePath = "Assets/Scenes/SampleScene.unity";
    const string MaterialsFolder = "Assets/Materials/Canyon";

    const float CorridorHalfWidth = 16f;
    const float CanyonLength = 280f;
    const float CanyonZStart = -10f;

    const int StrataBandCount = 5;
    const int ZSamples = 56;

    public static void Build()
    {
        Directory.CreateDirectory(Path.Combine(Application.dataPath, "Materials/Canyon"));
        EnsureMaterials();

        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        ClearCanyonGeometry();

        var root = new GameObject("Canyon");
        BuildFloor(root.transform);
        BuildTerracedCliffWall(root.transform, isLeft: true);
        BuildTerracedCliffWall(root.transform, isLeft: false);
        ConfigureEnvironment();
        ConfigurePreviewCamera();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        var screenshotPath = System.Environment.GetEnvironmentVariable("STARFORGE_CANYON_SCREENSHOT");
        if (!string.IsNullOrEmpty(screenshotPath))
            CapturePreview(screenshotPath);

        Debug.Log($"CanyonSceneBuilder: scene saved with {CountMeshes(root.transform)} mesh renderers under Canyon.");
    }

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
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var canyon = GameObject.Find("Canyon");
        if (canyon == null)
        {
            Debug.LogError("CanyonSceneBuilder.Verify: missing Canyon root object.");
            EditorApplication.Exit(1);
            return;
        }

        var meshes = CountMeshes(canyon.transform);
        var cliffLeft = GameObject.Find("Cliff_Wall_Left");
        var cliffRight = GameObject.Find("Cliff_Wall_Right");
        var fog = RenderSettings.fog;
        Debug.Log($"CanyonSceneBuilder.Verify: meshes={meshes}, cliffs L/R={cliffLeft != null}/{cliffRight != null}, fog={fog}");
        if (cliffLeft == null || cliffRight == null || meshes < 3 || !fog)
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
        foreach (var _ in root.GetComponentsInChildren<MeshRenderer>(true))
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
        CreateLitMaterial("Mat_Floor", new Color(0.34f, 0.3f, 0.27f));
        CreateLitMaterial("Mat_RockDark", new Color(0.26f, 0.22f, 0.2f));
        CreateLitMaterial("Mat_RockMid", new Color(0.52f, 0.36f, 0.26f));
        CreateLitMaterial("Mat_RockLight", new Color(0.72f, 0.52f, 0.38f));
        CreateLitMaterial("Mat_RockRust", new Color(0.62f, 0.32f, 0.22f));
        CreateLitMaterial("Mat_Accent", new Color(0.14f, 0.2f, 0.32f));
        AssetDatabase.SaveAssets();
    }

    static void BrightenMaterials()
    {
        EnsureMaterials();
        AssetDatabase.SaveAssets();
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
        mat.SetFloat("_Smoothness", 0.12f);
        mat.SetFloat("_Metallic", 0.04f);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    static Material GetMat(string name) =>
        AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/{name}.mat");

    static Material[] StrataMaterials() => new[]
    {
        GetMat("Mat_RockDark"), GetMat("Mat_RockMid"), GetMat("Mat_RockLight"),
        GetMat("Mat_RockRust"), GetMat("Mat_RockLight")
    };

    static void BuildFloor(Transform parent)
    {
        var mesh = CreateCorridorFloorMesh();
        var floor = new GameObject("Floor");
        floor.transform.SetParent(parent, false);
        AddMeshObject(floor, mesh, GetMat("Mat_Floor"));
    }

    /// <summary>
    /// One continuous terraced cliff per side: horizontal strata bands with wavy bedding lines and a solid setback profile.
    /// Only corridor-facing faces are meshed (no interior shells that read as holes).
    /// </summary>
    static void BuildTerracedCliffWall(Transform parent, bool isLeft)
    {
        var wallRoot = new GameObject(isLeft ? "Cliff_Wall_Left" : "Cliff_Wall_Right");
        wallRoot.transform.SetParent(parent, false);
        var seed = isLeft ? 11f : 73f;
        var mesh = CreateSolidStratifiedCliffMesh(isLeft, seed);
        AddMeshObject(wallRoot, mesh, StrataMaterials());
    }

    static Mesh CreateCorridorFloorMesh()
    {
        const int zSeg = 36;
        const int xSeg = 10;
        var verts = new List<Vector3>();
        var tris = new List<int>();
        for (var zi = 0; zi < zSeg; zi++)
        {
            for (var xi = 0; xi < xSeg; xi++)
            {
                var tx = xi / (float)(xSeg - 1);
                var tz = zi / (float)(zSeg - 1);
                var x = Mathf.Lerp(-CorridorHalfWidth, CorridorHalfWidth, tx);
                var z = Mathf.Lerp(CanyonZStart, CanyonZStart + CanyonLength, tz);
                var y = -0.45f + (Mathf.PerlinNoise(x * 0.05f, z * 0.02f) - 0.5f) * 0.25f;
                verts.Add(new Vector3(x, y, z));
            }
        }

        for (var zi = 0; zi < zSeg - 1; zi++)
        {
            for (var xi = 0; xi < xSeg - 1; xi++)
            {
                var a = zi * xSeg + xi;
                var b = a + 1;
                var c = a + xSeg;
                var d = c + 1;
                tris.Add(a); tris.Add(c); tris.Add(b);
                tris.Add(b); tris.Add(c); tris.Add(d);
            }
        }

        var mesh = new Mesh { name = "CorridorFloor" };
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        return mesh;
    }

    static Mesh CreateSolidStratifiedCliffMesh(bool isLeft, float seed)
    {
        const int yRes = 28;
        var side = isLeft ? -1f : 1f;
        var subTris = new List<int>[StrataBandCount];
        for (var i = 0; i < StrataBandCount; i++)
            subTris[i] = new List<int>();

        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();

        float Crest(float z) =>
            36f + Mathf.PerlinNoise(z * 0.032f + seed, seed) * 20f
                + Mathf.PerlinNoise(z * 0.08f + 3f, seed + 1f) * 8f;

        float FaceX(float z, float yNorm)
        {
            var bulk = Mathf.Lerp(1.2f, 13f, Mathf.Pow(yNorm, 0.9f));
            bulk += Mathf.PerlinNoise(z * 0.04f, seed) * 3f;
            var sweep = Mathf.PerlinNoise(z * 0.1f, yNorm * 2f + seed) * Mathf.Lerp(0.4f, 2.2f, yNorm);
            return side * (CorridorHalfWidth + bulk + sweep);
        }

        int StrataBand(float yNorm, float z)
        {
            var wobble = (Mathf.PerlinNoise(z * 0.16f, yNorm * 5f + seed) - 0.5f) * 0.12f;
            var t = Mathf.Clamp01(yNorm + wobble);
            var b = Mathf.FloorToInt(t * StrataBandCount);
            return b >= StrataBandCount ? StrataBandCount - 1 : b;
        }

        int Idx(int zi, int yi) => zi * yRes + yi;

        for (var zi = 0; zi < ZSamples; zi++)
        {
            var tz = zi / (float)(ZSamples - 1);
            var z = Mathf.Lerp(CanyonZStart, CanyonZStart + CanyonLength, tz);
            var crest = Crest(z);
            for (var yi = 0; yi < yRes; yi++)
            {
                var ty = yi / (float)(yRes - 1);
                var y = Mathf.Lerp(-0.4f, crest, ty);
                if (yi == yRes - 1)
                    y += (Mathf.PerlinNoise(z * 0.28f, seed) - 0.5f) * 4f;
                var x = FaceX(z, ty);
                verts.Add(new Vector3(x, y, z));
                uvs.Add(new Vector2(ty, tz));
            }
        }

        for (var zi = 0; zi < ZSamples - 1; zi++)
        {
            for (var yi = 0; yi < yRes - 1; yi++)
            {
                var a = Idx(zi, yi);
                var b = Idx(zi + 1, yi);
                var c = Idx(zi, yi + 1);
                var d = Idx(zi + 1, yi + 1);
                var midY = (verts[a].y + verts[d].y) * 0.5f;
                var zMid = (verts[a].z + verts[d].z) * 0.5f;
                var crestMid = Crest(zMid);
                var yNorm = crestMid > 0.1f ? midY / crestMid : 0f;
                var band = StrataBand(yNorm, zMid);

                if (isLeft)
                {
                    subTris[band].Add(a); subTris[band].Add(c); subTris[band].Add(b);
                    subTris[band].Add(b); subTris[band].Add(c); subTris[band].Add(d);
                }
                else
                {
                    subTris[band].Add(a); subTris[band].Add(b); subTris[band].Add(c);
                    subTris[band].Add(b); subTris[band].Add(d); subTris[band].Add(c);
                }
            }
        }

        var mesh = new Mesh { name = isLeft ? "SolidCliffLeft" : "SolidCliffRight" };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.subMeshCount = StrataBandCount;
        for (var s = 0; s < StrataBandCount; s++)
            mesh.SetTriangles(subTris[s], s);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    static void AddMeshObject(GameObject go, Mesh mesh, Material mat)
    {
        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.On;
        mr.receiveShadows = true;
    }

    static void AddMeshObject(GameObject go, Mesh mesh, Material[] subMaterials)
    {
        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = subMaterials;
        mr.shadowCastingMode = ShadowCastingMode.On;
        mr.receiveShadows = true;
    }

    static void ConfigureEnvironment()
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogColor = new Color(0.62f, 0.56f, 0.68f);
        RenderSettings.fogDensity = 0.0055f;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.55f, 0.58f, 0.72f);
        RenderSettings.ambientEquatorColor = new Color(0.42f, 0.38f, 0.36f);
        RenderSettings.ambientGroundColor = new Color(0.22f, 0.19f, 0.17f);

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
            Object.DestroyImmediate(go);
        if (go == null)
            go = new GameObject(lightName);
        var light = go.GetComponent<Light>() ?? go.AddComponent<Light>();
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
    }
}