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

    const float FlightHalfWidth = 11f;
    const float CanyonLength = 360f;
    const float CanyonZStart = -24f;

    const int StrataBandCount = 5;

    public static void Build()
    {
        Directory.CreateDirectory(Path.Combine(Application.dataPath, "Materials/Canyon"));
        EnsureMaterials();

        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        ClearCanyonGeometry();
        RemoveDefaultGround();

        var root = new GameObject("Canyon");
        BuildFloor(root.transform);
        BuildCliffWall(root.transform, isLeft: true);
        BuildCliffWall(root.transform, isLeft: false);
        BuildBaseBerm(root.transform, isLeft: true);
        BuildBaseBerm(root.transform, isLeft: false);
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
        if (cliffLeft == null || cliffRight == null || meshes < 5 || !fog)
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

    static void RemoveDefaultGround()
    {
        var plane = GameObject.Find("Plane");
        if (plane != null)
            Object.DestroyImmediate(plane);
        var ground = GameObject.Find("Ground");
        if (ground != null)
            Object.DestroyImmediate(ground);
    }

    static void EnsureMaterials()
    {
        CreateLitMaterial("Mat_Floor", new Color(0.34f, 0.3f, 0.27f));
        CreateLitMaterial("Mat_RockDark", new Color(0.24f, 0.2f, 0.18f));
        CreateLitMaterial("Mat_RockMid", new Color(0.5f, 0.35f, 0.25f));
        CreateLitMaterial("Mat_RockLight", new Color(0.74f, 0.54f, 0.39f));
        CreateLitMaterial("Mat_RockRust", new Color(0.64f, 0.33f, 0.22f));
        CreateLitMaterial("Mat_RockInterior", new Color(0.2f, 0.17f, 0.15f));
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
        mat.SetFloat("_Smoothness", 0.1f);
        mat.SetFloat("_Metallic", 0.03f);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    static Material GetMat(string name) =>
        AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/{name}.mat");

    static Material[] StrataMaterials() => new[]
    {
        GetMat("Mat_RockDark"), GetMat("Mat_RockMid"), GetMat("Mat_RockLight"),
        GetMat("Mat_RockRust"), GetMat("Mat_RockMid")
    };

    static void BuildFloor(Transform parent)
    {
        var mesh = CreateCorridorFloorMesh();
        var floor = new GameObject("Floor");
        floor.transform.SetParent(parent, false);
        AddMeshObject(floor, mesh, GetMat("Mat_Floor"));
    }

    static void BuildCliffWall(Transform parent, bool isLeft)
    {
        var wallRoot = new GameObject(isLeft ? "Cliff_Wall_Left" : "Cliff_Wall_Right");
        wallRoot.transform.SetParent(parent, false);
        var seed = isLeft ? 11f : 73f;

        var frontGo = new GameObject("CliffFace");
        frontGo.transform.SetParent(wallRoot.transform, false);
        AddMeshObject(frontGo, CreateCliffFaceMesh(isLeft, seed, smooth: false), StrataMaterials());

        var backGo = new GameObject("CliffBack");
        backGo.transform.SetParent(wallRoot.transform, false);
        AddMeshObject(backGo, CreateCliffFaceMesh(isLeft, seed + 99f, smooth: true, setback: 12f), GetMat("Mat_RockDark"));
    }

    static void BuildBaseBerm(Transform parent, bool isLeft)
    {
        var side = isLeft ? -1f : 1f;
        var seed = isLeft ? 5f : 61f;
        const int zSeg = 48;
        var verts = new List<Vector3>();
        var tris = new List<int>();
        for (var zi = 0; zi < zSeg; zi++)
        {
            var tz = zi / (float)(zSeg - 1);
            var z = Mathf.Lerp(CanyonZStart, CanyonZStart + CanyonLength, tz);
            var y0 = -0.42f + (Mathf.PerlinNoise(z * 0.04f, seed) - 0.5f) * 0.15f;
            var y1 = -0.18f + (Mathf.PerlinNoise(z * 0.06f, seed + 1f) - 0.5f) * 0.2f;
            verts.Add(new Vector3(side * FlightHalfWidth, y0, z));
            verts.Add(new Vector3(side * (FlightHalfWidth + 3.6f), y1, z));
        }

        for (var zi = 0; zi < zSeg - 1; zi++)
        {
            var a = zi * 2;
            var b = a + 1;
            var c = a + 2;
            var d = a + 3;
            tris.Add(a); tris.Add(c); tris.Add(b);
            tris.Add(b); tris.Add(c); tris.Add(d);
        }

        var mesh = new Mesh { name = isLeft ? "BaseBermLeft" : "BaseBermRight" };
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        var go = new GameObject(isLeft ? "Berm_Left" : "Berm_Right");
        go.transform.SetParent(parent, false);
        AddMeshObject(go, mesh, GetMat("Mat_RockMid"));
    }

    static Mesh CreateCorridorFloorMesh()
    {
        const int zSeg = 52;
        const int xSeg = 10;
        var verts = new List<Vector3>();
        var tris = new List<int>();
        for (var zi = 0; zi < zSeg; zi++)
        {
            for (var xi = 0; xi < xSeg; xi++)
            {
                var tx = xi / (float)(xSeg - 1);
                var tz = zi / (float)(zSeg - 1);
                var x = Mathf.Lerp(-FlightHalfWidth, FlightHalfWidth, tx);
                var z = Mathf.Lerp(CanyonZStart, CanyonZStart + CanyonLength, tz);
                var y = -0.42f + (Mathf.PerlinNoise(x * 0.08f, z * 0.025f) - 0.5f) * 0.35f;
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

    static Mesh CreateCliffFaceMesh(bool isLeft, float seed, bool smooth, float setback = 0f)
    {
        const int yRes = 50;
        const int zRes = 124;
        var side = isLeft ? -1f : 1f;
        var zMin = CanyonZStart - 8f;
        var zMax = CanyonZStart + CanyonLength + 36f;

        var subTris = new List<int>[StrataBandCount];
        for (var i = 0; i < StrataBandCount; i++)
            subTris[i] = new List<int>();

        var verts = new List<Vector3>();

        float Crest(float z) =>
            46f + Mathf.PerlinNoise(z * 0.024f + seed, seed) * 26f
                + Mathf.PerlinNoise(z * 0.06f, seed + 2f) * 11f;

        float FaceX(float z, float y, float crest)
        {
            var yNorm = crest > 0.15f ? Mathf.Clamp01(y / crest) : 0f;
            var bulk = Mathf.Lerp(2.5f, 14f, Mathf.Pow(yNorm, 0.88f));
            var macroZ = (Mathf.PerlinNoise(z * 0.014f + seed, 2f) - 0.5f) * 5f;
            var detailW = smooth ? 0f : Mathf.SmoothStep(0.22f, 0.85f, yNorm);
            var rippleZ = smooth ? 0f : (Mathf.PerlinNoise(z * 0.036f + seed, y * 0.05f) - 0.5f) * 2.4f * detailW;
            var rippleY = smooth ? 0f : (Mathf.PerlinNoise(z * 0.07f, y * 0.085f + seed) - 0.5f) * 1.4f * detailW;
            var gully = smooth ? 0f : Mathf.Max(0f, Mathf.PerlinNoise(z * 0.018f + seed, yNorm * 3f) - 0.57f) * 4.5f * detailW;
            var farT = Mathf.InverseLerp(CanyonZStart + CanyonLength - 80f, CanyonZStart + CanyonLength + 10f, z);
            var farPull = Mathf.SmoothStep(0f, 1f, farT) * 16f;
            return side * (FlightHalfWidth + setback + bulk + macroZ + rippleZ + rippleY - gully - farPull);
        }

        int StrataAt(float z, float y)
        {
            if (smooth)
                return 0;
            var bedding = z * 0.022f + y * 0.09f
                + (Mathf.PerlinNoise(z * 0.04f + seed, y * 0.025f) - 0.5f) * 0.08f;
            var idx = Mathf.FloorToInt(bedding * 1.1f) % StrataBandCount;
            return idx < 0 ? idx + StrataBandCount : idx;
        }

        int Idx(int zi, int yi) => zi * yRes + yi;

        for (var zi = 0; zi < zRes; zi++)
        {
            var tz = zi / (float)(zRes - 1);
            var z = Mathf.Lerp(zMin, zMax, tz);
            var crest = Crest(z);
            for (var yi = 0; yi < yRes; yi++)
            {
                var ty = yi / (float)(yRes - 1);
                var y = Mathf.Lerp(-0.36f, crest, ty);
                if (yi >= yRes - 4)
                    y += (Mathf.PerlinNoise(z * 0.31f, seed + yi) - 0.5f) * 5f;
                verts.Add(new Vector3(FaceX(z, y, crest), y, z));
            }
        }

        for (var zi = 0; zi < zRes - 1; zi++)
        {
            for (var yi = 0; yi < yRes - 1; yi++)
            {
                var a = Idx(zi, yi);
                var b = Idx(zi + 1, yi);
                var c = Idx(zi, yi + 1);
                var d = Idx(zi + 1, yi + 1);
                var zMid = (verts[a].z + verts[d].z) * 0.5f;
                var yMid = (verts[a].y + verts[d].y) * 0.5f;
                var band = StrataAt(zMid, yMid);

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

        var mesh = new Mesh { name = isLeft ? "CliffFaceLeft" : "CliffFaceRight" };
        mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(verts);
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
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.58f, 0.54f, 0.66f);
        RenderSettings.fogStartDistance = 28f;
        RenderSettings.fogEndDistance = 175f;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.52f, 0.56f, 0.7f);
        RenderSettings.ambientEquatorColor = new Color(0.4f, 0.36f, 0.38f);
        RenderSettings.ambientGroundColor = new Color(0.22f, 0.19f, 0.17f);

        var sun = Object.FindAnyObjectByType<Light>();
        if (sun != null && sun.type == LightType.Directional)
        {
            sun.color = new Color(1f, 0.94f, 0.87f);
            sun.intensity = 2.25f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.58f;
            sun.transform.rotation = Quaternion.Euler(40f, -26f, 0f);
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
        light.color = new Color(0.72f, 0.78f, 0.94f);
        light.intensity = 0.9f;
        light.shadows = LightShadows.None;
        go.transform.rotation = Quaternion.Euler(10f, 162f, 0f);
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
            cam.farClipPlane = 450f;
            cam.fieldOfView = 72f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = RenderSettings.fogColor;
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