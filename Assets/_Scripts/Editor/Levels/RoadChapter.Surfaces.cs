using UnityEngine;
using UnityEditor;
using Unity.AI.Navigation;
using static Crowds.EditorTools.KeyLevelBuilder;

namespace Crowds.EditorTools
{
    public static partial class RoadChapter
    {
        // Periodic grain is shared between the park and the motorhome.
        static Material Texture(Material material,string pattern,float repeat=1)
        {
            string file=$"{MaterialFolder}/Road_{pattern}.png";
            if (!System.IO.File.Exists(file))
            {
                var tex=new Texture2D(256,256,TextureFormat.RGB24,false);
                var random=new System.Random(37);
                for(int y=0;y<256;y++)
                for(int x=0;x<256;x++)
                {
                    float v=.89f+.11f*(float)random.NextDouble();
                    float a=x*Mathf.PI/128,b=y*Mathf.PI/128;
                    if(pattern=="Oak")
                    {
                        v+=.07f*Mathf.Sin(21*b+2*Mathf.Sin(a*2+b)+Mathf.Sin(4*a));
                        if(y%64<2) v*=.46f;
                    }
                    else if(pattern=="Canvas") v*=((x+y)%3==0?.79f:1)*((x-y)%4==0?.9f:1);
                    else if(pattern=="Vinyl")
                    {
                        if(x%64<2 || y%128<2) v*=.5f;
                        if(x%64==3 || y%128==3) v*=1.17f;
                    }
                    else v*=.85f+.14f*Mathf.Sin(4*a)*Mathf.Sin(4*b);
                    tex.SetPixel(x,y,new Color(v,v,v));
                }
                System.IO.File.WriteAllBytes(file,tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(file);
            }
            material.SetTexture("_BaseMap",Get<Texture2D>(file));
            material.SetTextureScale("_BaseMap",Vector2.one*repeat);
            EditorUtility.SetDirty(material);
            return material;
        }

        internal static void Stadium(Transform parent)
        {
            var wood=Texture(Surface("Ball_BenchWood"),"Oak");
            Texture(Surface("Ball_WallPad"),"Vinyl");
            Texture(Surface("Ball_Tarp"),"Canvas",3);
            var ball=Surface("Ball_Chalk");
            var root=Child(parent,"Bullpen details");
            root.gameObject.AddComponent<NavMeshModifier>().ignoreFromBuild=true;
            foreach(float side in new[]{-1f,1f})
            {
                var team=Surface(side>0?"Ball_SeatBlue":"Ball_SeatRed");
                for(int i=0;i<5;i++)
                {
                    float x=26+i*1.15f;
                    var post=new Vector3(x,FloorY+.09f,side*(46-x));
                    var bat=Child(root,"Ash bat");
                    bat.position=post;
                    bat.rotation=Quaternion.Euler(90,35+i*13,0);
                    foreach(var (y,r,len,m) in new[]{(0f,.055f,.19f,team),(.36f,.092f,.19f,wood),(.61f,.134f,.11f,wood)})
                        Primitive(PrimitiveType.Cylinder,"Bat",bat,m,new(0,y,0),Quaternion.identity,new(r,len,r));
                    Primitive(PrimitiveType.Sphere,"Ball",root,ball,post+new Vector3(.35f,0,-.6f*side),Quaternion.identity,Vector3.one*.175f);
                }
                for(int i=0;i<7;i++)
                {
                    var p=new Vector3(30-i*3,3.8f,side*(23+i*3));
                    Box(root,"Standard",Surface("Ball_Metal"),p,new(.075f,6,.075f));
                    for(int j=0;j<6;j++)
                        Box(root,"Pennant",j==1?ball:team,p+new Vector3(-.12f-j*.23f,2.4f,0),new(.24f,1.08f-.16f*j,.045f));
                }
                for(int i=0;i<4;i++)
                {
                    var p=new Vector3(34,.01f,side*(5+i*1.45f));
                    Primitive(PrimitiveType.Sphere,"Helmet",root,team,p+Vector3.down*.31f,Quaternion.identity,new(.44f,.38f,.46f));
                    Box(root,"Brim",team,p+new Vector3(-.22f,-.37f,0),new(.26f,.04f,.36f));
                }
            }
        }
        public static void Baseball() => BaseballLevelBuilder.Build();
    }
}