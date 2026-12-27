using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PopulousRemake
{
    // The HUD is drawn in logical points, with physical-pixel snapping at
    // the edge. Exposed art stays in atlases, even when several tabs are open.
    internal sealed partial class SunPaint : IDisposable
    {
        internal static readonly Color
            Obsidian=Tone(0x0a111b), Deep=Tone(0x131e2b), Shell=Tone(0x243443),
            Gilt=Tone(0xb88648), Metal=Tone(0x705742), Shine=Tone(0xffdc8e),
            White=Tone(0xfff5dd), Silver=Tone(0xc7d8e2), Ash=Tone(0x9baeba),
            Mana=Tone(0x55bbff), Life=Tone(0x91df7e), Fire=Tone(0xff8056);
        internal static Color Tone(int c,float a=1) => new Color32((byte)(c>>16),(byte)(c>>8),(byte)c,(byte)Mathf.RoundToInt(a*255));
        internal static Color Fade(Color c,float a) { c.a*=a; return c; }

        internal readonly Texture2D Spells, Shrines, Faces, Disk, Circle, Edge, Falloff, Gem, Cross, Glint, Shade, Wings;
        readonly Font sans, title;
        readonly Dictionary<int, GUIStyle> type=new();
        readonly List<Texture2D> owned=new();
        static Font Face(params string[] names) => Font.CreateDynamicFontFromOSFont(names,20);
        internal SunPaint()
        {
            CarveControls();
            Aurum=Resources.Load<Texture2D>("SunAurum");
            Dais=Resources.Load<Texture2D>("SunDais");
            Spells=Resources.Load<Texture2D>("SunEmbers");
            Shrines=Resources.Load<Texture2D>("SunSanctum");
            Faces=Resources.Load<Texture2D>("SunFolk");
            sans=Face("Segoe UI","Helvetica Neue","Arial");
            title=Face("Georgia","Cambria","Times New Roman");
            float Soft(float signed) => Mathf.Clamp01(.5f-signed);
            Disk=Bake(128,128,(u,v)=> Soft((Mathf.Sqrt(u*u+v*v)-.984f)*64));
            Circle=Bake(256,256,(u,v)=> Soft(Mathf.Abs(Mathf.Sqrt(u*u+v*v)-.973f)*128-1.6f));
            Edge=Bake(256,256,(u,v)=> Soft(Mathf.Abs(Mathf.Sqrt(u*u+v*v)-.966f)*128-3f));
            Falloff=Bake(128,128,(u,v)=> Mathf.Pow(Mathf.Max(0,1-Mathf.Sqrt(u*u+v*v)),1.8f));
            Gem=Bake(64,64,(u,v)=> Soft((Mathf.Abs(u)+Mathf.Abs(v)-.97f)*24));
            Cross=Bake(64,64,(u,v)=> Soft((Mathf.Min(Mathf.Abs(u),Mathf.Abs(v))-.34f)*32));
            Glint=Bake(128,16,(u,v)=> Mathf.Pow(1-Mathf.Abs(u),1.5f)*(1-Mathf.Abs(v)));
            Shade=Bake(8,128,(u,v)=> Mathf.Pow((1-v)*.5f,1.6f));
            Wings=Bake(160,44,(u,v)=>
            {
                u=Mathf.Abs(u);
                float y=v*.5f+.5f;
                float d=Mathf.Abs(y-.17f-u*.64f);
                return (u>.076f && d<.32f-.29f*u && y>.01f && u<.96f) ?
                    (Mathf.Repeat(u+y*.25f,.128f)<.112f ? 1-.22f*u : .12f):0;
            });
        }
        Texture2D Bake(int width,int height,Func<float,float,float> ink)
        {
            var t=new Texture2D(width,height,TextureFormat.RGBA32,true) { wrapMode=TextureWrapMode.Clamp,
                filterMode=FilterMode.Trilinear, name="Sun court ornament" };
            var px=new Color32[width*height];
            for (int y=0;y<height;y++)
            for (int x=0;x<width;x++)
                px[y*width+x]=new Color32(255,255,255,(byte)Mathf.RoundToInt(Mathf.Clamp01(
                    ink(2*(x+.5f)/width-1,2*(y+.5f)/height-1))*255));
            t.SetPixels32(px);
            t.Apply(true,true);
            owned.Add(t);
            return t;
        }

        internal static bool Painting => Event.current.type==EventType.Repaint;
        internal static Rect In(Rect r,float step) => new(r.x+step,r.y+step,r.width-step*2,r.height-step*2);
        internal static Rect Centre(Vector2 p,float size) => new(p.x-size*.5f,p.y-size*.5f,size,size);
        internal static void Tint(Rect r,Texture art,Color ink)
        {
            if (!Painting || r.width<=0 || r.height<=0 || ink.a<=0 || !art) return;
            var c=GUI.color; GUI.color=ink;
            GUI.DrawTexture(r,art,ScaleMode.StretchToFill,true);
            GUI.color=c;
        }
        internal static void Box(Rect r,Color ink) => Tint(r,Texture2D.whiteTexture,ink);
        internal static void Line(Vector2 from, Vector2 to, Color color, float thickness=1.25f)
        {
            if (!Painting) return;
            var d=to-from;
            var saved=GUI.matrix;
            GUI.matrix=saved*Matrix4x4.TRS(from,Quaternion.Euler(0,0,Mathf.Atan2(d.y,d.x)*Mathf.Rad2Deg),Vector3.one);
            Box(new Rect(0,-thickness*.5f,d.magnitude,thickness),color);
            GUI.matrix=saved;
        }
        internal static void Rim(Rect r,Color ink,float t=1)
        {
            Box(new Rect(r.x,r.y,r.width,t),ink); Box(new Rect(r.x,r.yMax-t,r.width,t),ink);
            Box(new Rect(r.x,r.y+t,t,r.height-t*2),ink); Box(new Rect(r.xMax-t,r.y+t,t,r.height-t*2),ink);
        }

        internal static Rect Cell(int tile,int columns=4,int rows=4,float pad=.036f)
        {
            float u=1f/columns,v=1f/rows;
            return new Rect((tile%columns+pad)*u,1-(tile/columns+1-pad)*v,(1-2*pad)*u,(1-2*pad)*v);
        }
        internal void Art(Rect r,Texture tex,int tile,float exposure=1)
        {
            if(!Painting || !tex)return;
            var cache=GUI.color;
            GUI.color=new Color(exposure,exposure,exposure,1);
            GUI.DrawTextureWithTexCoords(r,tex,tex==Faces?Cell(tile,3,2):Cell(tile));
            GUI.color=cache;
        }

        // Prime the same IMGUI path and the physical sizes used in battle
        // during the first paint, before the island begins to take orders.
        private bool ready;
        internal void ReadyLetters()
        {
            if(ready || !Painting)return;
            ready=true;
            const string letters="abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.,:;- +[]/%()?!\u00b7";
            var box=new Rect(0,0,3500,70);
            foreach(var nominal in new[]{12,13,14,15,16,17,18})
                Label(box,letters,nominal,Color.clear,TextAnchor.MiddleLeft,false,false);
            foreach(var nominal in new[]{16,17,18,19,20,22,24})
                Label(box,letters,nominal,Color.clear,TextAnchor.MiddleLeft,true,false);
        }

        private GUIStyle measure;
        private readonly GUIContent measuredWord=new();
        internal float Measure(string word,int size)
        {
            measure??=new GUIStyle {font=sans};
            measure.fontSize=size;
            measuredWord.text=word;
            return Mathf.Ceil(measure.CalcSize(measuredWord).x)+.7f;
        }

        internal void Label(Rect r,string text,float size,Color ink,TextAnchor anchor=TextAnchor.MiddleCenter,bool heading=false,bool shadow=true,bool wrap=false)
        {
            if(!Painting || string.IsNullOrEmpty(text))return;
            // A dynamic font requested at the physical height stays sharp under
            // fractional HUD scale factors and still lines up with its hit box.
            var saved=GUI.matrix;
            float s=saved.m00;
            bool pixels=s>0 && Mathf.Abs(saved.m01)+Mathf.Abs(saved.m10)<.0001f;
            if (pixels)
            {
                size*=s;
                r=new Rect(Mathf.Round(r.x*s+saved.m03),Mathf.Round(r.y*s+saved.m13),Mathf.Ceil(r.width*s),Mathf.Ceil(r.height*s));
                GUI.matrix=Matrix4x4.identity;
            }
            int n=Mathf.Max(8,Mathf.RoundToInt(size)), key=n+(heading?1000:0);
            if(!type.TryGetValue(key,out GUIStyle style))
            {
                type[key]=style=new GUIStyle {font=heading?title:sans,fontSize=n,richText=false,
                    clipping=TextClipping.Clip,wordWrap=false,normal={textColor=Color.white}};
            }
            var c=GUI.color;
            style.alignment=anchor; style.wordWrap=wrap;
            if (shadow)
            {
                GUI.color=new Color(0,0,0,.87f*ink.a);
                r.y+=1;GUI.Label(r,text,style);r.y-=1;
            }
            GUI.color=ink;
            GUI.Label(r,text,style);
            GUI.color=c;
            GUI.matrix=saved;
        }

        internal void Jewel(Vector2 center,float size,Color light)
        {
            Tint(Centre(center,size+3),Gem,Obsidian);
            Tint(Centre(center,size),Gem,light);
            Tint(Centre(center-Vector2.up*size*.1f,size*.42f),Gem,Fade(White,.65f));
        }

        internal void Panel(Rect r,bool raised=false)
        {
            if (!Painting)return;
            Box(In(r,-2),Tone(0x020508,.75f));
            Box(r,raised ? Gilt:Metal);
            Box(In(r,1.3f),Obsidian);
            Box(In(r,3),raised?Shell:Deep);
            Tint(In(r,3),Shade,Tone(0x02070e,.73f));
            Box(new Rect(r.x+3,r.y+3,r.width-6,1),Tone(0x90a5bd,.19f));
            Tint(new Rect(r.x,r.y-1,r.width,4),Glint,raised ? Shine:Gilt);
        }

        internal void Bar(Rect r,float portion,Color light)
        {
            Box(In(r,-1),Tone(0x02070e));
            Box(r,Tone(0x2e3b45));
            r.width*=Mathf.Clamp01(portion);
            Box(r,light);Tint(r,Shade,Tone(0x000a18,.43f));
            Box(new Rect(r.x,r.y,r.width,1),Fade(White,.34f));
        }
        public void Dispose()
        {
            foreach (var t in owned) if(t)Object.Destroy(t);
            if (sans)Object.Destroy(sans);
            if (title)Object.Destroy(title);
            ReleaseFaces();
            owned.Clear();type.Clear();
        }
    }
}
