using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Crowds.EditorTools
{
    // Side profiles follow ArtSource/Weapon. Coordinates in mm relative to the gameplay grip.
    internal static class CutsceneWeapons
    {
        const float FilmScale = 1f / 1.15f;
        const string Folder = "Assets/_Prefabs/Weapons/";
        const Sw Steel = Sw.Paint, Black = Sw.Paint2, Edge = Sw.Paint3, Dark = Sw.Glass,
            Grip = Sw.Tire, Silver = Sw.Rim, Rib = Sw.Hub, Mark = Sw.Chrome;

        internal static GameObject Model(GunConfig gun)
        {
            var source = gun.Model.gameObject;
            if (source.name != "AR" && source.name != "Shotgun") return source;
            return AssetDatabase.LoadAssetAtPath<GameObject>(Folder + source.name + "_Cutscene.prefab") ?? source;
        }

        [MenuItem("Tools/Crowds/Content/Build Cutscene Weapons")]
        static void Build()
        {
            var material = Palette();
            Save("AR", Rifle(), Magazine(), null, material);
            Save("Shotgun", Shotgun(), null, Pump(), material);
            AssetDatabase.SaveAssets();
            Preview();
        }

        static Material Palette()
        {
            const string png = "Assets/_Materials/Weapons/CutsceneMetal.png";
            const string path = "Assets/_Materials/Weapons/CutsceneMetal.mat";
            var tex = new Texture2D(32,32,TextureFormat.RGB24,false);
            Color32[] colors = {
                new(55,64,76,255), new(24,28,34,255), new(80,90,100,255), new(9,12,16,255),
                new(36,38,43,255), new(126,135,142,255), new(47,51,58,255), new(185,180,158,255)
            };
            for (int i=0; i<colors.Length; i++)
            {
                var uv = VehicleMesh.SlotUV((Sw)i);
                tex.SetPixel((int)(uv.x*32), (int)(uv.y*32), colors[i]);
            }
            File.WriteAllBytes(png,tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(png);
            var importer = (TextureImporter)AssetImporter.GetAtPath(png);
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat,path);
            }
            mat.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(png));
            mat.SetFloat("_Metallic",.35f);
            mat.SetFloat("_Smoothness",.42f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static void Save(string name, VehicleMesh body, VehicleMesh mag, VehicleMesh pump, Material mat)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Folder+name+".prefab");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(source);
            try
            {
                void Replace(string child, VehicleMesh part)
                {
                    var mesh = part.Build(name+"_Cutscene_"+child);
                    mesh.vertices = mesh.vertices.Select(v => v * .001f).ToArray();
                    mesh.RecalculateBounds();
                    var t = go.transform.Find(child);
                    t.localScale = Vector3.one * FilmScale;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(t);
                    var f = t.GetComponent<MeshFilter>();
                    var r = t.GetComponent<MeshRenderer>();
                    f.sharedMesh = SuburbBuilder.SaveMesh(mesh, Folder+"Meshes/"+mesh.name+".asset");
                    r.sharedMaterials = new[]{mat};
                    PrefabUtility.RecordPrefabInstancePropertyModifications(f);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(r);
                }
                Replace("Mesh",body);
                if (mag != null) Replace("Magazine",mag);
                if (pump != null)
                {
                    // A part of its own: it slides back along the gun (CutsceneActor.LongGun).
                    var part = new GameObject("Pump", typeof(MeshFilter), typeof(MeshRenderer));
                    part.transform.SetParent(go.transform, false);
                    Replace("Pump",pump);
                }
                // Scene roots compensate for the hand bone scale. Scale in grip space instead.
                var weapon = go.GetComponent<WeaponModel>();
                foreach (var point in new[] { weapon.Muzzle, weapon.LeftHandTarget })
                {
                    point.localPosition *= FilmScale;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(point);
                }
                go.name = name+"_Cutscene";
                PrefabUtility.SaveAsPrefabAsset(go,Folder+go.name+".prefab");
            }
            finally { Object.DestroyImmediate(go); }
        }

        static void Tube(VehicleMesh m, Sw s, float y, float from, float to, float radius) =>
            m.Cyl(s,s,new Vector3(0,y,(from+to)/2),radius,to-from,Vector3.forward,16);

        static void Profile(VehicleMesh m, Sw s, float halfWidth, params Vector2[] outline) =>
            m.Extrude(s,outline,-halfWidth,halfWidth);

        static void Bar(VehicleMesh m, Sw s, float z, float y, float endZ, float endY, float width, float height, float x=0)
        {
            var d = new Vector3(0,endY-y,endZ-z);
            m.Box(s,new Vector3(x,y,z)+d*.5f,new Vector3(width,height,d.magnitude),Quaternion.LookRotation(d,Vector3.up));
        }

        static Ring Section(float z, float low, float high, float w, float b=4) =>
            new(z,new Vector2[]{new(w-b,low),new(w,low+b),new(w,high-b),new(w-b,high)});

        static void Hull(VehicleMesh m, Sw s, params Ring[] rings) => m.Loft(rings,(_,_)=>s,s,s);

        static void Guard(VehicleMesh m, float y)
        {
            Bar(m,Black,4,y,14,y-27,10,5);
            Bar(m,Black,12,y-26,24,y-31,10,5);
            Bar(m,Black,23,y-31,57,y-30,10,5);
            Bar(m,Black,56,y-30,67,y-22,10,5);
            Bar(m,Black,66,y-23,72,y,10,5);
            Bar(m,Steel,33,y+2,29,y-13,6,6);
            Bar(m,Steel,29,y-12,37,y-22,6,4);
        }

        static VehicleMesh Rifle()
        {
            var m = new VehicleMesh();
            Hull(m,Steel,Section(-76,15,68,16),Section(-58,9,74,20),Section(145,9,74,20),Section(159,22,68,16));
            Profile(m,Steel,17,new(-50,16),new(75,16),new(70,-3),new(-36,-3));
            Profile(m,Steel,18,new(63,15),new(145,15),new(135,-29),new(66,-25));
            Bar(m,Edge,-63,69,150,69,41,3);
            // Open carrying handle, angled sight tower and adjustable stock.
            Profile(m,Steel,10,new(-57,71),new(-30,119),new(-9,118),new(-24,71));
            Profile(m,Steel,9,new(-32,119),new(121,110),new(127,102),new(-30,104));
            Bar(m,Steel,123,106,131,72,15,8);
            Bar(m,Black,-55,79,-22,79,36,6);
            m.Cyl(Edge,Black,new(0,106,-26),6,25,Vector3.right);
            Tube(m,Black,45,-249,-71,16);
            Tube(m,Rib,45,-253,-123,24);
            Tube(m,Black,45,-140,-126,25);
            Hull(m,Black,Section(-365,-47,67,20),Section(-348,-44,69,23),Section(-302,-14,69,23),Section(-178,7,69,22));
            Bar(m,Grip,-366,-48,-360,68,46,13);
            Bar(m,Steel,-347,69,-350,78,10,5);
            Bar(m,Steel,-350,78,-307,78,10,5);
            Bar(m,Steel,-307,78,-305,67,10,5);
            Profile(m,Grip,14,new(-304,3),new(-235,2),new(-221,-7),new(-285,-33));
            m.Cyl(Black,Edge,new(0,-9,-243),6,35,Vector3.right);
            Profile(m,Grip,17,new(-31,5),new(8,2),new(-31,-100),new(-77,-93));
            Bar(m,Black,-76,-94,-29,-101,37,8);
            for (int i=0;i<8;i++) Bar(m,Black,-33-i*4,-17-i*9,-4-i*4,-21-i*9,35,2);
            Guard(m,-2);
            Tube(m,Black,50,153,191,26);
            Tube(m,Steel,50,170,182,29);
            Tube(m,Grip,50,185,395,31);
            for (int i=0;i<15;i++) Tube(m,Rib,50,190+i*13,195+i*13,33);
            Bar(m,Black,186,50,394,50,67,5);
            Tube(m,Steel,50,390,406,30);
            Tube(m,Steel,50,404,607,10);
            Tube(m,Black,50,408,417,16);
            Tube(m,Black,50,442,457,15);
            Bar(m,Steel,449,35,448,118,15,12);
            Bar(m,Steel,407,63,447,116,12,8);
            Bar(m,Black,412,76,451,76,12,6);
            Tube(m,Black,50,510,544,15);
            Tube(m,Steel,50,542,640,14);
            Tube(m,Black,50,636,644,13);
            Tube(m,Dark,50,644,645,9);
            foreach (int side in new[]{-1,1})
            {
                for (int i=0;i<4;i++) Bar(m,Dark,592+i*11,47,594+i*11,54,3,4,side*14);
                Bar(m,Black,13,44,106,44,3,22,side*20);
                Bar(m,Edge,17,45,98,45,3,13,side*22);
                Bar(m,Black,15,34,104,34,4,4,side*22);
                Bar(m,Black,-19,21,12,15,6,7,side*21);
                for(int i=0;i<3;i++) Bar(m,Silver,83,-4-i*5,119-i*6,-4-i*5,2,1.6f,side*18);
            }
            foreach(int z in new[]{-52,-18,128}) m.Cyl(Black,Rib,new(0,24,z),5,45,Vector3.right);
            return m;
        }
        static VehicleMesh Magazine()
        {
            var m = new VehicleMesh();
            Hull(m,Steel,Section(69,-91,-20,15),Section(136,-92,-20,15));
            Profile(m,Steel,15,new(69,-87),new(136,-87),new(157,-166),new(89,-181),new(75,-132));
            Bar(m,Black,87,-181,160,-165,34,8);
            for (int i=0;i<4;i++)
            {
                float z=77+i*16;
                Bar(m,Black,z,-29,z,-90,32,4);
                Bar(m,Black,z,-89,z+7,-132,32,4);
                Bar(m,Black,z+7,-131,z+18,-175+i*3.5f,32,4);
            }
            return m;
        }

        static VehicleMesh Shotgun()
        {
            var m = new VehicleMesh();
            Hull(m,Grip,Section(-376,-120,12,23,9),Section(-352,-110,16,24,9),
                Section(-221,-57,19,21,8),Section(-161,-53,7,19,7),Section(-130,-62,1,18,6),
                Section(-104,-35,7,16,6),Section(-68,-16,24,15,6),Section(-33,-7,42,18,6));
            Hull(m,Black,Section(-390,-120,10,22,8),Section(-385,-123,13,24,8),Section(-375,-120,13,24,8));
            Hull(m,Rib,Section(-41,-10,39,19),Section(-12,-4,54,21),Section(18,-2,60,21),
                Section(157,-2,60,21),Section(172,2,57,19));
            Guard(m,0);
            Tube(m,Steel,45,165,622,12);
            Tube(m,Black,45,620,624,12.5f);
            Tube(m,Dark,45,624,625,9);
            Tube(m,Steel,14,164,558,12);
            Tube(m,Black,14,543,567,16);
            Tube(m,Rib,14,567,575,12);
            Tube(m,Black,14,575,582,6);
            Bar(m,Steel,544,21,555,39,14,9);
            m.Sphere(Mark,new(0,59,611),3.5f);
            foreach (int side in new[]{-1,1})
            {
                float x=side*21;
                Bar(m,Dark,60,39,137,39,2,21,x);
                Bar(m,Edge,61,40,136,40,2,14,x+side);
                Bar(m,Black,68,35,135,35,2,4,x+2*side);
                Bar(m,Grip,-148,-38,-61,2,3,17,side*18);
                for(int i=0;i<9;i++) Bar(m,Black,-146+6*i,-39+2*i,-139+6*i,-26+2*i,2,2,side*20);
            }
            foreach(int z in new[]{60,137}) m.Cyl(Black,Dark,new(0,39,z),10.5f,43,Vector3.right);
            foreach(int z in new[]{6,91}) m.Cyl(Steel,Black,new(0,11,z),3.4f,44,Vector3.right);
            return m;
        }

        static VehicleMesh Pump()
        {
            var m = new VehicleMesh();
            Hull(m,Grip,Section(234,-6,26,20,7),Section(250,-12,30,24,9),
                Section(413,-12,30,24,9),Section(432,-6,29,21,7));
            for(int i=0;i<19;i++)
            {
                float z=254+i*8.4f;
                Hull(m,Rib,Section(z,-13,28,25,9),Section(z+4,-13,28,25,9));
            }
            foreach (int side in new[]{-1,1}) Bar(m,Black,100,17,240,17,4,7,side*14); // into the receiver
            return m;
        }

        static void Preview()
        {
            var studio = PrefabPreviewRenderer.NewUtility(5);
            var sheet = new Texture2D(1280,800,TextureFormat.RGB24,false);
            try
            {
                var cam = studio.camera;
                cam.orthographic = true;
                cam.orthographicSize = .35f;
                cam.backgroundColor = new Color(.55f,.58f,.61f);
                studio.lights[0].intensity = 2.2f;
                studio.lights[0].transform.rotation = Quaternion.Euler(38,40,0);
                studio.lights[1].transform.rotation = Quaternion.Euler(35,145,0);
                foreach(var name in new[]{"AR","Shotgun"})
                {
                    var go = studio.InstantiatePrefabInScene(AssetDatabase.LoadAssetAtPath<GameObject>(Folder+name+"_Cutscene.prefab"));
                    go.transform.SetPositionAndRotation(new Vector3(.127f,name=="AR"?.192f:-.133f,0),Quaternion.Euler(0,-90,0));
                }
                cam.transform.SetPositionAndRotation(new Vector3(0,.14f,-2),Quaternion.Euler(4,0,0));
                PrefabPreviewRenderer.Blit(studio,sheet,0,0,1280,800);
                File.WriteAllBytes("ArtSource/LevelShots/CutsceneWeapons.png",sheet.EncodeToPNG());
            }
            finally { studio.Cleanup(); Object.DestroyImmediate(sheet); }
        }
    }
}
