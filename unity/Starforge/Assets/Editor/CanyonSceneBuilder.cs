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
    const float CliffThickness = 20f;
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
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        if (tex == null)
        {
            tex = BuildStrataTexture();
            var bytes = tex.EncodeToPNG();
            File.WriteAllBytes(Path.Combine(Application.dataPath, "Materials/Canyon/Tex_CliffStrata.png"), bytes);
            AssetDatabase.ImportAsset(texPath);
            tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        }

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
            var wobble = Mathf.Sin(y * 0.09f) * 3f + Mathf.Sin(y * 0.023f) * 6f;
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
        AddMeshObject(wallRoot, CreateCliffSlabMesh(isLeft, seed), GetMat("Mat_CliffFace"));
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

    static Mesh CreateCliffSlabMesh(bool isLeft, float seed)
    {
        const int yRes = 54;
        const int zRes = 104;
        var side = isLeft ? -1f : 1f;
        var zMin = CanyonZStart - 10f;
        var zMax = CanyonZStart + CanyonLength + 40f;
        var grid = zRes * yRes;

        var verts = new List<Vector3>(grid * 2);
        var uvs = new List<Vector2>(grid * 2);
        var tris = new List<int>();

        float Crest(float z) =>
            54f + Mathf.PerlinNoise(z * 0.016f + seed, seed) * 24f
                + Mathf.PerlinNoise(z * 0.038f, seed + 2f) * 9f;

        float SetbackAt(float ty)
        {
            var recess = Mathf.Lerp(3f, 18f, Mathf.Pow(ty, 0.9f));
            var pocket = Mathf.Max(0f, Mathf.PerlinNoise(ty * 5.5f + seed, seed * 0.17f) - 0.53f) * 7f * ty;
            var rough = (Mathf.PerlinNoise(ty * 7.5f + seed, ty * 3f) - 0.5f) * 1.4f * Mathf.SmoothStep(0.15f, 1f, ty);
            return recess - pocket + rough;
        }

        Vector2 StrataUv(float z, float y)
        {
            var v = (y + z * 0.16f) / CliffUvSpan;
            v += (Mathf.PerlinNoise(z * 0.018f, y * 0.05f + seed) - 0.5f) * 0.04f;
            var u = (z - zMin) / (zMax - zMin);
            return new Vector2(u * 2.5f, v * 5.5f);
        }

        int F(int zi, int yi) => zi * yRes + yi;
        int B(int zi, int yi) => grid + zi * yRes + yi;

        for (var zi = 0; zi < zRes; zi++)
        {
            var tz = zi / (float)(zRes - 1);
            var z = Mathf.Lerp(zMin, zMax, tz);
            var crest = Crest(z);
            for (var yi = 0; yi < yRes; yi++)
            {
                var ty = yi / (float)(yRes - 1);
                var y = Mathf.Lerp(-0.34f, crest, ty);
                if (yi >= yRes - 5)
                    y += (Mathf.PerlinNoise(z * 0.22f, seed + yi * 0.3f) - 0.5f) * 7f;
                var farT = Mathf.InverseLerp(CanyonZStart + CanyonLength - 75f, CanyonZStart + CanyonLength + 15f, z);
                var farPull = Mathf.SmoothStep(0f, 1f, farT) * 18f;
                var xf = side * (FlightHalfWidth + SetbackAt(ty) - farPull);
                verts.Add(new Vector3(xf, y, z));
                uvs.Add(StrataUv(z, y));
                verts.Add(new Vector3(xf + side * CliffThickness, y, z));
                uvs.Add(StrataUv(z, y));
            }
        }

        for (var zi = 0; zi < zRes - 1; zi++)
        {
            for (var yi = 0; yi < yRes - 1; yi++)
            {
                var fa = F(zi, yi);
                var fb = F(zi + 1, yi);
                var fc = F(zi, yi + 1);
                var fd = F(zi + 1, yi + 1);
                if (isLeft)
                {
                    tris.Add(fa); tris.Add(fc); tris.Add(fb);
                    tris.Add(fb); tris.Add(fc); tris.Add(fd);
                }
                else
                {
                    tris.Add(fa); tris.Add(fb); tris.Add(fc);
                    tris.Add(fb); tris.Add(fd); tris.Add(fc);
                }

                var ba = B(zi, yi);
                var bb = B(zi + 1, yi);
                var bc = B(zi, yi + 1);
                var bd = B(zi + 1, yi + 1);
                if (isLeft)
                {
                    tris.Add(ba); tris.Add(bb); tris.Add(bc);
                    tris.Add(bb); tris.Add(bd); tris.Add(bc);
                }
                else
                {
                    tris.Add(ba); tris.Add(bc); tris.Add(bb);
                    tris.Add(bb); tris.Add(bc); tris.Add(bd);
                }
            }
        }

        void SideEnd(int zi)
        {
            for (var yi = 0; yi < yRes - 1; yi++)
            {
                var fa = F(zi, yi);
                var fc = F(zi, yi + 1);
                var ba = B(zi, yi);
                var bc = B(zi, yi + 1);
                tris.Add(fa); tris.Add(ba); tris.Add(fc);
                tris.Add(ba); tris.Add(bc); tris.Add(fc);
            }
        }

        SideEnd(0);
        SideEnd(zRes - 1);

        for (var zi = 0; zi < zRes - 1; zi++)
        {
            var fa = F(zi, yRes - 1);
            var fb = F(zi + 1, yRes - 1);
            var ba = B(zi, yRes - 1);
            var bb = B(zi + 1, yRes - 1);
            tris.Add(fa); tris.Add(fb); tris.Add(ba);
            tris.Add(fb); tris.Add(bb); tris.Add(ba);
        }

        var mesh = new Mesh { name = isLeft ? "CliffSlabLeft" : "CliffSlabRight" };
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