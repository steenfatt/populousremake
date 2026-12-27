using System;
using UnityEngine;
using static PopulousRemake.SunPaint;

namespace PopulousRemake
{
    internal sealed partial class IslandHud
    {
        private bool choosePath,openPath,findPath,focusPath=true;
        private string pathNotice;

        // Run modal operations outside OnGUI so the text edit, mouse release
        // and any window focus change are finished before the scene loads.
        internal void ReadLocation()
        {
            if(findPath)
            {
                findPath=false;
                pathNotice=null;
                game.FindInstallation();
                focusPath=true;
                return;
            }
            if(choosePath)
            {
                choosePath=false;
                try
                {
                    string path=LocalGameDialog.Pick();
                    if(!string.IsNullOrWhiteSpace(path))
                    {
                        game.Folder=path;
                        openPath=true;
                    }
                }
                catch(Exception e)
                {
                    pathNotice="The file picker could not open. Paste the path instead.";
                    Debug.LogWarning("Local file picker: "+e.Message);
                }
                focusPath=true;
            }
            if(!openPath)return;
            openPath=false;
            pathNotice=null;
            game.Open(game.Folder);
            focusPath=true;
        }

        private void DrawSunLocation(float w,float h)
        {
            DrawDawn(w,h);
            float x=w*.745f;
            DrawMast(x,h*.5f-357,"First-time setup");
            var r=SunWindow(x,h*.5f+107,668,486,"Find your installation",seal:false);
            void Step(int number, float y, string text)
            {
                paint.Label(new Rect(r.x+28,r.y+y,38,54),number.ToString(),24,Shine,TextAnchor.MiddleCenter,true);
                paint.Label(new Rect(r.x+75,r.y+y,number==3?562:415,54),text,18,White,TextAnchor.MiddleLeft,false,true,true);
            }
            Step(1,91,"Install Populous: The Beginning from GOG.");
            if(SunKey(new Rect(r.xMax-177,r.y+95,144,46),"Open GOG",false,true,17))
                Application.OpenURL(GameInstallation.GogUrl);
            Step(2,151,"Install Enhanced Edition 1.5 (build 4752)\nin the same folder as the GOG game.");
            if(SunKey(new Rect(r.xMax-177,r.y+155,144,46),"Open PopRe",false,true,17))
                Application.OpenURL(GameInstallation.PatchUrl);
            Step(3,211,Application.platform == RuntimePlatform.OSXPlayer || Application.platform == RuntimePlatform.OSXEditor
                ? "Browse to the updated game data folder (or paste its path)."
                : "Click Find again, or browse to pop3_x64.exe.");
            var entry=new Rect(r.x+32,r.y+271,r.width-64,50);
            const string field="sun-local-game";
            var input=Event.current;
            bool enter=input.type==EventType.KeyDown && input.keyCode is KeyCode.Return or KeyCode.KeypadEnter;
            if(enter)input.Use();
            var edited=EditSunField(entry,field,game.Folder,32767,ref focusPath);
            if(edited!=game.Folder)pathNotice=string.Empty;
            game.Folder=edited;
            bool ready=!string.IsNullOrWhiteSpace(game.Folder);
            string info=pathNotice??game.LoadError;
            if(!string.IsNullOrEmpty(info))
            {
                if(info.Length>133)info=info.Substring(0,130)+"...";
                paint.Label(new Rect(r.x+32,r.y+325,r.width-64,61),info,16,Shine,TextAnchor.MiddleCenter,false,true,true);
            }
            else paint.Label(new Rect(r.x+25,r.y+335,r.width-50,42),"Paste the game folder here and click Continue.",16,Silver);
            var bottom=r.yMax-89;
            if(SunKey(new Rect(r.x+32,bottom,85,52),"Quit",false,true,17))Application.Quit();
            if(SunKey(new Rect(r.x+125,bottom,146,52),"Find again",!ready,true,17))findPath=true;
            if(SunKey(new Rect(r.x+279,bottom,92,52),"Paste",false,true,17))
            {
                game.Folder=GUIUtility.systemCopyBuffer?.Trim()??string.Empty;
                pathNotice=string.Empty;
                focusPath=true;
            }
            if(LocalGameDialog.Available && SunKey(new Rect(r.x+379,bottom,110,52),"Browse",false,true,17))
                choosePath=true;
            if((SunKey(new Rect(r.x+497,bottom,139,52),"Continue",ready,ready,17) || enter) && ready)
            {
                GUI.FocusControl(null);
                openPath=true;
            }
        }
    }
}
