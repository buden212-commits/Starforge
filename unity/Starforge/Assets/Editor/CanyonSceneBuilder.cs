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
    const float CliffInnerSetback = 6.2f;
    const float CorridorClearance = 4.2f;
    const float StrataLayerSpacing = 10.5f;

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
        if (cliffLeft == null || cliffRight == null || meshes < 22 || !fog)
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
        existing.SetColor("_BaseColor", new Color(0.92f, 0.88f, 0.84f));
        existing.SetFloat("_Smoothness", 0.12f);
        existing.SetFloat("_Metallic", 0.02f);
        EditorUtility.SetDirty(existing);
    }

    static Texture2D BuildStrataTexture()
    {
        const int size = 256;
        var dark = new Color(0.24f, 0.2f, 0.18f);
        var mid = new Color(0.5f, 0.34f, 0.24f);
        var light = new Color(0.72f, 0.54f, 0.38f);
        var rust = new Color(0.62f, 0.33f, 0.22f);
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
                var n0 = Mathf.PerlinNoise(u * 5.2f, v * 4.8f);
                var n1 = Mathf.PerlinNoise(u * 11f + 3.7f, v * 10f + 1.3f) * 0.45f;
                var n2 = Mathf.PerlinNoise(u * 23f, v * 21f) * 0.22f;
                var n = n0 + n1 + n2;
                var c = Color.Lerp(dark, mid, Mathf.SmoothStep(0.18f, 0.52f, n));
                c = Color.Lerp(c, light, Mathf.SmoothStep(0.45f, 0.78f, n) * 0.65f);
                c = Color.Lerp(c, rust, Mathf.PerlinNoise(u * 7f + 9f, v * 6f) * 0.28f);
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
        var rng = new System.Random((int)(seed * 8191f));
        var index = 0;
        var z = CanyonZStart - 8f;
        while (z < CanyonZStart + CanyonLength + 28f)
        {
            var zLen = 26f + (float)rng.NextDouble() * 34f;
            var centerZ = z + zLen * 0.5f;
            var height = 26f + (float)rng.NextDouble() * 44f;
            var outer = 20f + (float)rng.NextDouble() * 28f;
            var chunkSeed = seed + index * 23.7f + (float)rng.NextDouble() * 50f;
            var chunk = new GameObject($"CliffMass_{index:D2}");
            chunk.transform.SetParent(wallRoot.transform, false);
            var mesh = CreateIrregularRockMassMesh(isLeft, chunkSeed, centerZ, zLen, height, outer);
            AddMeshObject(chunk, mesh, StrataMaterials());
            index++;
            z += zLen * (0.74f + (float)rng.NextDouble() * 0.32f);
        }

        for (var s = 0; s < 3; s++)
        {
            var spireZ = CanyonZStart + 40f + (float)rng.NextDouble() * (CanyonLength - 60f);
            var spire = new GameObject($"CliffSpire_{s:D2}");
            spire.transform.SetParent(wallRoot.transform, false);
            var spireH = CliffHeight + 4f + (float)rng.NextDouble() * 22f;
            AddMeshObject(spire,
                CreateIrregularRockMassMesh(isLeft, seed + 500f + s * 91f, spireZ, 34f + (float)rng.NextDouble() * 24f,
                    spireH, 30f + (float)rng.NextDouble() * 18f),
                StrataMaterials());
        }

    }

    static int StrataBandForPosition(Vector3 p, float seed)
    {
        var warp = (Mathf.PerlinNoise(p.x * 0.06f + seed, p.y * 0.04f) - 0.5f) * 8f;
        warp += (Mathf.PerlinNoise(p.z * 0.05f, p.y * 0.07f + seed) - 0.5f) * 5f;
        var layer = Mathf.FloorToInt((p.y + warp) / StrataLayerSpacing);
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

    static void RoughenRockSurface(List<Vector3> verts, float side, float seed)
    {
        var bound = FlightHalfWidth + CliffInnerSetback + 1.5f;
        for (var i = 0; i < verts.Count; i++)
        {
            var v = verts[i];
            var towardCorridor = side < 0f ? v.x > -bound : v.x < bound;
            var n0 = Mathf.PerlinNoise(v.x * 0.11f + seed, v.y * 0.09f);
            var n1 = Mathf.PerlinNoise(v.z * 0.13f + seed, v.y * 0.12f) * 0.55f;
            var amp = towardCorridor ? 0.65f : 2.4f;
            var push = (n0 + n1 - 0.55f) * amp;
            if (side < 0f)
                v.x -= Mathf.Max(0f, push);
            else
                v.x += Mathf.Max(0f, push);
            v.y += (Mathf.PerlinNoise(seed + v.z * 0.08f, v.x * 0.05f) - 0.5f) * (towardCorridor ? 0.35f : 1.2f);
            verts[i] = v;
        }
    }

    static void EnforceCorridorClearance(List<Vector3> verts, float side)
    {
        for (var i = 0; i < verts.Count; i++)
        {
            var v = verts[i];
            var low = v.y < 22f;
            var bound = FlightHalfWidth + CorridorClearance + (low ? 1.8f : 0f);
            if (side < 0f)
                v.x = Mathf.Min(v.x, -bound);
            else
                v.x = Mathf.Max(v.x, bound);
            verts[i] = v;
        }
    }

    static void EnforceCorridorClearanceOnTriangles(List<Vector3> verts, List<int> tris, float side)
    {
        for (var pass = 0; pass < 4; pass++)
        {
            EnforceCorridorClearance(verts, side);
            for (var t = 0; t < tris.Count; t += 3)
            {
                var ia = tris[t];
                var ib = tris[t + 1];
                var ic = tris[t + 2];
                var a = verts[ia];
                var b = verts[ib];
                var c = verts[ic];
                var bound = FlightHalfWidth + CorridorClearance;
                var lowY = Mathf.Min(a.y, Mathf.Min(b.y, c.y)) < 24f;
                if (lowY)
                    bound += 2.2f;
                if (side < 0f)
                {
                    if (a.x > -bound || b.x > -bound || c.x > -bound)
                    {
                        a.x = Mathf.Min(a.x, -bound);
                        b.x = Mathf.Min(b.x, -bound);
                        c.x = Mathf.Min(c.x, -bound);
                    }
                }
                else
                {
                    if (a.x < bound || b.x < bound || c.x < bound)
                    {
                        a.x = Mathf.Max(a.x, bound);
                        b.x = Mathf.Max(b.x, bound);
                        c.x = Mathf.Max(c.x, bound);
                    }
                }

                verts[ia] = a;
                verts[ib] = b;
                verts[ic] = c;
            }
        }
    }

    static Vector2 RockFaceUv(Vector3 world, float seed)
    {
        var px = world.x * 0.055f + seed * 0.013f;
        var py = world.y * 0.052f;
        var pz = world.z * 0.049f;
        var nx = Mathf.PerlinNoise(py, pz);
        var ny = Mathf.PerlinNoise(px, pz);
        var nz = Mathf.PerlinNoise(px, py);
        return new Vector2(px + nx * 0.4f + nz * 0.2f, pz + ny * 0.4f + nz * 0.2f);
    }

    struct RockFaceGrid
    {
        public List<Vector3> Verts;
        public List<Vector2> Uvs;
        public List<int> Tris;
        public int ZRes;
        public int YRes;
    }

    static Mesh CreateIrregularRockMassMesh(bool isLeft, float seed, float centerZ, float zLen, float height,
        float outerSetback, float minHeightAboveFloor = 0f)
    {
        const int yRes = 24;
        const int zRes = 10;
        var side = isLeft ? -1f : 1f;
        var halfZ = zLen * 0.5f;
        var baseY = -0.38f;

        float ProfileDepth(float ty)
        {
            var stepped = Mathf.Floor(ty * 8f) / 8f;
            var depthT = Mathf.Lerp(stepped, ty, 0.35f);
            depthT = Mathf.Pow(depthT, 0.42f);
            var mass = Mathf.Lerp(0f, outerSetback - CliffInnerSetback, depthT);
            var detailGate = Mathf.SmoothStep(0.3f, 1f, ty);
            mass += (Mathf.PerlinNoise(seed * 0.19f, ty * 3.6f) - 0.5f) * 7f * detailGate;
            return CliffInnerSetback + Mathf.Max(3f, mass);
        }

        float ProfileY(float ty)
        {
            var floorLift = Mathf.Clamp01(minHeightAboveFloor / Mathf.Max(height, 1f));
            var tAdj = Mathf.Lerp(floorLift * 0.35f, 1f, ty);
            var y = baseY + minHeightAboveFloor + (height - minHeightAboveFloor) * Mathf.Pow(tAdj, 0.9f);
            y += (Mathf.PerlinNoise(seed, ty * 3.3f) - 0.5f) * height * 0.12f * Mathf.SmoothStep(0.25f, 1f, ty);
            return y;
        }

        RockFaceGrid BuildFace(bool isFront)
        {
            var grid = new RockFaceGrid
            {
                Verts = new List<Vector3>(zRes * yRes),
                Uvs = new List<Vector2>(zRes * yRes),
                Tris = new List<int>(),
                ZRes = zRes,
                YRes = yRes
            };
            for (var zi = 0; zi < zRes; zi++)
            {
                var tz = zi / (float)(zRes - 1);
                var z = centerZ + Mathf.Lerp(-halfZ, halfZ, tz);
                if (!isFront)
                    z += (Mathf.PerlinNoise(z * 0.055f + seed, 1.7f) - 0.5f) * 4f;
                for (var yi = 0; yi < yRes; yi++)
                {
                    var ty = yi / (float)(yRes - 1);
                    var y = ProfileY(ty);
                    if (ty > 0.8f)
                    {
                        var st = (ty - 0.8f) / 0.2f;
                        y += (Mathf.PerlinNoise(z * 0.08f + seed, ty * 4f) - 0.5f) * height * 0.2f * st;
                    }

                    var depth = ProfileDepth(ty);
                    if (!isFront)
                    {
                        depth += 7f + Mathf.PerlinNoise(seed + zi * 0.4f, ty * 4f) * 8f;
                        depth += (Mathf.PerlinNoise(z * 0.03f, ty * 2f) - 0.5f) * 6f;
                    }

                    var x = side * (FlightHalfWidth + depth);
                    var p = new Vector3(x, y, z);
                    grid.Verts.Add(p);
                    grid.Uvs.Add(RockFaceUv(p, seed));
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
                    var frontWinding = isLeft ^ isFront;
                    if (frontWinding)
                    {
                        grid.Tris.Add(a); grid.Tris.Add(c); grid.Tris.Add(b);
                        grid.Tris.Add(b); grid.Tris.Add(c); grid.Tris.Add(d);
                    }
                    else
                    {
                        grid.Tris.Add(a); grid.Tris.Add(b); grid.Tris.Add(c);
                        grid.Tris.Add(b); grid.Tris.Add(d); grid.Tris.Add(c);
                    }
                }
            }

            return grid;
        }

        var front = BuildFace(isFront: true);
        var back = BuildFace(isFront: false);
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();
        var fOff = 0;
        verts.AddRange(front.Verts);
        uvs.AddRange(front.Uvs);
        tris.AddRange(front.Tris);
        var bOff = verts.Count;
        verts.AddRange(back.Verts);
        uvs.AddRange(back.Uvs);
        foreach (var t in back.Tris)
            tris.Add(t + bOff);

        int F(int zi, int yi) => fOff + zi * yRes + yi;
        int B(int zi, int yi) => bOff + zi * yRes + yi;

        void AddQuad(int a, int b, int c, int d, bool flip)
        {
            if (flip)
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

        for (var yi = 0; yi < yRes - 1; yi++)
        {
            AddQuad(F(0, yi), F(0, yi + 1), B(0, yi), B(0, yi + 1), side < 0);
            AddQuad(F(zRes - 1, yi + 1), F(zRes - 1, yi), B(zRes - 1, yi + 1), B(zRes - 1, yi), side < 0);
        }

        for (var zi = 0; zi < zRes - 1; zi++)
        {
            AddQuad(F(zi, 0), B(zi, 0), F(zi + 1, 0), B(zi + 1, 0), true);
            AddQuad(F(zi + 1, yRes - 1), B(zi + 1, yRes - 1), F(zi, yRes - 1), B(zi, yRes - 1), true);
        }

        RoughenRockSurface(verts, side, seed);
        EnforceCorridorClearanceOnTriangles(verts, tris, side);

        var mesh = new Mesh { name = "IrregularRockMass" };
        mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        ApplyStrataSubmeshes(mesh, verts, tris, seed);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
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