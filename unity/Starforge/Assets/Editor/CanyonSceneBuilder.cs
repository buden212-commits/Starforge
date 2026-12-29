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
    const float CliffInnerSetback = 3f;
    const float SheerWallThickness = 10f;
    const float CorridorClearance = 1.15f;
    const float LaneHalfWidth = 8.5f;
    const float LaneFaceX = LaneHalfWidth + 0.03f;
    const float SheerCliffHeight = 46f;
    const float StrataLayerSpacing = 5.2f;
    const float CliffBackDepth = 42f;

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
        CreateLitMaterial("Mat_Floor", new Color(0.28f, 0.25f, 0.22f));
        CreateLitMaterial("Mat_RockDark", new Color(0.2f, 0.17f, 0.15f));
        CreateLitMaterial("Mat_RockMid", new Color(0.48f, 0.32f, 0.22f));
        CreateLitMaterial("Mat_RockLight", new Color(0.7f, 0.5f, 0.34f));
        CreateLitMaterial("Mat_RockRust", new Color(0.58f, 0.28f, 0.18f));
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
        existing.SetFloat("_Metallic", 0.01f);
        EditorUtility.SetDirty(existing);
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

    static Material[] StrataMaterials() => new[]
    {
        GetMat("Mat_RockDark"), GetMat("Mat_RockMid"), GetMat("Mat_RockLight"),
        GetMat("Mat_RockRust"), GetMat("Mat_RockMid")
    };

    static Material PickRockMaterial(int index, float seed)
    {
        var mats = StrataMaterials();
        var i = Mathf.Abs((int)(seed * 13.7f + index * 5)) % mats.Length;
        return mats[i];
    }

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
        return LaneFaceX + outwardOnly;
    }

    static float CrestHeight(float z, float seed)
    {
        return CliffHeight + 4f
            + Mathf.PerlinNoise(z * 0.009f + seed, seed) * 28f
            + Mathf.PerlinNoise(z * 0.021f, seed + 4f) * 14f;
    }

    static float CorridorWallRadius(float y) => FlightHalfWidth + CorridorClearance;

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
        const int zRes = 128;
        var side = isLeft ? -1f : 1f;
        var zMin = CanyonZStart - 12f;
        var zMax = CanyonZStart + CanyonLength + 36f;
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

                var mag = OutwardMagnitude(y, z, seed);
                var p = new Vector3(side * mag, y, z);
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

        var backOff = verts.Count;
        for (var zi = 0; zi < zRes; zi++)
        {
            var tz = zi / (float)(zRes - 1);
            var z = Mathf.Lerp(zMin, zMax, tz);
            for (var yi = 0; yi < yRes; yi++)
            {
                var front = verts[Idx(zi, yi)];
                var wobble = Mathf.PerlinNoise(z * 0.02f + seed, front.y * 0.03f) * 8f;
                var xb = side * (Mathf.Abs(front.x) + CliffBackDepth * 0.55f + wobble);
                var pb = new Vector3(xb, front.y, z);
                verts.Add(pb);
                uvs.Add(RockFaceUv(pb, seed + 17f));
            }
        }

        int B(int zi, int yi) => backOff + Idx(zi, yi);

        for (var zi = 0; zi < zRes - 1; zi++)
        {
            for (var yi = 0; yi < yRes - 1; yi++)
            {
                var a = B(zi, yi);
                var b = B(zi + 1, yi);
                var c = B(zi, yi + 1);
                var d = B(zi + 1, yi + 1);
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

        for (var yi = 0; yi < yRes - 1; yi++)
        {
            var a = Idx(0, yi);
            var b = Idx(0, yi + 1);
            var c = B(0, yi);
            var d = B(0, yi + 1);
            tris.Add(a); tris.Add(c); tris.Add(b);
            tris.Add(b); tris.Add(c); tris.Add(d);
            a = Idx(zRes - 1, yi);
            b = Idx(zRes - 1, yi + 1);
            c = B(zRes - 1, yi);
            d = B(zRes - 1, yi + 1);
            tris.Add(a); tris.Add(b); tris.Add(c);
            tris.Add(b); tris.Add(d); tris.Add(c);
        }

        ClampVerticesOutwardOnly(verts, side, zMin, zMax, isLeft ? 11f : 73f);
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

    static int StrataBandForPosition(Vector3 p, float seed)
    {
        var along = p.y * 0.58f + p.z * 0.16f + Mathf.Abs(p.x) * 0.04f;
        var warp = (Mathf.PerlinNoise(p.z * 0.07f + seed, p.y * 0.05f) - 0.5f) * 9f;
        warp += (Mathf.PerlinNoise(p.x * 0.04f, p.z * 0.06f + seed) - 0.5f) * 5f;
        var layer = Mathf.FloorToInt((along + warp) / StrataLayerSpacing);
        var band = layer % StrataBandCount;
        if (band < 0)
            band += StrataBandCount;
        return band;
    }

    static void ApplyStrataSubmeshes(Mesh mesh, List<Vector3> verts, List<int> tris, float seed)
    {
        var buckets = new List<int>[StrataBandCount];
        for (var i = 0; i < StrataBandCount; i++)
            buckets[i] = new List<int>(tris.Count / StrataBandCount);
        for (var t = 0; t < tris.Count; t += 3)
        {
            var a = tris[t];
            var b = tris[t + 1];
            var c = tris[t + 2];
            var center = (verts[a] + verts[b] + verts[c]) / 3f;
            var band = StrataBandForPosition(center, seed);
            buckets[band].Add(a);
            buckets[band].Add(b);
            buckets[band].Add(c);
        }

        mesh.subMeshCount = StrataBandCount;
        for (var i = 0; i < StrataBandCount; i++)
            mesh.SetTriangles(buckets[i], i);
    }

    static void ClampVerticesOutwardOnly(List<Vector3> verts, float side, float zMin, float zMax, float seed)
    {
        for (var i = 0; i < verts.Count; i++)
        {
            var v = verts[i];
            var minMag = InnerWallMagnitude(v.z, seed) - 0.02f;
            var mag = Mathf.Abs(v.x);
            if (mag < minMag)
                mag = minMag;
            v.x = side * mag;
            verts[i] = v;
        }
    }

    static Vector2 RockFaceUv(Vector3 world, float seed)
    {
        var u = world.z * 0.07f + (Mathf.PerlinNoise(world.y * 0.07f + seed, world.z * 0.035f) - 0.5f) * 1.8f;
        var v = world.y * 0.11f + (Mathf.PerlinNoise(world.z * 0.05f, world.y * 0.06f + seed) - 0.5f) * 2.4f;
        return new Vector2(u + seed * 0.005f, v);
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
                var x = Mathf.Lerp(-LaneFaceX, LaneFaceX, tx);
                var z = Mathf.Lerp(CanyonZStart, CanyonZStart + CanyonLength, tz);
                var y = -0.42f + (Mathf.PerlinNoise(z * 0.028f, 0.6f) - 0.5f) * 0.22f;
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
        RenderSettings.fogColor = new Color(0.48f, 0.44f, 0.54f);
        RenderSettings.fogStartDistance = 52f;
        RenderSettings.fogEndDistance = 268f;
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

        camGo.transform.position = new Vector3(0f, 24f, -26f);
        camGo.transform.rotation = Quaternion.Euler(42f, 0f, 0f);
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