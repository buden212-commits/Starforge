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
    const float CliffHeight = 58f;
    const float CliffUvSpan = 68f;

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
        EnsureCliffFaceMaterial();
        AssetDatabase.SaveAssets();
    }

    static void EnsureCliffFaceMaterial()
    {
        const string texPath = "Assets/Materials/Canyon/Tex_CliffStrata.png";
        const string matPath = "Assets/Materials/Canyon/Mat_CliffFace.mat";
        var tex = BuildStrataTexture();
        var bytes = tex.EncodeToPNG();
        File.WriteAllBytes(Path.Combine(Application.dataPath, "Materials/Canyon/Tex_CliffStrata.png"), bytes);
        AssetDatabase.ImportAsset(texPath);
        tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);

        var existing = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (existing == null)
        {
            existing = new Material(shader) { name = "Mat_CliffFace" };
            AssetDatabase.CreateAsset(existing, matPath);
        }

        existing.SetTexture("_BaseMap", tex);
        existing.SetColor("_BaseColor", Color.white);
        existing.SetFloat("_Smoothness", 0.08f);
        existing.SetFloat("_Metallic", 0.02f);
        EditorUtility.SetDirty(existing);
    }

    static Texture2D BuildStrataTexture()
    {
        const int h = 512;
        const int w = 4;
        var palette = new[]
        {
            new Color(0.24f, 0.2f, 0.18f), new Color(0.5f, 0.34f, 0.24f),
            new Color(0.76f, 0.56f, 0.4f), new Color(0.64f, 0.33f, 0.22f),
            new Color(0.44f, 0.3f, 0.22f)
        };
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false)
        {
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Bilinear
        };
        var bandH = h / (float)palette.Length;
        for (var y = 0; y < h; y++)
        {
            var wobble = Mathf.Sin(y * 0.045f) * 5f + Mathf.Sin(y * 0.017f) * 4f;
            var band = Mathf.FloorToInt((y + wobble) / bandH) % palette.Length;
            if (band < 0)
                band += palette.Length;
            var c = palette[band];
            for (var x = 0; x < w; x++)
                tex.SetPixel(x, y, c);
        }

        tex.Apply();
        return tex;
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
        AddMeshObject(wallRoot, CreateCliffMonolithMesh(isLeft, seed), GetMat("Mat_CliffFace"));
        var backGo = new GameObject(isLeft ? "Cliff_Back_Left" : "Cliff_Back_Right");
        backGo.transform.SetParent(wallRoot.transform, false);
        AddMeshObject(backGo, CreateCliffBackMesh(isLeft, seed), GetMat("Mat_RockDark"));
    }

    static Mesh CreateCliffBackMesh(bool isLeft, float seed)
    {
        const int yRes = 36;
        const int zRes = 64;
        var side = isLeft ? -1f : 1f;
        var zMin = CanyonZStart - 8f;
        var zMax = CanyonZStart + CanyonLength + 32f;
        var backInset = 34f;
        var verts = new List<Vector3>();
        var tris = new List<int>();

        for (var zi = 0; zi < zRes; zi++)
        {
            var z = Mathf.Lerp(zMin, zMax, zi / (float)(zRes - 1));
            var crest = CliffHeight + 8f + Mathf.PerlinNoise(z * 0.01f + seed, seed) * 18f;
            for (var yi = 0; yi < yRes; yi++)
            {
                var ty = yi / (float)(yRes - 1);
                var y = Mathf.Lerp(-1f, crest, ty);
                if (yi >= yRes - 3)
                    y += (Mathf.PerlinNoise(z * 0.06f, seed + yi) - 0.5f) * 8f;
                var x = side * (FlightHalfWidth + backInset);
                verts.Add(new Vector3(x, y, z));
            }
        }

        int Idx(int zi, int yi) => zi * yRes + yi;
        for (var zi = 0; zi < zRes - 1; zi++)
        {
            for (var yi = 0; yi < yRes - 1; yi++)
            {
                var a = Idx(zi, yi);
                var b = Idx(zi + 1, yi);
                var c = Idx(zi, yi + 1);
                var d = Idx(zi + 1, yi + 1);
                if (isLeft)
                {
                    tris.Add(a); tris.Add(b); tris.Add(c);
                    tris.Add(b); tris.Add(d); tris.Add(c);
                }
                else
                {
                    tris.Add(a); tris.Add(c); tris.Add(b);
                    tris.Add(b); tris.Add(c); tris.Add(d);
                }
            }
        }

        var mesh = new Mesh { name = isLeft ? "CliffBackLeft" : "CliffBackRight" };
        mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        return mesh;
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

    static Mesh CreateCliffMonolithMesh(bool isLeft, float seed)
    {
        const int yRes = 52;
        const int zRes = 112;
        var side = isLeft ? -1f : 1f;
        var zMin = CanyonZStart - 10f;
        var zMax = CanyonZStart + CanyonLength + 40f;

        var depthByY = new float[yRes];
        var yProfile = new float[yRes];
        var yPos = new float[zRes, yRes];
        var zPos = new float[zRes, yRes];

        float Crest(float z) =>
            CliffHeight + 5f + Mathf.PerlinNoise(z * 0.011f + seed, seed + 0.2f) * 26f
                + Mathf.PerlinNoise(z * 0.024f, seed + 3f) * 12f;

        for (var yi = 0; yi < yRes; yi++)
        {
            var ty = yi / (float)(yRes - 1);
            var yNorm = ty;
            var bulk = Mathf.Lerp(2f, 28f, Mathf.Pow(yNorm, 0.72f));
            var weather = (Mathf.PerlinNoise(seed * 0.31f, yNorm * 1.65f) - 0.5f) * 8f;
            weather += (Mathf.PerlinNoise(seed + 7f, yNorm * 4.5f) - 0.5f) * 4f;
            weather *= Mathf.SmoothStep(0.12f, 0.95f, yNorm);
            depthByY[yi] = bulk + weather;
        }

        var uniformTop = CliffHeight + 10f;
        for (var yi = 0; yi < yRes; yi++)
        {
            var ty = yi / (float)(yRes - 1);
            yProfile[yi] = Mathf.Lerp(-0.28f, uniformTop, ty);
        }

        const float skylineStart = 0.82f;
        for (var zi = 0; zi < zRes; zi++)
        {
            var tz = zi / (float)(zRes - 1);
            var z = Mathf.Lerp(zMin, zMax, tz);
            zPos[zi, 0] = z;
            var crest = Crest(z);
            var skyBase = Mathf.Lerp(uniformTop * skylineStart, uniformTop, 0.5f);
            for (var yi = 0; yi < yRes; yi++)
            {
                var ty = yi / (float)(yRes - 1);
                var y = yProfile[yi];
                if (ty > skylineStart)
                {
                    var st = (ty - skylineStart) / (1f - skylineStart);
                    y = Mathf.Lerp(skyBase, crest, st);
                    if (yi >= yRes - 6)
                        y += (Mathf.PerlinNoise(z * 0.07f + seed, yi * 0.35f) - 0.5f) * 12f;
                }

                yPos[zi, yi] = y;
                zPos[zi, yi] = z;
            }
        }

        var verts = new List<Vector3>(zRes * yRes);
        var uvs = new List<Vector2>(zRes * yRes);
        var tris = new List<int>();

        Vector2 StrataUv(float z, float y, float xf)
        {
            var creep = (Mathf.PerlinNoise(y * 0.05f + seed, z * 0.018f) - 0.5f) * 3.5f;
            var v = (y + creep) / CliffUvSpan;
            var u = (z - zMin) / (zMax - zMin);
            u += (Mathf.PerlinNoise(z * 0.02f, y * 0.03f) - 0.5f) * 0.08f;
            return new Vector2(u * 1.6f, v * 5.2f);
        }

        for (var zi = 0; zi < zRes; zi++)
        {
            var z = zPos[zi, 0];
            for (var yi = 0; yi < yRes; yi++)
            {
                var y = yPos[zi, yi];
                var d = depthByY[yi];
                var xf = side * (FlightHalfWidth + d);
                verts.Add(new Vector3(xf, y, z));
                uvs.Add(StrataUv(z, y, xf));
            }
        }

        int Idx(int zi, int yi) => zi * yRes + yi;

        for (var zi = 0; zi < zRes - 1; zi++)
        {
            for (var yi = 0; yi < yRes - 1; yi++)
            {
                var a = Idx(zi, yi);
                var b = Idx(zi + 1, yi);
                var c = Idx(zi, yi + 1);
                var d = Idx(zi + 1, yi + 1);
                if (isLeft)
                {
                    tris.Add(a); tris.Add(c); tris.Add(b);
                    tris.Add(b); tris.Add(c); tris.Add(d);
                }
                else
                {
                    tris.Add(a); tris.Add(b); tris.Add(c);
                    tris.Add(b); tris.Add(d); tris.Add(c);
                }
            }
        }

        var mesh = new Mesh { name = isLeft ? "CliffMonolithLeft" : "CliffMonolithRight" };
        mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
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
        RenderSettings.fogStartDistance = 16f;
        RenderSettings.fogEndDistance = 118f;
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