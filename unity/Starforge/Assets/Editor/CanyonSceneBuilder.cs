using System.Collections.Generic;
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

    const float CorridorHalfWidth = 17f;
    const float CanyonLength = 260f;
    const float CanyonZStart = 0f;

    public static void Build()
    {
        Directory.CreateDirectory(Path.Combine(Application.dataPath, "Materials/Canyon"));
        EnsureMaterials();

        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        ClearCanyonGeometry();

        var root = new GameObject("Canyon");
        BuildFloor(root.transform);
        BuildCliffWall(root.transform, isLeft: true);
        BuildCliffWall(root.transform, isLeft: false);
        BuildEndCliff(root.transform, atStart: true);
        BuildEndCliff(root.transform, atStart: false);
        ScatterWallDebris(root.transform);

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
        var cliffLeft = GameObject.Find("Cliff_Wall_Left");
        var cliffRight = GameObject.Find("Cliff_Wall_Right");
        var fog = RenderSettings.fog;
        Debug.Log($"CanyonSceneBuilder.Verify: meshes={meshes}, cliffs L/R={cliffLeft != null}/{cliffRight != null}, fog={fog}, fogDensity={RenderSettings.fogDensity}");
        if (cliffLeft == null || cliffRight == null || meshes < 12 || !fog)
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

    static Material[] RockStrataMaterials() => new[]
    {
        GetMat("Mat_RockDark"), GetMat("Mat_RockMid"), GetMat("Mat_RockLight"),
        GetMat("Mat_RockRust"), GetMat("Mat_Accent")
    };

    static void BuildFloor(Transform parent)
    {
        var floorMesh = CreateCorridorFloorMesh();
        var floor = new GameObject("Floor");
        floor.transform.SetParent(parent, false);
        floor.transform.localPosition = Vector3.zero;
        AddMeshObject(floor, floorMesh, GetMat("Mat_Floor"));

        var rng = new System.Random(4102);
        for (var i = 0; i < 10; i++)
        {
            var rubble = new GameObject($"FloorRubble_{i}");
            rubble.transform.SetParent(parent, false);
            var z = 12f + i * 22f + (float)rng.NextDouble() * 6f;
            var side = i % 2 == 0 ? -1f : 1f;
            var x = side * (10f + (float)rng.NextDouble() * 6f);
            rubble.transform.localPosition = new Vector3(x, -0.35f + (float)rng.NextDouble() * 0.2f, z);
            rubble.transform.localRotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 12f - 6f);
            rubble.transform.localScale = Vector3.one * (1.2f + (float)rng.NextDouble() * 2.5f);
            AddMeshObject(rubble, CreateRubbleMesh(rng), GetMat(i % 3 == 0 ? "Mat_RockDark" : "Mat_RockMid"));
        }
    }

    static void BuildCliffWall(Transform parent, bool isLeft)
    {
        var wallRoot = new GameObject(isLeft ? "Cliff_Wall_Left" : "Cliff_Wall_Right");
        wallRoot.transform.SetParent(parent, false);

        const int segmentCount = 10;
        var segLen = CanyonLength / segmentCount;
        var seed = isLeft ? 17 : 91;

        for (var s = 0; s < segmentCount; s++)
        {
            var z0 = CanyonZStart + s * segLen;
            var z1 = z0 + segLen + 0.5f;
            var segment = new GameObject($"CliffSegment_{s:00}");
            segment.transform.SetParent(wallRoot.transform, false);
            var mesh = CreateCliffSegmentMesh(isLeft, z0, z1, seed + s * 13);
            AddMeshObject(segment, mesh, RockStrataMaterials());
        }
    }

    static void BuildEndCliff(Transform parent, bool atStart)
    {
        var go = new GameObject(atStart ? "Cliff_Face_Start" : "Cliff_Face_End");
        go.transform.SetParent(parent, false);
        var z = atStart ? -2f : CanyonZStart + CanyonLength + 2f;
        var mesh = CreateEndCapCliffMesh(atStart, z);
        AddMeshObject(go, mesh, RockStrataMaterials());
    }

    static void ScatterWallDebris(Transform parent)
    {
        var rng = new System.Random(8821);
        for (var i = 0; i < 22; i++)
        {
            var side = i % 2 == 0 ? -1f : 1f;
            var z = 8f + (float)rng.NextDouble() * (CanyonLength - 16f);
            var chunk = new GameObject($"LedgeRock_{i}");
            chunk.transform.SetParent(parent, false);
            var setback = CorridorHalfWidth + 12f + (float)rng.NextDouble() * 22f;
            chunk.transform.localPosition = new Vector3(side * setback, 4f + (float)rng.NextDouble() * 32f, z);
            chunk.transform.localRotation = Quaternion.Euler(
                (float)rng.NextDouble() * 25f - 12f,
                (float)rng.NextDouble() * 360f,
                (float)rng.NextDouble() * 18f - 9f);
            chunk.transform.localScale = Vector3.one * (0.8f + (float)rng.NextDouble() * 2.2f);
            AddMeshObject(chunk, CreateRubbleMesh(rng), GetMat(i % 4 == 0 ? "Mat_RockRust" : "Mat_RockLight"));
        }
    }

    static Mesh CreateCorridorFloorMesh()
    {
        const int zSeg = 32;
        const int xSeg = 8;
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();

        for (var zi = 0; zi < zSeg; zi++)
        {
            for (var xi = 0; xi < xSeg; xi++)
            {
                var tx = xi / (float)(xSeg - 1);
                var tz = zi / (float)(zSeg - 1);
                var x = Mathf.Lerp(-CorridorHalfWidth - 4f, CorridorHalfWidth + 4f, tx);
                var z = Mathf.Lerp(CanyonZStart, CanyonZStart + CanyonLength, tz);
                var y = -0.5f + (Mathf.PerlinNoise(x * 0.08f, z * 0.03f) - 0.5f) * 0.6f;
                y += Mathf.PerlinNoise(z * 0.07f, x * 0.05f + 12f) * 0.35f;
                verts.Add(new Vector3(x, y, z));
                uvs.Add(new Vector2(tx, tz));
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
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>
    /// Vertical cliff face with jagged crest and wavy strata submeshes (materials follow face height + noise).
    /// </summary>
    static Mesh CreateCliffSegmentMesh(bool isLeft, float zMin, float zMax, int seed)
    {
        const int zRes = 18;
        const int yRes = 22;
        var side = isLeft ? -1f : 1f;
        var strataMats = 5;

        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var subTris = new List<int>[strataMats];
        for (var i = 0; i < strataMats; i++)
            subTris[i] = new List<int>();

        float WallHeightAt(float z)
        {
            var n1 = Mathf.PerlinNoise(z * 0.04f + seed * 0.1f, seed * 0.07f);
            var n2 = Mathf.PerlinNoise(z * 0.11f + 4f, seed * 0.02f + 8f);
            return 26f + n1 * 24f + n2 * 14f;
        }

        float WallXAt(float z, float yNorm, float crest)
        {
            var baseSetback = 6f + Mathf.PerlinNoise(z * 0.06f, seed) * 10f;
            var bulge = Mathf.PerlinNoise(z * 0.18f + yNorm * 3f, seed + yNorm * 5f) * 8f;
            var recess = Mathf.PerlinNoise(z * 0.25f, yNorm * 8f + seed) * 5f;
            var undercut = yNorm > 0.55f ? Mathf.Sin(yNorm * 6.28f + z * 0.08f) * 2.5f : 0f;
            return side * (CorridorHalfWidth + baseSetback + bulge - recess * 0.4f + undercut);
        }

        int Idx(int zi, int yi) => zi * yRes + yi;

        for (var zi = 0; zi < zRes; zi++)
        {
            var tz = zi / (float)(zRes - 1);
            var z = Mathf.Lerp(zMin, zMax, tz);
            var crest = WallHeightAt(z);

            for (var yi = 0; yi < yRes; yi++)
            {
                var ty = yi / (float)(yRes - 1);
                var y = ty * crest;
                if (yi == yRes - 1)
                {
                    var jag = (Mathf.PerlinNoise(z * 0.42f, seed) - 0.5f) * 6f;
                    jag += Mathf.Sin(z * 0.35f + seed) * 2f;
                    y += jag;
                }
                else if (yi > yRes - 4)
                {
                    y += (Mathf.PerlinNoise(z * 0.5f, ty * 10f + seed) - 0.5f) * 3f;
                }

                var x = WallXAt(z, ty, crest);
                verts.Add(new Vector3(x, y, z));
                uvs.Add(new Vector2(ty, tz));
            }
        }

        int StrataIndex(float yNorm, float z, float x)
        {
            var wobble = (Mathf.PerlinNoise(z * 0.2f, yNorm * 4f + seed) - 0.5f) * 0.22f;
            var t = Mathf.Clamp01(yNorm + wobble);
            var band = Mathf.FloorToInt(t * strataMats);
            if (band >= strataMats) band = strataMats - 1;
            return band;
        }

        var frontCount = verts.Count;
        var backVerts = new List<Vector3>();
        const float shellDepth = 10f;
        for (var i = 0; i < frontCount; i++)
        {
            var v = verts[i];
            var depthNoise = Mathf.PerlinNoise(v.z * 0.08f, v.y * 0.06f + seed) * 4f;
            backVerts.Add(new Vector3(v.x - side * (shellDepth + depthNoise), v.y * 0.98f, v.z));
        }

        verts.AddRange(backVerts);

        for (var zi = 0; zi < zRes - 1; zi++)
        {
            for (var yi = 0; yi < yRes - 1; yi++)
            {
                var a = Idx(zi, yi);
                var b = Idx(zi + 1, yi);
                var c = Idx(zi, yi + 1);
                var d = Idx(zi + 1, yi + 1);

                void AddFrontQuad(int i0, int i1, int i2, int i3)
                {
                    var midY = (verts[i0].y + verts[i1].y + verts[i2].y + verts[i3].y) * 0.25f;
                    var crestEst = WallHeightAt((verts[i0].z + verts[i3].z) * 0.5f);
                    var yNorm = crestEst > 0.01f ? midY / crestEst : 0f;
                    var si = StrataIndex(yNorm, verts[i0].z, verts[i0].x);
                    if (isLeft)
                    {
                        subTris[si].Add(i0); subTris[si].Add(i2); subTris[si].Add(i1);
                        subTris[si].Add(i1); subTris[si].Add(i2); subTris[si].Add(i3);
                    }
                    else
                    {
                        subTris[si].Add(i0); subTris[si].Add(i1); subTris[si].Add(i2);
                        subTris[si].Add(i1); subTris[si].Add(i3); subTris[si].Add(i2);
                    }
                }

                AddFrontQuad(a, b, c, d);

                var ba = frontCount + a;
                var bb = frontCount + b;
                var bc = frontCount + c;
                var bd = frontCount + d;
                var dark = 0;
                if (isLeft)
                {
                    subTris[dark].Add(ba); subTris[dark].Add(bb); subTris[dark].Add(bc);
                    subTris[dark].Add(bb); subTris[dark].Add(bd); subTris[dark].Add(bc);
                }
                else
                {
                    subTris[dark].Add(ba); subTris[dark].Add(bc); subTris[dark].Add(bb);
                    subTris[dark].Add(bb); subTris[dark].Add(bc); subTris[dark].Add(bd);
                }

                if (yi == yRes - 2)
                {
                    var top = strataMats - 1;
                    if (isLeft)
                    {
                        subTris[top].Add(c); subTris[top].Add(d); subTris[top].Add(bc);
                        subTris[top].Add(d); subTris[top].Add(bd); subTris[top].Add(bc);
                    }
                    else
                    {
                        subTris[top].Add(c); subTris[top].Add(bc); subTris[top].Add(d);
                        subTris[top].Add(d); subTris[top].Add(bc); subTris[top].Add(bd);
                    }
                }
            }
        }

        var mesh = new Mesh { name = isLeft ? "CliffLeft" : "CliffRight" };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.subMeshCount = strataMats;
        for (var s = 0; s < strataMats; s++)
            mesh.SetTriangles(subTris[s], s);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    static Mesh CreateEndCapCliffMesh(bool atStart, float zCenter)
    {
        const int xRes = 24;
        const int yRes = 26;
        var strataMats = 5;
        var seed = atStart ? 3 : 77;

        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var subTris = new List<int>[strataMats];
        for (var i = 0; i < strataMats; i++)
            subTris[i] = new List<int>();

        float XExtent(float yNorm, float xNorm)
        {
            var wall = CorridorHalfWidth + 14f + Mathf.PerlinNoise(yNorm * 3f, xNorm * 2f + seed) * 18f;
            return Mathf.Lerp(-wall, wall, xNorm);
        }

        for (var yi = 0; yi < yRes; yi++)
        {
            for (var xi = 0; xi < xRes; xi++)
            {
                var ty = yi / (float)(yRes - 1);
                var tx = xi / (float)(xRes - 1);
                var crest = 38f + Mathf.PerlinNoise(tx * 2f, seed) * 16f;
                var y = ty * crest;
                if (yi == yRes - 1)
                    y += (Mathf.PerlinNoise(tx * 8f, seed + 2f) - 0.5f) * 8f;

                var x = XExtent(ty, tx);
                var z = zCenter + (Mathf.PerlinNoise(tx * 4f, ty * 5f + seed) - 0.5f) * 6f;
                if (atStart)
                    z -= Mathf.Abs(tx - 0.5f) * 4f;

                verts.Add(new Vector3(x, y, z));
                uvs.Add(new Vector2(tx, ty));
            }
        }

        int Idx(int yi, int xi) => yi * xRes + xi;

        for (var yi = 0; yi < yRes - 1; yi++)
        {
            for (var xi = 0; xi < xRes - 1; xi++)
            {
                var a = Idx(yi, xi);
                var b = Idx(yi, xi + 1);
                var c = Idx(yi + 1, xi);
                var d = Idx(yi + 1, xi + 1);
                var midY = (verts[a].y + verts[d].y) * 0.5f;
                var si = Mathf.Clamp(Mathf.FloorToInt((midY / 48f + (Mathf.PerlinNoise(verts[a].x, midY) - 0.5f) * 0.15f) * strataMats), 0, strataMats - 1);
                subTris[si].Add(a); subTris[si].Add(c); subTris[si].Add(b);
                subTris[si].Add(b); subTris[si].Add(c); subTris[si].Add(d);
            }
        }

        var mesh = new Mesh { name = atStart ? "CliffCapStart" : "CliffCapEnd" };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.subMeshCount = strataMats;
        for (var s = 0; s < strataMats; s++)
            mesh.SetTriangles(subTris[s], s);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    static Mesh CreateRubbleMesh(System.Random rng)
    {
        var verts = new List<Vector3>();
        var tris = new List<int>();
        var v = new Vector3[8];
        for (var i = 0; i < 8; i++)
        {
            v[i] = new Vector3(
                ((float)rng.NextDouble() - 0.5f) * 1.6f,
                ((float)rng.NextDouble() - 0.3f) * 1.4f,
                ((float)rng.NextDouble() - 0.5f) * 1.6f);
        }

        void Face(int i0, int i1, int i2, int i3)
        {
            var baseIdx = verts.Count;
            verts.Add(v[i0]); verts.Add(v[i1]); verts.Add(v[i2]); verts.Add(v[i3]);
            tris.Add(baseIdx); tris.Add(baseIdx + 1); tris.Add(baseIdx + 2);
            tris.Add(baseIdx + 1); tris.Add(baseIdx + 3); tris.Add(baseIdx + 2);
        }

        Face(0, 1, 2, 3);
        Face(4, 7, 6, 5);
        Face(0, 4, 5, 1);
        Face(2, 6, 7, 3);
        Face(0, 3, 7, 4);
        Face(1, 5, 6, 2);

        var mesh = new Mesh { name = "Rubble" };
        mesh.SetVertices(verts);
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
    }

    static void AddMeshObject(GameObject go, Mesh mesh, Material[] subMaterials)
    {
        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = subMaterials;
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