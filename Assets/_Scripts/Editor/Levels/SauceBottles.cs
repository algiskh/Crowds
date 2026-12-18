using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
    internal static class SauceBottles
    {
        const string Folder = "Assets/_Prefabs/Props/Diner/";
        const string Atlas = "Assets/Textures/Dinery/Dinery_Sauces.png";

        [MenuItem("Tools/Crowds/Content/Build Sauce Bottles")]
        static void Build()
        {
            var texture = new Texture2D(128, 128, TextureFormat.RGB24, false);
            Paint(texture, 0, false);
            Paint(texture, 64, true);
            File.WriteAllBytes(Atlas, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(Atlas);
            var importer = (TextureImporter)AssetImporter.GetAtPath(Atlas);
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();

            const string path = Folder + "SauceBottle.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!mesh)
            {
                mesh = new Mesh { name = "SauceBottle" };
                AssetDatabase.CreateAsset(mesh, path);
            }
            Shape(mesh);
            EditorUtility.SetDirty(mesh);
            var ketchup = Save("Ketchup", mesh, null);
            var mustard = Save("Mustard", mesh, ketchup);
            AssetDatabase.SaveAssets();
            Preview(ketchup, mustard);
        }

        static GameObject Save(string name, Mesh mesh, GameObject parent)
        {
            string path = "Assets/_Materials/Diner/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Atlas));
            mat.SetTextureOffset("_BaseMap", new Vector2(0, parent ? .5f : 0));
            mat.SetFloat("_Smoothness", .43f);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            var go = parent ? (GameObject)PrefabUtility.InstantiatePrefab(parent)
                : new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            try
            {
                go.name = name;
                if (!parent) go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = mat;
                if (parent) PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                return PrefabUtility.SaveAsPrefabAsset(go, Folder + name + ".prefab");
            }
            finally { Object.DestroyImmediate(go); }
        }

        static void Paint(Texture2D tex, int offset, bool mustard)
        {
            Color body = mustard ? new Color32(255,176,12,255) : new Color32(227,35,27,255);
            Color ink = mustard ? new Color32(76,46,19,255) : new Color32(152,16,24,255);
            Color cream = new Color32(255,242,196,255);
            for (int y = 0; y < 64; y++)
            for (int x = 0; x < 128; x++)
            {
                float u = x - 63.5f, v = y - 25;
                float r = Mathf.Sqrt(u*u*.76f + v*v);
                Color c = body * Mathf.Lerp(.78f,1, Mathf.Clamp01(y/9f));
                if (y == 8 || y == 42) c = cream;
                if (y == 10 || y == 40) c = ink;
                if (r < 17) c = r > 16 ? cream : r > 14.8f ? ink : cream;
                if (Mathf.Abs(u) < 20 && y >= 16 && y <= 24) c = ink;
                if (y >= 52 && y <= 58) c = cream * (x%4 == 0 ? .74f : 1);
                if (y >= 62) c = ink * .32f;
                tex.SetPixel(x, y + offset, c);
            }
            void Dot(int x, int y, Color color) => tex.SetPixel(x, y + offset, color);
            void Disc(int x, int y, int radius, Color color)
            {
                for (int i = -radius; i <= radius; i++)
                for (int j = -radius; j <= radius; j++)
                    if (i*i+j*j <= radius*radius) Dot(x+i,y+j,color);
            }
            Color green = new Color32(44,110,51,255);
            if (mustard)
            {
                for (int i = 0; i < 4; i++)
                {
                    int x = 60 + i%2*7, y = 28 + i/2*6;
                    Disc(x,y,4,green);
                    Disc(x,y,3,body);
                }
                Disc(64,31,2,ink);
            }
            else
            {
                Disc(62,30,6,ink);
                Disc(66,30,6,ink);
                Disc(62,31,5,body);
                Disc(66,31,5,body);
                Disc(60,33,1,cream);
                for (int i = -5; i <= 5; i++) Disc(64+i,34+Mathf.Abs(i)/3,1,green);
                Disc(64,36,1,green);
            }
            Disc(64,12,1,ink);
            // Five-row lettering on the wraparound badge.
            const string alphabet = "KETCHUPMSARD";
            int[] glyphs = {0x9aca9,0xf8e8f,0xf2222,0x78887,0x99f99,0x99996,0xe9e88,
                            0x9ff99,0x7861e,0x69f99,0xe9ea9,0xe999e};
            string word = mustard ? "MUSTARD" : "KETCHUP";
            for (int k = 0; k < word.Length; k++)
            for (int i = 0; i < 20; i++)
                if ((glyphs[alphabet.IndexOf(word[k])] & (1 << (19-i))) != 0)
                    Dot(47 + k*5 + i%4, 22-i/4, cream);
        }

        static void Shape(Mesh mesh)
        {
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var indices = new List<int>();
            const int sides = 8;
            var normals = new List<Vector3>();

            // Radius and height in mm. Tilt the normals up at the shoulder.
            void Ring(float radius, float height, float row, float tilt = 0, bool connect = true)
            {
                float angle = tilt * Mathf.Deg2Rad;
                for (int i = 0; i <= sides; i++)
                {
                    float t = (float)i / sides;
                    float a = (t - .5f) * 2 * Mathf.PI;
                    var radial = new Vector3(Mathf.Sin(a), 0, -Mathf.Cos(a));
                    int n = vertices.Count;
                    vertices.Add((radius * radial + height * Vector3.up) * .001f);
                    normals.Add(radial * Mathf.Cos(angle) + Vector3.up * Mathf.Sin(angle));
                    uv.Add(new Vector2(.5f + 127 * t, row + .5f) / 128);
                    if (!connect || i == sides) continue;
                    int m = n - sides - 1;
                    indices.AddRange(new[] { m, n, m+1, m+1, n, n+1 });
                }
            }

            // Flat caps use a triangle fan with no center vertex or UV seam.
            void Cap(float radius, float height, int row, bool bottom = false)
            {
                int start = vertices.Count;
                for (int i = 0; i < sides; i++)
                {
                    float a = i * 2 * Mathf.PI / sides;
                    vertices.Add(new Vector3(radius * Mathf.Sin(a), height, -radius * Mathf.Cos(a)) * .001f);
                    normals.Add(bottom ? Vector3.down : Vector3.up);
                    uv.Add(new Vector2(.5f, (row + .5f) / 128));
                    if (i < 2) continue;
                    int n = start + i;
                    indices.Add(start);
                    indices.Add(bottom ? n-1 : n);
                    indices.Add(bottom ? n : n-1);
                }
            }

            Cap(30, 0, 2, true);
            Ring(30, 0, 2, -40, false);
            Ring(33, 5, 4);
            Ring(33, 118, 46);
            Ring(30, 130, 48, 30);
            Ring(20, 143, 48, 45);

            Ring(20, 143, 54, -90, false);
            Ring(25, 143, 54, -15);
            Ring(25, 163, 56, 10);
            Cap(25, 163, 56);

            Ring(12, 163, 46, 25, false);
            Ring(4, 203, 46, 10);
            Cap(4, 203, 63);

            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(indices, 0);
            mesh.SetNormals(normals);
        }

        static void Preview(GameObject ketchup, GameObject mustard)
        {
            if (PrefabUtility.GetPrefabAssetType(mustard) != PrefabAssetType.Variant ||
                mustard.GetComponent<MeshRenderer>().sharedMaterial == ketchup.GetComponent<MeshRenderer>().sharedMaterial)
                throw new System.InvalidOperationException("Invalid mustard variant");
            var studio = PrefabPreviewRenderer.NewUtility(5);
            var sheet = new Texture2D(1024,640,TextureFormat.RGB24,false);
            try
            {
                var cam = studio.camera;
                cam.orthographic = true;
                cam.backgroundColor = new Color(.15f,.21f,.24f);
                studio.lights[0].transform.rotation = Quaternion.Euler(35,35,0);
                studio.lights[1].transform.rotation = Quaternion.Euler(30,145,0);
                var a = studio.InstantiatePrefabInScene(ketchup);
                var b = studio.InstantiatePrefabInScene(mustard);
                a.transform.position = Vector3.left*.046f;
                b.transform.position = Vector3.right*.046f;
                for (int i = 0; i < 2; i++)
                {
                    cam.orthographicSize = .122f;
                    cam.transform.rotation = Quaternion.Euler(i == 0 ? 9 : 52,0,0);
                    cam.transform.position = Vector3.up*.101f - cam.transform.forward;
                    PrefabPreviewRenderer.Blit(studio,sheet,i*512,0,512,640);
                }
                Directory.CreateDirectory("ArtSource/LevelShots");
                File.WriteAllBytes("ArtSource/LevelShots/SauceBottles.png",sheet.EncodeToPNG());
            }
            finally
            {
                studio.Cleanup();
                Object.DestroyImmediate(sheet);
            }
        }
    }
}
