using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PopulousRemake
{
    // The quality of the island can be changed without softening the HUD
    // or changing screen coordinates for picking, dragging and panning.
    internal sealed class SunDisplay : IDisposable
    {
        private static readonly int[] Rates={-1,0,60,90,120,144,165,240};
        private static readonly int[] Scales={70,85,100,115,130};
        private readonly bool remember;
        private readonly int originalSync,originalRate;
        private readonly UniversalRenderPipelineAsset pipeline;
        private readonly float originalScale;
        private Vector2Int restored;
        private int resizingUntil;
        private bool confined;

        internal int Rate {get;private set;}=-1;
        internal int Scale {get;private set;}=100;
        internal int Shadows {get;private set;}=2;
        internal int Smoothing {get;private set;}=2;
        internal bool Bloom {get;private set;}=true;
        private static bool DesktopPlayer => Application.platform==RuntimePlatform.WindowsPlayer ||
            Application.platform==RuntimePlatform.OSXPlayer;
        internal bool CanResize => DesktopPlayer &&
            Time.frameCount>=resizingUntil;
        internal bool CanScale => pipeline;
        internal string Timing => Rate==-1?"Unlimited":Rate==0?"Display sync":Rate+" fps";
        internal string Quality => Shadows==2?"Soft":Shadows==1?"Hard":"Off";
        internal string Filter => Smoothing==2?"High   (SMAA)":Smoothing==1?"Fast   (FXAA)":"Off";

        internal SunDisplay(bool persist)
        {
            pipeline=GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if(pipeline)originalScale=pipeline.renderScale;
            originalSync=QualitySettings.vSyncCount;
            originalRate=Application.targetFrameRate;
            remember=persist && !Application.isEditor;
            if(remember)
            {
                int rate=PlayerPrefs.GetInt("SunFrameRate",-1);
                if(Array.IndexOf(Rates,rate)>=0)Rate=rate;
                int scale=PlayerPrefs.GetInt("SunRenderScale",100);
                if(Array.IndexOf(Scales,scale)>=0)Scale=scale;
                Shadows=Mathf.Clamp(PlayerPrefs.GetInt("SunShadows",2),0,2);
                Smoothing=Mathf.Clamp(PlayerPrefs.GetInt("SunAntialiasing",2),0,2);
                Bloom=PlayerPrefs.GetInt("SunGlow",1)!=0;
            }
            restored=new Vector2Int(1280,720);
            if(DesktopPlayer)
            {
                // Unity can remember a previous windowed session, even when
                // the project default is fullscreen. Honour explicit launch
                // options used for windowed play and capture.
                string[] args=Environment.GetCommandLineArgs();
                if(!Array.Exists(args,arg=>string.Equals(arg,"-screen-fullscreen",StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(arg,"-window-mode",StringComparison.OrdinalIgnoreCase)))
                {
                    int w=Display.main.systemWidth,h=Display.main.systemHeight;
                    if(w>0 && h>0 && (Screen.fullScreenMode!=FullScreenMode.FullScreenWindow ||
                        Screen.width!=w || Screen.height!=h))
                    {
                        Screen.SetResolution(w,h,FullScreenMode.FullScreenWindow);
                        resizingUntil=Time.frameCount+3;
                    }
                }
            }
        }

        internal void ConfineForEdges(bool active)
        {
            if(Application.platform!=RuntimePlatform.WindowsPlayer)return;
            bool capture=active && Application.isFocused && Screen.fullScreen && CanResize;
            if(capture)
            {
                if(Cursor.lockState!=CursorLockMode.Confined)Cursor.lockState=CursorLockMode.Confined;
                confined=true;
            }
            else if(confined)
            {
                Cursor.lockState=CursorLockMode.None;
                confined=false;
            }
        }

        internal void Resize()
        {
            if(!CanResize)return;
            ConfineForEdges(false);
            // Use the desktop's current mode. Never change its refresh rate
            // or put a monitor into an exclusive video mode.
            int width=Display.main.systemWidth,height=Display.main.systemHeight;
            if(width<=0 || height<=0)return;
            if(Screen.fullScreen)
            {
                width=Mathf.Min(restored.x,Mathf.Max(640,width-48));
                height=Mathf.Min(restored.y,Mathf.Max(480,height-90));
                Screen.SetResolution(width,height,FullScreenMode.Windowed);
            }
            else
            {
                restored=new Vector2Int(Screen.width,Screen.height);
                Screen.SetResolution(width,height,FullScreenMode.FullScreenWindow);
            }
            resizingUntil=Time.frameCount+3;
        }

        internal void SetFocus(bool focused,int backgroundRate)
        {
            if(Application.isEditor)return;
            QualitySettings.vSyncCount=focused && Rate==0 ? 1:0;
            Application.targetFrameRate=focused?(Rate>0?Rate:-1):backgroundRate;
        }

        internal void Apply(IslandCamera rig)
        {
            if(pipeline) pipeline.renderScale=Scale*.01f;
            rig?.SetVisualQuality(Shadows,Smoothing,Bloom);
        }

        private static int Next(int[] options,int value,int dir) =>
            options[(Array.IndexOf(options,value)+dir+options.Length)%options.Length];

        internal enum Option { FrameRate, Resolution, Shadows, Smoothing, Glow, Reset }

        internal void Set(Option option,int dir,IslandCamera rig,int backgroundRate)
        {
            switch(option)
            {
                case Option.FrameRate: Rate=Next(Rates,Rate,dir);break;
                case Option.Resolution: Scale=Next(Scales,Scale,dir);break;
                case Option.Shadows: Shadows=(Shadows+3+dir)%3;break;
                case Option.Smoothing: Smoothing=(Smoothing+3+dir)%3;break;
                case Option.Glow: Bloom=!Bloom;break;
                case Option.Reset:
                    Rate=-1; Scale=100; Shadows=Smoothing=2; Bloom=true;
                    break;
            }
            SetFocus(Application.isFocused,backgroundRate);
            Apply(rig);
            if(!remember)return;
            PlayerPrefs.SetInt("SunFrameRate",Rate);
            PlayerPrefs.SetInt("SunRenderScale",Scale);
            PlayerPrefs.SetInt("SunShadows",Shadows);
            PlayerPrefs.SetInt("SunAntialiasing",Smoothing);
            PlayerPrefs.SetInt("SunGlow",Bloom?1:0);
            PlayerPrefs.Save();
        }

        public void Dispose()
        {
            ConfineForEdges(false);
            if(pipeline)pipeline.renderScale=originalScale;
            QualitySettings.vSyncCount=originalSync;
            Application.targetFrameRate=originalRate;
        }
    }

    internal sealed partial class IslandCamera
    {
        internal void SetVisualQuality(int shadows,int smoothing,bool glow)
        {
            if(sunLight)sunLight.shadows=shadows==2?LightShadows.Soft:shadows==1?LightShadows.Hard:LightShadows.None;
            if(Camera.TryGetComponent(out UniversalAdditionalCameraData data))
                data.antialiasing=smoothing==2?AntialiasingMode.SubpixelMorphologicalAntiAliasing:
                    smoothing==1?AntialiasingMode.FastApproximateAntialiasing:AntialiasingMode.None;
            daylight?.SetGlow(glow);
        }
    }
}
