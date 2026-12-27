using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PopulousRemake
{
    public sealed partial class IslandSession : MonoBehaviour
    {
        internal static readonly Vector2Int NearShore = new Vector2Int(4, 115);
        internal static readonly Vector2Int FarShore = new Vector2Int(4, 120);
        internal static readonly Vector2Int SecondNearShore = new Vector2Int(3, 2);
        internal static readonly Vector2Int DakiniShore = new Vector2Int(3, 7);
        private static readonly Vector2Int PracticeCameraOffset = new Vector2Int(-1, 3);
        internal WorldMap Map { get; private set; }
        internal IslandSimulation Sim { get; private set; }
        private SunMagic spellLight;
        internal IslandCamera Rig { get; private set; }
        internal CharacterArt Art { get; private set; }
        internal SimUnit SelectedUnit => UnitAt(selectedIndex);
        internal UnitRole Selected => SelectedUnit.Role;
        internal int SelectedBraveNumber => selectedIndex;
        internal bool Targeting { get; private set; }
        internal bool Guide;
        internal bool ArenaView => Sim?.ArmageddonActive == true;
        internal bool Crossed { get; private set; }
        internal bool ReachedDakiniShore { get; private set; }
        internal string Notice { get; private set; }
        internal bool ShowNoticeInWorld { get; private set; }
        internal string Folder = "";
        internal string LoadError { get; private set; }
        internal Vector2Int? HoverCell { get; private set; }
        private Vector2 spellAim;
        private Vector2? pointedGround;
        internal Vector2Int? OrderCell { get; private set; }
        internal float OrderTime { get; private set; }
        internal Vector2Int? SelectedDestination => SelectionCount > 0 && (!IsNetworkGuest || NetworkReady) &&
            SelectedUnit.IsAlive && SelectedUnit.HasDestination && !SelectedUnit.IsInsideHut
            ? new Vector2Int(SelectedUnit.GoalX, SelectedUnit.GoalZ) : null;
        internal bool CanInspectOrder => !hud.DialogOpen && !Targeting && !PlacingHut && !ChoosingRallyPoint && !PreviewingRoute &&
            (!IsNetworkGuest || (PeerResponsive && !pendingGuestMove.HasValue));
        internal bool ShowWalkingRoute => Guide && !ArenaView && SelectionCount == 1 && !PreviewingRoute && !hud.DialogOpen && !Targeting && !PlacingHut && !ChoosingRallyPoint &&
            (!IsNetworkGuest || (PeerResponsive && !pendingGuestMove.HasValue)) && SelectedUnit.PreviewStepCount > 0;

        private IslandHud hud;
        private IslandPointer pointerArt;
        private int? hoveredFollower;
        private bool hoveringGuard;
        private DwellingSite pointedBuildingSurface;
        internal bool HasGamePointer => pointerArt != null;
        private WorldLandscape landscape;
        internal System.Collections.Generic.IReadOnlyList<WorldLandscape.Pool> Marshes => landscape.Pools;
        internal float Waterline(Vector2 from,Vector2 direction)=>landscape.Waterline(from,direction);
        private FollowerSelectionView[] followerSelections;
        private WalkingRouteView walkingRoute;
        private SettlementWorkEffects workEffects;
        private BridgeSmokeView smoke;
        private GameObject island;
        private PopulousCharacterView[] followers;
        private Transform[] followerSortGroups;
        private PopulousCharacterView[] enemyViews;
        private WildmanView[] wildmanViews = Array.Empty<WildmanView>();
        internal WildmanView[] Islanders => wildmanViews;
        private Vector2[] previousEnemies;
        private PopulousCharacterView guardView => Sim.VaultGuard == null ? null : enemyViews[0];
        private SimUnit hoveredEnemy;
        internal enum SoloMap { Journey, Dakini, Inferno, PrisonRescue }
        internal SoloMap CurrentIsland => soloMap;
        private SoloMap soloMap;
        internal bool BonusSpellRules { get; private set; }
        internal bool FullSpellbook { get; private set; }
        internal bool ModelledSkirmish { get; private set; } = true;
        private Vector2[] previousPositions;
        private int selectedIndex;
        private bool[] farIsland;
        private bool[] dakiniIsland;
        private double accumulated;
        private float? timeScaleBeforePause;
        internal bool SoloPaused => timeScaleBeforePause.HasValue;
        internal bool CanPauseSolo => Sim != null && Table==null && link == null;
        private float noticeUntil;
        private StoneHead noticeAwaitingDelivery;
        private bool noticeForSelection;
        private bool restartRequested;
        private bool followingSelected;
        private bool waitForSpaceRelease;
        internal const int BackgroundFrameRate = 30;
        internal SunDisplay Video { get; private set; }
        private int? previousFrameRate;
        internal bool CameraOwnsPointer { get; private set; }

        private bool waitingForTitle, villageRequested;
        private void Start()
        {
            if (ShamanTrial.Requested)
            {
                // The study scene is self-contained. Never open a map, save or LAN link.
                enabled = false;
                gameObject.AddComponent<ShamanTrial>();
                return;
            }
            Application.runInBackground = true;
            referenceCrossing = Array.IndexOf(Environment.GetCommandLineArgs(), "--reference-crossing") >= 0;
            referenceProgression = Array.IndexOf(Environment.GetCommandLineArgs(), "--reference-progression") >= 0;
            referenceGuardSpell = Array.IndexOf(Environment.GetCommandLineArgs(), "--reference-guard-spell") >= 0;
            referenceConstruction = Array.IndexOf(Environment.GetCommandLineArgs(), "--reference-training") >= 0;
            referenceWestConstruction = Array.IndexOf(Environment.GetCommandLineArgs(), "--reference-training-west") >= 0;
            referenceConstruction |= referenceWestConstruction;
            referenceRealtime = Array.IndexOf(Environment.GetCommandLineArgs(), "--reference-realtime") >= 0;
            referenceProgression |= referenceGuardSpell || referenceConstruction;
            string[] args = Environment.GetCommandLineArgs();
            ModelledSkirmish = Array.IndexOf(args, "--classic-art") < 0;
            TribalFigure.SelectCaster(args);
            if (!IsReferenceRun && Array.IndexOf(args, "--host") < 0 && Array.IndexOf(args, "--join") < 0)
                soloMap = Array.IndexOf(args, "--prison-rescue") >= 0 ? SoloMap.PrisonRescue :
                    Array.IndexOf(args, "--inferno") >= 0 ? SoloMap.Inferno :
                    Array.IndexOf(args, "--skirmish") >= 0 ? SoloMap.Dakini :
                    Array.IndexOf(args, "--journey") >= 0 || !IslandHud.Modern ? SoloMap.Journey : SoloMap.Inferno;
            FullSpellbook = soloMap==SoloMap.Inferno && Array.IndexOf(args,"--full-spellbook")>=0;
            BonusSpellRules = FullSpellbook || soloMap==SoloMap.Inferno && Array.IndexOf(args,"--bonus-spells")>=0;
            // Explicit map launches, saved test seeds and network/reference runs
            // go straight to their requested scene. The main menu needs no simulation.
            waitingForTitle = IslandHud.Modern && !IsReferenceRun && soloMap==SoloMap.Inferno &&
                (Array.IndexOf(args,"--menu")>=0 || !Array.Exists(args,arg=>arg is
                    "--inferno" or "--bonus-spells" or "--full-spellbook" or "--match-seed" or "--classic-art"));
            if(IslandHud.Modern && !IsReferenceRun)
                Video=new SunDisplay(Array.IndexOf(args,"--session-video")<0);
            SetWindowFrameRate(Application.isFocused);
            LoadAudioSettings();
            hud = new IslandHud(this);
            villageRequested=IslandHud.Modern && !IsReferenceRun && soloMap==SoloMap.Inferno &&
                Array.IndexOf(args,"--village")>=0 && Array.IndexOf(args,"--menu")<0;
            trainingRequested=IslandHud.Modern && !IsReferenceRun && Array.IndexOf(args,"--training")>=0;
            shoreRequested=trainingRequested || IslandHud.Modern && !IsReferenceRun &&
                (Array.IndexOf(args,"--lobby")>=0 || Array.IndexOf(args,"--shores")>=0);
            int index = Array.IndexOf(args, "--game-dir");
            if (index >= 0) Open(index + 1 < args.Length ? args[index + 1] : "");
            else FindInstallation();
            if (LoadError != null) Debug.Log("Choose your Populous installation.");
        }

        internal void FindInstallation()
        {
            string player = Directory.GetParent(Application.dataPath).FullName;
            var candidates = GameInstallation.Locations(player, PlayerPrefs.GetString("EnhancedEditionDirectory", ""));
            // A player may have installed or repaired the folder in the field while the game was open.
            Folder = GameInstallation.Find(new[] { Folder }.Concat(candidates), out var problem);
            LoadError = problem;
            if (problem == null) OpenInstalledGame();
        }

        internal void Open(string path)
        {
            Folder=GameInstallation.Folder(path);
            LoadError=GameInstallation.Problem(Folder);
            if (LoadError == null) OpenInstalledGame();
        }

        private void OpenInstalledGame()
        {
            // A launcher can reach this point twice on a new installation.
            // Keep its opening across invalid paths and consume it only once.
            if(villageRequested)
            {
                villageRequested=false;
                if(StartCoastalVillage())return;
            }
            if(waitingForTitle || shoreRequested)
            {
                bool lobby=shoreRequested;
                OpenMainMenu();
                PlayerPrefs.SetString("EnhancedEditionDirectory",Folder);
                PlayerPrefs.Save();
                if(trainingRequested)BeginTraining();
                else if(lobby)hud.StartSoloSkirmish();
                return;
            }
            OpenIsland(Folder,false);
        }

        private void OpenIsland(string directory, bool restartHostedCrossing, RestoredInferno restored = null)
        {
            ClearIsland(restartHostedCrossing);
            try
            {
                int levelNumber = soloMap==SoloMap.PrisonRescue ? 15 : soloMap==SoloMap.Inferno ? 23 : 1;
                var shores=Table?.NeedsWorld==true ? new EightShores(Table.Rules.Seed,Table.Rules.Map) : null;
                Map = shores!=null ? WorldMap.Shores(shores,Table.Rules,Table.Local) :
                    restored?.Map ?? WorldMap.Load(directory, levelNumber);
                Map.ActivateView();
                walkingSpace = new WalkingSpace();
                Art = CharacterArt.Load(directory, levelNumber);
                pointerArt = IslandPointer.Load(directory, Map.LandscapeSet);
                Rig = new IslandCamera(Camera.main, directory, Map.ShamanSpawn, Map.LandscapeSet);
                Video?.Apply(Rig);
                island = new GameObject(shores!=null ? "Skirmish map" : soloMap==SoloMap.PrisonRescue ? "Incarcerated" : soloMap == SoloMap.Inferno ? "Inferno" : "The Journey Begins");
                landscape = island.AddComponent<WorldLandscape>();
                landscape.Initialize(Map, directory, restored?.InitialHeights);
                planPreview = new TrainingPlanPreview(island.transform);
                walkingRoute = new WalkingRouteView(landscape);
                var s = referenceCrossing ? NearShore : Map.ShamanSpawn;
                var spawns = new (float x, float z)[Map.BraveSpawns.Count];
                for (int i = 0; i < spawns.Length; i++)
                    spawns[i] = (Map.BraveSpawns[i].x, Map.BraveSpawns[i].y);
                Sim = shores!=null ? IslandSimulation.CreateShores(Map,shores,Table.Rules) : soloMap switch
                {
                    SoloMap.Inferno => restored?.Match ?? NewInfernoMatch(Map, directory, NewMatchSeed(),
                        BonusSpellRules,FullSpellbook),
                    SoloMap.Dakini => IslandSimulation.CreateSkirmish(Map, Map.DakiniVillage, Environment.TickCount, Map.DakiniBuildings),
                    SoloMap.PrisonRescue => CreatePrisonRescue(Map),
                    _ => new IslandSimulation(Map, s.x, s.y, spawns)
                };
                if(shores!=null) Table.Attach(Sim);
                VillageOpening=CoastalVillage.IsOpening(restored?.Journal);
                lastAngelSoundTurn=Sim.TickNumber;
                if (IslandHud.Modern)
                {
                    FieldAudio=new BattlefieldMix(this,island.transform);
                    spellLight=island.AddComponent<SunMagic>();
                    spellLight.Initialize(this);
                }
                Sim.BlastStarted += ShowBlast;
                FirewarriorVolleyView.Create(this, island.transform);
                if (Sim.IsFourTribeMatch)
                {
                    Sim.ConvertStarted += ShowConvert;
                    Sim.SummonStarted += ShowSummon;
                    Sim.UnitDied += ShowGhostDispersal;
                    Sim.MeteorStarted += ShowSpellMeteor;
                    Sim.HazardStarted += ShowHazard;
                    Sim.FireDisasterStarted += ShowFireDisaster;
                    Sim.FlattenStarted += ShowFlatten;
                    Sim.GroundSpellStarted += ShowGroundSpell;
                    Sim.HypnotismStarted += ShowHypnotism;
                    Sim.EnchantmentStarted += ShowHypnotism;
                    Sim.ExceptionalStarted += ShowHypnotism;
                    Sim.InvisibilityEnded += PlayRevealSound;
                    wildmanViews = new WildmanView[Sim.Wildmen.Count];
                    for (int i = 0; i < wildmanViews.Length; i++)
                        wildmanViews[i] = WildmanView.Create(island.transform, this, Sim.Wildmen[i]);
                }
                Sim.SwarmStarted += ShowSwarm;
                Sim.LightningStarted += ShowLightning;
                Sim.LightningImpact += (x, z) => landscape.LightStrike(x, z, Sim.TickNumber);
                if(IslandHud.Modern)Sim.Report+=hud.RememberReport;
                else Sim.RivalSpellCast+=hud.ReportRivalSpell;
                if (!Sim.IsSkirmish) OpenWorship();
                if (Sim.Head != null) Sim.StartBuildingAttacks(Map.DakiniBuildings, Environment.TickCount);
                island.AddComponent<BuildingAttackEffects>().Initialize(this, landscape);
                if (Sim.OtherPeople.Count > 0) island.AddComponent<GuardFightAudio>().Initialize(this);
                if (Sim.IsFourTribeMatch) island.AddComponent<ReincarnationEffects>().Initialize(this);
                if (Sim.Head != null || Sim.IsFourTribeMatch) workEffects = SettlementWorkEffects.Create(this, island.transform);
                if (Sim.Head != null || Sim.FirestormHead != null || Sim.OnShores)
                {
                    worshipEffects = island.AddComponent<WorshipEffects>();
                    worshipEffects.Initialize(this, hud, landscape);
                    var discovery = RegisterEffectSource(island.AddComponent<AudioSource>());
                    Sim.DiscoverySoundDue += cue =>
                    {
                        var clip = Art.DiscoverySound(cue);
                        if (clip != null) discovery.PlayOneShot(clip, .65f);
                    };
                }
                if (!Sim.IsSkirmish) Sim.FaceBravesToward(Map.ShamanSpawn.x, Map.ShamanSpawn.y);
                smoke = island.AddComponent<BridgeSmokeView>();
                smoke.Initialize(this,spellLight);
                music = island.AddComponent<IslandMusic>();
                music.Initialize(this, MusicVolume, MusicEnabled);
                if (!IslandHud.Modern && Map.LandscapeSet == 'u')
                    island.AddComponent<LandscapeAmbience>().Initialize(this,hud);
                else if (Art.ShoreAmbience != null)
                {
                    var sea = RegisterEffectSource(island.AddComponent<AudioSource>(), .16f);
                    sea.clip = Art.ShoreAmbience;
                    sea.loop = true;
                    sea.Play();
                }
                followers = new PopulousCharacterView[Sim.MyPeople.Count + 1];
                followerSelections = new FollowerSelectionView[followers.Length];
                followerSortGroups = new Transform[followers.Length];
                previousPositions = new Vector2[followers.Length];
                followers[0] = MakeView("Shaman", true, Sim.Viewer);
                if (Sim.IsFourTribeMatch)
                {
                    Sim.BridgeStarted += () => PlayIncantation(Sim.Viewer, "BRDGE", Sim.MyShaman.X, Sim.MyShaman.Z, Sim.TickNumber);
                    Sim.BridgeGroundSoundDue += (x,z) =>
                    {
                        PlaySpellSound(Art.BridgeGroundSound(), Sim.Viewer, x, z, .39f);
                        PlaySpellSound(Art.FightSound("SP_LND_BRDGE"), Sim.Viewer, x, z, .73f);
                    };
                }
                else
                {
                    Sim.BridgeStarted += followers[0].PlayCastVoice;
                    Sim.BridgeGroundSoundDue += (_,_) => followers[0].PlayBridgeGround();
                }
                for (int i = 1; i < followers.Length; i++)
                    followers[i] = MakeView($"{UnitAt(i).Role} {i}", false, Sim.Viewer);
                Sim.WarriorTrained += (_, warrior) =>
                {
                    for (int i = 1; i <= Sim.MyPeopleCount; i++)
                    {
                        if (UnitAt(i) != warrior) continue;
                        followers[i].name = $"Warrior {i}";
                        if (warrior.HasDestination)
                            Debug.Log($"Warrior {i} rallied to ({warrior.GoalX}, {warrior.GoalZ}) on turn {Sim.TickNumber}. Waiting: {warrior.IsWaitingForRoute}.");
                        break;
                    }
                    if(warrior.Tribe==Sim.Viewer)Message("A Brave has finished training as a Warrior.");
                };
                enemyViews = new PopulousCharacterView[Sim.OtherPeople.Count];
                previousEnemies = new Vector2[enemyViews.Length];
                for (int i = 0; i < enemyViews.Length; i++)
                {
                    var enemy = Sim.OtherPeople[i];
                    enemyViews[i] = MakeView($"{enemy.Tribe} {enemy.Role}", enemy.Role == UnitRole.Shaman, enemy.Tribe);
                }
                Sim.PersonAdded += AddPersonView;
                if (Sim.IsFourTribeMatch)
                {
                    Sim.SettlementTrained += (_, graduate) =>
                    {
                        if (graduate.Tribe != Sim.Viewer) return;
                        for (int i = 1; i <= Sim.MyPeopleCount; i++)
                            if (UnitAt(i) == graduate) { ForgetNumberedMember(i); break; }
                    };
                }
                farIsland = Sim.IsSkirmish ? null : ConnectedLand(Map, FarShore);
                dakiniIsland = Sim.Vault == null ? null : ConnectedLand(Map, DakiniShore);
                RememberPositions();
                landscape.SetDakiniHutStyle((IslandHud.Modern || Sim.IsSkirmish) && ModelledSkirmish);
                selectedIndex = Sim.Prison!=null ? 1 : 0;
                if (!Sim.IsFourTribeMatch) selectedIndices.Add(selectedIndex);
                // Frame the six followers and their first objective together, including at 800 x 600.
                Rig.Reset(Sim.Prison!=null ? new Vector2(Sim.Prison.X,Sim.Prison.Z+1) : Sim.IsFourTribeMatch ? s : Sim.IsSkirmish ? new Vector2(4, IslandHud.Modern?9.5f:10) : Sim.Head != null ? Vector2.Lerp(s, Map.LandBridgeHead.Value, .5f) :
                    s + PracticeCameraOffset, Sim.IsFourTribeMatch ? 45f : 0f, sideRail: Sim.IsFourTribeMatch);
                if(Sim.Shores?.Training==true)Rig.RestoreView(s.x,s.y,25f,27.5f);
                if (referenceCrossing)
                {
                    Guide = false;
                    Rig.Center(4, 117);
                }
                Rig.Position(landscape);
                PoseFollowers(1);
                AimingAdvance = Targeting = Crossed = ReachedDakiniShore = false;
                OrderCell = HoverCell = null;
                Notice = LoadError = null;
                accumulated = 0;
                hud.ResetMap();
                if(restored!=null) RestoreInfernoView(restored.Journal);
                if (!IsReferenceRun)
                {
                    PlayerPrefs.SetString("EnhancedEditionDirectory", directory);
                    PlayerPrefs.Save();
                    if (restartHostedCrossing)
                    {
                        AttachNetworkIsland();
                        Message("Crossing restarted.");
                        Debug.Log("LAN crossing restarted.");
                    }
                    else if (!Sim.IsSkirmish) OpenNetwork();
                }
                if(Sim.OnShores)
                    Debug.Log($"Match ready. Seed {Table.Rules.Seed}, seat {Table.Local+1}, {Table.Rules.ActiveCount} tribes, {Table.Rules.Humans} human seats.");
                else if (Sim.IsFourTribeMatch)
                    Debug.Log($"Inferno ready. Blue Shaman alive: {Sim.MyShaman.IsAlive}, {Sim.MyLivingCount} followers, {Sim.LivingEnemies} opposing people.");
                else if (Sim.Prison!=null)
                    Debug.Log($"Prison rescue ready at ({Sim.Prison.X},{Sim.Prison.Z}).");
                else if (Sim.IsSkirmish)
                    Debug.Log($"Dakini skirmish ready. Shaman ({Sim.MyShaman.X}, {Sim.MyShaman.Z}), {Sim.MyPeopleCount} followers, {Sim.OtherPeople.Count} Dakini.");
                else Debug.Log($"World 1 ready. Shaman {s}, {Sim.MyPeopleCount} active Braves. " +
                          $"Authored spawns {string.Join(", ", Map.BraveSpawns)}. {Map.Size} x {Map.Size} cells.");
            }
            catch (Exception e)
            {
                LoadError = e.Message;
                Debug.LogWarning("Could not open the island: " + e);
                ClearIsland();
                hud.ResetMap();
            }
        }

        private PopulousCharacterView MakeView(string name, bool isShaman, Tribe tribe)
        {
            var actor = new GameObject(name);
            actor.transform.SetParent(island.transform, false);
            var view = actor.AddComponent<PopulousCharacterView>();
            view.ViewCamera = Rig.Camera;
            view.Initialize(Art, isShaman, tribe);
            RegisterEffectSource(actor.GetComponent<AudioSource>());
            return view;
        }

        private void AddPersonView(SimUnit unit)
        {
            var position = new Vector2(unit.X, unit.Z);
            if (unit.Tribe == Sim.Viewer)
            {
                int slot = Sim.MyPeople.Count;
                Array.Resize(ref followers, slot + 1);
                Array.Resize(ref previousPositions, slot + 1);
                Array.Resize(ref followerSelections, slot + 1);
                Array.Resize(ref followerSortGroups, slot + 1);
                followers[slot] = MakeView($"{unit.Role} {slot}", false, unit.Tribe);
                previousPositions[slot] = position;
            }
            else
            {
                int slot = Sim.OtherPeople.Count - 1;
                Array.Resize(ref enemyViews, slot + 1);
                Array.Resize(ref previousEnemies, slot + 1);
                enemyViews[slot] = MakeView($"{unit.Tribe} {unit.Role}", false, unit.Tribe);
                previousEnemies[slot] = position;
            }
        }

        private static bool[] ConnectedLand(WorldMap map, Vector2Int start)
        {
            int size = map.Size;
            var seen = new bool[size * size];
            var pending = new Queue<Vector2Int>();
            pending.Enqueue(start);
            seen[start.y * size + start.x] = true;
            Vector2Int[] directions = { Vector2Int.left, Vector2Int.right, Vector2Int.up, Vector2Int.down };
            while (pending.Count > 0)
            {
                Vector2Int cell = pending.Dequeue();
                foreach (var step in directions)
                {
                    int x = (cell.x + step.x + size) % size, z = (cell.y + step.y + size) % size;
                    int i = z * size + x;
                    if (seen[i] || map.GetHeight(x, z) <= map.WaterHeight) continue;
                    seen[i] = true;
                    pending.Enqueue(new Vector2Int(x, z));
                }
            }
            return seen;
        }

        internal void ToggleSoloPause()
        {
            if(Table!=null){Table.TogglePause();return;}
            if (!CanPauseSolo) return;
            if (SoloPaused) ResumeSolo();
            else
            {
                timeScaleBeforePause = Time.timeScale;
                Time.timeScale = 0f;
            }
            Debug.Log($"Solo {(SoloPaused ? "paused" : "resumed")} at turn {Sim.TickNumber}.");
        }

        private void ResumeSolo()
        {
            if (timeScaleBeforePause is not float previous) return;
            if (Time.timeScale == 0f) Time.timeScale = previous;
            timeScaleBeforePause = null;
        }

        private void Update()
        {
            if(AttendShores())return;
            if (UpdateInfernoLoad()) { Video?.ConfineForEdges(false); return; }
            if (restartRequested) { restartRequested = false; OpenIsland(Folder, IsNetworkHost); }
            if(hud.AtTitle)
            {
                Video?.ConfineForEdges(false);
                hud.PumpDirectory(Time.realtimeSinceStartupAsDouble);
                var titleKeys=Keyboard.current;
                if(!hud.CaptureSpellKey(titleKeys) && Application.isFocused && titleKeys!=null)
                {
                    if(titleKeys.f11Key.wasPressedThisFrame)Video?.Resize();
                    hud.ReadTitleKeys(titleKeys);
                }
                return;
            }
            if (Sim == null)
            {
                Video?.ConfineForEdges(false);
                if(IslandHud.Modern)hud.ReadLocation();
                return;
            }
            bool pausedAtFrameStart = SoloPaused;
            PumpNetwork();
            var keys = Keyboard.current;
            var mouse = Mouse.current;
            bool typing=!IsReferenceRun && hud.ReadDefeat(keys) || Table!=null && hud.ReadShoreKeys(keys);
            if(typing || IslandHud.Modern && hud.CaptureSpellKey(keys))keys=null;
            if(Video!=null && Application.isFocused && keys?.f11Key.wasPressedThisFrame==true)
                Video.Resize();
            // A release outside the client can reach the input device without generating an IMGUI MouseUp.
            if (hud.DraggingMap && mouse?.leftButton.isPressed != true)
            {
                if (mouse?.leftButton.wasReleasedThisFrame != true) hud.CancelMapDrag();
                else if (IslandHud.Modern && Application.isFocused)
                    hud.ReleaseOnChart(mouse.position.ReadValue());
            }
            hud.AdvanceGlobe();
            // Honour the camera-only toggle as soon as the globe is dismissed.
            // Keep terrain clicks locked until the returning eye has settled.
            bool islandControls=!typing && !IsReferenceRun && !hud.QueryActive && !hud.WorldView && !hud.DialogOpen && !hud.DraggingMap;
            bool gameplayInput=islandControls && !hud.ViewingWorld;
            bool viewInput=ReadCameraOnly(keys,islandControls);
            if(viewInput)gameplayInput=false;
            if (!viewInput && !IsReferenceRun && keys != null)
            {
                if (keys.escapeKey.wasPressedThisFrame)
                {
                    if (hud.SystemMenuOpen) hud.BackFromSystemMenu();
                    else if (hud.DialogOpen || hud.QueryActive) hud.CloseDialogs();
                    else if (hud.WorldView) hud.ToggleWorldView();
                    else if (hud.DraggingMap) hud.CancelMapDrag();
                    else if (hud.EventsOpen) hud.CloseEvents();
                    else if (AimingAdvance) CancelTargeting();
                    else if (selectionAnchor.HasValue) CancelSelectionDrag();
                    else if (Rig.GrabbingTerrain) Rig.CancelPointerGestures();
                    else if (IslandHud.Modern && !Targeting && !PlacingHut && !ChoosingRallyPoint && hud.ObservingRival) hud.ForgetInspectedPerson();
                    else if (IslandHud.Modern && !Targeting && !PlacingHut && !ChoosingRallyPoint && hud.InspectionOpen) hud.CloseInspection();
                    else if ((IslandHud.Modern || Sim.IsFourTribeMatch) && !Targeting && !PlacingHut && !ChoosingRallyPoint) hud.OpenSystemMenu();
                    else CancelTargeting();
                    gameplayInput = false;
                }
                else if (Sim.IsFourTribeMatch && Sim.SkirmishEnded && !hud.DialogOpen && !hud.QueryActive &&
                    Application.isFocused && keys.spaceKey.wasPressedThisFrame)
                {
                    CancelSelectionDrag();
                    hud.OpenSystemMenu();
                    gameplayInput=false;
                }
                else if (!ArenaView && Sim.IsFourTribeMatch && !hud.DialogOpen && !hud.QueryActive && !hud.DraggingMap && Application.isFocused &&
                    (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame))
                {
                    CancelSelectionDrag();
                    hud.ToggleWorldView();
                    gameplayInput = false;
                }
                else if (hud.WorldView && !hud.DialogOpen && Application.isFocused) hud.ReadGlobeKeys(keys);
                else if (!hud.Spectating && !ArenaView && keys.rKey.wasPressedThisFrame && !hud.QueryActive && (!hud.DialogOpen || hud.ShowRoster) && !hud.DraggingMap && Application.isFocused)
                {
                    hud.ShowRoster = !hud.ShowRoster;
                    gameplayInput = false;
                }
                else if (hud.ShowRoster && Application.isFocused)
                {
                    for (int i = 0; i <= Sim.MyPeopleCount && i < 9; i++)
                        if (keys[(Key)((int)Key.Digit1 + i)].wasPressedThisFrame && VisitRosterFollower(i))
                        {
                            hud.ShowRoster = false;
                            break;
                        }
                }
                else if (!ArenaView && keys.f1Key.wasPressedThisFrame && !hud.ShowNetwork && !hud.ShowRoster && !hud.ShowModeSwitch)
                {
                    if (Sim.IsFourTribeMatch && !hud.DialogOpen) hud.OpenArticle(0);
                    else if (hud.DialogOpen && !hud.ShowControls) hud.CloseDialogs();
                    else hud.ShowControls = !hud.ShowControls;
                    gameplayInput = false;
                }
            }
            Vector2 pointer = referencePointer ?? (mouse != null ? mouse.position.ReadValue() : Vector2.zero);
            bool administrativeInput = gameplayInput;
            bool mapInput=IslandHud.Modern && hud.WorldView && !typing && !hud.DialogOpen && !IsReferenceRun;
            Video?.ConfineForEdges((administrativeInput || mapInput) && Rig.EdgeScrolling && mouse!=null);
            gameplayInput &= !ArenaView;
            bool overWorld = !typing && !viewInput && !ArenaView && !hud.ViewingWorld && !hud.DialogOpen && !hud.DraggingMap && pointer.x >= IslandHud.PixelWidth && pointer.x < Screen.width &&
                             pointer.y >= 0 && pointer.y < Screen.height && !hud.CombatPanelContains(pointer) && !hud.VehiclePanelContains(pointer);
            if ((!gameplayInput && !CameraOnly) || !Application.isFocused || PlacingHut || ChoosingRallyPoint) StopCameraFollow();
            if (Application.isFocused && keys?.spaceKey.isPressed != true)
            {
                followingSelected = false;
                waitForSpaceRelease = false;
            }
            if (administrativeInput && keys != null)
            {
                if(Table==null && Sim.IsFourTribeMatch && Application.isFocused && keys.f8Key.wasPressedThisFrame)
                {
                    if(TryLoadInferno())return;
                    if(!HasInfernoSave)Message("No quicksave yet.",showInWorld:true);
                }
                if(Table==null && Sim.IsFourTribeMatch && Application.isFocused && keys.f9Key.wasPressedThisFrame)TrySaveInferno();
                if ((IslandHud.Modern || Sim.IsSkirmish) && Application.isFocused && keys.f7Key.wasPressedThisFrame)
                {
                    if (!ModelledSkirmish) ToggleSkirmishArt();
                    Message(TribalFigure.NextCaster(),showInWorld:true);
                }
                if (keys.pKey.wasPressedThisFrame && Application.isFocused) ToggleSoloPause();
            }
            bool readingStatus = ReadStatusShortcut(keys,(gameplayInput || IslandHud.Modern && (hud.ShowLevelStatus || administrativeInput && ArenaView)) && Application.isFocused);
            if(IslandHud.Modern && hud.ShowLevelStatus)gameplayInput=false;
            // The spectator rail takes over orders, while map navigation,
            // statistics, speed and pause remain available.
            bool spectatorCamera=gameplayInput && hud.Spectating;
            if(spectatorCamera)gameplayInput=false;
            bool mapPointKey = gameplayInput && Application.isFocused && Sim.IsFourTribeMatch && keys != null &&
                mouse?.middleButton.isPressed != true && ReadInfernoMapPoint(keys);
            if (gameplayInput && keys != null)
            {
                if (Table==null && keys.f6Key.wasPressedThisFrame && (IslandHud.Modern || Sim.IsSkirmish)) ToggleSkirmishArt();
                for (int i = 0; i < 9; i++)
                {
                    if (!keys[(Key)((int)Key.Digit1 + i)].wasPressedThisFrame) continue;
                    if (Sim.IsFourTribeMatch && i < InfernoJournal.GroupCount)
                    {
                        if(IslandHud.Modern)RecallCompany(i,keys.ctrlKey.isPressed,keys.shiftKey.isPressed,keys.altKey.isPressed);
                        else UseNumberedGroup(i,keys.shiftKey.isPressed,keys.ctrlKey.isPressed,keys.altKey.isPressed);
                    }
                    else if (i <= Sim.MyPeopleCount) Select(i);
                }
                if (Application.isFocused && Sim.IsFourTribeMatch)
                {
                    if (keys.homeKey.wasPressedThisFrame) hud.OpenInfernoTab(1);
                    if (keys.insertKey.wasPressedThisFrame) hud.OpenInfernoTab(0);
                    if (keys.pageUpKey.wasPressedThisFrame) hud.OpenInfernoTab(2);
                    if (keys.backspaceKey.wasPressedThisFrame && keys.shiftKey.isPressed) RecallPreviousSelection();
                }
                if (keys.tabKey.wasPressedThisFrame)
                {
                    if(SurveyingShore)FocusSlipway();
                    else CycleSelection(false);
                }
                if (keys.fKey.wasPressedThisFrame) FindIdleBrave();
                if (IslandHud.Modern && Application.isFocused && !keys.altKey.isPressed && !keys.ctrlKey.isPressed)
                {
                    if(keys.sKey.wasPressedThisFrame)
                    {
                        CancelSelectionDrag();
                        CancelTargeting();
                        StopSelectedOrder();
                    }
                    else if(Sim.IsFourTribeMatch && keys.aKey.wasPressedThisFrame && !AimingAdvance)ToggleAdvance();
                    else if(Sim.IsFourTribeMatch && keys.hKey.wasPressedThisFrame)HoldSelected();
                }
                if (!mapPointKey && keys.xKey.wasPressedThisFrame) StopSelectedOrder();
                if (keys.gKey.wasPressedThisFrame)
                {
                    if (IsNetworkHost || IsNetworkGuest) FocusPartnerPing();
                    else if (Sim.IsFourTribeMatch) GuardSelectedShaman();
                }
                if(IslandHud.Modern)ReadSpellShortcut(keys);
                else
                {
                    if (keys.lKey.wasPressedThisFrame) ChooseSpell(IslandSpell.LandBridge);
                    if (keys.iKey.wasPressedThisFrame && (Sim.LightningHead != null || Sim.IsSkirmish)) ChooseSpell(IslandSpell.Lightning);
                    if (keys.jKey.wasPressedThisFrame && Sim.IsSkirmish) ChooseSpell(IslandSpell.Blast);
                    if (keys.kKey.wasPressedThisFrame && Sim.IsSkirmish) ChooseSpell(IslandSpell.Swarm);
                    if (!mapPointKey && keys.cKey.wasPressedThisFrame && Sim.IsFourTribeMatch) ChooseSpell(IslandSpell.Convert);
                    if (keys.yKey.wasPressedThisFrame && Sim.IsFourTribeMatch) ChooseSpell(IslandSpell.Hypnotism);
                    if (keys.uKey.wasPressedThisFrame && Sim.IsFourTribeMatch) ChooseSpell(IslandSpell.Invisibility);
                    if (keys.mKey.wasPressedThisFrame && Sim.IsFourTribeMatch) ChooseSpell(IslandSpell.MagicalShield);
                }
                if (Application.isFocused && keys.nKey.wasPressedThisFrame && Sim.IsFourTribeMatch)
                    Sim.Orders.ReleaseWaiters();
                if (keys.bKey.wasPressedThisFrame)
                {
                    if (IslandHud.Modern && Sim.IsFourTribeMatch) hud.OpenInfernoTab(hud.BuildingsOpen ? 1 : 0);
                    else ToggleHutPlan();
                }
                if (keys.spaceKey.wasPressedThisFrame && Application.isFocused)
                {
                    if (PlacingHut) RotateHutPlan();
                    else if (Sim.RingingTower is {} tower && !ChoosingRallyPoint)
                    {
                        StopCameraFollow();
                        Rig.Center(WorldMap.Near(tower.X,Rig.Focus.x),WorldMap.Near(tower.Z,Rig.Focus.y));
                    }
                    else if (SelectionCount > 0 && !ChoosingRallyPoint && !waitForSpaceRelease) followingSelected = SelectedUnit.IsAlive;
                }
            }
            ReadCommandGesture(gameplayInput,keys);
            bool wasPanning = Rig.TerrainPanHeld;
            if ((gameplayInput || spectatorCamera || CameraOnly && !ArenaView) && Application.isFocused)
            {
                if (!ReadCameraViewShortcut(keys, mouse))
                {
                    float wheel = IslandCamera.WheelSteps(mouse);
                    Rig.ReadInput(pointer, overWorld || CameraOnly, !followingSelected && !selectionAnchor.HasValue,
                        landscape, wheel, !readingStatus, CameraOnly);
                    if (!CameraOnly && wheel != 0 && !overWorld && !wasPanning && !mouse.middleButton.isPressed &&
                        !mouse.leftButton.isPressed && !mouse.rightButton.isPressed)
                        hud.ScrollMap(pointer, wheel);
                }
            }
            // Entering the globe already cancelled the terrain gesture. Repeating
            // that every frame would continually disarm its edge scrolling.
            else if (!Application.isFocused || !mapInput && (!ArenaView || !administrativeInput)) Rig.CancelPointerGestures();
            // Leave the whole mouse gesture with the camera, including the frame the button lifts.
            CameraOwnsPointer = wasPanning || Rig.TerrainPanHeld;
            bool worldClick = gameplayInput && Application.isFocused && overWorld && mouse != null &&
                !CameraOwnsPointer && !mouse.middleButton.isPressed &&
                (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame);
            if (gameplayInput && Application.isFocused && !worldClick && mouse?.middleButton.isPressed != true && keys != null)
            {
                if (Sim.IsFourTribeMatch && !IslandHud.Modern && keys.hKey.wasPressedThisFrame)
                {
                    StopCameraFollow();
                    Rig.VisitLocation(Map.ShamanSpawn);
                }
                else if (Sim.IsFourTribeMatch && keys.periodKey.wasPressedThisFrame && Sim.MyShaman.IsAlive)
                {
                    StopCameraFollow();
                    Rig.VisitLocation(new Vector2(Sim.MyShaman.X, Sim.MyShaman.Z));
                }
                else if (!Sim.IsFourTribeMatch && keys.hKey.wasPressedThisFrame) FocusNextHut();
                else if (!mapPointKey && keys.vKey.wasPressedThisFrame) FocusCombat();
            }
            // While following, resolve clicks against the last displayed view, then position the
            // new frame once its simulation and interpolated follower coordinates are known.
            if (!followingSelected && !ArenaView) Rig.Position(landscape);
            if (!followingSelected || worldClick || HoldingSpell || selectionAnchor.HasValue) UpdateHover(pointer, overWorld);
            if(IslandHud.Modern)ReleaseSpell(keys,mouse,gameplayInput,overWorld,worldClick);
            if (!gameplayInput || !Application.isFocused || CameraOwnsPointer || mouse?.middleButton.isPressed == true ||
                Targeting || AimingAdvance || PlacingHut || ChoosingRallyPoint)
                CancelSelectionDrag();
            if (hud.QueryActive && Application.isFocused && overWorld && mouse!=null)
            {
                if (mouse.leftButton.wasPressedThisFrame) hud.OpenArticle(QueryWorld());
                else if (mouse.rightButton.wasPressedThisFrame) hud.CloseDialogs();
            }
            if (worldClick)
            {
                bool shift = keys != null && (keys.leftShiftKey.isPressed || keys.rightShiftKey.isPressed);
                if (mouse.leftButton.wasPressedThisFrame)
                {
                    if (Table!=null && keys?.altKey.isPressed==true)
                    {
                        if(HoverCell is {} spot)Table.MarkMap(spot.x,spot.y);
                    }
                    else if (shift && (IsNetworkHost || IsNetworkGuest))
                    {
                        if (HoverCell.HasValue) PingAt(HoverCell.Value);
                    }
                    else if(AimingAdvance)
                    {
                        if(HoverCell.HasValue)AdvanceTo(HoverCell.Value,shift);
                    }
                    else if (Targeting || PlacingHut || ChoosingRallyPoint) LeftClickWorld();
                    else BeginSelectionDrag(pointer);
                }
                if (mouse.rightButton.wasPressedThisFrame)
                {
                    CancelSelectionDrag();
                    if(!shift && FlagSite!=null)RightClickWorld(null,HoverCell);
                    else if(aimingAtDragon && !Targeting)AimVolley();
                    else if (!(shift && !AimingAdvance && !QuickAdvance && TryDrainMarsh()) && !DraftWorldCommand(keys,hoveringGuard) &&
                        (Targeting || PlacingHut || ChoosingRallyPoint || !ExposeSpyUnderPointer(pointer)))
                        RightClickWorld(hoveredSite, HoverCell, hoveringGuard, hoveredHut, shift, HoveredEnemyBuilding, pointedGround);
                }
            }
            if (selectionAnchor.HasValue && mouse != null)
                ReadSelectionDrag(pointer, overWorld, mouse.leftButton.wasReleasedThisFrame);
            double step = 1.0 / IslandSimulation.TicksPerSecond;
            // Keep the sub-turn fraction so positions and water stay at the displayed instant.
            if(Table!=null)Table.Advance(Time.unscaledDeltaTime);
            else if (!SoloPaused && !pausedAtFrameStart)
                accumulated += Time.unscaledDeltaTime * (referenceProgression && !referenceRealtime ? 4 : 1);
            while (accumulated >= step)
            {
                if (!IsNetworkGuest)
                {
                    RememberPositions();
                    Sim.Tick();
                    RecordBridgeEffects();
                    PruneSelection();
                    if (referenceCrossing) RecordCrossingTick();
                    CheckArrival();
                    if (referenceProgression) RecordProgressionTick();
                    PublishNetworkTick();
                }
                accumulated -= step;
            }
            float alpha = Table!=null ? Table.Fraction : IsNetworkGuest ? NetworkBlend : (float)(accumulated / step);
            if (ArenaView)
            {
                if (!Rig.ArenaView)
                {
                    StopCameraFollow();
                    CancelTargeting();
                    CancelSelectionDrag();
                    Rig.CancelPointerGestures();
                    hud.BeginArena();
                    UpdateHover(pointer, false);
                }
                if((administrativeInput || CameraOnly) && Application.isFocused)
                    Rig.ReadArenaInput(mouse,keys,pointer,landscape,!CameraOnly);
                FrameArena(alpha);
                gameplayInput = overWorld = false;
            }
            bool followFrame = followingSelected;
            if (followFrame)
            {
                if (SelectedUnit.IsAlive)
                {
                    Vector2 point = DisplayPosition(SelectedUnit, previousPositions[selectedIndex], alpha);
                    if(IslandHud.Modern)
                        point=VisibleFooting(SelectedUnit,followers[selectedIndex],point);
                    if (SelectedUnit.IsInsideHut && SelectedUnit.HutOrder is TrainingHut hut)
                        point = new Vector2(hut.X, hut.Z);
                    Rig.Center(WorldMap.Near(point.x, Rig.Focus.x), WorldMap.Near(point.y, Rig.Focus.y));
                }
                else StopCameraFollow();
                Rig.Position(landscape);
            }
            UpdateSpellSounds();
            landscape.SetSimulationTurn(Sim, alpha, Guide && !CameraOnly && !hud.DialogOpen ? TrainingProgressHut : null, Art,Rig.Camera.transform.rotation);
            foreach(var dragon in Sim.Angels)FlyingModel(dragon)?.Focus(dragon==SkyHover && dragon.Alive);
            smoke.Present(alpha);
            if (Sim.IsFourTribeMatch) PresentTowerSmoke();
            PoseFollowers(alpha);
            if(IslandHud.Modern)PosePortrait(Sim.TickNumber+alpha);
            workEffects?.Present(alpha);
            if (followFrame) UpdateHover(pointer, overWorld);
            UpdateRoutePreview(keys, mouse, pointer, gameplayInput, overWorld);
            if (PreviewState != RoutePreviewState.None)
                walkingRoute.ShowPreview(this, SelectedUnit, DisplayPosition(SelectedUnit, previousPositions[selectedIndex], alpha));
            else if (!CameraOnly && ShowWalkingRoute)
                walkingRoute.Show(this, SelectedUnit, DisplayPosition(SelectedUnit, previousPositions[selectedIndex], alpha));
            else
                walkingRoute.Hide();
            UpdateCastPreview(pointer);
            UpdatePlanPreview();
            if(IslandHud.Modern)
            {
                bool show=!CameraOnly && !Targeting && !AimingAdvance && !PlacingHut && !ChoosingRallyPoint && !hud.DialogOpen && !hud.ViewingWorld &&
                    !hoveredFollower.HasValue && !hoveringGuard && !SelectionBox.HasValue;
                landscape.LightBuilding(show?pointedBuildingSurface:null,show?HoveredEnemyBuilding:null,show?hoveredHut:null,
                    show && PointingAtHome?HoverCell:null,show?PointedStoneHead:null,show && hoveredBoat==null?pointedWood:null);
            }
            if (Time.unscaledTime >= noticeUntil || noticeAwaitingDelivery?.RewardPending == false)
            {
                Notice = null;
                noticeAwaitingDelivery = null;
            }
        }

        private void FrameArena(float alpha)
        {
            var center = Sim.ArenaCenter;
            Rig.FrameArmageddon(center.x, center.z, Sim.ArenaAge + alpha,Sim.ArenaCountdown-alpha);
            if(IslandHud.Modern)Rig.FrameSpectator(Sim,landscape,alpha);
            Rig.Position(landscape);
        }

        private void RecordBridgeEffects()
        {
            int turn = Sim.TickNumber;
            landscape.RecordBridgeWash(turn, smoke.Emissions(turn));
            smoke.RecordChanges(turn);
        }

        private void UpdateHover(Vector2 pointer, bool overWorld)
        {
            hoveredBoat = null;
            pointedWood = null;
            PointedSettlement = null;
            pointedBuildingSurface = null;
            PointedBuildingInfo = null;
            pointedHeadSurface = null;
            HoverCell = null;
            HoveredEnemyBuilding = null;
            PointingAtHome = false;
            Ray pickRay = overWorld ? Rig.Camera.ScreenPointToRay(pointer) : default;
            float groundDistance = float.PositiveInfinity;
            pointedGround = null;
            if (overWorld && landscape.TryPick(pickRay, out Vector3 hit))
            {
                groundDistance = Vector3.Distance(pickRay.origin, hit);
                HoverCell = new Vector2Int(WrapCell(hit.x), WrapCell(hit.z));
                spellAim = new Vector2(hit.x, hit.z);
                pointedGround = spellAim;
            }
            if (PointAtDragon(pickRay,groundDistance) || ChoosingRallyPoint)
            {
                hoveredSite = null;
                hoveringGuard = false;
                hoveredEnemy = null;
                hoveredHut = null;
                hoveredFollower = null;
                return;
            }
            if (overWorld && !PlacingHut && hud.TryPointAtShore(pointer, out var marked))
            {
                HoverCell = marked;
                spellAim = marked;
            }
            hoveredSite = overWorld && !Targeting && !PlacingHut && (Sim.Head != null || Sim.FirestormHead != null || Sim.OnShores) ?
                PickWorshipSite(pickRay, pointer, groundDistance) : null;
            hoveredEnemy = null;
            hoveringGuard = overWorld && !PlacingHut && HitGuard(pointer, groundDistance);
            hoveredHut = overWorld && !Targeting && !PlacingHut ? PickTrainingHut(pickRay, groundDistance) : null;
            if (overWorld && !Targeting && !PlacingHut && hoveredHut == null && !hoveredSite.HasValue &&
                landscape.TryPickHomeHut(pickRay, groundDistance, out var dwelling))
            {
                PointingAtHome = true;
                HoverCell = dwelling;
            }
            // Use the front surface under the pointer. A distant roof or its
            // ground plot must not steal the order from a visible tree crown.
            float timberLimit=float.PositiveInfinity;
            if (Sim.IsFourTribeMatch && overWorld && !PlacingHut && !Targeting && (hud.QueryActive || SelectedTimberWorker()))
            {
                float depth=groundDistance;
                pointedWood=landscape.PickTimber(pickRay,Sim,ref depth);
                if (IslandHud.Modern && pointedWood!=null) timberLimit=depth;
            }
            if (Sim.DakiniBuildings.Count > 0 && overWorld && !PlacingHut && !hoveringGuard &&
                (!Targeting || TargetingLightning || TargetingBlast))
            {
                HoveredEnemyBuilding = landscape.PickDakiniBuilding(pickRay,Mathf.Min(groundDistance,timberLimit),out var roof,includeGround:!TargetingLightning);
                if (!Targeting && HoveredEnemyBuilding is {} other && Sim.Allied(Sim.Viewer,other.Owner)) HoveredEnemyBuilding = null;
                if (Targeting && HoveredEnemyBuilding != null)
                {
                    spellAim = TargetingBlast ? new Vector2(roof.x, roof.z) :
                        new Vector2(HoveredEnemyBuilding.X, HoveredEnemyBuilding.Z);
                    HoverCell = new Vector2Int(WrapCell(spellAim.x), WrapCell(spellAim.y));
                }
            }
            // Blast pushes outward from the clicked ground point. Snapping to the guard's
            // centre makes clicks on opposite sides of the same actor indistinguishable.
            if (hoveringGuard && TargetingLightning)
            {
                spellAim = new Vector2(hoveredEnemy.X, hoveredEnemy.Z);
                HoverCell = new Vector2Int(WrapCell(spellAim.x), WrapCell(spellAim.y));
            }
            if (Sim.IsFourTribeMatch && overWorld && !PlacingHut)
            {
                if (!Targeting && landscape.TryPickBoat(pickRay,out var boat)) hoveredBoat = boat;
                var roof = landscape.PickVillageSite(pickRay,groundDistance,out bool onStructure,timberLimit);
                if (IslandHud.Modern && (roof!=null || HoveredEnemyBuilding!=null)) pointedWood=null;
                if (roof != null)
                    foreach (var site in Sim.Dwellings)
                        if (site.Construction == roof) { pointedBuildingSurface=site; break; }
                // Ground triangles and the plan colliders can separate on a
                // steep plot. Use the exact wrapped building footprint as a
                // fallback, never a bounding square around the centre.
                if(IslandHud.Modern && !Targeting && pointedWood==null && pointedBuildingSurface==null && HoverCell is Vector2Int pointerCell)
                    pointedBuildingSurface=PlotAt(pointerCell);
                if (!Targeting)
                {
                    PointedSettlement=pointedBuildingSurface;
                    if (HoveredEnemyBuilding==null && pointedBuildingSurface!=null && !Sim.Allied(Sim.Viewer,pointedBuildingSurface.Tribe) &&
                        pointedBuildingSurface?.AssaultTarget?.UnderConstruction==true)
                        HoveredEnemyBuilding=pointedBuildingSurface.AssaultTarget;
                }
                if (onStructure || roof?.Stage<0 || IslandHud.Modern && pointedBuildingSurface!=null) PointedBuildingInfo=pointedBuildingSurface;
            }
            hoveredFollower = null;
            if (overWorld && !Targeting && !PlacingHut)
            {
                float nearest = float.MaxValue;
                bool foundBody = false;
                for (int i = 0; i <= Sim.MyPeopleCount; i++)
                {
                    var view = followers[i];
                    var unit = UnitAt(i);
                    if (!unit.IsAlive || unit.IsInsideHut ||
                        !view.HitTest(Rig.Camera, pointer, CanControl(unit.Role) ? SelectionPadding : 0f)) continue;
                    bool body = view.HitsBody(pickRay);
                    if (foundBody && !body) continue;
                    // A near miss can hit the ground well in front of the follower. Check the
                    // follower's own sightline in that case so sloping ground doesn't steal the click.
                    if (body ? !landscape.CanSeeActor(pickRay, Vector3.Dot(view.AimPoint - pickRay.origin, pickRay.direction), groundDistance) :
                        !CanSeeFollower(view)) continue;
                    // Transparent sprites sort by their pivot's distance from the perspective camera.
                    // If the pointer misses all bodies, use the nearest padded target as before.
                    float distance = body ? (view.SpritePivot - Rig.Camera.transform.position).sqrMagnitude :
                        ((Vector2)Rig.Camera.WorldToScreenPoint(view.AimPoint) - pointer).sqrMagnitude;
                    if (body == foundBody && distance >= nearest) continue;
                    foundBody = body;
                    nearest = distance;
                    hoveredFollower = i;
                }
                // A padded near miss on a friend should not steal a rival's body.
                if(IslandHud.Modern && hoveringGuard && !foundBody)hoveredFollower=null;
            }
        }

        private bool HitGuard(Vector2 pointer, float? groundDistance = null)
        {
            var ray = Rig.Camera.ScreenPointToRay(pointer);
            float nearest = float.PositiveInfinity;
            hoveredEnemy = null;
            for (int i = 0; i < Sim.OtherPeople.Count; i++)
            {
                var view = enemyViews[i];
                var candidate = Sim.OtherPeople[i];
                if (candidate.IsInsideHut || (candidate.DisplayTribe == Sim.Viewer && (SelectionCount != 1 || Selected != UnitRole.Spy)) ||
                    !candidate.IsAlive || candidate.IsInvisible || !view.HitTest(Rig.Camera, pointer, Sim.IsSkirmish ? 4f : 0f)) continue;
                float depth = Vector3.Dot(view.AimPoint - ray.origin, ray.direction);
                if (depth >= nearest || !landscape.CanSeeActor(ray, depth, groundDistance)) continue;
                hoveredEnemy = Sim.OtherPeople[i];
                nearest = depth;
            }
            return hoveredEnemy != null;
        }

        private bool ExposeSpyUnderPointer(Vector2 pointer)
        {
            if (!Sim.IsFourTribeMatch || hud.QueryActive) return false;
            var ray = Rig.Camera.ScreenPointToRay(pointer);
            SimUnit suspect = null;
            PopulousCharacterView ordinaryTarget = null;
            float closest = float.PositiveInfinity;
            for (int i = 0; i < Sim.OtherPeople.Count; i++)
            {
                var person = Sim.OtherPeople[i];
                if (person == hoveredEnemy) ordinaryTarget = enemyViews[i];
                if (!person.IsAlive || person.IsInvisible || person.IsInsideHut || person.DisplayTribe == person.Tribe || Sim.Allied(person.Tribe,Sim.Viewer)) continue;
                var view = enemyViews[i];
                float depth = Vector3.Dot(view.AimPoint - ray.origin, ray.direction);
                if (depth >= closest || !view.HitsBody(ray) || !landscape.CanSeeActor(ray, depth)) continue;
                closest = depth;
                suspect = person;
            }
            if (suspect == null) return false;
            if (hoveredFollower.HasValue && InFront(followers[hoveredFollower.Value])) return false;
            if (ordinaryTarget != null && hoveredEnemy != suspect && InFront(ordinaryTarget)) return false;
            if(SelectionCount==0 && SelectedBoat==null)return Sim.Orders.ExposeEnemySpy(suspect);
            // Choosing a specific disguised actor is a direct order, even
            // when that person appears to belong to our own tribe.
            AttackRival(suspect);
            return true;

            bool InFront(PopulousCharacterView view) =>
                Vector3.Dot(view.AimPoint - ray.origin, ray.direction) < closest && view.HitsBody(ray);
        }

        private void LeftClickWorld()
        {
            if (ChoosingRallyPoint)
            {
                if (HoverCell.HasValue) SetRallyPoint(HoverCell);
            }
            else if (PlacingHut) PlaceHutAtPointer();
            else if (Targeting)
            {
                if (HoverCell.HasValue)
                {
                    bool repeat=Sim.IsFourTribeMatch && Keyboard.current?.ctrlKey.isPressed==true &&
                        Sim.SpellShots((int)armedSpell)>1;
                    if(aimingAtDragon && TargetingLightning)AimSkyBolt();
                    else Cast(spellAim);
                    if (repeat) Targeting=true;
                }
            }
            else SelectUnderPointer(hoveredFollower, hoveredHut);
        }

        private void RightClickWorld(WorshipSite? site, Vector2Int? ground, bool guard = false, TrainingHut hut = null, bool shift = false, DakiniBuilding enemyBuilding = null, Vector2? worldPoint = null)
        {
            if (Targeting || PlacingHut || ChoosingRallyPoint) CancelTargeting();
            else if(!shift && hoveredFollower==0 && RallyToShaman())return;
            else if(!shift && SetBuildingFlag(ground,PointedSettlement==InspectedSettlement))return;
            else if(IslandHud.Modern && AppearanceTarget() is {} model)AttackRival(model);
            else if(IslandHud.Modern && guard && PointingAtAlly)
            {
                if(SelectionCount==0 && SelectedBoat==null)hud.InspectRival(hoveredEnemy);
                else if(ground.HasValue)Move(ground.Value);
            }
            else if (IslandHud.Modern && guard && hoveredEnemy!=null)
            {
                if(SelectionCount==0 && SelectedBoat==null)hud.InspectRival(hoveredEnemy);
                else OrderAttack();
            }
            else if (!IslandHud.Modern && shift && Sim.IsFourTribeMatch && ground.HasValue && worldPoint is Vector2 point && Sim.Orders.RemoveSwamp(point.x,point.y)) return;
            else if (shift && PointedSettlement != null && Sim.Orders.CancelSettlementPlan(PointedSettlement)) return;
            else if (Sim.IsFourTribeMatch && SelectedBoat==null && hoveredFollower is int person &&
                     (SelectionCount==0 || SelectionCount==1 && IsSelected(person)))
                hud.InspectPerson(person,UnitAt(person));
            else if (hoveredBoat?.Tribe==Sim.Viewer && SelectionCount==0 && (SelectedBoat==null || SelectedBoat==hoveredBoat))
                InspectBoat(hoveredBoat);
            else if (SelectedBoat==null && SelectionCount==0 && PointedSettlement!=null) InspectSettlement(PointedSettlement);
            else if (SelectedBoat!=null && enemyBuilding!=null && !guard) AttackBuilding(enemyBuilding);
            else if (SelectedBoat!=null && guard) OrderAttack();
            else if (SelectedBoat != null && ground.HasValue) Move(ground.Value);
            else if (hoveredBoat != null && hoveredBoat.CanEmbark(Sim.Viewer) && SelectionCount > 0 && !HasEmbarkedSelection)
            {
                bool boarded=false;
                foreach (int slot in selectedIndices) boarded|=Sim.Orders.OrderBoard(UnitAt(slot),hoveredBoat);
                if (ground.HasValue) Signal(ground.Value,boarded?OrderFlash.Work:OrderFlash.Denied);
            }
            else if (Sim.IsFourTribeMatch && hoveredFollower==0 && SelectionCount>(IsSelected(0) ? 1 : 0)) GuardSelectedShaman();
            else if (guard) OrderAttack();
            else if (enemyBuilding != null) AttackBuilding(enemyBuilding);
            else if (hut != null && shift) InspectHut(hut, true);
            else if (hut != null) OrderHut(hut);
            else if (site.HasValue) Worship(site.Value);
            else if (PointedSettlement?.Tribe == Sim.Viewer)
            {
                if(AssignSettlementWorkers(PointedSettlement)==0 && SelectionCount>0)
                {
                    Signal(new Vector2(PointedSettlement.X,PointedSettlement.Z),OrderFlash.Denied);
                    if(IslandHud.Modern) Message(Sim.RaiderAt(PointedSettlement)!=null ? "Select an available defender." : PointedSettlement.Complete ?
                        "No space for that group here." : "Select an available Brave to build.",showInWorld:true);
                }
            }
            else if (pointedWood!=null && SelectedTimberWorker()) OrderPointedTimber();
            else if (!IslandHud.Modern && ground.HasValue && Sim.IsFourTribeMatch && OrderAtSettlement(ground.Value)) return;
            else if (ground.HasValue && shift && CanOrderIdleBraves) GatherIdleBraves(ground.Value);
            else if (ground.HasValue) Move(ground.Value);
        }

        internal bool CanOrderIdleBraves => CanPauseSolo && Sim.Head != null;

        private void GatherIdleBraves(Vector2Int cell)
        {
            if (!Sim.Orders.TryOrderIdleBraves(cell.x, cell.y, out int ordered))
            {
                Message("Choose dry land for the gathering point.", showInWorld: true);
                return;
            }
            if (ordered == 0)
            {
                Message("No idle Braves to gather.", showInWorld: true);
                return;
            }
            OrderCell = cell;
            OrderTime = Time.unscaledTime;
            Signal(cell,OrderFlash.Move);
            string followersOrdered = ordered == 1 ? "1 idle Brave" : $"{ordered} idle Braves";
            Message($"{followersOrdered} ordered to gather.", showInWorld: true);
            Debug.Log($"{followersOrdered} ordered to gather at {cell} on turn {Sim.TickNumber}.");
        }

        internal DakiniBuilding HoveredEnemyBuilding { get; private set; }

        private void AttackBuilding(DakiniBuilding site)
        {
            var cell = new Vector2Int(site.X, site.Z);
            int count = 0;
            foreach (int i in SelectedAttackers())
            {
                if (!Sim.Orders.OrderBuildingAttack(UnitAt(i), site)) continue;
                if (count++ == 0) followers[i].AcknowledgeMove(cell);
            }
            if (count == 0)
            {
                Message("Select a follower to attack this building.", showInWorld: true);
                return;
            }
            OrderCell = cell;
            OrderTime = Time.unscaledTime;
            Signal(cell,OrderFlash.Strike);
            if(!IslandHud.Modern)Message($"Attack the {site.Owner} {site.Name}.", forSelection:true);
        }

        private IEnumerable<int> SelectedAttackers() =>
            SelectionCount==0 && SelectedBoat!=null
                ? Enumerable.Range(0,Sim.MyPeopleCount+1).Where(i=>UnitAt(i).Boat==SelectedBoat)
                : selectedIndices;

        private bool PointingAtAlly=>Sim.OnShores && hoveredEnemy!=null && hoveredEnemy.DisplayTribe!=Sim.Viewer &&
            Sim.Allied(Sim.Viewer,hoveredEnemy.DisplayTribe);

        private void OrderAttack() => AttackRival(hoveredEnemy ?? Sim.VaultGuard);

        private void AttackRival(SimUnit guard)
        {
            if (guard == null) return;
            var cell = new Vector2Int(WrapCell(guard.X), WrapCell(guard.Z));
            int ordered = 0;
            foreach (int i in SelectedAttackers())
            {
                if (!Sim.Orders.OrderAttack(UnitAt(i), guard)) continue;
                if (ordered == 0) followers[i].AcknowledgeMove(cell);
                ordered++;
            }
            if (ordered == 0)
            {
                if(IslandHud.Modern)
                {
                    Signal(cell,OrderFlash.Denied);
                }
                return;
            }
            OrderCell = cell;
            OrderTime = Time.unscaledTime;
            bool roleAction=RoleCursor(guard) is PointerState.Mask or PointerState.Preach;
            Signal(new Vector2(guard.X,guard.Z),roleAction?OrderFlash.Work:OrderFlash.Strike);
            if(IslandHud.Modern)return;
            Message($"Attack the {guard.DisplayTribe} {guard.DisplayRole(Sim.Viewer)}.", forSelection: true);
        }

        private void CheckArrival()
        {
            if (Sim.IsSkirmish) return;
            if (!Sim.HasCastLandBridge || (Crossed && (Sim.Vault == null || ReachedDakiniShore))) return;
            for (int i = 0; i <= Sim.MyPeopleCount; i++)
            {
                var unit = UnitAt(i);
                if (!unit.IsAlive || unit.HasDestination) continue;
                int cell = WrapCell(unit.Z) * Map.Size + WrapCell(unit.X);
                if (Sim.Vault != null && !ReachedDakiniShore && dakiniIsland[cell])
                {
                    ReachedDakiniShore = true;
                    Message("Your tribe reached the Dakini shore.");
                    Debug.Log($"Reached the Dakini shore on turn {Sim.TickNumber}.");
                }
                if (i > 0 && !Crossed && farIsland[cell])
                {
                    Crossed = true;
                    Message("The Brave reached the far shore.");
                    Debug.Log($"Brave {i} arrived across the channel on turn {Sim.TickNumber}.");
                }
            }
        }

        internal SimUnit UnitAt(int index) => index == 0 ? Sim.MyShaman : Sim.MyPeople[index - 1];

        private void RememberPositions()
        {
            if(spellLight)spellLight.RememberClouds();
            bool track=IslandHud.Modern && ModelledSkirmish;
            if(track)foreach(var view in wildmanViews)view.Remember();
            for (int i = 0; i < Sim.OtherPeople.Count; i++)
            {
                previousEnemies[i] = new Vector2(Sim.OtherPeople[i].X, Sim.OtherPeople[i].Z);
                if(track)enemyViews[i].Flight.Remember(this,Sim.OtherPeople[i]);
            }
            for (int i = 0; i <= Sim.MyPeopleCount; i++)
            {
                var unit = UnitAt(i);
                previousPositions[i] = new Vector2(unit.X, unit.Z);
                if(track)followers[i].Flight.Remember(this,unit);
            }
        }

        private WalkingSpace walkingSpace;
        private readonly WallPositions wallPlaces=new WallPositions();

        private void PoseFollowers(float alpha)
        {
            bool models=IslandHud.Modern && ModelledSkirmish;
            if(models)
            {
                contacts.Clear();
                wallPlaces.Begin(Sim);
                walkingSpace.Prepare(this,landscape,followers,previousPositions,enemyViews,previousEnemies);
            }
            foreach (var view in wildmanViews) view.Present(alpha,walkingSpace);
            for (int i = 0; i <= Sim.MyPeopleCount; i++)
                Pose(followers[i], UnitAt(i), previousPositions[i], alpha, i == 0 && Sim.IsShamanCasting);
            if(!models)SortCoincidentFollowers();
            for (int i = 0; i < enemyViews.Length; i++)
            {
                if (i < Sim.OtherPeople.Count)
                {
                    var unit = Sim.OtherPeople[i];
                    bool casting = unit.Role == UnitRole.Shaman && (Sim.RivalCastAge(unit.Tribe) >= 0 || Sim.HazardCastAgeFor(unit.Tribe) >= 0 || Sim.SummonCastAgeFor(unit.Tribe) >= 0 || Sim.ConvertCastAgeFor(unit.Tribe) >= 0 || Sim.HypnotismCastAgeFor(unit.Tribe) >= 0 || Sim.EnchantmentCastAgeFor(unit.Tribe) >= 0);
                    Pose(enemyViews[i], unit, previousEnemies[i], alpha, casting);
                    if(IslandHud.Modern)enemyViews[i].Trace(!CameraOnly && enemyViews[i].Flight.Tumble && !unit.IsInvisible);
                }
                else if (enemyViews[i].gameObject.activeSelf) enemyViews[i].gameObject.SetActive(false);
            }
            if(models)AlignStrikes();
            UpdateFollowerSelection();
        }

        private void SortCoincidentFollowers()
        {
            // At a shared destination two sprites can have the exact same pivot. Give just
            // those sprites a local draw order while the group keeps their normal world depth.
            for (int i = 0; i <= Sim.MyPeopleCount; i++)
            {
                var view = followers[i];
                Transform group = null;
                var unit = UnitAt(i);
                if ((unit.IsAlive || unit.IsDying) && !unit.IsInsideHut)
                {
                    for (int j = 0; j <= Sim.MyPeopleCount; j++)
                    {
                        if (i == j || !view.GroundPosition.Equals(followers[j].GroundPosition)) continue;
                        var other = UnitAt(j);
                        if ((!other.IsAlive && !other.IsDying) || other.IsInsideHut) continue;
                        int first = Math.Min(i, j);
                        group = followerSortGroups[first];
                        if (first == i)
                        {
                            if (group == null)
                            {
                                group = new GameObject("Coincident followers").transform;
                                group.SetParent(island.transform, false);
                                group.gameObject.AddComponent<UnityEngine.Rendering.SortingGroup>();
                                followerSortGroups[first] = group;
                            }
                            group.position = view.BillboardPosition(Rig.Camera.transform.forward);
                        }
                        break;
                    }
                }
                view.SetSortingGroup(group, island.transform, i);
            }
        }

        private void UpdateFollowerSelection()
        {
            for (int i = 0; i < followerSelections.Length; i++)
            {
                bool selected=IsSelected(i);
                bool preview=IslandHud.Modern && i<=Sim.MyPeopleCount && SelectionBox is Rect drag &&
                    InsideSelection(i,drag,out _);
                bool show=IslandHud.Modern ? (preview || selected && (!SelectionBox.HasValue || ExtendSelection)) : Guide && selected;
                show=show && !CameraOnly && !ArenaView && i<=Sim.MyPeopleCount && UnitAt(i).IsAlive && !UnitAt(i).IsInsideHut &&
                    (!IslandHud.Modern || UnitAt(i).Boat==null && !UnitAt(i).InGuardTower);
                if(IslandHud.Modern && i<followers.Length && followers[i])
                    followers[i].Trace(show || !CameraOnly && i<=Sim.MyPeopleCount && followers[i].Flight.Tumble);
                if(!show)
                {
                    followerSelections[i]?.Hide();
                    continue;
                }
                var view = followers[i];
                Vector3 position = view.transform.position;
                followerSelections[i] ??= new FollowerSelectionView(landscape, Map);
                followerSelections[i].Show(new Vector2(position.x, position.z), view.AimPoint.y,preview);
            }
        }

        private static Vector2 DisplayPosition(SimUnit unit, Vector2 previous, float alpha) => new Vector2(
            Mathf.Lerp(previous.x, WorldMap.Near(unit.X, previous.x), alpha),
            Mathf.Lerp(previous.y, WorldMap.Near(unit.Z, previous.y), alpha));

        private void Pose(PopulousCharacterView view, SimUnit unit, Vector2 prev, float alpha, bool casting)
        {
            int spirit=unit.SpiritDraw(Sim.TickNumber);
            bool present = unit.IsAlive || spirit>=0 || (unit.IsDying && (unit.SoulStart<0 || Sim.TickNumber<unit.SoulStart));
            if(IslandHud.Modern && ModelledSkirmish)
                view.Finish.Present(unit,Map,Sim.TickNumber+alpha,ref spirit,ref present);
            if(IslandHud.Modern && unit.ArenaArrival>Sim.TickNumber)present=false;
            if (view.gameObject.activeSelf != present) view.gameObject.SetActive(present);
            if (!present) return;
            // Indoor followers can still answer when selected by number or from the sidebar.
            view.SetEnchantment(unit,Sim.TickNumber,Sim.Viewer);
            bool indoors = unit.IsInsideHut && !unit.InGuardTower;
            view.ShowFigure(!indoors && (spirit>=0 || !unit.IsInvisible || unit.Tribe == Sim.Viewer));
            if (indoors) return;
            bool joining=unit.FoundingAt(Sim.TickNumber);
            view.SetRole(unit.DisplayRole(Sim.Viewer), (IslandHud.Modern || Sim.IsSkirmish) && ModelledSkirmish,
                joining?Tribe.Neutral:Sim.BannerFor(unit.DisplayTribe));
            if(IslandHud.Modern && unit.RelocatedTurn==Sim.TickNumber)
            {
                // Teleport and the entrance to the arena aren't walking
                // segments. Never sweep a body across the map for a frame.
                prev=new Vector2(unit.X,unit.Z);
                view.Stride=default;
            }
            Vector2 position = DisplayPosition(unit, prev, alpha);
            var facing=new Vector2(unit.FacingX,unit.FacingZ);
            if(IslandHud.Modern && ModelledSkirmish)
            {
                view.Stride.Apply(unit,prev,Sim.TickNumber,alpha,ref position);
                view.Passing.Apply(unit,Sim.TickNumber,alpha,ref position,ref facing);
                view.Footing.Apply(unit,landscape,Map,wallPlaces,Sim.TickNumber+alpha,ref position,ref facing);
                view.Duel.Apply(unit,Map,Sim.TickNumber+alpha,ref position,ref facing);
            }
            bool hasPrayerOrder = HasWorshipOrder(unit);
            bool praying = hasPrayerOrder ? IsPraying(unit) : Sim.MyPeopleCount > 1 && unit.IsPrayingToShaman;
            var fightAction=unit.DrawnAction(Sim.TickNumber);
            var pose = unit.IsDying ? CharacterPose.Idle : casting ? CharacterPose.Cast :
                unit.InCombat || fightAction!=CombatAction.Idle ? FightPose(fightAction) :
                unit.AttackTarget != null && unit.IsMoving ? CharacterPose.Walk :
                praying ? CharacterPose.Pray :
                Sim.Vault?.IsStanding(unit) == true ? CharacterPose.Idle :
                unit.PrisonWalking || unit.IsMoving || (hasPrayerOrder && !unit.HasDestination) ? CharacterPose.Walk : CharacterPose.Idle;
            int personalCastAge = unit.Role == UnitRole.Shaman ? Mathf.Max(Sim.ConvertCastAgeFor(unit.Tribe), Mathf.Max(Sim.HypnotismCastAgeFor(unit.Tribe), Sim.EnchantmentCastAgeFor(unit.Tribe))) : -1;
            if (unit.Role == UnitRole.Shaman && personalCastAge < 0) personalCastAge = Mathf.Max(Sim.HazardCastAgeFor(unit.Tribe),Sim.SummonCastAgeFor(unit.Tribe));
            if (unit.Role == UnitRole.Shaman && personalCastAge < 0) personalCastAge = Sim.RivalCastAge(unit.Tribe);
            if (unit == Sim.MyShaman && personalCastAge < 0) personalCastAge = Sim.ExceptionalCastAge;
            if (unit == Sim.MyShaman && personalCastAge < 0) personalCastAge = Mathf.Max(Sim.FlattenCastAge,Mathf.Max(Sim.FireDisasterCastAge,Sim.GroundSpellCastAge));
            float phase = casting ? (personalCastAge >= 0 ? personalCastAge / (float)Sim.CastingTurns : Sim.CastAnimationProgress) : unit.AirDraw < 0 && fightAction!=CombatAction.Idle ?
                Mathf.Clamp01((Sim.TickNumber - unit.CombatActionTurn + alpha) / Mathf.Max(1,unit.PoseEnds-unit.CombatActionTurn)) : -1;
            if(IslandHud.Modern && ModelledSkirmish && !casting && phase>=0)
                phase=MeleeStance.StrikePhase(unit.Role,fightAction,phase,unit.ContactDelay,unit.CombatActionDuration);
            if(IslandHud.Modern && ModelledSkirmish && spirit<0 && !casting && pose==CharacterPose.Idle)
            {
                var finish=view.Finish.ContinueSwing(unit,Sim.TickNumber+alpha,fightAction,ref facing,ref phase);
                if(finish!=fightAction)pose=FightPose(finish);
            }
            var point = WorldPoint(position.x, position.y) + Vector3.up * (Mathf.Max(unit.Boat?.PassengerHeight ?? 0, Mathf.Max(unit.LightningBodyHeight, unit.AirHeight)) * WorldMap.HeightScale);
            bool flightSample=IslandHud.Modern && ModelledSkirmish &&
                view.Flight.Sample(this,unit,prev,alpha,ref point,ref facing);
            if (!flightSample && Sim.TryBlastFlightPose(unit,alpha,out var flight))
            {
                point = WorldPoint(flight.x,flight.z);
                point.y += flight.altitude * WorldMap.HeightScale - Map.SurfaceHeight(flight.x,flight.z);
            }
            if(IslandHud.Modern && ModelledSkirmish && (unit.AngelCarrier!=null || flightSample))
                view.Flight.Carry(unit.AngelCarrier==null?null:landscape.Spirit(unit.AngelCarrier),
                    unit,Sim.TickNumber,alpha,ref point,ref facing);
            view.Crossing=null;
            view.LandingPhase=-1;
            if (unit.Boat!=null && IslandHud.Modern)
            {
                view.Crossing=landscape.Crossing(unit.Boat,alpha,Sim.TickNumber+alpha,Rig.Focus);
                view.Seat=unit.VehicleSeat;
                point=view.Crossing.Passenger(view.Seat);
            }
            else if(IslandHud.Modern && Sim.TryLandingStep(unit,alpha,out var landing))
            {
                var path=landscape.Crossing(landing.ship,alpha,Sim.TickNumber+alpha,Rig.Focus);
                view.Seat=unit.VehicleSeat;
                view.LandingPhase=landing.phase;
                point=path.StepAshore(view.Seat,WorldPoint(landing.x,landing.z),landing.phase);
            }
            if (unit.InGuardTower) point = TowerFixturePoint(unit.Residence,480f/752f);
            int sermon = unit.PreachingDraw(Sim.TickNumber);
            // A convert is a fresh member of the new roster. Carry the
            // kneeling pose across the switch and rise in the new colours.
            if(IslandHud.Modern && unit.SteadfastUntil>Sim.TickNumber && unit.ConversionFlashTurn>=0 &&
                Sim.TickNumber-unit.ConversionFlashTurn<2 && !unit.InCombat && !unit.IsMoving)
                sermon=144;
            int spy = unit.SpyDraw(Sim.TickNumber);
            int drowning = spirit>=0 ? spirit : unit.SwampDraw(Sim.TickNumber);
            point.y+=unit.SpiritHeight(Sim.TickNumber,alpha)*WorldMap.HeightScale;
            if(IslandHud.Modern && ModelledSkirmish)point.y+=view.Finish.Rise;
            int deckPose=unit.FirewarriorDraw(Sim.TickNumber);
            if (deckPose<0) deckPose=unit.Role==UnitRole.Shaman ? 424 : 408;
            float voyageFrame=unit.Boat==null ? -1 : unit.Boat.Route==null ? 0 :
                Mathf.Max(0,Sim.TickNumber-unit.Boat.TravelStart+alpha);
            int draw=drowning >= 0 ? drowning : unit.Boat != null ? deckPose : unit.LightningDraw >= 0 ? unit.LightningDraw : unit.AirDraw >= 0 ? unit.AirDraw :
                    unit.GroundShoved ? (unit.Role == UnitRole.Shaman ? 584 : 296) :
                    unit.GroundBurnUntil>Sim.TickNumber ? (unit.Role==UnitRole.Shaman ? 616 : 416) :
                    unit.PanicDraw >= 0 ? unit.PanicDraw : unit.BuildingDraw >= 0 ? unit.BuildingDraw :
                    spy >= 0 ? spy : sermon >= 0 ? sermon : unit.FirewarriorDraw(Sim.TickNumber);
            if(IslandHud.Modern && unit.AtBuilding && unit.Role==UnitRole.Shaman && !unit.HittingBuilding && draw==616)
            {
                draw=-1;
                pose=CharacterPose.Idle;
            }
            if (Sim.IsFourTribeMatch && unit.AttackTarget!=null && fightAction==CombatAction.Idle &&
                !unit.IsDying && !unit.IsAirborne && !unit.GroundShoved && unit.Boat==null && !casting && draw<0 &&
                (unit.TribalFight!=null || unit.AttackTarget.TribalFight!=null))
            {
                // Fighters walk around the defender to take a place in the fight or its
                // outside ring. No ordinary pathfinding order runs during these steps.
                var step=new Vector2(GridRoutes.Delta(prev.x,unit.X,Map.Size),GridRoutes.Delta(prev.y,unit.Z,Map.Size));
                if (step.sqrMagnitude>.000009f && step.sqrMagnitude<.25f)
                {
                    pose=CharacterPose.Walk;
                    phase=-1;
                    facing=step.normalized;
                }
                else if (unit.Role!=UnitRole.Shaman && unit.TribalFight?.Formed==false &&
                    (unit.OpeningPush || unit.OpeningShoveTurn>=0 && Sim.TickNumber==unit.OpeningShoveTurn+6))
                {
                    // During the opening, the feet keep their walking rhythm even on a stationary turn.
                    pose=CharacterPose.Walk;
                    phase=-1;
                }
            }
            int frame=spirit>=0 ? unit.SpiritFrame(Sim.TickNumber,alpha) : unit.PreachingFrame(Sim.TickNumber,draw);
            bool openingShove=draw<0 && !casting && !unit.IsDying && unit.ShowingOpeningShove(Sim.TickNumber);
            if (draw<0 && !casting && !unit.IsDying &&
                (fightAction is CombatAction.Push or CombatAction.Punch or CombatAction.Kick ||
                 fightAction==CombatAction.Flinch && unit.Role!=UnitRole.Shaman))
                frame=Sim.TickNumber-unit.CombatActionTurn;
            if (draw==112 && unit.AirDraw==112)
            {
                // The first step of a fast shove carries the fourth flinch frame into release.
                draw=-1;
                pose=CharacterPose.Flinch;
                frame=4;
            }
            if(IslandHud.Modern && ModelledSkirmish && pose==CharacterPose.Flinch && phase>=0)
                phase=view.Duel.Reaction(Sim.TickNumber+alpha,phase,unit.PoseEnds);
            if(IslandHud.Modern && ModelledSkirmish && view.Duel.Skidding && !unit.IsDying && !casting &&
                unit.LightningDraw<0 && draw is -1 or 48 or 128 or 424 or 112 or 296 or 584)
            {
                pose=CharacterPose.Pushed;
                draw=-1;
                phase=Mathf.Clamp01(view.Duel.SkidAge/3.8f);
            }
            if(IslandHud.Modern && ModelledSkirmish && unit.DoorwayClashTurn>=0 && draw<0 && !casting && !unit.IsDying)
                DoorwayClash.Pose(unit,Sim.TickNumber+alpha,ref facing,ref pose,ref phase);
            if (unit.AtBuilding && draw==96) frame=(Sim.TickNumber-unit.FirstRoofStrike)&3;
            if (unit.AtBuilding && draw is 40 or 88)
            {
                // Both four-frame groups keep advancing across the walk-to-chop transition.
                frame=(Sim.TickNumber-unit.WallAnimationStart)&3;
                if (draw==40) pose=CharacterPose.Walk;
            }
            if (IslandHud.Modern && ModelledSkirmish && view.Footing.Repositioning &&
                !casting && unit.AtBuilding && !unit.IsDying && draw is 40 or 88 or 96 or 424 or 616)
            {
                pose=CharacterPose.Walk;
                draw=-1;
                phase=-1;
            }
            view.Founding=Sim.IsFourTribeMatch && Sim.Shores?.Training!=true && unit.Role==UnitRole.Shaman && !unit.InterruptedOpeningRitual &&
                Sim.TickNumber<=52 && pose==CharacterPose.Idle && draw<0 && unit.IsAlive;
            if (view.Founding)
            {
                // The sprite has eight headings. The sculpt carries its full
                // turn in the pelvis so each foot can pivot independently.
                int eighth=Mathf.Max(0,(Sim.TickNumber-35)/2);
                float angle=-eighth*Mathf.PI*.25f;
                facing=new Vector2(Mathf.Sin(angle),Mathf.Cos(angle));
                frame=Mathf.Max(0,Sim.TickNumber-1)%12;
                pose=CharacterPose.Cast;
                phase=(frame+.125f)/12;
            }
            view.InvocationTurns=Sim.CastingTurns;
            view.CastingSpell=casting && spellLight ? spellLight.Gesture(unit.Tribe) : default;
            view.StrikingWall=unit.HittingBuilding && unit.AtBuilding && draw is 88 or 424;
            view.WallStrokeStart=Sim.OnShores && view.StrikingWall ? unit.WallAnimationStart : -1;
            view.SetDownTurn=unit.SetDownTurn;
            if(view.SetDownTurn>0)
            {
                view.PutDown=WorldPoint(unit.TimberX,unit.TimberZ);
                view.PileAngle=TimberStockpiles.DropAngle(unit.TimberX,unit.TimberZ);
            }
            view.PickingUp=unit.WorkAction==HutWorkAction.Chop && unit.Source is { IsLoose:true };
            var work=unit.WorkAction;
            if(IslandHud.Modern && ModelledSkirmish && draw<0 && !casting && !praying && unit.IsAlive &&
                pose is CharacterPose.Walk or CharacterPose.Idle)
                view.Passing.Job.Action(ref pose,ref work);
            view.SetPose(point, facing, pose, phase,draw,
                work, unit.ShowingBundle, casting ? (personalCastAge >= 0 ? personalCastAge : Mathf.Max(Sim.BlastCastAge, Sim.SwarmCastAge)) : -1,
                Sim.TickNumber + alpha,frame,
                Sim.TickNumber-unit.WorkActionTurn+alpha,hasPrayerOrder,Sim.TickNumber-unit.FirewarriorReleaseTurn,voyageFrame,
                openingShove);
            if(IslandHud.Modern && ModelledSkirmish && draw<0 && pose is CharacterPose.Push or CharacterPose.Punch or CharacterPose.Kick)
                PrepareContact(unit,view,alpha);
            if (view.PrayerVoiceDue && worshipEffects && worshipEffects.TryPlayPrayer(unit))
                view.MarkPrayerVoiced();
        }

        internal void ToggleSkirmishArt()
        {
            if (!Sim.IsSkirmish && !IslandHud.Modern) return;
            ModelledSkirmish = !ModelledSkirmish;
            if(IslandHud.Modern && ModelledSkirmish)
                for(int i=0;i<=Sim.MyPeopleCount;i++)followers[i].SetSortingGroup(null,island.transform,i);
            landscape.SetDakiniHutStyle(ModelledSkirmish);
        }

        private static CharacterPose FightPose(CombatAction action) => action switch
        {
            CombatAction.Push => CharacterPose.Push,
            CombatAction.Punch => CharacterPose.Punch,
            CombatAction.Kick => CharacterPose.Kick,
            CombatAction.Flinch => CharacterPose.Flinch,
            CombatAction.Pushed => CharacterPose.Pushed,
            _ => CharacterPose.Idle
        };

        internal Vector3 StaffPoint(Tribe tribe, Vector3 caster)
        {
            if (tribe == Sim.Viewer && followers != null && followers[0] &&
                followers[0].StaffPoint(caster, out var tip)) return tip;
            for (int i=0; i<Sim.OtherPeople.Count && i<enemyViews.Length; i++)
            {
                var unit=Sim.OtherPeople[i];
                if (unit.Tribe == tribe && unit.Role == UnitRole.Shaman && enemyViews[i] &&
                    enemyViews[i].StaffPoint(caster,out tip)) return tip;
            }
            return caster+Vector3.up*.78f;
        }

        internal Vector3 WorldPoint(float x, float z)
        {
            x = WorldMap.Near(x, Rig.Focus.x);
            z = WorldMap.Near(z, Rig.Focus.y);
            return new Vector3(x, landscape.DisplayHeight(x, z), z);
        }

        internal Color32 RadarColour(int x, int z) => landscape.RadarColour(x,z);

        private int WrapCell(float value)
        {
            int cell = Mathf.RoundToInt(value) % Map.Size;
            return cell < 0 ? cell + Map.Size : cell;
        }

        internal void Select(UnitRole role) => Select(role == UnitRole.Shaman ? 0 : 1);

        internal void SelectNextBrave() => CycleSelection(true);

        internal bool CanFindIdleBraves => Sim != null && CanControl(UnitRole.Brave) && (!IsNetworkGuest || NetworkReady);

        internal int IdleBraveCount
        {
            get
            {
                if (!CanFindIdleBraves) return 0;
                int count = 0;
                for (int i = 0; i < Sim.MyPeopleCount; i++)
                    if (Sim.IsIdleBrave(Sim.MyPeople[i])) count++;
                return count;
            }
        }

        internal void FindIdleBrave()
        {
            if (!CanFindIdleBraves) return;
            for (int offset = 0; offset < Sim.MyPeopleCount; offset++)
            {
                int i = (selectedIndex + offset) % Sim.MyPeopleCount;
                if (!Sim.IsIdleBrave(Sim.MyPeople[i])) continue;
                Select(i + 1);
                if (!followingSelected) FocusSelected();
                return;
            }
            Message("No idle Braves.", forSelection: true);
        }

        private void CycleSelection(bool bravesOnly, bool acknowledge = true)
        {
            int count = Sim.MyPeopleCount + 1;
            for (int step = 1; step <= count; step++)
            {
                int index = (selectedIndex + step) % count;
                if ((bravesOnly && index == 0) || !UnitAt(index).IsAlive || UnitAt(index).Imprisoned || !CanControl(UnitAt(index).Role)) continue;
                Select(index, acknowledge);
                return;
            }
        }

        internal void Select(int index, bool acknowledge = true)
        {
            if (index < 0 || index > Sim.MyPeopleCount || !UnitAt(index).IsAlive || UnitAt(index).Imprisoned) return;
            if (!CanControl(UnitAt(index).Role)) { Message("Your partner controls that follower."); return; }
            CloseSettlementInspection();
            if (index != selectedIndex || SelectionCount != 1)
            {
                RememberSelection();
                OrderCell = null;
                if (noticeForSelection) Notice = null;
            }
            SelectedBoat = null;
            inspectedBoat = null;
            selectedIndex = index;
            selectedIndices.Clear();
            selectedIndices.Add(index);
            if (SelectedUnit.WorkAction is HutWorkAction.Queue or HutWorkAction.Train)
                inspectedHut = null;
            CancelTargeting();
            UpdateFollowerSelection();
            hud?.ShowOrdersForSelection(true);
            if (acknowledge) followers[index].PlaySelectionVoice();
        }

        internal bool VisitRosterFollower(int index)
        {
            var unit = UnitAt(index);
            if (!unit.IsAlive || (IsNetworkGuest && !PeerResponsive)) return false;
            StopCameraFollow();
            if (CanControl(unit.Role)) Select(index);
            FocusUnit(unit);
            return true;
        }

        internal void FocusSelected() => FocusUnit(SelectedUnit);

        internal int FindCombatant(out int count)
        {
            count = 0;
            if (link != null || Sim == null || Sim.LivingEnemies == 0)
                return -1;
            int index = -1;
            bool selectedIsFighting = false;
            for (int i = 0; i <= Sim.MyPeopleCount; i++)
            {
                var ally = UnitAt(i);
                if (!ally.IsAlive || !ally.InCombat || ally.AttackTarget?.IsAlive != true) continue;
                count++;
                if (index < 0 || ally.AttackTarget.AttackTarget == ally) index = i;
                if (i == selectedIndex) selectedIsFighting = true;
            }
            return selectedIsFighting ? selectedIndex : index;
        }

        internal void FocusCombat()
        {
            int index = FindCombatant(out _);
            if (index < 0) return;
            var ally = UnitAt(index);
            var guard = ally.AttackTarget;
            float x = (ally.X + WorldMap.Near(guard.X, ally.X)) * .5f;
            float z = (ally.Z + WorldMap.Near(guard.Z, ally.Z)) * .5f;
            StopCameraFollow();
            Rig.Center(WorldMap.Near(x, Rig.Focus.x), WorldMap.Near(z, Rig.Focus.y));
        }

        internal bool HasCameraView(int slot) => Rig.HasSavedView(slot);

        internal void SaveCameraView(int slot) => Rig.SaveView(slot);

        internal bool RecallCameraView(int slot)
        {
            if (!Rig.RecallView(slot)) return false;
            StopCameraFollow();
            Rig.Position(landscape);
            return true;
        }

        private bool ReadInfernoMapPoint(Keyboard keys)
        {
            if (keys.ctrlKey.isPressed || keys.altKey.isPressed || keys.leftMetaKey.isPressed || keys.rightMetaKey.isPressed)
                return false;
            int slot = keys.zKey.wasPressedThisFrame ? 0 : keys.xKey.wasPressedThisFrame ? 1 :
                keys.cKey.wasPressedThisFrame ? 2 : keys.vKey.wasPressedThisFrame ? 3 : -1;
            if (slot < 0) return false;
            if (keys.shiftKey.isPressed) Rig.SetMapPoint(slot);
            else if (Rig.VisitMapPoint(slot)) StopCameraFollow();
            return true;
        }

        // A successful recall takes precedence over continuous camera movement for this frame.
        private bool ReadCameraViewShortcut(Keyboard keys, Mouse mouse)
        {
            if (keys == null) return false;
            int slot = keys.f2Key.wasPressedThisFrame ? 0 : keys.f3Key.wasPressedThisFrame ? 1 :
                keys.f4Key.wasPressedThisFrame ? 2 : -1;
            bool viewOrder = keys.endKey.wasPressedThisFrame && !keys.ctrlKey.isPressed && !keys.tKey.isPressed;
            if ((slot < 0 && !viewOrder) || keys.altKey.isPressed || keys.shiftKey.isPressed ||
                keys.leftMetaKey.isPressed || keys.rightMetaKey.isPressed) return false;
            if (mouse != null && (mouse.leftButton.isPressed || mouse.leftButton.wasPressedThisFrame ||
                mouse.rightButton.isPressed || mouse.rightButton.wasPressedThisFrame ||
                mouse.middleButton.isPressed || mouse.middleButton.wasReleasedThisFrame)) return false;
            if (viewOrder)
            {
                if (!CanInspectOrder || SelectedDestination is not Vector2Int goal) return false;
                StopCameraFollow();
                Rig.Center(WorldMap.Near(goal.x, Rig.Focus.x), WorldMap.Near(goal.y, Rig.Focus.y));
                return true;
            }
            if (!keys.ctrlKey.isPressed) return RecallCameraView(slot);
            SaveCameraView(slot);
            return false;
        }

        // Follow the feet through a sidestep or a visit to a wall. At close
        // zoom the work point may be an entire doorway out of view.
        private Vector2 VisibleFooting(SimUnit unit,PopulousCharacterView view,Vector2 fallback)
        {
            if(!view || !view.Footing.AtWall(unit,Sim.TickNumber) &&
                !view.Passing.Stepping(unit,Sim.TickNumber))return fallback;
            Vector3 p=view.GroundPosition;
            return new Vector2(WorldMap.Near(p.x,fallback.x),WorldMap.Near(p.z,fallback.y));
        }

        internal Vector2 VisibleFooting(SimUnit unit)
        {
            Vector2 position=new(unit.X,unit.Z);
            return IslandHud.Modern ? VisibleFooting(unit,FightingFigure(unit),position) : position;
        }

        private void FocusUnit(SimUnit unit)
        {
            if (unit.IsInsideHut && unit.HutOrder is TrainingHut hut) Rig.Center(hut.X, hut.Z);
            else
            {
                var p=VisibleFooting(unit);
                Rig.Center(p.x,p.y);
            }
        }

        internal void StopCameraFollow()
        {
            followingSelected = false;
            if (Keyboard.current?.spaceKey.isPressed == true) waitForSpaceRelease = true;
        }

        internal bool CanStopSelectedOrder
        {
            get
            {
                if (Targeting || PlacingHut || ChoosingRallyPoint || SelectionCount == 0) return false;
                if (IsNetworkGuest) return CanStopGuestOrder;
                foreach (int i in selectedIndices) if (Sim.CanStopOrder(UnitAt(i))) return true;
                return false;
            }
        }

        internal void StopSelectedOrder()
        {
            AimingAdvance=false;
            if (!CanStopSelectedOrder || TryNetworkStop()) return;
            int stopped = 0;
            foreach (int i in selectedIndices) if (Sim.Orders.OrderStop(UnitAt(i))) stopped++;
            inspectedHut = null;
            OrderCell = null;
            Message(stopped == 1 ? "Order stopped." : $"{stopped} orders stopped.", forSelection: true);
            Debug.Log(SelectionCount == 1 ? $"{followers[selectedIndex].name} stopped on turn {Sim.TickNumber}." :
                $"{stopped} selected followers stopped on turn {Sim.TickNumber}.");
        }

        internal Vector2Int MinimapCell(Vector2 location) => new Vector2Int(WrapCell(location.x), WrapCell(location.y));

        internal void RightClickMinimap(Vector2 location, bool shift)
        {
            var cell=MinimapCell(location);
            if(!shift && SetBuildingFlag(cell,false))return;
            if(AimingAdvance || QuickAdvance) { AdvanceTo(cell,shift);return; }
            if(IslandHud.Modern && shift && Sim.IsFourTribeMatch && SelectionCount>0 && SelectedBoat==null &&
                !Targeting && !ChoosingRallyPoint && !PlacingHut)
                IssueQueued(new FollowerCommand(FollowerAction.Walk,cell.x,cell.y),true,cell);
            else RightClickWorld(null,cell,shift:shift);
        }

        internal void PingMinimap(Vector2 location) => PingAt(MinimapCell(location));

        internal void ToggleSpell()
        {
            PlacingHut = false;
            ChoosingRallyPoint = false;
            if (Sim.MyShaman.Imprisoned) {Message("Free your Shaman first.");return;}
            if (!Sim.MyShaman.IsAlive) return;
            if (IsNetworkGuest) { Message("The host controls the Shaman."); return; }
            if (Targeting && armedSpell == IslandSpell.LandBridge) { Targeting = false; return; }
            if (Sim.LandBridgeCharges == 0)
            {
                if (Sim.Head?.RewardPending == true)
                    Message("A Land Bridge charge is on its way.", untilDelivery: Sim.Head);
                else
                    Message(Sim.Head != null ? "Worship at the Stone Head to earn Land Bridge." : "Land Bridge charge spent.");
                return;
            }
            if (Selected != UnitRole.Shaman || SelectionCount != 1) Select(UnitRole.Shaman);
            hud.BuildingsOpen = false;
            armedSpell = IslandSpell.LandBridge;
            Targeting = true;
        }

        private void Move(Vector2Int cell)
        {
            if (SelectedBoat is {} vessel && (!Sim.OnShores || SelectionCount==0))
            {
                // A ground order on a boat means the same thing as selecting
                // everyone aboard. Balloons can hover over dry land.
                bool land=Sim.OnShores && !vessel.IsBalloon && Sim.IsLandDestination(cell.x,cell.y);
                bool accepted=land ? Sim.Orders.OrderDisembark(vessel,cell.x,cell.y) :
                    Sim.Orders.OrderBoatMove(vessel,cell.x,cell.y);
                if (!accepted)
                {
                    Signal(cell,OrderFlash.Denied);
                    Message("The boat cannot reach that shore.");
                }
                else
                {
                    if(land)AddCrewToSelection(vessel);
                    Signal(cell,OrderFlash.Move);
                }
                return;
            }
            if (SelectionCount == 0) return;
            if (HandleNetworkMove(cell)) return;
            if (SelectionCount > 1)
            {
                MoveGroup(cell);
                return;
            }
            bool moved = Sim.IsFourTribeMatch && SelectedUnit.Boat == null && SelectedUnit.Role == UnitRole.Preacher && !Sim.CanWaitForFight(SelectedUnit) ?
                Sim.Orders.OrderPreach(SelectedUnit, cell.x, cell.y) : Sim.Orders.OrderGroundMove(SelectedUnit, cell.x, cell.y);
            if (!moved) { Signal(cell,OrderFlash.Denied); Message("Choose a point on dry land.", forSelection: true); return; }
            inspectedHut = null;
            AcknowledgeGroundMove(cell, new[] { SelectedUnit });
            Signal(cell,OrderFlash.Move);
            OrderCell = null;
            if (SelectedUnit.IsWaitingForRoute) Notice = null;
            else Message("Move order given.", forSelection: true);
            Debug.Log($"{followers[selectedIndex].name} ordered to {cell} on turn {Sim.TickNumber}. Waiting: {SelectedUnit.IsWaitingForRoute}.");
        }

        private bool TrySpellApproach(Vector2 aim)
        {
            if (!IsNetworkGuest && Sim.IsFourTribeMatch && CheckSpellTarget(aim)==IslandSimulation.CastTarget.OutOfRange)
            {
                bool autoCast=AutoCastSpells ^ (Keyboard.current?.altKey.isPressed==true);
                if (Sim.Orders.ApproachSpell((int)armedSpell,aim.x,aim.y,autoCast))
                {
                    Signal(aim,OrderFlash.Magic);
                    Targeting=!autoCast;
                    Message(autoCast ? $"Moving into range to cast {IslandHud.SpellTitle((int)armedSpell)}." : "Moving into spell range. Click to confirm once in reach.",forSelection:true);
                    return true;
                }
            }
            return false;
        }

        private void Cast(Vector2 aim)
        {
            if (!TrySpellApproach(aim)) CastHere(aim);
        }

        private void CastHere(Vector2 aim)
        {
            if (armedSpell != IslandSpell.LandBridge && armedSpell != IslandSpell.Lightning) { CastSkirmishSpell(aim); return; }
            if (TargetingLightning) { CastLightning(aim); return; }
            if (IsNetworkGuest) { Message("The host controls the Shaman."); return; }
            if (!Sim.Orders.CastSpell(12,aim.x,aim.y))
            {
                if (Sim.MyShaman.Boat?.IsBalloon==true) Message("You cannot cast Landbridge from a Balloon.", showInWorld:true);
                else if (Sim.MyShaman.Boat==null) Message("Move the Shaman closer, then choose the far shore.");
                return;
            }
            var cell = new Vector2Int(WrapCell(aim.x), WrapCell(aim.y));
            Targeting = false;
            Signal(aim,OrderFlash.Magic);
            OrderCell = cell;
            OrderTime = Time.unscaledTime;
            Message("Casting Land Bridge.", forSelection: true);
            Debug.Log($"Land Bridge targeted {cell} from ({Sim.MyShaman.X:F2}, {Sim.MyShaman.Z:F2}) on turn {Sim.TickNumber}.");
        }

        private void Message(string text, bool forSelection = false, StoneHead untilDelivery = null, bool showInWorld = false)
        {
            Notice = text;
            ShowNoticeInWorld = showInWorld;
            noticeForSelection = forSelection;
            noticeAwaitingDelivery = untilDelivery;
            noticeUntil = Time.unscaledTime + 3.5f;
        }
        internal void Restart()
        {
            if (IsNetworkGuest) Message("The host can restart the crossing.");
            else if(VillageOpening)StartCoastalVillage();
            else restartRequested = true;
        }
        internal void SwitchSoloMode(bool inferno = false, bool bonusSpells = false)
        {
            SelectSoloIsland(inferno ? SoloMap.Inferno : Sim.IsSkirmish ? SoloMap.Journey : SoloMap.Dakini, bonusSpells);
        }
        internal void SelectSoloIsland(SoloMap destination,bool bonusSpells,bool fullSpellbook=false)
        {
            if ((!CanPauseSolo && !hud.AtTitle) || pendingJoin != null) return;
            FullSpellbook=destination==SoloMap.Inferno && fullSpellbook;
            BonusSpellRules = FullSpellbook || destination == SoloMap.Inferno && bonusSpells;
            soloMap = destination;
            restartRequested = true;
        }
        private void OnGUI()
        {
            if(CameraOnly)
            {
                if(reviewStop>=0 && reviewCaption)hud.DrawBuildingTour(reviewStop,reviewStops[reviewStop].name);
                return;
            }
            Vector2? devicePoint = referencePointer ?? Mouse.current?.position.ReadValue();
            if (!IslandHud.Modern && landscape && Sim!=null && !PlacingHut && !ChoosingRallyPoint && hud!=null &&
                !hud.DialogOpen && !hud.ViewingWorld && !hoveredFollower.HasValue && !hoveringGuard &&
                devicePoint.HasValue && Event.current.type==EventType.Repaint)
                landscape.DrawBuildingHover(Rig.Camera,devicePoint.Value,pointedBuildingSurface,HoveredEnemyBuilding,hoveredHut,
                    PointingAtHome ? HoverCell : null,PointedStoneHead,Sim.TickNumber);
            hud?.Draw();
            if(InHarbour)return;
            if (!IslandHud.Modern && worshipEffects && !ArenaView && !hud.ViewingWorld && !hud.DialogOpen && Event.current.type == EventType.Repaint)
                worshipEffects.DrawFlight();
            if (pointerArt == null || Sim == null || Event.current.type != EventType.Repaint) return;
            if (!devicePoint.HasValue) { pointerArt.Release(); return; }
            Vector2 mouse = new Vector2(devicePoint.Value.x, Screen.height - devicePoint.Value.y);
            var state = PointerState.Arrow;
            if (Rig.GrabbingTerrain && !hud.DialogOpen)
            {
                pointerArt.Draw(mouse, PointerState.GrabTerrain, Sim.TickNumber);
                return;
            }
            bool world = !ArenaView && mouse.x >= IslandHud.PixelWidth && !hud.ViewingWorld && !hud.DialogOpen && !hud.DraggingMap &&
                !hud.CombatPanelContains(devicePoint.Value) && !hud.VehiclePanelContains(devicePoint.Value);
            if (Targeting && !hud.DialogOpen) state = PointerState.SpellArrowOnly;
            if (world && PlacingHut)
                state=HoveredHutPlacement?.BlockedCells==0 ? PointerState.BuildPlan : PointerState.BuildPlanBlocked;
            else if (world && Targeting)
            {
                var target = HoveredCastTarget;
                state = target == IslandSimulation.CastTarget.Available ? PointerState.Spell :
                    target == IslandSimulation.CastTarget.OutOfRange ? PointerState.SpellOutOfRange : PointerState.SpellBlocked;
            }
            else if (world && (AimingAdvance || QuickAdvance))
                state=HoverCell is Vector2Int goal && GridRoutes.WalkHeight(Map,goal.x,goal.y)>Map.WaterHeight ?
                    PointerState.Attack : IslandHud.Modern ? PointerState.MoveBlocked : PointerState.SpellBlocked;
            else if (world && aimingAtDragon)state=PointerState.Attack;
            else if (world && hoveredFollower==0 && CanRallyToShaman) state=PointerState.Guard;
            else if (world && IslandHud.Modern && AppearanceTarget()!=null) state=PointerState.Mask;
            else if (world && hoveringGuard && SelectionCount > 0)
                state=PointingAtAlly?PointerState.Move:RoleCursor(hoveredEnemy);
            else if (world && HoveredEnemyBuilding != null)
                state=SelectionCount>0 ? RoleCursor(null) : PointerState.Arrow;
            else if (world && hoveredBoat!=null && SelectionCount>0 && !HasEmbarkedSelection)
                state=hoveredBoat.CanEmbark(Sim.Viewer) ? PointerState.Enter : PointerState.MoveBlocked;
            else if (world && HoverCell.HasValue && (SelectedBoat?.Passengers.Count>0 || HasEmbarkedSelection))
                state=PointerState.Move;
            else if (world && Sim.IsFourTribeMatch && hoveredFollower.HasValue && SelectionCount > 0)
                state = hoveredFollower==0 && CanEscort ? PointerState.Guard : PointerState.Move;
            else if (world && PointedSettlement?.Tribe == Sim.Viewer && SelectionCount > 0)
                state = PointedSettlement.Complete || Sim.RaiderAt(PointedSettlement)!=null ? PointerState.Enter : PointerState.Build;
            else if (world && hoveredHut != null && CanAssignSelectedBrave(hoveredHut))
                state = hoveredHut.Stage < 4 ? PointerState.Build : PointerState.Enter;
            else if (world && pointedWood!=null && !hoveredSite.HasValue && SelectedTimberWorker())
                state=Selected==UnitRole.Spy ? PointerState.Ignite : pointedWood.IsLoose ? PointerState.PickUpWood : PointerState.GatherWood;
            else if (world && hoveredSite.HasValue)
                state = SelectionCount == 0 || (hoveredSite == WorshipSite.Vault && !IsSelected(0)) ?
                    PointerState.Arrow : PointerState.Worship;
            else if (world && SelectionCount > 0 && HoverCell.HasValue && !hoveredFollower.HasValue)
            {
                var cell = HoverCell.Value;
                state = GridRoutes.WalkHeight(Map, cell.x, cell.y) > Map.WaterHeight ? PointerState.Move : PointerState.MoveBlocked;
            }
            if (hud.QueryActive) state=PointerState.Query;
            else if(IslandHud.Modern && !hud.DialogOpen && !hud.ViewingWorld && hud.GuardPortrait(mouse))
                state=PointerState.Guard;
            int commandCount=Sim.IsFourTribeMatch && (!IslandHud.Modern || !hud.DialogOpen && !ArenaView && !hud.DraggingMap) ?
                SelectionCount : 0;
            bool compactCount=!IslandHud.Modern && commandCount>0 && Sim.MyPeople.Count>=100 &&
                Sim.TribePopulation(Sim.Viewer)-(Sim.MyShaman.IsAlive ? 1 : 0)>=100;
            if (referencePointer.HasValue)
                pointerArt.DrawSprites(Vector2Int.FloorToInt(mouse), state, Sim.TickNumber, Sim.TickNumber & 3, armedSpell,
                    buildingModel: Sim.IsFourTribeMatch ? SettlementModel : 7,commandCount:commandCount,compactCount:compactCount);
            else pointerArt.Draw(mouse, state, Sim.TickNumber, armedSpell, Sim.IsFourTribeMatch ? SettlementModel : 7,commandCount,compactCount);
        }

        internal Tribe? PointedReincarnationSite => !hoveredFollower.HasValue && !hoveringGuard && HoverCell is Vector2Int cell ?
            Sim.ReincarnationOwner(cell.x,cell.y) : null;

        internal IslandSimulation.CastTarget? HoveredCastTarget => Targeting && HoverCell.HasValue ? CheckSpellTarget(spellAim) : null;

        private void UpdateCastPreview(Vector2 pointer)
        {
            if ((IslandHud.Modern || Guide) && !hud.DialogOpen && !hud.ViewingWorld && !IsNetworkGuest && !CameraOnly)
            {
                int preview=IslandHud.Modern && Application.isFocused ? hud.HoveredRune(pointer) : 0;
                var caster = new Vector2(Sim.MyShaman.X, Sim.MyShaman.Z);
                if(preview!=0)
                {
                    // Range only. Do not change the armed spell, create a
                    // target footprint or submit an order on hover.
                    landscape.ShowCastReach(caster,Sim.PlayerSpellRange(preview),caster,null,preview);
                    return;
                }
                if(!Targeting){landscape.HideCastReach();return;}
                var hovered = HoveredCastTarget;
                if (IslandHud.Modern || (hovered ?? CheckSpellTarget(caster)) != IslandSimulation.CastTarget.Blocked)
                {
                    float radius=Sim.PlayerSpellRange((int)armedSpell);
                    landscape.ShowCastReach(caster, radius, spellAim, hovered, (int)armedSpell);
                    return;
                }
            }
            landscape.HideCastReach();
        }

        internal IslandSimulation.CastTarget CheckSpellTarget(Vector2 aim) => Sim.CheckPlayerSpellTarget((int)armedSpell,aim.x,aim.y);

        private void OnDisable() { ShowInterface(); SetWindowFrameRate(true); ResumeSolo(); ReleasePointer(); }
        private void OnApplicationFocus(bool focused)
        {
            SetWindowFrameRate(focused);
            if (focused) return;
            if(CameraOnly)Cursor.visible=true;
            SaveAudioSettings();
            // The input system can resync a held key when the window becomes active again.
            waitForSpaceRelease = true;
            ReleasePointer();
        }

        private void SetWindowFrameRate(bool focused)
        {
            if (Application.platform != RuntimePlatform.WindowsPlayer &&
                Application.platform != RuntimePlatform.OSXPlayer) return;
            if(Video!=null)
            {
                Video.SetFocus(focused,BackgroundFrameRate);
                return;
            }
            int current = Application.targetFrameRate;
            if (focused)
            {
                if (previousFrameRate is int restore && current == BackgroundFrameRate)
                {
                    Application.targetFrameRate = restore;
                    Debug.Log($"Restored foreground frame-rate target {restore}.");
                }
                previousFrameRate = null;
            }
            else if (!previousFrameRate.HasValue && (current <= 0 || current > BackgroundFrameRate))
            {
                // The simulation and LAN connection continue while another window has focus.
                previousFrameRate = current;
                Application.targetFrameRate = BackgroundFrameRate;
                Debug.Log($"Background frame-rate target {BackgroundFrameRate}.");
            }
        }

        private void ReleasePointer()
        {
            Video?.ConfineForEdges(false);
            CancelSelectionDrag();
            StopCameraFollow();
            Rig?.CancelPointerGestures();
            pointerArt?.Release();
            hud?.CancelMapDrag();
        }

        private void ClearIsland(bool keepHosting = false)
        {
            ShowInterface();
            if (landscape) landscape.ClearBridgeWash();
            worshipEffects = null;
            ResumeSolo();
            StopCameraFollow();
            CameraOwnsPointer = false;
            if (keepHosting)
            {
                Map.HeightChanged -= ChangedHeight;
                // Dropping the old connection discards queued orders and snapshots from that round.
                link.Drop("The host restarted the crossing.");
            }
            else CloseNetwork(false);
            planPreview?.Dispose();
            planPreview = null;
            if (followerSelections != null)
                foreach (var selection in followerSelections) selection?.Dispose();
            followerSelections = null;
            wildmanViews = Array.Empty<WildmanView>();
            selectedIndices.Clear();
            lastVisitedFollower.Clear();
            rosterVisit=null;
            commandsInGesture=0;
            previousSelection.Clear();
            LoadGroups(null);
            selectedBoat=inspectedBoat=null;
            CancelSelectionDrag();
            walkingRoute?.Dispose();
            walkingRoute = null;
            walkPreview = null;
            PreviewingRoute = false;
            pendingRouteHover = null;
            workEffects = null;
            PlacingHut = false;
            ChoosingRallyPoint = false;
            inspectedHut = hoveredHut = null;
            hutOrientation = 0;
            if (island != null) { island.SetActive(false); Destroy(island); }
            ReleaseGlobeAudio();
            effectSources.Clear();
            spellSounds.Clear();
            FieldAudio=null;
            music = null;
            Art?.Dispose();
            pointerArt?.Dispose();
            pointerArt = null;
            Rig?.Dispose();
            Art = null; Sim = null; Rig = null; Map = null;
            followers = null;
            followerSortGroups = null;
            enemyViews = null;
            previousEnemies = null;
            hoveredEnemy = null;
            hoveringGuard = false;
            SkyHover=null;
            SkySignal=default;
            aimingAtDragon=false;
            previousPositions = null;
        }
        private void OnDestroy() { LeaveTable(); CancelInfernoLoad(); SaveAudioSettings(); ClearIsland(); portrait?.Dispose(); DisposeButtons(); hud?.Dispose(); Video?.Dispose(); }
    }
}
