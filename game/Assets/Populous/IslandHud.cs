using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PopulousRemake
{
    internal sealed partial class IslandHud : IDisposable
    {
        private const float Width = 172;
        private const float MapSize = 144;
        private Rect MapRect => Modern ? CompassRect(Screen.height/Scale) : game.Sim?.IsFourTribeMatch == true ? new Rect(-1,-1,InfernoWidth,InfernoWidth) : new Rect((Width - MapSize) / 2 - 2, 49, MapSize, MapSize);
        private static readonly int[] MapSpans = { 32, 50, 96 };
        private const int DefaultMapZoom = 1;
        private const float MapRadiusSquared = .21f;
        private const int MapResolution = 128;
        internal static float Scale => Modern ? Mathf.Clamp(Mathf.Min(Screen.height/806f,Screen.width/1416f),.35f,4f) : activeWidth == InfernoWidth ? Mathf.Min(Screen.height/675f,Screen.width/470f) : Mathf.Clamp(Mathf.Min(Screen.height / 630f, Screen.width / 900f), 0.55f, 1.5f);
        private static float activeWidth = Width;
        internal static float PixelWidth => Modern ? 0 : activeWidth * Scale;
        internal bool ShowControls;
        internal bool ShowNetwork;
        internal bool ShowRoster;
        private int rosterPage;
        private bool showModeSwitch, chooserHasQuickSave, chooserHasNamedSave;
        internal bool ShowModeSwitch
        {
            get => showModeSwitch;
            private set
            {
                if(value && !showModeSwitch)
                {
                    chooserHasQuickSave=game.HasInfernoSave;
                    chooserHasNamedSave=false;
                    for(int slot=1;slot<=IslandSession.NamedInfernoSlots && !chooserHasNamedSave;slot++)
                        chooserHasNamedSave=game.HasSlot(slot);
                }
                showModeSwitch=value;
            }
        }
        internal bool DialogOpen => defeatOpen || speaking || (Modern && ShowLevelStatus) || SystemMenuOpen || BookOpen || showNarrative || showInfernoMenu || ShowControls || ShowNetwork || ShowRoster || ShowModeSwitch;
        internal bool DraggingMap { get; private set; }
        internal bool BuildingsOpen;
        // Remember who will be affected. A guest arriving or leaving cancels confirmation.
        private bool? restartWithGuest;
        private string endpoint;
        private float copiedAddressUntil;
        private TrainingHut pressedTrainingHut;
        private (TrainingHut hut, string text, float until) trainingNotice;
        private readonly IslandSession game;
        private readonly Texture2D stone, mapTex, pingRing, orderFlags, rallyStandard, rallyReticles;
        private readonly Color32[] mapPixels = new Color32[MapResolution * MapResolution];
        private readonly int[] mapRowInset = new int[MapResolution];
        private float radarHeading;
        private Vector2 radarRight=Vector2.right,radarUp=Vector2.up;
        private readonly Color32[] mapColors = new Color32[761];
        private readonly List<(TrainingHut site, bool complete)> mapHuts = new();
        private static readonly Color32 MapHutColor = new Color32(255, 181, 133, 255);
        private static readonly string[] HutFoundationSymbol =
        {
            " ###   ### ", "#+++# #+++#", "#+++# #+++#", "#++#   #++#", " ##     ## ", "           ",
            " ##     ## ", "#++#   #++#", "#+++# #+++#", "#+++# #+++#", " ###   ### "
        };
        private static readonly string[] HutReadySymbol =
        {
            "     #     ", "    #+#    ", "   #+++#   ", "  #+++++#  ", " #+++++++# ", "#+++++++++#",
            " #+++++++# ", " #++###++# ", " #++# #++# ", " #++# #++# ", "  ##   ##  "
        };
        private WorldMap renderedMap;
        private uint renderedRevision;
        private Vector2 renderedCenter;
        private Vector2 mapCenter;
        // Clicks and overlays use the scale of the last painted map, even if a wheel event is pending.
        private float MapSpan { get; set; } = MapSpans[DefaultMapZoom];
        private float requestedMapZoom = DefaultMapZoom;
        private int RequestedMapIndex => Mathf.RoundToInt(requestedMapZoom);
        private Vector2Int? rallyAimCell;
        private bool rallyAimValid;
        private float nextMap;
        private GUIStyle label, orderTitle, orderDetail, panelFace;
        private static readonly Color Dark = new Color32(49, 32, 21, 255);
        private static readonly Color Ink = new Color32(50, 32, 18, 255);
        private static readonly Color Light = new Color32(251, 224, 156, 255);
        private static readonly Color Gold = new Color32(180, 126, 54, 255);
        private static readonly Color Blue = new Color32(33, 64, 101, 255);
        private static readonly Color Paper = new Color32(255, 242, 206, 255);
        private static readonly Color Jade = new Color32(143, 228, 192, 255);
        private static readonly Color WaitingOrder = new Color32(255, 198, 93, 255);
        private static readonly Color OwnPing = new Color32(116, 226, 255, 255);
        private static readonly Color PartnerPing = new Color32(255, 180, 77, 255);
        private static readonly Color32 OrderGold = new Color32(255, 211, 118, 255);
        private static readonly Color32 RallyLilac = new Color32(213, 181, 255, 255);
        private static readonly Color32 RallyLand = new Color32(165, 229, 222, 255);
        private static readonly Color32 RallyWater = new Color32(255, 152, 122, 255);
        private static readonly Color32 EnemyLife = new Color32(245, 146, 108, 255);
        private static readonly Color32 LifeTrack = new Color32(94, 76, 61, 255);
        private static readonly string[] CameraViewKeys = { "F2", "F3", "F4" };
        private SimUnit VisiblePartnerOrder => !game.Guide || DialogOpen || game.Targeting || game.PlacingHut ? null : game.PartnerWithOrder;

        internal IslandHud(IslandSession session)
        {
            game = session;
            endpoint = session.LastJoinedAddress;
            stone = new Texture2D(64, 64, TextureFormat.RGB24, false);
            stone.wrapMode = TextureWrapMode.Repeat;
            var pixels = new Color32[64 * 64];
            for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
            {
                float grain = Mathf.PerlinNoise(x * .17f, y * .17f) * .55f +
                    Mathf.PerlinNoise(x * .71f + 11, y * .71f) * .45f;
                pixels[y * 64 + x] = Color.Lerp(new Color32(161, 111, 53, 255),
                    new Color32(226, 182, 100, 255), grain);
            }
            stone.SetPixels32(pixels); stone.Apply(false, true);
            mapTex = new Texture2D(MapResolution, MapResolution, TextureFormat.RGBA32, false);
            mapTex.filterMode = Modern ? FilterMode.Bilinear : FilterMode.Point;
            mapTex.wrapMode = TextureWrapMode.Clamp;
            PrepareMapPixels();
            pingRing = MakePingRing();
            orderFlags = MakeOrderFlags();
            rallyStandard = MakeRallyStandard();
            rallyReticles = MakeRallyReticles();
            routeReticles = MakeRouteReticles();
        }

        private static Texture2D MakeRallyReticles()
        {
            const int size = 15;
            var texture = new Texture2D(2 * size, size, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size * 2];
            for (int shape = 0; shape < 2; shape++)
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int dx = x - size / 2, dy = y - size / 2;
                int index = y * 2 * size + shape * size + x;
                if (Stroke(dx, dy, shape)) pixels[index] = shape == 0 ? RallyLand : RallyWater;
                else if (Stroke(dx - 1, dy, shape) || Stroke(dx + 1, dy, shape) ||
                         Stroke(dx, dy - 1, shape) || Stroke(dx, dy + 1, shape)) pixels[index] = (Color32)Dark;
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;

            static bool Stroke(int dx, int dy, int shape)
            {
                int x = Math.Abs(dx), y = Math.Abs(dy);
                int outer = Math.Max(x, y);
                if (shape == 1) return Math.Abs(x - y) <= 1 && outer <= 5;
                return x + y <= 1 || outer >= 4 && outer <= 5 && Math.Min(x, y) >= 2;
            }
        }

        private static Texture2D MakeRallyStandard()
        {
            // A forked hanging banner on a crossbar, with the tip of its staff at the marked cell.
            string[] rows =
            {
                "#############", "#+++++++++++#", "##+++++++++##", " #+++++++++# ",
                " #+++++++++# ", " #+++++++++# ", " #++++#++++# ", " #+++#+#+++# ",
                " #++# # #++# ", " #+# +#+ #+# ", " ##  +#+  ## ", "     +#+     ",
                "     +#+     ", "     +#+     ", "     +#+     ", "     ###     "
            };
            var texture = new Texture2D(13, 16, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[13 * 16];
            for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < rows[y].Length; x++)
                if (rows[y][x] != ' ') pixels[(15 - y) * 13 + x] = rows[y][x] == '+' ? RallyLilac : (Color32)Dark;
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private static Texture2D MakeOrderFlags()
        {
            // The two halves share a pole. The pointed fly signals movement and the square flag carries pause bars.
            const int width = 13, height = 16;
            var texture = new Texture2D(width * 2, height, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[width * 2 * height];
            for (int flag = 0; flag < 2; flag++)
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int edge = flag == 0 ? width - Math.Abs(2 * y - 7) : width - 1;
                bool cloth = y < 8 && x <= edge;
                if (!cloth && x > 2) continue;
                bool pole = x == 1 && y > 0 && y < height - 1;
                int lastGoldX = flag == 0 ? edge - 2 : edge - 1;
                bool fill = cloth && y > 0 && y < 7 && x > 1 && x <= lastGoldX;
                bool bars = flag == 1 && y >= 2 && y <= 5 && (x == 4 || x == 5 || x == 8 || x == 9);
                pixels[(height - 1 - y) * (width * 2) + flag * width + x] = (pole || fill) && !bars ? OrderGold : (Color32)Dark;
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private static Texture2D MakePingRing()
        {
            const int size = 32;
            var ring = new Texture2D(size, size, TextureFormat.RGBA32, false);
            ring.wrapMode = TextureWrapMode.Clamp;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float edge = Mathf.Abs(new Vector2(x - 15.5f, y - 15.5f).magnitude - 12.5f);
                float core = Mathf.Clamp01(2.1f - edge);
                pixels[y * size + x] = new Color(core, core, core, Mathf.Clamp01(3.5f - edge));
            }
            ring.SetPixels32(pixels);
            ring.Apply(false, true);
            return ring;
        }

        internal void ResetMap()
        {
            arenaIsland=previousResult=null;
            defeatOpen=Spectating=resultDismissed=false;
            ForgetInspectedPerson();
            ShowLevelStatus=false;
            CloseSystemMenu(false);
            CancelMapDrag();
            requestedMapZoom = game.Sim?.IsFourTribeMatch == true ? MapSpans.Length - 1 : DefaultMapZoom;
            renderedMap = null;
            nextMap = -1;
            BuildingsOpen = false;
            islandNotices.Clear();
            ResetReports();
            showNarrative=false;
            currentBattles.Clear();
            ongoingBattles.Clear();
            lastNoticeScan=-1;
            previousWorshipTribes=0;
            ResetBook();
            followersOpen = nearbyFollowers = WorldView = globeDragging = false;
            journey=0;
            ShowModeSwitch = false;
            ShowRoster = false;
            rosterPage = 0;
            restartWithGuest = null;
            pressedTrainingHut = null;
            trainingNotice = default;
        }

        internal void CancelMapDrag()
        {
            if (!DraggingMap) return;
            DraggingMap = false;
            nextMap = -1;
        }

        internal void BeginArena()
        {
            CancelMapDrag();
            WorldView = globeDragging = ShowRoster = false;
            journey=0;
            if (QueryActive) ResetBook();
        }

        internal void CloseDialogs()
        {
            CloseSystemMenu(true);
            if (ShowNetwork) game.CancelPendingJoin();
            ResetBook();
            showInfernoMenu = false;
            showNarrative = false;
            ShowControls = ShowNetwork = ShowRoster = ShowModeSwitch = false;
            if(Modern)ShowLevelStatus=false;
        }

        private static Rect CombatPanelRect(float width) => new Rect(width - 252, 20, 232, 102);

        internal bool CombatPanelContains(Vector2 screenPoint)
        {
            float scale = Scale;
            var point = new Vector2(screenPoint.x, Screen.height - screenPoint.y) / scale;
            if (Modern) return SunContains(point,Screen.width/scale,Screen.height/scale);
            if (game.Sim?.IsFourTribeMatch == true &&
                (InfernoMenuButton(Screen.height/scale).Contains(point) ||
                 NoticeTabContains(InfernoMenuButton(Screen.height/scale),point) ||
                 BuildingQueryContains(point) || PersonQueryContains(point) || HeadPrayerContains(point) || SchoolPanelContains(point) ||
                 (game.Sim.SkirmishEnded && VerdictRect().Contains(point)))) return true;
            if (DialogOpen || !game.Guide) return false;
            return CombatPanelRect(Screen.width / scale).Contains(point) && game.FindCombatant(out _) >= 0;
        }

        internal void Draw()
        {
            if (label == null) label = new GUIStyle(GUI.skin.label);
            var input = Event.current;
            if (game.CameraOwnsPointer && !DialogOpen && input.button <= 1 &&
                (input.type == EventType.MouseDown || input.type == EventType.MouseDrag || input.type == EventType.MouseUp))
                input.Use();
            activeWidth = game.Sim?.IsFourTribeMatch == true ? InfernoWidth : Width;
            float s = Scale;
            var previous = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1));
            float height = Screen.height / s;
            float width = Screen.width / s;
            if (Modern) { paint??=new SunPaint(); paint.ReadyLetters(); }
            if (Modern && game.InHarbour) DrawHarbour(width,height);
            else if (Modern && game.LoadingInferno) DrawSunLoading(width,height);
            else if (game.LoadingInferno) DrawInfernoLoadProgress(width,height);
            else if (AtTitle) DrawSunMenu(width,height);
            else if (game.Sim == null && Modern) DrawSunLocation(width,height);
            else if (game.Sim == null) DrawLocation(width, height);
            else
            {
                var networkBox = new Rect((width + Width - 360) / 2, (height - 265) / 2, 360, 265);
                var networkButton = new Rect(networkBox.x + 18, networkBox.y + 168, 135, 29);
                // A handshake or Escape can close the pending view while Cancel join is held.
                // Reserve its mouse capture before any controls that change with the island.
                if (ReadSidebarButton(Modern ? SunCancelJoin(width,height) : networkButton, ShowNetwork && game.PendingJoinAddress != null))
                    game.CancelPendingJoin();
                if (!game.ArenaView) DrawBattlefield(width, height, s);
                else if(Modern) DrawArena(width,height);
                else if (!DialogOpen && game.Sim.TickNumber % 6 >= 3)
                {
                    // Font 3 spells ARMAGEDDON in 110 x 19 physical pixels in EE.
                    var caption = new Rect(0, height - 19 / s, 110 / s, 19 / s);
                    if (!game.Art.DrawVerdictLine(caption, "ARMAGEDDON", 1 / s))
                        Text(caption, "ARMAGEDDON", 12, Paper, false, false, TextAnchor.MiddleLeft);
                }
                if (DialogOpen && !showNarrative) Fill(new Rect(0, 0, width, height), new Color(0f, 0f, 0f, .30f));
                if (defeatOpen) DrawDefeat(width,height);
                else if (Modern && (SystemMenuOpen || ShowModeSwitch || showInfernoMenu || ShowControls)) DrawSunMenu(width,height);
                else if (SystemMenuOpen) DrawSystemMenu(width,height);
                else if (showNarrative) DrawNarrative();
                else if (BookOpen) DrawEncyclopaedia(width,height);
                else if (showInfernoMenu) DrawInfernoMenu(width,height);
                else if (ShowModeSwitch) DrawModeSwitch(width, height);
                else if (Modern && ShowNetwork) DrawSunNetwork(width,height);
                else if (ShowNetwork) DrawNetwork(networkBox, networkButton);
                else if (ShowControls) DrawControls(width, height);
                else if (Modern && ShowRoster) DrawSunRoster(width,height);
                else if (ShowRoster) DrawRoster(width, height);
                else if (Modern && ShowLevelStatus)DrawSunResults(width,height);
                else if (Modern && game.Sim.SkirmishEnded) DrawSunVerdict(width,height);
                else if (game.Sim.IsFourTribeMatch && game.Sim.SkirmishEnded) DrawInfernoVerdict();
                else if (game.Sim.SkirmishEnded)
                    DrawWorldNotice(width, height, 284, game.Sim.SkirmishWon ?
                        "Victory · Dakini tribe defeated" :
                        "Defeat · Your tribe has fallen");
                // The skirmish rail, targeting icons and world markers already
                // carry this information. Keep help banners on teaching islands.
                else if (!Coastal && !game.ArenaView)
                {
                    if (game.PreviewState != RoutePreviewState.None)
                    {
                        var style = PreviewStyle(game.PreviewState);
                        DrawWorldNotice(width, height, 208, style.text, style.color);
                    }
                    else if (game.CheckingRoute)
                        DrawWorldNotice(width, height, 208, "Checking route…", RouteBlue);
                    else if (Modern && !ViewingWorld && DrawSunTargetStatus(width,height))
                    {
                        // A specific target message takes priority over general notices.
                    }
                    else if (game.ShowNoticeInWorld && game.Notice != null)
                        DrawWorldNotice(width, height, 284, game.Notice);
                    else if (Time.unscaledTime < trainingNotice.until && trainingNotice.hut == game.IdleTrainingHut)
                        DrawWorldNotice(width, height, 320, trainingNotice.text);
                    else if (game.Rig.ViewNotice is string notice) DrawWorldNotice(width, height, 236, notice);
                }
                if (!Modern && game.Sim.IsFourTribeMatch && !game.ArenaView && !DialogOpen) DrawInfernoTooltip(width,height);
                if (Modern && !DialogOpen && !game.ArenaView) DrawSunTooltip(width,height);
                if(game.Table!=null)DrawShoreHud(width,height);
                if (pausedForSystemMenu && !DialogOpen && !game.LoadingInferno) CloseSystemMenu(true);
            }
            GUI.matrix = previous;
        }

        private void DrawBattlefield(float width, float height, float s)
        {
            if (Modern) { DrawSunCourt(width,height,s); return; }
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && !DialogOpen;
            var combatPanel = CombatPanelRect(width);
            var viewFight = new Rect(combatPanel.x + 140, combatPanel.y + 7, 83, 24);
            int fighterCount = 0;
            int fighter = DialogOpen || !game.Guide ? -1 : game.FindCombatant(out fighterCount);
            if (ReadSidebarButton(viewFight, fighter >= 0))
            {
                game.FocusCombat();
                nextMap = -1;
            }
            if (WorldView) DrawWorldView(width,height);
            if (game.Sim.IsFourTribeMatch) DrawInfernoPanel(height);
            else DrawPanel(height);
            GUI.enabled = enabled;
            if (!WorldView)
            {
                DrawMarkers();
                DrawWorldFollowerMarkers();
            }
            if (!DialogOpen && game.SelectionBox is Rect box && Event.current.type == EventType.Repaint)
                DrawSelectionBox(box, s);
            if (!DialogOpen && fighter >= 0) DrawCombatPanel(combatPanel, viewFight, fighter, fighterCount);
            if (game.Sim.IsFourTribeMatch) DrawLevelStatus();
        }

        private void DrawWorldNotice(float width, float height, float noticeWidth, string notice, Color? stripe = null)
        {
            if (Modern) { SunNotice(width,height,notice,stripe); return; }
            var status = new Rect((width + Width - noticeWidth) / 2, height - 46, noticeWidth, 28);
            Fill(status, Dark);
            Fill(new Rect(status.x, status.y, 3, status.height), stripe ?? Jade);
            Text(Inset(status, 3), notice, 13, Paper, false, false, TextAnchor.MiddleCenter);
        }

        private static void DrawSelectionBox(Rect screen, float scale)
        {
            var box = new Rect(screen.xMin / scale, (Screen.height - screen.yMax) / scale,
                screen.width / scale, screen.height / scale);
            Color edge = Paper;
            Fill(new Rect(box.x, box.y, box.width, 1), edge);
            Fill(new Rect(box.x, box.yMax - 1, box.width, 1), edge);
            Fill(new Rect(box.x, box.y, 1, box.height), edge);
            Fill(new Rect(box.xMax - 1, box.y, 1, box.height), edge);
        }

        private void DrawModeSwitch(float width, float height)
        {
            var box = new Rect((width + Width - 320) / 2, (height - 145) / 2, 320, 145+(chooserHasQuickSave?31:0)+(chooserHasNamedSave?31:0));
            Fill(box, Gold);
            Fill(Inset(box, 2), Dark);
            bool skirmish = !game.Sim.IsSkirmish;
            Text(new Rect(box.x + 15, box.y + 10, 290, 23), skirmish ? "Dakini skirmish" : "The Journey Begins", 17, Paper, true);
            Text(new Rect(box.x + 15, box.y + 36, 290, 36), skirmish ?
                "Lead a landing party against the Dakini village with four charged spells." :
                "Leave the battle and start World 1 again at your tribeâ€™s reincarnation site.", 13, Paper, false, true);
            if (!game.Sim.IsFourTribeMatch && SimpleButton(new Rect(box.x + 15, box.y + 76, 290, 24), "Inferno   Â·   Four tribes"))
            {
                ShowModeSwitch = false;
                game.SwitchSoloMode(true);
            }
            DrawLoadSavedMatch(box);
            if (SimpleButton(new Rect(box.x + 15, box.yMax - 39, 110, 27), "Cancel")) ShowModeSwitch = false;
            if (SimpleButton(new Rect(box.xMax - 170, box.yMax - 39, 155, 27), skirmish ? "Start skirmish" : "Start World 1"))
            {
                ShowModeSwitch = false;
                game.SwitchSoloMode();
            }
        }

        private void DrawPanel(float height)
        {
            float bottom = height - 73;
            var finder = new Rect(100, bottom - 32, Width - 114, 26);
            bool hasSites = game.HasHutPlan && game.Sim.TrainingHuts.Count > 0;
            bool canFind = game.CanFindHut;
            var restartRow = new Rect(10, bottom + 32, Width - 24, 26);
            var pauseButton = new Rect(94, restartRow.y, 64, restartRow.height);
            if (ReadSidebarButton(finder, canFind)) game.FocusNextHut();
            if (ReadSidebarButton(pauseButton, game.CanPauseSolo)) game.ToggleSoloPause();
            var trainIdle = new Rect(10, 413, Width - 24, 24);
            var trainingHut = game.IdleTrainingHut;
            if (Event.current.type == EventType.MouseDown && Event.current.button == 0)
                pressedTrainingHut = trainIdle.Contains(Event.current.mousePosition) ? trainingHut : null;
            if (ReadSidebarButton(trainIdle, trainingHut != null) && trainingHut == pressedTrainingHut)
                trainingNotice = (trainingHut, game.TrainIdleBrave(trainingHut), Time.unscaledTime + 3.5f);
            if (Event.current.rawType == EventType.MouseUp || pressedTrainingHut != trainingHut) pressedTrainingHut = null;
            if (restartWithGuest.HasValue && (!game.IsNetworkHost || restartWithGuest.Value != game.NetworkReady ||
                DialogOpen || Keyboard.current?.escapeKey.wasPressedThisFrame == true ||
                (Event.current.rawType == EventType.MouseDown && !restartRow.Contains(Event.current.mousePosition))))
                restartWithGuest = null;
            DrawPanelStone(new Rect(0, 0, Width - 3, height), 706);
            Fill(new Rect(Width - 4, 0, 2, height), Gold);
            Fill(new Rect(Width - 2, 0, 2, height), Dark);
            Fill(new Rect(0, 0, Width - 4, 42), Dark);
            string mode = game.Sim.IsSkirmish ? "SKIRMISH" : "WORLD 1";
            Text(new Rect(10, 2, 80, 15), game.SoloPaused ? "PAUSED" : mode, 10, Light, true);
            Inscription(new Rect(9, 19, Width - 20, 23), game.Sim.Prison!=null ? "Incarcerated" : game.Sim.IsFourTribeMatch ? "Inferno" :
                game.Sim.IsSkirmish ? "Dakini Village" : "The Journey Begins");
            if (game.CanPauseSolo && game.PendingJoinAddress == null &&
                SimpleButton(new Rect(92, 1, 66, 19), game.Sim.IsSkirmish ? "World 1" : "Skirmish"))
                ShowModeSwitch = true;
            DrawMap(MapRect);

            DrawTribeTabs();
            string shamanLabel = game.Sim.ShamanReturnTurn is int returning ?
                $"Returns {Mathf.CeilToInt((returning - game.Sim.TickNumber) / (float)IslandSimulation.TicksPerSecond)}s" : "Shaman";
            UnitButton(new Rect(9, 232, 73, 70), UnitRole.Shaman, shamanLabel, "1");
            string braveName = game.SelectionCount == 1 && game.Selected != UnitRole.Shaman ?
                $"{game.Selected} {game.SelectedBraveNumber}" : game.Sim.MyPeopleCount == 1 ? "Brave" : "Followers";
            string braveKey = game.Sim.MyPeopleCount == 1 ? "2" : $"2â€“{Mathf.Min(9,game.Sim.MyPeopleCount + 1)}";
            UnitButton(new Rect(85, 232, 73, 70), UnitRole.Brave, braveName, braveKey);
            var strip = new Rect(8, 306, Width - 20, 25);
            DrawPanelStone(strip, 700);
            string title = BuildingsOpen ? "BUILDINGS" : "SPELLS";
            bool idleFinder = game.CanFindIdleBraves && game.IdleBraveCount > 0;
            Inscription(new Rect(strip.x + 5, strip.y, idleFinder ? 75 : strip.width - 10, strip.height), title, true);
            if (idleFinder && SimpleButton(new Rect(strip.xMax - 67, strip.y + 2, 64, 21), $"{game.IdleBraveCount} idle   F"))
                game.FindIdleBrave();
            var lightningHead = game.Sim.LightningHead;
            bool skirmish = game.Sim.IsSkirmish;
            bool showLightning = skirmish || lightningHead != null && (game.ShowMiddleIsland || game.Sim.LightningCharges > 0 ||
                lightningHead.Worshippers > 0 || lightningHead.Progress > 0 || lightningHead.RewardPending);
            if (BuildingsOpen) { pointedSpell = null; DrawBuildingPanel(); }
            else DrawSpellRack(showLightning);
            bool canStop = game.CanStopSelectedOrder;
            float ordersY = BuildingsOpen ? 424 : skirmish ? 401 + SpellRowHeight : 401;
            if (trainingHut != null)
            {
                DrawButtonFrame(trainIdle, false, true);
                Text(Inset(trainIdle, 3), "Train idle Brave", 12, Ink, true, false, TextAnchor.MiddleCenter);
                ordersY = trainIdle.yMax + 4;
            }
            float footerTop = bottom - (restartWithGuest.HasValue || game.IsNetworkHost || game.IsNetworkGuest ? 67 : 32);
            float ordersHeight = canStop ? Mathf.Clamp(footerTop - ordersY - 4, 80, 108) : 80;
            Rect orders = new Rect(9, ordersY, Width - 22, ordersHeight);
            DrawPanelStone(orders, 700);
            Fill(Inset(orders, 2), new Color(.11f, .065f, .04f, .83f));
            DrawOrderStatus(orders, canStop);
            if (canStop && SimpleButton(new Rect(orders.x + 6, orders.yMax - 27, orders.width - 12, 23), "Stop order   X"))
                game.StopSelectedOrder();
            if (restartWithGuest.HasValue)
                Text(new Rect(11, bottom - 67, Width - 24, 34), restartWithGuest.Value ?
                    "Restart the crossing for both players?" : "Start a fresh crossing?", 12, Ink, true, true);
            else if (game.NetworkReady && !game.PeerResponsive)
            {
                var status = new Rect(10, bottom - 67, Width - 24, 32);
                Fill(status, Dark);
                Fill(new Rect(status.x, status.y, 3, status.height), PartnerPing);
                Text(new Rect(status.x + 8, status.y, status.width - 13, status.height),
                    game.NetworkStatus, 12, Paper, true, true, TextAnchor.MiddleLeft);
            }
            else if (!DialogOpen && game.ActivePing(true).HasValue)
            {
                var hint = new Rect(10, bottom - 67, Width - 24, 32);
                Fill(hint, Dark);
                var key = new Rect(hint.x + 6, hint.y + 6, 20, 20);
                Fill(key, PartnerPing);
                Text(key, "G", 12, Ink, true, false, TextAnchor.MiddleCenter);
                Text(new Rect(key.xMax + 3, hint.y, hint.width - 32, hint.height),
                    "View teammate ping", 12, Paper, false, false, TextAnchor.MiddleLeft);
            }
            else if (VisiblePartnerOrder is SimUnit partner)
                DrawPartnerOrderButton(new Rect(10, bottom - 67, Width - 24, 32), partner);
            else if (game.IsNetworkGuest || game.IsNetworkHost)
                Text(new Rect(11, bottom - 67, Width - 24, 34), game.NetworkStatus, 11, Ink, true, true);
            if (game.Sim.Prison!=null)
                Text(new Rect(10, bottom - 32, Width - 24, 26), game.Sim.MyShaman.Imprisoned ? "Shaman imprisoned" : "Shaman freed", 12, Ink, true);
            else if (game.Sim.IsSkirmish && !game.Sim.IsFourTribeMatch)
                Text(new Rect(10, bottom - 32, Width - 24, 26), $"Dakini remaining   {game.Sim.LivingEnemies} / {game.Sim.OtherPeople.Count}", 12, Ink, true);
            else if (!game.Sim.IsSkirmish && SimpleButton(new Rect(10, bottom - 32, hasSites ? 87 : Width - 24, 26), game.Guide ? "Hide guide" : "Show guide"))
                game.Guide = !game.Guide;
            if (hasSites)
            {
                DrawButtonFrame(finder, false, canFind);
                Text(Inset(finder, 3), "Find hut", 12, canFind ? Ink : Dark * .68f, true, false, TextAnchor.MiddleCenter);
            }
            if (SimpleButton(new Rect(10, bottom, 72, 26), "Controls"))
            { ShowControls = !ShowControls; ShowNetwork = false; }
            if (!game.Sim.IsSkirmish && SimpleButton(new Rect(86, bottom, 72, 26), "LAN co-op"))
            { ShowNetwork = !ShowNetwork; ShowControls = false; }
            if (game.IsNetworkGuest)
                Text(restartRow, "Host can restart", 12, Ink, false, false, TextAnchor.MiddleCenter);
            else if (restartWithGuest.HasValue)
            {
                if (SimpleButton(new Rect(restartRow.x, restartRow.y, 72, restartRow.height), "Cancel"))
                    restartWithGuest = null;
                if (SimpleButton(new Rect(86, restartRow.y, 72, restartRow.height), "Restart"))
                {
                    restartWithGuest = null;
                    game.Restart();
                }
            }
            else if (game.CanPauseSolo)
            {
                var restart = new Rect(restartRow.x, restartRow.y, 81, restartRow.height);
                if (SimpleButton(restart, "Restart")) game.Restart();
                DrawButtonFrame(pauseButton, game.SoloPaused, true);
                Text(pauseButton, game.SoloPaused ? "Resume" : "Pause", 12, game.SoloPaused ? Paper : Ink,
                    true, false, TextAnchor.MiddleCenter);
            }
            else if (SimpleButton(restartRow, "Restart crossing")) restartWithGuest = game.NetworkReady;
        }

        private void DrawCombatPanel(Rect panel, Rect viewFight, int index, int fighterCount)
        {
            Fill(panel, Gold);
            Fill(Inset(panel, 1), Dark);
            string title = fighterCount == 1 ? "In combat" : $"{fighterCount} allies fighting";
            Text(new Rect(panel.x + 10, panel.y + 6, 126, 24), title, 16, Paper, true, false, TextAnchor.MiddleLeft);
            DrawButtonFrame(viewFight, false, true);
            Text(Inset(viewFight, 2), "View fight   V", 12, Ink, true, false, TextAnchor.MiddleCenter);

            SimUnit unit = game.UnitAt(index);
            string name = index == 0 ? "Shaman" : $"{unit.Role} {index}";
            DrawLifeMeter(panel, 54, name, unit, Jade);
            DrawLifeMeter(panel, 85, $"Dakini {unit.AttackTarget.Role}", unit.AttackTarget, EnemyLife);
        }

        private void DrawLifeMeter(Rect panel, float y, string name, SimUnit unit, Color color)
        {
            var track = new Rect(panel.x + 10, panel.y + y, panel.width - 20, 6);
            float life = Mathf.Clamp01((float)unit.Life / unit.MaxLife);
            int percent = Mathf.Min(100, unit.Life * 100 / unit.MaxLife);
            float pixel = 1f / Scale;
            float fillWidth = life >= 1f ? track.width : Mathf.Clamp(track.width * life, pixel, track.width - pixel);
            Text(new Rect(track.x, track.y - 20, track.width - 50, 20), name, 13, Paper, true, false, TextAnchor.MiddleLeft);
            Text(new Rect(track.xMax - 48, track.y - 20, 48, 20), percent == 0 ? "<1%" : $"{percent}%",
                12, Paper, false, false, TextAnchor.MiddleRight);
            Fill(track, LifeTrack);
            Fill(new Rect(track.x, track.y, fillWidth, track.height), color);
        }

        private void DrawPartnerOrderButton(Rect rect, SimUnit partner)
        {
            if (PanelButton(rect, false, true))
            {
                game.FocusPartnerOrder();
                nextMap = -1;
            }
            bool waiting = partner.IsWaitingForRoute;
            DrawOrderFlag(new Vector2(rect.x + 8, rect.y + 25), 17, waiting);
            if (orderTitle == null)
            {
                orderTitle = new GUIStyle(GUIStyle.none) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
                orderTitle.normal.textColor = Ink;
                orderDetail = new GUIStyle(orderTitle) { fontSize = 11, fontStyle = FontStyle.Normal };
            }
            var title = new Rect(rect.x + 25, rect.y + 2, rect.width - 29, 15);
            GUI.Label(title, "View allyâ€™s order", orderTitle);
            GUI.Label(new Rect(title.x, rect.y + 16, title.width, 14), waiting ? "Waiting for a route" : "Walking", orderDetail);
        }

        private void DrawOrderStatus(Rect orders, bool canStop)
        {
            if (game.IsNetworkGuest && !game.PeerResponsive)
            {
                Text(new Rect(orders.x + 8, orders.y + 6, orders.width - 16, 20),
                    "New orders paused", 13, PartnerPing, true);
                Text(new Rect(orders.x + 8, orders.y + 27, orders.width - 16, 48),
                    "Give your next order when the host responds.", 12, Paper, false, true);
                return;
            }
            if (pointedSpell is IslandSpell spell)
            {
                var head = spell == IslandSpell.LandBridge ? game.Sim.Head : spell == IslandSpell.Lightning ? game.Sim.LightningHead : null;
                Inscription(new Rect(orders.x + 8, orders.y + 4, orders.width - 16, 21), SpellName(spell));
                string hint = game.IsNetworkGuest ? "The host controls the Shaman." : head?.RewardPending == true ?
                    "A shot is on its way." : $"Shots   {Charges(spell)} / {ShotLimit(spell)}";
                if (game.Sim.IsFourTribeMatch)
                    hint += game.Sim.IsChargingSpell((int)spell) ? "\nRight-click to pause charging." : "\nRight-click to charge.";
                Text(new Rect(orders.x + 8, orders.y + 29, orders.width - 16, 30), hint, 12, Paper, false, true);
                return;
            }
            for (int tab = 0; tab < 3; tab++)
            {
                if (!TabRect(tab).Contains(Event.current.mousePosition)) continue;
                string name = tab == 0 ? "Buildings" : tab == 1 ? "Spells" : "Followers";
                Inscription(new Rect(orders.x + 8, orders.y + 4, orders.width - 16, 22), name);
                string hint = tab == 0 ? (game.HasHutPlan ? "Choose a building plan." :
                    game.Sim.IsSkirmish ? "No plans in this battle." : "Learn a plan at the Vault.") :
                    tab == 1 ? "Choose a spell to cast." : "Inspect your tribe.   R";
                Text(new Rect(orders.x + 8, orders.y + 30, orders.width - 16, 36), hint, 12, Paper, false, true);
                return;
            }
            if (!game.Targeting && game.HoveredEnemyBuilding is DakiniBuilding building)
            {
                Inscription(new Rect(orders.x + 8, orders.y + 4, orders.width - 16, 22), building.Name);
                Text(new Rect(orders.x + 8, orders.y + 30, orders.width - 16, 17),
                    $"{building.Owner}   Â·   {Mathf.CeilToInt(100f * building.Durability / building.MaxDurability)}%", 12, Paper);
                return;
            }
            if (!BuildingsOpen && game.PointedSiteName is string siteName)
            {
                Inscription(new Rect(orders.x + 8, orders.y + 5, orders.width - 16, 22), siteName);
                if (game.PointingAtHome)
                    Text(new Rect(orders.x + 8, orders.y + 30, orders.width - 16, 36), "Your settlement", 12, Paper);
                return;
            }
            var selected = game.SelectedUnit;
            if (game.ChoosingRallyPoint)
            {
                bool unavailable = rallyAimCell.HasValue && !rallyAimValid;
                Text(new Rect(orders.x + 8, orders.y + 5, orders.width - 16, 23),
                    unavailable ? "Choose dry land" : "Place rally point", 13, unavailable ? RallyWater : RallyLilac, true);
                Text(new Rect(orders.x + 8, orders.y + 27, orders.width - 15, 51),
                    unavailable ? "New Warriors need a point on land." : rallyAimCell.HasValue ?
                    "Click to send new Warriors here." : "Click land on the island or minimap.", 12, Paper, false, true);
                return;
            }
            if (game.TrainingProgressHut is TrainingHut training)
            {
                DrawTrainingProgress(orders, training, selected, canStop);
                return;
            }

            var hut = game.DisplayedHut;
            bool showHut = BuildingsOpen && hut != null && (game.InspectingHut || selected.IsAlive && !selected.InCombat);
            var planHint = game.PlacingHut ? PlacementHint() : default;
            string status = game.PlacingHut ? planHint.title : game.Targeting ? $"Aim {SpellName(game.ArmedSpell)}" :
                showHut ?
                    (hut.Stage == 4 ? "Warrior Training Hut" : hut.Stage < 0 ? "Preparing the site" : "Building the hut") :
                game.SelectionCount == 0 ? "Select followers" : game.SelectionCount > 1 ? $"{game.SelectionCount} selected" :
                !selected.IsAlive ? "Follower lost" : selected.InCombat ? "Fighting the Dakini" :
                selected.BuildingTarget != null ? "Attacking a building" :
                selected == game.Sim.MyShaman && game.Sim.IsShamanCasting ? game.FollowerActivity(0) :
                game.Sim.Vault?.IsPraying(selected) == true ? "Learning at the Vault" :
                game.Sim.LightningHead?.IsPraying(selected) == true ?
                    $"Worshipping  {game.Sim.LightningHead.Progress} / {game.Sim.LightningHead.Threshold}" :
                game.Sim.Head?.IsPraying(selected) == true ? $"Worshipping  {game.Sim.Head.Progress} / 28" :
                selected.IsWaitingForRoute ? "Waiting for a route" : selected.IsMoving ? "Walking" :
                selected == game.Sim.MyShaman && game.Sim.BridgePhase != SpellPhase.Idle ? "Ground rising" :
                game.Sim.Vault?.PlanUnlocked == true ? "Hut plan learned" :
                game.Crossed && game.Sim.Vault == null ? "Crossing complete" : "Awaiting orders";
            Color statusColor = game.PlacingHut && game.HoveredHutPlacement is HutPlacementAssessment placement
                ? (placement.BlockedCells == 0 ? Jade : PartnerPing)
                : (game.Crossed ? Jade : Light);
            Text(new Rect(orders.x + 8, orders.y + 6, orders.width - 16, 20), status, 13, statusColor, true);
            string detail = game.PlacingHut ? planHint.detail :
                game.Targeting ? CastHint() :
                showHut ? HutDetail(hut) :
                game.SelectionCount == 0 ? "Click a follower or drag a box around a group." :
                game.SelectionCount > 1 ? (game.Notice ?? "Right-click to order this group.") :
                selected.InCombat ? $"Life   {selected.Life} / {selected.MaxLife}" :
                selected.BuildingTarget != null ? selected.BuildingTarget.Name :
                (game.ShowNoticeInWorld ? null : game.Notice) ?? (selected.IsWaitingForRoute ? "Will move when a route opens." :
                selected.IsMoving ? $"Moving to ({selected.GoalX}, {selected.GoalZ})." :
                game.Sim.IsFourTribeMatch ? "Right-click to move or act. Select a building plan to start your settlement." :
                game.Sim.Prison!=null ? (game.Sim.MyShaman.Imprisoned ? "Select Braves and right-click the Prison to free your Shaman." : "Your Shaman is free.") :
                game.Sim.IsSkirmish ? "Right-click a Dakini follower or hut to attack." :
                game.ShowMiddleIsland ? MiddleIslandHint() : game.Crossed ? "Your Brave is on the other island." :
                game.NeedsFirstCharge ? (game.Sim.Head.RewardPending ? "Land Bridge is being granted." :
                    game.Sim.Head.Worshippers > 0 ? "The Stone Head grants Land Bridge." : "Right-click the Stone Head with a follower.") :
                game.IsNetworkGuest || game.Selected == UnitRole.Brave ? "Right-click Far shore to send the Brave." :
                game.Sim.LandBridgeCharges == 0 ? "Send the Brave to the far shore." :
                game.Sim.CanCastLandBridge(IslandSession.FarShore.x, IslandSession.FarShore.y) ?
                    "Press L, then click the far shore." : "Right-click Near shore to move the Shaman.");
            float detailHeight = canStop ? orders.height - 59 : 50;
            Text(new Rect(orders.x + 8, orders.y + 27, orders.width - 16, detailHeight), detail, 12, Paper, false, true);
        }

        private (string title, string detail) PlacementHint()
        {
            if (game.HoveredHutPlacement is not HutPlacementAssessment site)
                return ("Place training hut", "Point at the ground to check a site. Right-click cancels.");
            var reasons = site.Reasons;
            if ((reasons & HutPlacementReason.OutsideTerritory) != 0)
                return ("Outside settlement", "Move the plan closer to your settlement.");
            if ((reasons & HutPlacementReason.Occupied) != 0)
                return ("Space reserved", "Move clear of buildings, plans and the home circle.");
            if ((reasons & HutPlacementReason.Scenery) != 0)
                return ("Scenery in the way", "Leave more room around nearby scenery.");
            if ((reasons & HutPlacementReason.Water) != 0)
                return ("Too close to water", "Move the marked tiles farther inland.");
            if ((reasons & HutPlacementReason.Steep) != 0)
                return ("Slope too steep", "Move the marked tiles onto flatter ground.");
            if (site.BlockedCells != 0)
                return ("Site unavailable", "Choose another site.");
            string detail = game.HutOrientation switch
            {
                0 => "Door faces north. Space turns. Click to place.",
                1 => "Door faces east. Space turns. Click to place.",
                2 => "Door faces south. Space turns. Click to place.",
                _ => "Door faces west. Space turns. Click to place."
            };
            return ("Ready to place", detail);
        }

        private string CastHint() => game.HoveredCastTarget switch
        {
            IslandSimulation.CastTarget.Available => "Click to cast. Right-click to cancel.",
            IslandSimulation.CastTarget.OutOfRange => "Out of reach. Move closer or cast from higher ground.",
            IslandSimulation.CastTarget.Blocked when !game.Sim.MyShaman.IsAlive => "Wait for the Shaman to return.",
            IslandSimulation.CastTarget.Blocked when Charges(game.ArmedSpell) == 0 =>
                "Earn another charge to cast this spell.",
            IslandSimulation.CastTarget.Blocked => "Wait for the current cast to finish.",
            _ => "Point at the island or water to choose a target."
        };

        private void DrawBuildingPanel()
        {
            var button = new Rect(10, 337, Width - 24, 39);
            if (PanelButton(button, game.PlacingHut, true)) game.ToggleHutPlan();
            var icon = game.Art.GetTrainingHutIcon(true, game.PlacingHut);
            if (icon != null) GUI.DrawTexture(new Rect(15, 341, 31, 30), icon, ScaleMode.ScaleToFit);
            Text(new Rect(51, 339, 100, 33), "Warrior\nTraining Hut", 12, game.PlacingHut ? Paper : Ink, true);
            var row = new Rect(10, 382, Width - 24, 29);
            if (game.PlacingHut)
            {
                if (SimpleButton(row, "Rotate Â· Space")) game.RotateHutPlan();
            }
            else if (game.DisplayedHut is TrainingHut hut)
            {
                bool canAssign = game.CanAssignSelectedBrave(hut);
                var left = new Rect(row.x, row.y, 71, row.height);
                var right = new Rect(row.x + 74, row.y, row.width - 74, row.height);
                if (game.ChoosingRallyPoint)
                {
                    bool canClear = hut.RallyPoint.HasValue;
                    if (SimpleButton(canClear ? left : row, "Cancel")) game.CancelTargeting();
                    if (canClear && SimpleButton(right, "Clear rally")) game.SetRallyPoint(null);
                }
                else if (game.RallyHut != null)
                {
                    if (canAssign && SimpleButton(left, "Train")) game.OrderHut(hut);
                    if (SimpleButton(canAssign ? right : row, hut.RallyPoint.HasValue ? "Move rally" : "Set rally"))
                        game.BeginRallyPoint();
                }
                else if (canAssign && SimpleButton(row, hut.Stage == 4 ? "Send Brave to train" : "Send Brave to build"))
                    game.OrderHut(hut);
            }
        }

        private static string HutDetail(TrainingHut hut)
        {
            if (hut.Stage < 4) return $"Wood   {hut.Wood} / 800\nWorkers   {hut.WorkerCount}";
            if (hut.RallyPoint is { } rally) return $"New Warriors rally at ({rally.x}, {rally.z}).";
            return "Select a Brave and right-click the hut to train a Warrior.";
        }

        private void DrawTrainingProgress(Rect card, TrainingHut hut, SimUnit selected, bool canStop)
        {
            float x = card.x + 8, width = card.width - 16;
            int place = hut.Queue.IndexOf(selected) + 1;
            string waiting = place > 0 ? $"Queue position {place} of {hut.QueuedCount}" : $"{hut.QueuedCount} waiting";
            if (hut.Trainee == null)
            {
                Text(new Rect(x, card.y + 6, width, 20), "Waiting to enter", 13, Light, true);
                Text(new Rect(x, card.y + 27, width, 18), waiting, 12, Paper);
                return;
            }

            string title = "Warrior training";
            for (int i = 0; i < game.Sim.MyPeopleCount; i++)
                if (game.Sim.MyPeople[i] == hut.Trainee) { title = $"Brave {i + 1} training"; break; }

            int mana = hut.TrainingMana;
            int goal = TrainingHut.RequiredTrainingMana;
            Text(new Rect(x, card.y + 5, width - 25, 20), title, 13, Light, true);
            Text(new Rect(x + width - 37, card.y + 5, 37, 20), $"{100 * mana / goal}%", 12, Jade, true, false, TextAnchor.UpperRight);
            // At short window heights the queue and Stop button take priority over the raw mana count.
            bool showMana = !canStop || card.height >= 94;
            float barY = card.y + (showMana ? 44 : 27);
            if (showMana)
                Text(new Rect(x, card.y + 25, width, 17), $"Mana  {mana} / {goal}", 12, Paper);
            Fill(new Rect(x, barY, width, 6), Blue);
            Fill(new Rect(x, barY, width * mana / goal, 6), Jade);
            Text(new Rect(x, barY + 7, width, 18), waiting, 12, Paper);
        }

        private string MiddleIslandHint()
        {
            if (game.HasHutPlan && game.Sim.TrainingHuts.Count == 0) return "Choose Buildings to place the Warrior Training Hut near home.";
            if (game.ReachedDakiniShore) return "Your tribe reached the Dakini shore.";
            if (!game.Sim.Vault.PlanUnlocked && game.Selected == UnitRole.Shaman)
                return "Right-click the Vault to learn the Warrior Training Hut plan.";
            if (!game.Sim.LightningHead.Depleted)
                return "Worship at the second Stone Head for Lightning.";
            if (game.Sim.LightningHead.RewardPending) return "The final Lightning shot is being granted.";
            return !game.Sim.Vault.PlanUnlocked ? "Send the Shaman to the Vault of Knowledge." :
                "Cast another Land Bridge from Near shore to Dakini shore.";
        }

        private void UnitButton(Rect rect, UnitRole unit, string name, string key)
        {
            bool active = unit == UnitRole.Shaman ? game.IsSelected(0) :
                game.SelectionCount > (game.IsSelected(0) ? 1 : 0);
            bool available = unit == UnitRole.Shaman ? game.Sim.MyShaman.IsAlive : game.Sim.MyLivingCount > 0;
            if (PanelButton(rect, active, available))
            {
                if (unit == UnitRole.Brave) game.SelectNextBrave();
                else game.Select(unit);
            }
            var portrait = game.Art.GetPortrait(unit == UnitRole.Brave && game.Selected != UnitRole.Shaman ? game.Selected : unit);
            var well = new Rect(rect.center.x - 19, rect.y + 5, 38, 40);
            Fill(well, active ? Light : Gold);
            Fill(Inset(well, 1), new Color32(38, 27, 24, 255));
            if (portrait != null) GUI.DrawTexture(Inset(well, 2), portrait, ScaleMode.ScaleToFit);
            Text(new Rect(rect.x + 2, rect.y + 45, rect.width - 4, 20),
                name, name.Length > 9 ? 10 : 12, Ink, true, false, TextAnchor.MiddleCenter);
            if (available) Text(new Rect(rect.xMax - 22, rect.y + 4, 18, 12), key, 9, Ink, true, false, TextAnchor.MiddleRight);
        }

        private static bool ReadSidebarButton(Rect rect, bool available)
        {
            // Allocate before the training and order controls, which can change while the button is held.
            int id = GUIUtility.GetControlID(FocusType.Passive, rect);
            Event input = Event.current;
            if (!available || !GUI.enabled || input.rawType == EventType.Ignore || input.rawType == EventType.MouseLeaveWindow)
            {
                if (GUIUtility.hotControl == id) GUIUtility.hotControl = 0;
                return false;
            }
            if (input.button != 0) return false;
            if (input.type == EventType.MouseDown && GUIUtility.hotControl == 0 && rect.Contains(input.mousePosition))
            {
                GUIUtility.hotControl = id;
                input.Use();
            }
            else if (input.type == EventType.MouseUp && GUIUtility.hotControl == id)
            {
                GUIUtility.hotControl = 0;
                input.Use();
                return rect.Contains(input.mousePosition);
            }
            return false;
        }

        private bool PanelButton(Rect rect, bool active, bool enabled)
        {
            DrawButtonFrame(rect, active, enabled);
            return enabled && GUI.Button(rect, GUIContent.none, GUIStyle.none);
        }

        private void DrawButtonFrame(Rect rect, bool active, bool enabled, bool spellFace = false)
        {
            bool hover = enabled && GUI.enabled && rect.Contains(Event.current.mousePosition);
            int tile = spellFace ? (active ? 740 : hover ? 749 : 758) : (active ? 758 : hover ? 749 : 740);
            var face = game.Art?.PanelTile(tile);
            if (face != null)
            {
                if (Event.current.type == EventType.Repaint)
                {
                    panelFace ??= new GUIStyle { border = new RectOffset(6, 6, 5, 5) };
                    panelFace.normal.background = face;
                    panelFace.Draw(rect, GUIContent.none, false, false, false, false);
                    if (!enabled) Fill(Inset(rect, 2), new Color(.3f, .17f, .05f, .26f));
                }
                return;
            }
            Fill(rect, Dark);
            Fill(Inset(rect, 1), active ? Light : Gold);
            Fill(Inset(rect, 3), active ? Blue : Event.current.type != EventType.Layout && rect.Contains(Event.current.mousePosition) && enabled
                ? new Color32(241, 205, 131, 255) : new Color32(211, 171, 99, 255));
        }

        private bool SimpleButton(Rect r, string text)
        {
            bool click = PanelButton(r, false, true);
            Text(Inset(r, 3), text, 12, Ink, true, false, TextAnchor.MiddleCenter);
            return click;
        }

        private void PrepareMapPixels()
        {
            mapColors[0] = new Color32(39, 93, 111, 255);
            for (int h = 1; h < mapColors.Length; h++)
                mapColors[h] = Color.Lerp(new Color32(202, 180, 111, 255), new Color32(113, 113, 63, 255), h / 760f);

            // The circular rim is stationary. Only the interior of each row samples the world.
            for (int y = 0; y < MapResolution; y++)
            {
                mapRowInset[y] = MapResolution / 2;
                float dz = (y + .5f) / MapResolution - .5f;
                for (int x = 0; x < MapResolution; x++)
                {
                    float dx = (x + .5f) / MapResolution - .5f;
                    float radius = dx * dx + dz * dz;
                    if (radius <= .223f) mapRowInset[y] = Math.Min(mapRowInset[y], x);
                    else if (radius <= .25f) mapPixels[y * MapResolution + x] = Modern ? SunPaint.Deep : radius > .238f ? Dark : Light;
                }
            }
        }

        private void RefreshMapTerrain()
        {
            WorldMap map = game.Map;
            int hutCount = game.Sim.IsFourTribeMatch ? game.Sim.Dwellings.Count : game.HasHutPlan ? game.Sim.TrainingHuts.Count : 0;
            bool inferno=game.Sim.IsFourTribeMatch;
            float span=DraggingMap ? MapSpan : inferno && RequestedMapIndex==2 ? 104 : MapSpans[RequestedMapIndex];
            float heading=DraggingMap ? radarHeading : inferno ? game.Rig.Heading : 0;
            if (MapSpan==span && renderedMap==map && renderedRevision==map.HeightRevision && renderedCenter.Equals(mapCenter) &&
                radarHeading==heading && MapHutsMatch(hutCount)) return;

            MapSpan=span;
            radarHeading=heading;
            float a=heading*Mathf.Deg2Rad;
            radarRight=new Vector2(Mathf.Cos(a),-Mathf.Sin(a));
            radarUp=new Vector2(-radarRight.y,radarRight.x);
            float step=(float)MapSpan/MapResolution;
            for (int y=0;y<MapResolution;y++)
            {
                var row=mapCenter+radarUp*((y+.5f-MapResolution*.5f)*step);
                int inset=mapRowInset[y];
                for (int x=inset;x<MapResolution-inset;x++)
                {
                    var at=row+radarRight*((x+.5f-MapResolution*.5f)*step);
                    int tx=Mathf.RoundToInt(at.x),tz=Mathf.RoundToInt(at.y);
                    int index=y*MapResolution+x;
                    mapPixels[index]=inferno ? game.RadarColour(tx,tz) : mapColors[Math.Min(map.GetHeight(tx,tz),mapColors.Length-1)];
                }
            }
            mapHuts.Clear();
            for (int i = 0; i < hutCount; i++)
            {
                var hut = MapSite(i);
                mapHuts.Add((hut, hut.Complete));
                Color32 ink = game.Sim.IsFourTribeMatch ? TribeColour(game.Sim.Dwellings[i].Tribe) : MapHutColor;
                PaintMapHut(hut,ink);
            }
            mapTex.SetPixels32(mapPixels);
            mapTex.Apply(false);
            renderedMap = map;
            renderedRevision = map.HeightRevision;
            renderedCenter = mapCenter;
        }

        private TrainingHut MapSite(int index) => game.Sim.IsFourTribeMatch ? game.Sim.Dwellings[index].Construction : game.Sim.TrainingHuts[index];

        private static Color32 TribeColour(Tribe tribe) => tribe switch {
            Tribe.Blue => new Color32(88,168,255,255), Tribe.Matak => new Color32(78,195,78,255),
            Tribe.Chumara => new Color32(247,211,63,255), _ => new Color32(235,59,34,255)
        };

        private bool MapHutsMatch(int count)
        {
            if (mapHuts.Count != count) return false;
            for (int i = 0; i < count; i++)
                if (mapHuts[i].site != MapSite(i) || mapHuts[i].complete != MapSite(i).Complete) return false;
            return true;
        }

        private void PaintMapHut(TrainingHut hut, Color32 color)
        {
            // MapPoint uses GUI coordinates from the top. Texture rows count from the bottom.
            MapPoint(new Rect(0, 0, MapResolution, MapResolution), hut.X, hut.Z, out Vector2 point);
            var symbol = hut.Complete ? HutReadySymbol : HutFoundationSymbol;
            int left = Mathf.FloorToInt(point.x) - symbol[0].Length / 2;
            int top = MapResolution - 1 - Mathf.FloorToInt(point.y) + symbol.Length / 2;
            for (int row = 0; row < symbol.Length; row++)
            {
                int y = top - row;
                if (y < 0 || y >= MapResolution) continue;
                int start = Math.Max(0, mapRowInset[y] - left);
                int end = Math.Min(symbol[row].Length, MapResolution - mapRowInset[y] - left);
                for (int col = start; col < end; col++)
                {
                    char ink = symbol[row][col];
                    if (ink != ' ') mapPixels[y * MapResolution + left + col] = ink == '+' ? color : (Color32)Dark;
                }
            }
        }

        private void DrawMap(Rect r)
        {
            if (!game.Sim.IsFourTribeMatch) DrawPanelStone(new Rect(3, r.y - 4, Width - 10, r.height + 8), 700);

            if (Event.current.type == EventType.Repaint && (nextMap < 0 || Time.unscaledTime >= nextMap))
            {
                nextMap = Time.unscaledTime + .18f;
                // Keep the map under the pointer stationary until the drag ends.
                if (!DraggingMap) mapCenter = WorldView ? globeCenter : game.Rig.Focus;
                RefreshMapTerrain();
            }
            GUI.DrawTexture(r, mapTex);
            for (int i = 0; i < 4; i++)
            {
                var corner = game.Art.PanelTile(690 + i);
                if (corner != null) GUI.DrawTexture(new Rect(r.x + i % 2 * r.width / 2, r.y + i / 2 * r.height / 2,
                    r.width / 2, r.height / 2), corner);
            }
            if (!game.Sim.IsFourTribeMatch)
            {
                DrawMapZoomButton(new Rect(r.x - 4, r.yMax - 22, 24, 22), "âˆ’", 1);
                DrawMapZoomButton(new Rect(r.xMax - 20, r.yMax - 22, 24, 22), "+", -1);
            }
            UpdateRallyAim(r);
            if (Event.current.type == EventType.Repaint && (game.ShowWalkingRoute || game.PreviewStepCount > 0))
                DrawMapRoute(r, game.SelectedUnit);
            if (game.Sim.IsFourTribeMatch) DrawScannerWildmen(r);
            else DrawMapHeading(r);
            float northLabelX = r.center.x;
            if (!DialogOpen && Event.current.type == EventType.Repaint && game.RallyHut?.RallyPoint is { } rally &&
                MapPoint(r, rally.x, rally.z, out Vector2 rallyPoint))
                DrawRallyStandard(rallyPoint, 17, rallyPoint.y < r.y + 23);
            if (Event.current.type == EventType.Repaint && VisiblePartnerOrder is SimUnit partner &&
                MapPoint(r, partner.GoalX, partner.GoalZ, out Vector2 flagPoint))
            {
                // Near the rim, extend the flag into the map while keeping its pole at the destination.
                Vector2 radial = flagPoint - r.center;
                bool nearRim = radial.sqrMagnitude > (r.width * .5f - 22) * (r.width * .5f - 22);
                DrawOrderFlag(flagPoint, 16, partner.IsWaitingForRoute, nearRim && radial.x > 0, nearRim && radial.y < 0);
            }
            if (game.Guide && Event.current.type == EventType.Repaint && !game.PreviewingRoute && !game.PlacingHut &&
                game.SelectedDestination is Vector2Int goal)
            {
                bool waiting = game.SelectedUnit.IsWaitingForRoute;
                if (MapPoint(r, goal.x, goal.y, out Vector2 destination))
                    DestinationGlyph(destination, 8, waiting);
                else if (game.CanInspectOrder)
                {
                    Vector2 direction = (destination - r.center).normalized;
                    Vector2 tip = r.center + direction * (r.width * .5f - 3);
                    DrawChevron(tip, Mathf.Atan2(direction.x, -direction.y) * Mathf.Rad2Deg, waiting ? WaitingOrder : Jade);
                    DestinationGlyph(tip - direction * 6, 7, waiting);
                    // Give the north label room when the order points through it.
                    if (direction.y < 0 && Mathf.Abs(tip.x - r.center.x) < 13)
                        northLabelX = tip.x - 14;
                }
            }
            if (!game.Sim.IsFourTribeMatch) Text(new Rect(northLabelX - 7, r.y + 2, 15, 15), "N", 9, Paper, true, false, TextAnchor.MiddleCenter);
            MapDot(r, game.Sim.MyShaman, Color.white);
            for (int i = 0; i < game.Sim.MyPeopleCount; i++)
                MapDot(r, game.Sim.MyPeople[i], TribeColour(game.Sim.MyPeople[i].DisplayTribe));
            foreach (var enemy in game.Sim.OtherPeople)
                if (!enemy.IsInvisible) MapDot(r, enemy, TribeColour(enemy.DisplayTribe));
            if (game.Sim.IsFourTribeMatch) DrawScannerCompass(r);
            if (!DialogOpen && Event.current.type == EventType.Repaint)
            {
                if (rallyAimCell is Vector2Int aim && MapPoint(r, aim.x, aim.y, out Vector2 cursor))
                    DrawRallyReticle(cursor, 14);
                DrawMapPing(r, false);
                DrawMapPing(r, true);
                if (game.PreviewState != RoutePreviewState.None &&
                    MapPoint(r, game.PreviewDestination.x, game.PreviewDestination.y, out Vector2 preview))
                    DrawRouteReticle(preview, Mathf.Max(18, 17 / Scale));
            }
            ReadMapInput(r);
        }

        private void DrawMapZoomButton(Rect rect, string symbol, int step)
        {
            int target = RequestedMapIndex + step;
            bool available = target >= 0 && target < MapSpans.Length;
            if (ReadSidebarButton(rect, available && Application.isFocused && !game.CameraOwnsPointer && !DraggingMap))
                SetMapZoom(target);
            DrawButtonFrame(rect, false, available);
            Text(rect, symbol, 17, available ? Ink : new Color32(121, 98, 66, 255), true, false, TextAnchor.MiddleCenter);
        }

        private void SetMapZoom(float index)
        {
            requestedMapZoom = Mathf.Clamp(index, 0, MapSpans.Length - 1);
            if (MapSpans[RequestedMapIndex] != MapSpan) nextMap = -1;
        }

        internal void ScrollMap(Vector2 screenPointer, float steps)
        {
            Vector2 point = new Vector2(screenPointer.x, Screen.height - screenPointer.y) / Scale;
            if ((Modern || !game.Sim.IsFourTribeMatch || point.y<121) && renderedMap == game.Map && ChartOffset(point,MapRect,1).sqrMagnitude <= .25f)
            {
                if(Coastal)
                {
                    if(!DraggingMap)ChangeChartZoom(-Mathf.Clamp(steps,-2f,2f),point);
                }
                else SetMapZoom(requestedMapZoom - steps);
            }
        }

        private void UpdateRallyAim(Rect map)
        {
            rallyAimCell = null;
            if (!game.ChoosingRallyPoint || DialogOpen) return;
            Vector2 pointer = Coastal?HudPointer:Event.current.mousePosition;
            Vector2 offset = ChartOffset(pointer,map,MapSpan);
            if (offset.sqrMagnitude < MapSpan * MapSpan * MapRadiusSquared)
                rallyAimCell = game.MinimapCell(RadarTarget(offset));
            else if (pointer.x >= Width && pointer.x < Screen.width / Scale && pointer.y >= 0 && pointer.y < Screen.height / Scale)
                rallyAimCell = game.HoverCell;
            if (rallyAimCell is Vector2Int cell)
            {
                rallyAimValid = game.Sim.TryResolveRallyCell(cell.x, cell.y, out var destination);
                if (rallyAimValid) rallyAimCell = new Vector2Int(destination.x, destination.z);
            }
        }

        private Vector2 RadarTarget(Vector2 offset) => mapCenter+radarRight*offset.x-radarUp*offset.y;

        private void ReadMapInput(Rect map)
        {
            int id = GUIUtility.GetControlID(FocusType.Passive, map);
            Event input = Event.current;
            if (!GUI.enabled || GUIUtility.hotControl != id ||
                input.rawType == EventType.Ignore || input.rawType == EventType.MouseLeaveWindow)
                CancelMapDrag();
            if (!DraggingMap && GUIUtility.hotControl == id) GUIUtility.hotControl = 0;
            if (!GUI.enabled || renderedMap != game.Map || (!Modern && !DraggingMap && game.Sim.IsFourTribeMatch && input.mousePosition.y>=121)) return;

            // IMGUI reports the lower edge of the pointer's pixel on Windows.
            // Use the same device position as the final release and rally preview.
            Vector2 offset = ChartOffset(Coastal && Mouse.current!=null?HudPointer:input.mousePosition,map,MapSpan);
            float radiusSquared = MapSpan * MapSpan * MapRadiusSquared;
            if (!DraggingMap)
            {
                if (input.type != EventType.MouseDown || GUIUtility.hotControl != 0 ||
                    input.button > 1 || offset.sqrMagnitude >= radiusSquared) return;
                if (QueryHit(map,64)) return;
                if(Room!=null && input.button==0 && (input.alt || Keyboard.current?.altKey.isPressed==true))
                {
                    var mark=game.MinimapCell(RadarTarget(offset));
                    Room.MarkMap(mark.x,mark.y);
                    input.Use();
                    return;
                }
                bool shift = input.shift || Keyboard.current?.shiftKey.isPressed == true;
                if (input.button == 1)
                {
                    if (!Modern && game.Sim.IsFourTribeMatch && !shift) ToggleWorldView();
                    else game.RightClickMinimap(RadarTarget(offset), shift);
                    input.Use();
                    return;
                }
                if (game.AimingAdvance)
                {
                    game.AdvanceTo(game.MinimapCell(RadarTarget(offset)),shift);
                    input.Use();
                    return;
                }
                if (game.ChoosingRallyPoint)
                {
                    game.SetRallyPoint(game.MinimapCell(RadarTarget(offset)));
                    input.Use();
                    return;
                }
                if ((game.IsNetworkHost || game.IsNetworkGuest) && shift)
                {
                    game.PingMinimap(RadarTarget(offset));
                    input.Use();
                    return;
                }
                game.StopCameraFollow();
                DraggingMap = true;
                GUIUtility.hotControl = id;
            }
            else if (input.button != 0 || (input.type != EventType.MouseDrag && input.type != EventType.MouseUp))
                return;

            PanOnMap(offset);
            if (input.type == EventType.MouseUp)
            {
                CancelMapDrag();
                GUIUtility.hotControl = 0;
            }
            input.Use();
        }

        private void PanOnMap(Vector2 offset)
        {
            Vector2 target = RadarTarget(Vector2.ClampMagnitude(offset, MapSpan * Mathf.Sqrt(MapRadiusSquared)));
            if (WorldView) PanGlobe(target);
            else if(Coastal) game.Rig.Jump(Mathf.Repeat(target.x,game.Map.Size),Mathf.Repeat(target.y,game.Map.Size));
            else game.Rig.Center(Mathf.Repeat(target.x, game.Map.Size), Mathf.Repeat(target.y, game.Map.Size));
        }

        private bool MapPoint(Rect map, float x, float z, out Vector2 point)
        {
            float dx = WorldMap.Near(x, mapCenter.x) - mapCenter.x;
            float dz = WorldMap.Near(z, mapCenter.y) - mapCenter.y;
            var offset=new Vector2(dx,dz);
            point=map.center+new Vector2(Vector2.Dot(offset,radarRight)*map.width,-Vector2.Dot(offset,radarUp)*map.height)/MapSpan;
            return dx * dx + dz * dz < MapSpan * MapSpan * MapRadiusSquared;
        }

        private void MapDot(Rect map, SimUnit unit, Color color)
        {
            if (!unit.IsAlive || !MapPoint(map, unit.X, unit.Z, out Vector2 p)) return;
            if (game.Sim.IsFourTribeMatch)
            {
                if (unit.IsInsideHut || unit.Boat!=null) return;
                var ink=ScannerInk(unit.DisplayTribe);
                float pixel=map.width/124f;
                if (unit.Role==UnitRole.Shaman)
                {
                    for (int y=-3;y<=3;y++)
                    {
                        float half=3-Mathf.Abs(y);
                        Fill(new Rect(p.x-(half+.5f)*pixel,p.y+(y-.5f)*pixel,(2*half+1)*pixel,pixel),ink);
                    }
                }
                else Fill(new Rect(p.x-pixel,p.y-pixel,2*pixel,2*pixel),ink);
                return;
            }
            Fill(new Rect(p.x - 3, p.y - 3, 7, 7), Dark);
            Fill(new Rect(p.x - 2, p.y - 2, 5, 5), color);
        }

        private void DrawMapRoute(Rect map, SimUnit unit)
        {
            int size = game.Map.Size;
            bool preview = game.PreviewingRoute;
            int count = preview ? game.PreviewStepCount : unit.PreviewStepCount;
            for (int i = 0; i < count; i++)
            {
                int cell = preview ? game.PreviewStep(i) : unit.PreviewStep(i);
                if (!MapPoint(map, cell % size, cell / size, out Vector2 point)) continue;
                Fill(new Rect(point.x - 1.5f, point.y - 1.5f, 3, 3), Dark);
                Fill(new Rect(point.x - 1, point.y - 1, 2, 2), preview ? RouteBlue : Jade);
            }
        }

        private void DrawMapPing(Rect map, bool partner)
        {
            if (game.ActivePing(partner) is not Vector2Int cell) return;
            if (MapPoint(map, cell.x, cell.y, out var point))
                DrawPing(point, 16, partner);
            else if (partner)
            {
                var bearing = (point - map.center).normalized;
                var tip = map.center + bearing * (map.width * .5f - 4);
                DrawChevron(tip, Mathf.Atan2(bearing.x, -bearing.y) * Mathf.Rad2Deg, PartnerPing);
            }
        }

        private void DrawPing(Vector2 point, float diameter, bool partner)
        {
            Color tint = partner ? PartnerPing : OwnPing;
            float pulse = .5f - .5f * Mathf.Cos(game.PingAge(partner) * Mathf.PI * 2);
            float size = diameter * (1 + .32f * pulse);
            var previous = GUI.color;
            GUI.color = tint;
            GUI.DrawTexture(new Rect(point.x - size * .5f, point.y - size * .5f, size, size), pingRing);
            GUI.color = previous;
            var center = new Rect(point.x - 2.5f, point.y - 2.5f, 5, 5);
            Fill(center, Dark);
            Fill(Inset(center, 1), tint);
        }

        private void DrawOrderFlag(Vector2 pole, float height, bool waiting, bool left = false, bool below = false)
        {
            float width = height * (13f / 16f);
            var rect = new Rect(left ? pole.x - width + height / 16 : pole.x - height / 16,
                below ? pole.y : pole.y - height, width, height);
            var uv = new Rect((waiting ? .5f : 0) + (left ? .5f : 0), below ? 1 : 0, left ? -.5f : .5f, below ? -1 : 1);
            GUI.DrawTextureWithTexCoords(rect, orderFlags, uv);
        }

        private static void DestinationGlyph(Vector2 center, float size, bool waiting)
        {
            var old = GUI.matrix;
            GUI.matrix = old * Matrix4x4.TRS(center, Quaternion.Euler(0, 0, 45), Vector3.one);
            var bounds = new Rect(-size / 2, -size / 2, size, size);
            Fill(bounds, Dark);
            Fill(Inset(bounds, 1), waiting ? WaitingOrder : Jade);
            GUI.matrix = old;
            if (waiting)
            {
                Fill(new Rect(center.x - size * .22f, center.y - size * .24f, size * .15f, size * .48f), Dark);
                Fill(new Rect(center.x + size * .07f, center.y - size * .24f, size * .15f, size * .48f), Dark);
            }
            else Fill(new Rect(center.x - size * .12f, center.y - size * .12f, size * .24f, size * .24f), Dark);
        }

        private void DrawRallyStandard(Vector2 pole, float height, bool below)
        {
            float width = height * (13f / 16f);
            var rect = new Rect(pole.x - width / 2, below ? pole.y : pole.y - height, width, height);
            GUI.DrawTextureWithTexCoords(rect, rallyStandard, new Rect(0, below ? 1 : 0, 1, below ? -1 : 1));
        }

        private void DrawRallyReticle(Vector2 center, float size) =>
            GUI.DrawTextureWithTexCoords(new Rect(center.x - size / 2, center.y - size / 2, size, size), rallyReticles,
                new Rect(rallyAimValid ? 0 : .5f, 0, .5f, 1));

        private void DrawMarkers()
        {
            if (DialogOpen || game.PlacingHut) return;
            if (Event.current.type == EventType.Repaint && game.RallyHut?.RallyPoint is { } rally &&
                MarkerRects(new Vector2Int(rally.x, rally.z), "", false, out _, out Vector2 rallyPoint) &&
                rallyPoint.x < Screen.width / Scale)
                DrawRallyStandard(rallyPoint, 23, rallyPoint.y < 23);
            if (game.ChoosingRallyPoint)
            {
                if (Event.current.type == EventType.Repaint && rallyAimCell is Vector2Int aim &&
                    MarkerRects(aim, "", false, out _, out Vector2 cursor) && cursor.x < Screen.width / Scale)
                    DrawRallyReticle(cursor, 21);
                return;
            }
            if (game.Guide && game.ShowMiddleIsland)
            {
                if (!game.Sim.Vault.PlanUnlocked) Mark(game.Map.WarriorVault.Value, "Vault", Light, false);
                if (!game.Sim.LightningHead.Depleted) Mark(game.Map.LightningHead.Value, "Stone Head", Paper, true);
                if (game.ShowSecondChannel)
                {
                    Mark(IslandSession.SecondNearShore, "Near shore", Light, false);
                    Mark(IslandSession.DakiniShore, "Dakini shore", Paper, true);
                }
            }
            else if (game.Guide && !game.Crossed && !game.Sim.IsSkirmish)
            {
                if (game.NeedsFirstCharge)
                    Mark(game.Map.LandBridgeHead.Value, "Stone Head", Paper, true);
                else
                {
                    if (game.Sim.LandBridgeCharges != 0)
                        Mark(IslandSession.NearShore, "Near shore", Light, false);
                    Mark(IslandSession.FarShore, "Far shore", Paper, true);
                }
            }
            if (game.Targeting && !game.HasGamePointer && game.HoverCell.HasValue)
            {
                var cell = game.HoverCell.Value;
                var target = game.HoveredCastTarget;
                bool valid = target == IslandSimulation.CastTarget.Available;
                string action = valid ? "Cast" : target == IslandSimulation.CastTarget.OutOfRange ? "Out of reach" : "Unavailable";
                Mark(cell, action, valid ? Jade : new Color(1, .54f, .40f), false);
            }
            else if (game.Guide && !game.PreviewingRoute && game.OrderCell.HasValue && Time.unscaledTime - game.OrderTime < 1.7f)
                Mark(game.OrderCell.Value, "", Jade, false);
            if (Event.current.type == EventType.Repaint && VisiblePartnerOrder is SimUnit partner &&
                MarkerRects(new Vector2Int(partner.GoalX, partner.GoalZ), "", false, out _, out Vector2 flagPoint) &&
                flagPoint.x < Screen.width / Scale)
                DrawOrderFlag(flagPoint, 21, partner.IsWaitingForRoute, flagPoint.x > Screen.width / Scale - 18, flagPoint.y < 21);
            if (game.Guide && !game.PreviewingRoute && game.SelectedDestination is Vector2Int goal &&
                MarkerRects(goal, "", false, out _, out Vector2 point) && point.x < Screen.width / Scale - 12)
            {
                Fill(new Rect(point.x - 1, point.y - 5, 2, 5), Dark);
                DestinationGlyph(point + Vector2.down * 11, 11, game.SelectedUnit.IsWaitingForRoute);
            }
            if (Event.current.type == EventType.Repaint)
            {
                DrawWorldPing(false);
                DrawWorldPing(true);
                if (game.PreviewState != RoutePreviewState.None &&
                    MarkerRects(game.PreviewDestination, "", false, out _, out Vector2 preview) && preview.x < Screen.width / Scale - 12)
                    DrawRouteReticle(preview, 23);
            }
        }

        private void DrawWorldPing(bool partner)
        {
            if (game.ActivePing(partner) is Vector2Int cell &&
                MarkerRects(cell, "", false, out _, out Vector2 point) && point.x < Screen.width / Scale - 14)
                DrawPing(point, 27, partner);
        }

        internal bool TryPointAtShore(Vector2 screenPoint, out Vector2Int cell)
        {
            cell = default;
            if (!game.Guide || DialogOpen || game.NeedsFirstCharge || game.Sim.IsSkirmish) return false;
            bool second = game.ShowSecondChannel;
            if (!second && (game.ShowMiddleIsland || game.Crossed)) return false;
            var farCell = second ? IslandSession.DakiniShore : IslandSession.FarShore;
            var nearCell = second ? IslandSession.SecondNearShore : IslandSession.NearShore;
            var point = new Vector2(screenPoint.x, Screen.height - screenPoint.y) / Scale;
            if (MarkerRects(farCell, second ? "Dakini shore" : "Far shore", true, out var far, out _) && far.Contains(point))
            { cell = farCell; return true; }
            if ((second || game.Sim.LandBridgeCharges > 0) &&
                MarkerRects(nearCell, "Near shore", false, out var near, out _) && near.x >= Width && near.Contains(point))
            { cell = nearCell; return true; }
            return false;
        }

        internal bool TryPointAtObjective(Vector2 screen, out Vector2Int cell)
        {
            cell = default;
            if (!game.Guide || DialogOpen) return false;
            var point = new Vector2(screen.x, Screen.height - screen.y) / Scale;
            if (game.NeedsFirstCharge && Hit(game.Map.LandBridgeHead.Value, "Stone Head", true))
                cell = game.Map.LandBridgeHead.Value;
            else if (game.ShowMiddleIsland && !game.Sim.Vault.PlanUnlocked && Hit(game.Map.WarriorVault.Value, "Vault", false))
                cell = game.Map.WarriorVault.Value;
            else if (game.ShowMiddleIsland && !game.Sim.LightningHead.Depleted && Hit(game.Map.LightningHead.Value, "Stone Head", true))
                cell = game.Map.LightningHead.Value;
            else return false;
            return true;

            bool Hit(Vector2Int target, string text, bool right) =>
                MarkerRects(target, text, right, out var tag, out _) && tag.x >= Width && tag.Contains(point);
        }

        private bool MarkerRects(Vector2Int cell, string text, bool labelRight, out Rect tag, out Vector2 point)
        {
            Vector3 p = game.Rig.Camera.WorldToScreenPoint(game.WorldPoint(cell.x, cell.y) + Vector3.up * .08f);
            point = new Vector2(p.x, Screen.height - p.y) / Scale;
            float w = text.Length * 6f + 12;
            tag = new Rect(labelRight ? point.x + 9 : point.x - w - 9, point.y - 11, w, 20);
            return p.z > 0 && p.x > PixelWidth + 20 && p.y > 10 && p.y < Screen.height - 10;
        }

        private void Mark(Vector2Int cell, string text, Color color, bool labelRight)
        {
            if (!MarkerRects(cell, text, labelRight, out Rect tag, out Vector2 point)) return;
            float x = point.x, y = point.y;
            Fill(new Rect(x - 7, y, 15, 1.5f), color);
            Fill(new Rect(x, y - 3, 1.5f, 7), color);
            if (text.Length == 0) return;
            if (tag.x < Width) return;
            Fill(tag, new Color(.1f, .10f, .075f, .75f));
            Text(tag, text, 11, color, false, false, TextAnchor.MiddleCenter);
        }

        private void DrawRoster(float w, float h)
        {
            int count = game.Sim.MyPeopleCount + 1;
            int rows = Mathf.Clamp(Mathf.FloorToInt((h - 144) / 38), 1, count);
            int pages = (count + rows - 1) / rows;
            rosterPage = Mathf.Clamp(rosterPage, 0, pages - 1);
            float height = 84 + 38 * rows + (pages > 1 ? 31 : 0);
            var box = new Rect((w + Width - 390) / 2, (h - height) / 2, 390, height);
            Fill(box, Gold);
            Fill(Inset(box, 2), Dark);
            Text(new Rect(box.x + 18, box.y + 10, 235, 32), "Follower roster", 21, Paper, true);
            if (SimpleButton(new Rect(box.xMax - 79, box.y + 13, 64, 26), "Back")) ShowRoster = false;
            Text(new Rect(box.x + 18, box.y + 45, box.width - 36, 23),
                game.IsNetworkHost || game.IsNetworkGuest ? "Select your follower or look at your partnerâ€™s follower." :
                "Choose a follower to select them and center the camera.", 13, Light);
            bool waiting = game.IsNetworkGuest && !game.PeerResponsive;
            int first = rosterPage * rows;
            for (int i = first; i < Mathf.Min(first + rows,count); i++)
            {
                var unit = game.UnitAt(i);
                bool partner = !game.CanControl(unit.Role);
                bool enabled = unit.IsAlive && !waiting;
                var row = new Rect(box.x + 12, box.y + 74 + (i - first) * 38, box.width - 24, 36);
                bool selected = game.IsSelected(i);
                bool hover = enabled && row.Contains(Event.current.mousePosition);
                Fill(row, selected ? Blue : hover ? new Color32(66, 81, 83, 255) : new Color32(48, 56, 58, 255));
                if (selected) Fill(new Rect(row.x, row.y, 3, row.height), Jade);
                var badge = new Rect(row.x + 8, row.y + 7, 34, 22);
                Fill(badge, Dark);
                Text(badge, partner ? "Ally" : (i + 1).ToString(), 12, partner ? PartnerPing : Light,
                    true, false, TextAnchor.MiddleCenter);
                string name = i == 0 ? "Shaman" : $"{unit.Role} {i}";
                Text(new Rect(row.x + 50, row.y, 105, row.height), name, 14,
                    enabled ? Paper : Light, true, false, TextAnchor.MiddleLeft);
                Text(new Rect(row.x + 159, row.y, row.width - 167, row.height),
                    waiting ? "Waiting for host" : game.FollowerActivity(i), 13, Paper, false, false, TextAnchor.MiddleLeft);
                if (enabled && GUI.Button(row, GUIContent.none, GUIStyle.none) && game.VisitRosterFollower(i))
                    ShowRoster = false;
            }
            if (pages > 1)
            {
                float y = box.yMax - 35;
                if (rosterPage > 0 && SimpleButton(new Rect(box.x + 12, y, 78, 25), "Previous")) rosterPage--;
                Text(new Rect(box.center.x - 50, y, 100, 25), $"{rosterPage + 1} / {pages}", 13, Paper, false, false, TextAnchor.MiddleCenter);
                if (rosterPage + 1 < pages && SimpleButton(new Rect(box.xMax - 90, y, 78, 25), "Next")) rosterPage++;
            }
        }

        private void DrawControls(float w, float h)
        {
            var box = new Rect((w + Width - 370) / 2, (h - 484) / 2, 370, 484);
            Fill(box, Gold); Fill(Inset(box, 2), Dark);
            Text(new Rect(box.x + 18, box.y + 14, 220, 30), "Island controls", 21, Light, true);
            if (game.Sim.IsSkirmish && SimpleButton(new Rect(box.xMax - 139, box.y + 13, 121, 25),
                    game.ModelledSkirmish ? "F6  Classic art" : "F6  3D models"))
                game.ToggleSkirmishArt();
            string findIdle = game.CanFindIdleBraves ? "    F  Find idle" : "";
            string selectionKeys = game.Sim.IsFourTribeMatch ? "Click / drag  Select    Shift+1-6  Set group    1-6  Recall" :
                $"Click / drag  Select    1-{Mathf.Min(9,game.Sim.MyPeopleCount + 1)}  Pick    Tab  Cycle{findIdle}";
            string rightClick = game.Sim.IsFourTribeMatch ? "Right-click  Order    Ctrl+1-6  Add group    Alt+1-6  Visit" :
                game.CanOrderIdleBraves ? "Right-click  Order    Shift + right-click  Gather idle Braves" :
                game.Sim.IsSkirmish ? "Right-click  Move or act    P  Pause" : "Right-click  Move or act";
            string spellKeys = game.Sim.IsFourTribeMatch ? "J Blast   I Lightning   L Bridge   K Swarm   Ctrl+C Convert" :
                game.Sim.IsSkirmish ? "J  Blast    I  Lightning    L  Land Bridge    K  Swarm" : game.CanPauseSolo ? "L / I   Land Bridge / Lightning     P   Pause / resume" :
                "L / I, then click   Land Bridge / Lightning";
            string navigation = game.Sim.IsFourTribeMatch ?
                "B  Place hut   Space  Rotate   Ctrl+X  Stop order\nWASD / edges  Pan   Q/E  Orbit   Wheel  Zoom\n" +
                "H  Reincarnation site     .  Shaman     Ctrl+V  Battle\nShift+Z/X/C/V  Set map point     Z/X/C/V  Visit\n" +
                "Tap S  Level status    Hold S  Pan back    R  Roster" :
                "B, click   Place hut (Space rotates)     Hold T   Check route\nWASD / edges   Pan     Q/E or middle-drag   Orbit\nShift + middle-drag   Pan terrain     Wheel   Zoom\nSpace  Center/follow    End  View order    R  Roster    X  Stop\nMinimap   Drag to pan, wheel to zoom, right-click to move";
            Text(new Rect(box.x + 18, box.y + 45, box.width - 36, 128),
                $"{selectionKeys}\n{rightClick}\n{spellKeys}\n{navigation}", 13, Paper);
            Text(new Rect(box.x + 18, box.y + 175, box.width - 36, 39), game.Sim.IsFourTribeMatch ?
                "Return or right-click the scanner for World View. Use arrows or middle-drag to rotate. Right-click the globe to land there. Shift + right-click the scanner to order a move." : game.Sim.IsSkirmish ?
                (game.Sim.Prison!=null ? "Drag-select the rescue party and right-click the prison. Select your Shaman after the cage breaks." :
                "Right-click a red villager to attack. Defeat every Dakini to win the skirmish.") : game.IsNetworkHost || game.IsNetworkGuest ?
                "Shift + left-click the island or minimap to ping. Press G to find your teammateâ€™s ping." : game.HasHutPlan ?
                "Press H to visit each hut. On the minimap, corners mark construction and a roof marks a finished hut." : game.Sim.Head != null ?
                "Learn the hut plan at the Vault. Select Braves and right-click the plan to build, or a finished hut to train." :
                "Lead the Shaman to the near shore, cast at the far shore, then order a Brave across.", 12, Light, false, true);
            Text(new Rect(box.x + 18, box.y + 213, 120, 26), "Sound", 16, Paper, true);
            Fill(new Rect(box.x + 76, box.y + 225, box.width - 94, 1), Gold);
            DrawSoundPreferences(box.x,box.y + 242);

            Text(new Rect(box.x + 18, box.y + 346, 132, 27), "Camera views", 16, Paper, true);
            Text(new Rect(box.x + 130, box.y + 346, 220, 27), "Ctrl + F2â€“F4 to save Â· F2â€“F4 to go",
                12, Light, false, false, TextAnchor.MiddleRight);
            Text(new Rect(box.x + 18, box.y + 378, 78, 24), "Save view", 13, Paper, true, false, TextAnchor.MiddleLeft);
            Text(new Rect(box.x + 18, box.y + 408, 78, 24), "Go to view", 13, Paper, true, false, TextAnchor.MiddleLeft);
            for (int slot = 0; slot < CameraViewKeys.Length; slot++)
            {
                var save = new Rect(box.x + 100 + slot * 85, box.y + 378, 78, 24);
                var visit = new Rect(save.x, box.y + 408, save.width, save.height);
                if (SimpleButton(save, CameraViewKeys[slot]))
                {
                    game.SaveCameraView(slot);
                    ShowControls = false;
                }
                if (game.HasCameraView(slot))
                {
                    if (SimpleButton(visit, CameraViewKeys[slot]) && game.RecallCameraView(slot))
                        ShowControls = false;
                }
                else Text(visit, "Empty", 12, Light, false, false, TextAnchor.MiddleCenter);
            }
            if (SimpleButton(new Rect(box.x + 18, box.y + 445, 90, 26), "Back")) ShowControls = false;
            if (game.Sim.IsFourTribeMatch && SimpleButton(new Rect(box.x+151,box.y+445,201,26),
                game.AutoCastSpells ? "Autocast Spell  On" : "Autocast Spell  Off"))
                game.ToggleAutoCastSpells();
        }

        private void DrawSoundPreferences(float x,float y)
        {
            Text(new Rect(x + 18, y, 73, 28), "Master", 13, Light, true, false, TextAnchor.MiddleLeft);
            if (SimpleButton(new Rect(x + 18, y + 37, 73, 26), game.MusicEnabled ? "Music on" : "Music off"))
                game.SetMusicEnabled(!game.MusicEnabled);
            Text(new Rect(x + 18, y + 72, 73, 28), "Effects", 13, Light, true, false, TextAnchor.MiddleLeft);

            int master = VolumeRow(x, y, game.MasterVolume);
            int music = VolumeRow(x, y + 36, game.MusicVolume);
            int effects = VolumeRow(x, y + 72, game.EffectsVolume);
            if (master != game.MasterVolume) game.SetMasterVolume(master);
            if (music != game.MusicVolume) game.SetMusicVolume(music);
            if (effects != game.EffectsVolume) game.SetEffectsVolume(effects);
        }

        private int VolumeRow(float x, float y, int volume)
        {
            if (SimpleButton(new Rect(x + 97, y + 1, 24, 26), "âˆ’")) volume = Mathf.Max(0, volume - 10);
            if (SimpleButton(new Rect(x + 275, y + 1, 24, 26), "+")) volume = Mathf.Min(100, volume + 10);
            var slider = new Rect(x + 129, y, 137, 28);
            volume = Mathf.RoundToInt(GUI.HorizontalSlider(slider, volume, 0, 100, GUIStyle.none, GUIStyle.none));
            float fill = slider.width * volume / 100f;
            Fill(new Rect(slider.x, slider.center.y - 2, slider.width, 4), Gold);
            Fill(new Rect(slider.x, slider.center.y - 2, fill, 4), Jade);
            Fill(new Rect(slider.x + fill - 3, slider.center.y - 7, 6, 14), Paper);
            Text(new Rect(x + 303, y, 48, 28), $"{volume}%", 13, Paper, true, false, TextAnchor.MiddleRight);
            return volume;
        }

        private void DrawNetwork(Rect box, Rect sessionButton)
        {
            string pending = game.PendingJoinAddress;
            Fill(box, Gold); Fill(Inset(box, 2), Dark);
            Text(new Rect(box.x + 18, box.y + 14, 320, 30), "Play together on LAN", 20, Light, true);
            string help = pending == null ? "The host commands the Shaman. A friend commands the Brave and can move their own camera." :
                game.SoloPaused ? "Your solo island stays paused until you enter the hostâ€™s crossing." :
                "Your solo island keeps running until you enter the hostâ€™s crossing.";
            Text(new Rect(box.x + 18, box.y + 52, 320, 48), help, 13, Paper, false, true);
            if (pending != null || game.IsNetworkGuest || game.IsNetworkHost)
            {
                string address = pending ?? game.HostInviteAddress;
                string status = game.NetworkStatus;
                if (address != null && !status.Contains(address)) status += "\n" + address;
                Text(new Rect(box.x + 18, box.y + 108, 324, 55), status, 13, Light, true, true);
                if (pending != null)
                {
                    DrawButtonFrame(sessionButton, false, true);
                    Text(Inset(sessionButton, 3), "Cancel join", 12, Ink, true, false, TextAnchor.MiddleCenter);
                }
                else if (SimpleButton(sessionButton, "Leave co-op"))
                {
                    if (game.IsNetworkGuest && game.LastJoinedAddress.Length > 0) endpoint = game.LastJoinedAddress;
                    copiedAddressUntil = 0f;
                    game.LeaveNetwork();
                    ShowNetwork = false;
                }
                if (pending == null && address != null && SimpleButton(new Rect(box.x + 174, box.y + 168, 168, 29),
                    Time.unscaledTime < copiedAddressUntil ? "Copied" : "Copy address"))
                {
                    GUIUtility.systemCopyBuffer = address;
                    copiedAddressUntil = Time.unscaledTime + 2f;
                }
            }
            else
            {
                Text(new Rect(box.x + 18, box.y + 100, 312, 20), "Host address (IPv4 or IPv4:port)", 12, Paper);
                endpoint = GUI.TextField(new Rect(box.x + 18, box.y + 122, 324, 27), endpoint, 64);
                if (SimpleButton(new Rect(box.x + 18, box.y + 161, 145, 30), "Host on this PC"))
                    game.StartHost("");
                if (SimpleButton(new Rect(box.x + 174, box.y + 161, 168, 30), "Join host"))
                    game.JoinHost(endpoint.Trim());
                string detail = game.NetworkStatus == "Solo"
                    ? "A successful join replaces your solo island with the hostâ€™s crossing."
                    : game.NetworkStatus;
                Text(new Rect(box.x + 18, box.y + 195, 324, 31), detail, 11, Paper, false, true);
            }
            if (SimpleButton(new Rect(box.x + 18, box.yMax - 41, 80, 27), "Back")) CloseDialogs();
        }

        private void DrawMapHeading(Rect map)
        {
            if (Event.current.type != EventType.Repaint) return;
            var heading = Quaternion.Euler(0, 0, game.Rig.Heading);
            var tip = (Vector3)map.center + heading * new Vector3(0, 18 - map.height * .5f, 0);
            DrawChevron(tip, game.Rig.Heading, Paper);
        }

        private static void DrawChevron(Vector2 tip, float angle, Color color)
        {
            var previous = GUI.matrix;
            var heading = Quaternion.Euler(0, 0, angle);
            var left = previous * Matrix4x4.TRS(tip, heading * Quaternion.Euler(0, 0, 42), Vector3.one);
            var right = previous * Matrix4x4.TRS(tip, heading * Quaternion.Euler(0, 0, -42), Vector3.one);
            var border = new Rect(-2.3f, -1.3f, 4.6f, 10);
            var stroke = new Rect(-1.1f, -.35f, 2.2f, 8);
            GUI.matrix = left;
            Fill(border, Dark);
            GUI.matrix = right;
            Fill(border, Dark);
            Fill(stroke, color);
            GUI.matrix = left;
            Fill(stroke, color);
            GUI.matrix = previous;
        }

        private void DrawLocation(float w, float h)
        {
            Fill(new Rect(0, 0, w, h), new Color32(32, 48, 51, 255));
            var r = new Rect((w - 480) / 2, (h - 230) / 2, 480, 230);
            Fill(r, Gold); Fill(Inset(r, 2), Dark);
            Text(new Rect(r.x + 20, r.y + 14, 440, 34), "Locate Populous Enhanced Edition", 20, Paper, true);
            Text(new Rect(r.x + 20, r.y + 55, 438, 48), "Copy the path to your Enhanced Edition game folder, paste it here and press Enter.", 13, Light, false, true);
            const string pathField = "Enhanced Edition path";
            Event input = Event.current;
            bool submit = GUI.GetNameOfFocusedControl() == pathField && input.type == EventType.KeyDown &&
                (input.keyCode == KeyCode.Return || input.keyCode == KeyCode.KeypadEnter);
            if (submit) input.Use();
            GUI.SetNextControlName(pathField);
            game.Folder = GUI.TextField(new Rect(r.x + 20, r.y + 110, 334, 27), game.Folder);
            if (SimpleButton(new Rect(r.x + 364, r.y + 110, 96, 27), "Paste path"))
            {
                string path = GUIUtility.systemCopyBuffer;
                if (!string.IsNullOrWhiteSpace(path)) game.Folder = path.Trim();
                GUI.FocusControl(pathField);
            }
            if (SimpleButton(new Rect(r.x + 20, r.y + 148, 140, 30), "Open World 1") || submit)
                game.Open(game.Folder);
            if (!string.IsNullOrEmpty(game.LoadError)) Text(new Rect(r.x + 20, r.y + 186, 440, 35), game.LoadError, 11, Paper, false, true);
        }

        private void Text(Rect rect, string text, int size, Color color, bool bold = false, bool wrap = false,
            TextAnchor anchor = TextAnchor.UpperLeft)
        {
            label.fontSize = size; label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            label.normal.textColor = color; label.wordWrap = wrap; label.alignment = anchor;
            GUI.Label(rect, text, label);
        }
        private static Rect Inset(Rect r, float n) => new Rect(r.x + n, r.y + n, r.width - n * 2, r.height - n * 2);
        private static void Fill(Rect rect, Color color)
        {
            var old = GUI.color; GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }
        public void Dispose()
        {
            DisposeAtlas();
            StopBrowsing();
            UnityEngine.Object.Destroy(coastChart);
            paint?.Dispose();
            UnityEngine.Object.Destroy(selectedFollowerArrow);
            UnityEngine.Object.Destroy(pointedFollowerCorner);
            UnityEngine.Object.Destroy(pointedFollowerElbows);
            UnityEngine.Object.Destroy(stone);
            UnityEngine.Object.Destroy(mapTex);
            foreach (var glyph in globeGlyphTextures.Values) UnityEngine.Object.Destroy(glyph);
            UnityEngine.Object.Destroy(compass);
            UnityEngine.Object.Destroy(globeTexture);
            UnityEngine.Object.Destroy(globeRim);
            UnityEngine.Object.Destroy(stars);
            UnityEngine.Object.Destroy(pingRing);
            UnityEngine.Object.Destroy(orderFlags);
            UnityEngine.Object.Destroy(rallyStandard);
            UnityEngine.Object.Destroy(rallyReticles);
            UnityEngine.Object.Destroy(routeReticles);
        }
    }
}
