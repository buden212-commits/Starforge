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
        BuildRockSpurs(root.transform, isLeft: true);
        BuildRockSpurs(root.transform, isLeft: false);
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
        var mesh = CreateDisplacedCliffMassMesh(isLeft, seed);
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

    static Mesh CreateDisplacedCliffMassMesh(bool isLeft, float seed)
    {
        const int yRes = 36;
        var side = isLeft ? -1f : 1f;
        var subTris = new List<int>[StrataBandCount];
        for (var i = 0; i < StrataBandCount; i++)
            subTris[i] = new List<int>();

        var verts = new List<Vector3>();

        float Crest(float z) =>
            42f + Mathf.PerlinNoise(z * 0.028f + seed, seed) * 24f
                + Mathf.PerlinNoise(z * 0.07f, seed + 1f) * 10f;

        float BandY(float z, int bandIndex, float crest)
        {
            var t = bandIndex / (float)StrataBandCount;
            var wobble = (Mathf.PerlinNoise(z * 0.13f + bandIndex * 1.1f, seed + bandIndex) - 0.5f) * 4f;
            if (bandIndex == StrataBandCount)
                wobble += (Mathf.PerlinNoise(z * 0.19f, seed + 40f) - 0.5f) * 7f;
            return crest * t + wobble;
        }

        float FaceX(float z, float y, float crest)
        {
            var yNorm = crest > 0.1f ? Mathf.Clamp01(y / crest) : 0f;
            var taper = Mathf.Lerp(2f, 16f, Mathf.Pow(yNorm, 0.82f));
            var ripples = Mathf.PerlinNoise(z * 0.06f, y * 0.12f + seed) * Mathf.Lerp(1f, 2.5f, yNorm);
            var alcove = Mathf.Max(0f, Mathf.PerlinNoise(z * 0.04f, yNorm * 5f + seed) - 0.42f) * 9f;
            var buttress = Mathf.Max(0f, Mathf.PerlinNoise(z * 0.015f + 8f, seed + 5f) - 0.62f) * 7f;
            var bandIndex = Mathf.FloorToInt(yNorm * StrataBandCount);
            if (bandIndex >= StrataBandCount) bandIndex = StrataBandCount - 1;
            var bandTopY = BandY(z, bandIndex + 1, crest);
            var lip = 0f;
            if (y > bandTopY - 0.8f && y < bandTopY + 0.3f)
                lip = -2.2f;
            return side * (CorridorHalfWidth + taper + ripples + buttress - alcove + lip);
        }

        int StrataAt(float yNorm, float z)
        {
            var wobble = (Mathf.PerlinNoise(z * 0.15f, yNorm * 5f + seed) - 0.5f) * 0.1f;
            var b = Mathf.FloorToInt(Mathf.Clamp01(yNorm + wobble) * StrataBandCount);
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
                var y = Mathf.Lerp(-0.42f, crest, ty);
                if (yi >= yRes - 3)
                    y += (Mathf.PerlinNoise(z * 0.31f, seed) - 0.5f) * 5f * (yi - (yRes - 3));
                var x = FaceX(z, y, crest);
                verts.Add(new Vector3(x, y, z));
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
                var zMid = (verts[a].z + verts[d].z) * 0.5f;
                var yMid = (verts[a].y + verts[d].y) * 0.5f;
                var crestMid = Crest(zMid);
                var band = StrataAt(yMid / crestMid, zMid);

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

        var mesh = new Mesh { name = isLeft ? "DisplacedCliffLeft" : "DisplacedCliffRight" };
        mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.subMeshCount = StrataBandCount;
        for (var s = 0; s < StrataBandCount; s++)
            mesh.SetTriangles(subTris[s], s);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    static void BuildRockSpurs(Transform parent, bool isLeft)
    {
        var side = isLeft ? -1f : 1f;
        var seed = isLeft ? 31f : 97f;
        var root = new GameObject(isLeft ? "Cliff_Spurs_Left" : "Cliff_Spurs_Right");
        root.transform.SetParent(parent, false);

        for (var i = 0; i < 8; i++)
        {
            var z = CanyonZStart + 24f + i * 32f + Mathf.PerlinNoise(i, seed) * 12f;
            var crest = 42f + Mathf.PerlinNoise(z * 0.03f, seed) * 18f;
            var yBase = crest * (0.25f + Mathf.PerlinNoise(i + 2f, seed) * 0.45f);
            var setback = CorridorHalfWidth + 6f + Mathf.PerlinNoise(z * 0.05f, seed + i) * 8f;
            var protrude = 3f + Mathf.PerlinNoise(i, seed + 1f) * 4f;

            var spur = new GameObject($"Spur_{i:00}");
            spur.transform.SetParent(root.transform, false);
            spur.transform.localPosition = new Vector3(side * (setback - side * protrude * 0.5f), yBase, z);
            var mat = StrataMaterials()[i % StrataBandCount];
            AddMeshObject(spur, CreateRockSpurMesh(side, protrude, 10f + i % 4 * 2f, 14f + i % 3 * 3f, seed + i), mat);
        }
    }

    static Mesh CreateRockSpurMesh(float side, float protrude, float height, float depthZ, float seed)
    {
        var halfZ = depthZ * 0.5f;
        var halfH = height * 0.5f;
        var front = 0f;
        var back = -side * protrude;
        var top = halfH;
        var bot = -halfH;

        var v = new[]
        {
            new Vector3(front, bot, -halfZ), new Vector3(front, top, -halfZ),
            new Vector3(back, top, -halfZ), new Vector3(back, bot, -halfZ),
            new Vector3(front, bot, halfZ), new Vector3(front, top, halfZ),
            new Vector3(back, top, halfZ), new Vector3(back, bot, halfZ)
        };
        for (var i = 0; i < v.Length; i++)
        {
            v[i].y += (Mathf.PerlinNoise(seed + i, i) - 0.5f) * 1.2f;
            v[i].x += (Mathf.PerlinNoise(i, seed) - 0.5f) * 0.8f;
        }

        var tris = new List<int>();
        void Face(int a, int b, int c, int d)
        {
            tris.Add(a); tris.Add(b); tris.Add(c);
            tris.Add(c); tris.Add(b); tris.Add(d);
        }

        if (side < 0)
        {
            Face(0, 1, 3, 2);
            Face(5, 4, 6, 7);
            Face(4, 0, 7, 3);
            Face(1, 5, 2, 6);
            Face(3, 2, 7, 6);
            Face(4, 5, 0, 1);
        }
        else
        {
            Face(0, 3, 1, 2);
            Face(5, 6, 4, 7);
            Face(4, 7, 0, 3);
            Face(1, 2, 5, 6);
            Face(3, 7, 2, 6);
            Face(4, 0, 5, 1);
        }

        var mesh = new Mesh { name = "RockSpur" };
        mesh.SetVertices(v);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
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
        RenderSettings.fogDensity = 0.0062f;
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