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

    const float CliffHeight = 58f;
    const float LaneFace = CanyonPath.FloorHalfWidth + 0.03f;
    const float SheerCliffHeight = 46f;
    const float CrestCapDepth = 26f;
    const float FloorUnderCliff = 14f;
    const float FloorTextureMeters = 64f;

    public const float FogStart = 70f;
    public const float FogEnd = 300f;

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

        var width = MeasureFloorWidth(cliffLeft, cliffRight);
        Debug.Log($"CanyonSceneBuilder.Verify: floor width between cliffs min={width.x:F1} m, max={width.y:F1} m");
        EditorApplication.Exit(width.x >= 65f && width.y <= 75f ? 0 : 1);
    }

    /// <summary>
    /// Narrowest and widest floor along the flight range, from the built cliff vertices at flying height.
    /// </summary>
    static Vector2 MeasureFloorWidth(GameObject cliffLeft, GameObject cliffRight)
    {
        var min = float.MaxValue;
        var max = 0f;
        for (var z = CanyonPath.FlightMinZ; z <= CanyonPath.FlightMaxZ; z += 4f)
        {
            var width = NearestRock(cliffLeft, z) + NearestRock(cliffRight, z);
            min = Mathf.Min(min, width);
            max = Mathf.Max(max, width);
        }

        return new Vector2(min, max);
    }

    static float NearestRock(GameObject wall, float z)
    {
        var center = new Vector2(CanyonPath.CenterX(z), z);
        var nearest = float.MaxValue;
        foreach (var filter in wall.GetComponentsInChildren<MeshFilter>())
        {
            foreach (var v in filter.sharedMesh.vertices)
            {
                if (v.y < 24f)
                    nearest = Mathf.Min(nearest, Vector2.Distance(center, new Vector2(v.x, v.z)));
            }
        }

        return nearest;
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
        CreateLitMaterial("Mat_Floor", new Color(0.88f, 0.84f, 0.82f));
        CreateLitMaterial("Mat_RockDark", new Color(0.2f, 0.17f, 0.15f));
        CreateLitMaterial("Mat_RockMid", new Color(0.48f, 0.32f, 0.22f));
        CreateLitMaterial("Mat_RockLight", new Color(0.7f, 0.5f, 0.34f));
        CreateLitMaterial("Mat_RockRust", new Color(0.58f, 0.28f, 0.18f));
        CreateLitMaterial("Mat_RockInterior", new Color(0.2f, 0.17f, 0.15f));
        CreateLitMaterial("Mat_Accent", new Color(0.14f, 0.2f, 0.32f));
        EnsureCliffFaceMaterial();
        EnsureFloorTexture();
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
        existing.SetFloat("_Metallic", 0.01f);
        EditorUtility.SetDirty(existing);
    }

    static void EnsureFloorTexture()
    {
        const int size = 512;
        const string texPath = "Assets/Materials/Canyon/Tex_CanyonFloor.png";
        var shade = new Color(0.62f, 0.46f, 0.34f);
        var sand = new Color(0.80f, 0.61f, 0.45f);
        var tex = new Texture2D(size, size, TextureFormat.RGB24, true);
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var u = x / (float)size;
                var v = y / (float)size;
                var n = TiledNoise(u, v, 5f) * 0.3f + TiledNoise(u, v, 21f) * 0.35f + TiledNoise(u, v, 70f) * 0.35f;
                var c = Color.Lerp(shade, sand, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.32f, 0.66f, n)));
                var gravel = Mathf.InverseLerp(0.62f, 0.78f, TiledNoise(u, v, 90f));
                tex.SetPixel(x, y, Color.Lerp(c, shade * 0.7f, gravel * 0.6f));
            }
        }

        File.WriteAllBytes(Path.Combine(Application.dataPath, "Materials/Canyon/Tex_CanyonFloor.png"), tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(texPath);

        var floor = GetMat("Mat_Floor");
        floor.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
        EditorUtility.SetDirty(floor);
    }

    static float TiledNoise(float u, float v, float frequency)
    {
        float Sample(float a, float b) => Mathf.PerlinNoise(a * frequency + 50f, b * frequency + 50f);
        var bottom = Mathf.Lerp(Sample(u, v), Sample(u - 1f, v), u);
        var top = Mathf.Lerp(Sample(u, v - 1f), Sample(u - 1f, v - 1f), u);
        return Mathf.Lerp(bottom, top, v);
    }

    static Texture2D BuildStrataTexture()
    {
        const int size = 512;
        var dark = new Color(0.22f, 0.18f, 0.16f);
        var mid = new Color(0.52f, 0.36f, 0.26f);
        var light = new Color(0.78f, 0.58f, 0.4f);
        var rust = new Color(0.66f, 0.34f, 0.22f);
        var tex = new Texture2D(size, size, TextureFormat.RGB24, true)
        {
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Bilinear
        };
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var u = x / (float)size;
                var v = y / (float)size;
                var warp = Mathf.PerlinNoise(u * 3f, v * 6f) * 4f;
                var strata = Mathf.PerlinNoise(u * 2.2f, v * 32f + warp);
                var n0 = Mathf.PerlinNoise(u * 5f, v * 5f);
                var n1 = Mathf.PerlinNoise(u * 13f + 2.1f, v * 11f + 1.4f) * 0.55f;
                var n2 = Mathf.PerlinNoise(u * 26f, v * 22f) * 0.28f;
                var n = n0 + n1 + n2;
                var band = Mathf.SmoothStep(0.18f, 0.82f, strata);
                var c = Color.Lerp(dark, mid, band);
                c = Color.Lerp(c, light, Mathf.SmoothStep(0.35f, 0.9f, n + band * 0.35f));
                c = Color.Lerp(c, rust, Mathf.PerlinNoise(u * 8f, v * 7f) * 0.28f);
                tex.SetPixel(x, y, c);
            }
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
        mat.SetFloat("_Smoothness", 0.06f);
        mat.SetFloat("_Metallic", 0.03f);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    static Material GetMat(string name) =>
        AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/{name}.mat");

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
        var cliff = new GameObject("Cliff_Surface");
        cliff.transform.SetParent(wallRoot.transform, false);
        AddMeshObject(cliff, CreateContinuousCliffMesh(isLeft, seed), GetMat("Mat_CliffFace"));
    }

    static float InnerWallMagnitude(float z, float seed)
    {
        var outwardOnly = Mathf.PerlinNoise(z * 0.055f + seed, 2.1f) * 0.12f;
        return LaneFace + outwardOnly;
    }

    static float CrestHeight(float z, float seed)
    {
        return CliffHeight + 4f
            + Mathf.PerlinNoise(z * 0.009f + seed, seed) * 28f
            + Mathf.PerlinNoise(z * 0.021f, seed + 4f) * 14f;
    }

    /// <summary>World X of a point on a cliff, given its distance from the lane center line.</summary>
    static float CliffX(float side, float magnitude, float z)
    {
        var relief = magnitude - LaneFace;
        return CanyonPath.CenterX(z) + side * (CanyonPath.AcrossToX(LaneFace, z) + relief);
    }

    /// <summary>Outward relief on top of a sheer wall plane (no slope toward the lane).</summary>
    static float OutwardRelief(float y, float z, float yNorm, float seed)
    {
        var n0 = Mathf.PerlinNoise(z * 0.016f + seed, y * 0.022f);
        var n1 = Mathf.PerlinNoise(z * 0.042f, y * 0.068f + seed) * 0.6f;
        var n2 = Mathf.PerlinNoise(z * 0.11f + seed * 0.17f, y * 0.14f) * 0.35f;
        var ridge = Mathf.Pow(Mathf.Clamp01(n0 + n1 + n2 - 0.36f), 1.55f);
        var crag = Mathf.PerlinNoise(z * 0.19f + seed, y * 0.31f);
        crag = Mathf.Pow(Mathf.Clamp01(crag - 0.5f), 2f) * 14f;
        var midBoost = y > 1.5f && y < 48f ? 1.55f : 1.1f;
        var relief = (ridge * (14f + yNorm * 28f) + crag) * midBoost;
        relief += MidCliffColumnRelief(y, z, seed);
        return relief;
    }

    static float MidCliffColumnRelief(float y, float z, float seed)
    {
        if (y < 1.5f || y > 52f)
            return 0f;
        var column = Mathf.PerlinNoise(z * 0.048f + seed * 0.41f, 2.7f);
        column = Mathf.Pow(Mathf.Clamp01(column - 0.44f), 1.85f);
        var vertical = Mathf.PerlinNoise(z * 0.09f + seed, y * 0.13f);
        vertical = Mathf.Pow(Mathf.Clamp01(vertical - 0.35f), 1.4f);
        return column * vertical * 18f;
    }

    static float PlanBulge(float z, float seed)
    {
        var w0 = Mathf.PerlinNoise(z * 0.017f + seed, 0.9f);
        var w1 = Mathf.PerlinNoise(z * 0.048f, seed + 1.7f) * 0.6f;
        return Mathf.Max(0f, w0 + w1 - 0.44f) * 5.5f;
    }

    static float FacetRelief(float y, float z, float seed)
    {
        var f0 = Mathf.PerlinNoise(z * 0.071f + seed, y * 0.095f);
        var f1 = Mathf.PerlinNoise(z * 0.17f, y * 0.21f + seed * 0.31f) * 0.62f;
        var f2 = Mathf.PerlinNoise(z * 0.31f + seed, y * 0.38f) * 0.34f;
        var crag = Mathf.Pow(Mathf.Clamp01(f0 + f1 + f2 - 0.38f), 1.15f);
        var yLift = Mathf.Clamp01((y + 0.5f) / CliffHeight);
        var scale = Mathf.Lerp(2.6f, 16f, Mathf.Pow(yLift, 0.55f));
        return 0.32f + crag * scale;
    }

    static float OutwardMagnitude(float y, float z, float seed)
    {
        var yNorm = Mathf.Clamp01(Mathf.Max(y, 0f) / CliffHeight);
        var inner = InnerWallMagnitude(z, seed);
        var facets = FacetRelief(y, z, seed);
        var sheerBlend = Mathf.Pow(Mathf.Clamp01(y / SheerCliffHeight), 2.2f);
        var skyline = Mathf.Max(0f, Mathf.PerlinNoise(z * 0.024f + seed, 9f) - 0.46f) * (10f + 18f * yNorm);
        var bulk = (OutwardRelief(y, z, yNorm, seed) + PlanBulge(z, seed) * 0.45f) * sheerBlend;
        return inner + facets + skyline * sheerBlend + bulk;
    }

    static Mesh CreateContinuousCliffMesh(bool isLeft, float seed)
    {
        const int yRes = 88;
        const int zRes = 182;
        var side = isLeft ? -1f : 1f;
        const float zMin = CanyonPath.StartZ;
        const float zMax = CanyonPath.EndZ;
        var verts = new List<Vector3>(yRes * zRes * 2);
        var uvs = new List<Vector2>(yRes * zRes * 2);
        var tris = new List<int>();

        int Idx(int zi, int yi) => zi * yRes + yi;

        for (var zi = 0; zi < zRes; zi++)
        {
            var tz = zi / (float)(zRes - 1);
            var z = Mathf.Lerp(zMin, zMax, tz);
            var crest = CrestHeight(z, seed);
            for (var yi = 0; yi < yRes; yi++)
            {
                var ty = yi / (float)(yRes - 1);
                var y = Mathf.Lerp(-0.74f, crest, ty);
                if (ty > 0.76f)
                {
                    var st = (ty - 0.76f) / 0.24f;
                    y += Mathf.Max(0f, Mathf.PerlinNoise(z * 0.082f + seed, yi * 0.29f) - 0.42f) * 16f * st;
                    y += (Mathf.PerlinNoise(seed + zi * 0.17f, ty * 5.2f) - 0.52f) * 9f * st;
                }

                var mag = Mathf.Max(OutwardMagnitude(y, z, seed), InnerWallMagnitude(z, seed));
                var p = new Vector3(CliffX(side, mag, z), y, z);
                verts.Add(p);
                uvs.Add(RockFaceUv(p, seed + (isLeft ? 0.85f : 0.15f)));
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

        // Closes the crest outward so the rock reads as solid mass from above.
        var capOffset = verts.Count;
        for (var zi = 0; zi < zRes; zi++)
        {
            var rim = verts[Idx(zi, yRes - 1)];
            var depth = CrestCapDepth + Mathf.PerlinNoise(rim.z * 0.02f + seed, 4.3f) * 8f;
            var p = new Vector3(rim.x + side * depth, rim.y - 3f, rim.z);
            verts.Add(p);
            uvs.Add(RockFaceUv(p, seed + 17f));
        }

        for (var zi = 0; zi < zRes - 1; zi++)
        {
            var a = Idx(zi, yRes - 1);
            var b = Idx(zi + 1, yRes - 1);
            var c = capOffset + zi;
            var d = capOffset + zi + 1;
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

        var mesh = ToFlatShadedMesh(verts, uvs, tris);
        mesh.RecalculateBounds();
        mesh.name = isLeft ? "CliffContinuousLeft" : "CliffContinuousRight";
        return mesh;
    }

    static Mesh ToFlatShadedMesh(List<Vector3> verts, List<Vector2> uvs, List<int> tris)
    {
        var outVerts = new List<Vector3>(tris.Count);
        var outUvs = new List<Vector2>(tris.Count);
        var outTris = new List<int>(tris.Count);
        for (var t = 0; t < tris.Count; t += 3)
        {
            var i0 = tris[t];
            var i1 = tris[t + 1];
            var i2 = tris[t + 2];
            var baseIdx = outVerts.Count;
            outVerts.Add(verts[i0]);
            outVerts.Add(verts[i1]);
            outVerts.Add(verts[i2]);
            outUvs.Add(uvs[i0]);
            outUvs.Add(uvs[i1]);
            outUvs.Add(uvs[i2]);
            outTris.Add(baseIdx);
            outTris.Add(baseIdx + 1);
            outTris.Add(baseIdx + 2);
        }

        var mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
        mesh.SetVertices(outVerts);
        mesh.SetUVs(0, outUvs);
        mesh.SetTriangles(outTris, 0);
        mesh.RecalculateNormals();
        return mesh;
    }

    static Vector2 RockFaceUv(Vector3 world, float seed)
    {
        var u = world.z * 0.07f + (Mathf.PerlinNoise(world.y * 0.07f + seed, world.z * 0.035f) - 0.5f) * 1.8f;
        var v = world.y * 0.11f + (Mathf.PerlinNoise(world.z * 0.05f, world.y * 0.06f + seed) - 0.5f) * 2.4f;
        return new Vector2(u + seed * 0.005f, v);
    }

    static float FloorHeight(float across, float z)
    {
        var y = -0.45f + (Mathf.PerlinNoise(z * 0.045f + 3f, across * 0.05f + 40f) - 0.5f) * 1.5f;
        y += (Mathf.PerlinNoise(z * 0.16f, across * 0.17f + 9f) - 0.5f) * 0.35f;

        // Scree climbs only outside the flyable floor, hiding the joint with the cliff base.
        var scree = Mathf.Max(0f, Mathf.Abs(across) - CanyonPath.FloorHalfWidth);
        return y + scree * (0.35f + Mathf.PerlinNoise(z * 0.09f, across * 0.1f + 21f) * 0.5f);
    }

    static Mesh CreateCorridorFloorMesh()
    {
        const int zSeg = 146;
        const int xSeg = 26;
        const float halfSpan = CanyonPath.FloorHalfWidth + FloorUnderCliff;
        var verts = new List<Vector3>(zSeg * xSeg);
        var uvs = new List<Vector2>(zSeg * xSeg);
        var tris = new List<int>();
        for (var zi = 0; zi < zSeg; zi++)
        {
            var z = Mathf.Lerp(CanyonPath.StartZ, CanyonPath.EndZ, zi / (float)(zSeg - 1));
            for (var xi = 0; xi < xSeg; xi++)
            {
                var across = Mathf.Lerp(-halfSpan, halfSpan, xi / (float)(xSeg - 1));
                var x = CanyonPath.CenterX(z) + CanyonPath.AcrossToX(across, z);
                verts.Add(new Vector3(x, FloorHeight(across, z), z));
                uvs.Add(new Vector2(x, z) / FloorTextureMeters);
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

        var mesh = ToFlatShadedMesh(verts, uvs, tris);
        mesh.RecalculateBounds();
        mesh.name = "CorridorFloor";
        return mesh;
    }

    static void AddMeshObject(GameObject go, Mesh mesh, Material mat)
    {
        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        // The cliffs are single-sided, so one-sided casters would let sun through from behind.
        mr.shadowCastingMode = ShadowCastingMode.TwoSided;
        mr.receiveShadows = true;
    }

    static void ConfigureEnvironment()
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.48f, 0.44f, 0.54f);
        RenderSettings.fogStartDistance = FogStart;
        RenderSettings.fogEndDistance = FogEnd;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.52f, 0.54f, 0.66f);
        RenderSettings.ambientEquatorColor = new Color(0.4f, 0.36f, 0.38f);
        RenderSettings.ambientGroundColor = new Color(0.26f, 0.22f, 0.2f);

        var sun = Object.FindAnyObjectByType<Light>();
        if (sun != null && sun.type == LightType.Directional)
        {
            sun.color = new Color(1f, 0.95f, 0.88f);
            sun.intensity = 1.95f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.38f;
            sun.transform.rotation = Quaternion.Euler(38f, -6f, 0f);
            RenderSettings.sun = sun;
        }

        EnsureCanyonFillLights();
    }

    static void EnsureCanyonFillLights()
    {
        EnsureDirectionalFill("CanyonFillLight", new Color(0.74f, 0.8f, 0.96f), 0.58f, Quaternion.Euler(12f, 168f, 0f));
        EnsureDirectionalFill("CanyonWallLight_Right", new Color(1f, 0.92f, 0.82f), 0.52f, Quaternion.Euler(22f, 34f, 0f));
        EnsureDirectionalFill("CanyonWallLight_Left", new Color(0.95f, 0.9f, 0.98f), 0.48f, Quaternion.Euler(18f, -38f, 0f));
    }

    static void EnsureDirectionalFill(string lightName, Color color, float intensity, Quaternion rotation)
    {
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
        light.color = color;
        light.intensity = intensity;
        light.shadows = LightShadows.None;
        go.transform.rotation = rotation;
    }

    static void ConfigurePreviewCamera()
    {
        var camGo = GameObject.FindGameObjectWithTag("MainCamera");
        if (camGo == null)
            return;

        camGo.transform.position = new Vector3(0f, 47f, 5f);
        camGo.transform.rotation = Quaternion.Euler(45f, 0f, 0f);
        var cam = camGo.GetComponent<Camera>();
        if (cam != null)
        {
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 500f;
            cam.fieldOfView = 62f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = RenderSettings.fogColor;
        }

        var urp = camGo.GetComponent<UniversalAdditionalCameraData>();
        if (urp != null)
            urp.renderPostProcessing = false;
    }
}