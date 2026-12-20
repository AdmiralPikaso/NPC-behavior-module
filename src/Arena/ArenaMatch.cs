using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Godot;
using Zero.Actors;
using Zero.Ai.Core;
using Zero.Ai.Navigation;
using Zero.Ai.Nodes;
using Zero.Ai.Stealth;
using Zero.Ai.Tactics;
using Zero.Common.Visual;
using Zero.Player;

namespace Zero.Arena;

public enum ArenaMode
{
    /// <summary>Играет человек; клавиши 1–5 — тактика, R — новый раунд.</summary>
    Play,
    /// <summary>Автоматический прогон: бот-игрок против каждой тактики, итог в docs/Результаты/runs.</summary>
    Experiment,
}

/// <summary>
/// Арена для сравнения тактик: отряд из N NPC против одного игрока.
/// Раунд заканчивается смертью игрока (победа отряда), гибелью отряда (победа игрока)
/// или по таймауту (ничья). Стартовые позиции зависят только от номера раунда,
/// поэтому все тактики проходят одинаковые наборы стартов.
/// </summary>
[GlobalClass]
public partial class ArenaMatch : Node3D
{
    [Export] public ArenaMode Mode { get; set; } = ArenaMode.Play;
    [Export] public NavigationRegion3D? NavigationRegion { get; set; }
    [Export] public PlayerController? Player { get; set; }
    [Export] public PackedScene? NpcScene { get; set; }
    [Export] public int SquadSize { get; set; } = 4;
    [Export] public bool IncludeCasters { get; set; }
    [Export] public int RoundsPerTactic { get; set; } = 12;
    [Export] public float RoundTimeout { get; set; } = 120f;
    [Export] public int Seed { get; set; } = 7;
    [Export] public TacticKind StartTactic { get; set; } = TacticKind.Flank;
    /// <summary>Прогон: только эта тактика (-1 — все по очереди).</summary>
    [Export] public int OnlyTactic { get; set; } = -1;
    [ExportGroup("Игрок-бот")]
    [Export] public float BotHealth { get; set; } = 250f;
    [Export] public float BotFireCooldown { get; set; } = 0.45f;
    /// <summary>Стиль бота: false — напористый, true — обороняется у своей точки старта.</summary>
    [Export] public bool DefensiveBot { get; set; }
    /// <summary>Записывать итог в docs/Результаты/runs (выключено у сцен для записи роликов).</summary>
    [Export] public bool SaveReport { get; set; } = true;
    /// <summary>Добавка к имени файлов отчёта, чтобы отдельный прогон не затирал общие сводки.</summary>
    [Export] public string ReportSuffix { get; set; } = "";
    [ExportGroup("Спавн")]
    /// <summary>Центр спавна игрока (X,Z); по X добавляется случайный разброс ±SpawnJitterX. Дефолт — юг арены v1.</summary>
    [Export] public Vector3 PlayerSpawnCenter { get; set; } = new(0f, 0f, 16f);
    /// <summary>Центр спавна отряда (X,Z); бойцы выстраиваются по X с шагом 2 м. Дефолт — север арены v1.</summary>
    [Export] public Vector3 SquadSpawnCenter { get; set; } = new(0f, 0f, -16f);
    /// <summary>Полуразмах случайного разброса спавнов по X, м. Дефолт 10 воспроизводит v1 (rng*20-10).</summary>
    [Export] public float SpawnJitterX { get; set; } = 10f;
    /// <summary>
    /// Токены огня (настройка сложности для любой тактики): сколько бойцов одновременно стреляют
    /// по приказу; 0 — без ограничения. В игре переключается клавишей T.
    /// </summary>
    [Export] public int MaxShooters { get; set; }
    /// <summary>
    /// Опция «смельчаки» поверх любой тактики: особо храбрый боец в одиночку идёт на штурм, когда отряд
    /// давно не попадал по цели. В игре: B — включить/выключить, P — отправить смельчака сейчас.
    /// </summary>
    [Export] public bool BraveFighters { get; set; }
    [ExportGroup("Стелс")]
    /// <summary>
    /// Стелс-режим: отряд стартует патрулём и не знает об игроке (зрение, слух, подозрение,
    /// тревога, поиск), ночь с факелами; бот-игрок подкрадывается и устраняет тихо.
    /// </summary>
    [Export] public bool Stealth { get; set; }
    [Export] public float StealthAmbient { get; set; } = 0.22f;
    [ExportGroup("Игровой профиль")]
    /// <summary>
    /// Только ручная игра (Play): быстрее убивает и восстанавливает здоровье. Враги не меняются; прогоны
    /// с ботом профиль не затрагивает. В игре F1 переключает игровой профиль и профиль замеров.
    /// </summary>
    [Export] public bool PlayProfile { get; set; } = true;
    /// <summary>Урон выстрела игрока: 25 — враг со 100 HP падает с четырёх попаданий.</summary>
    [Export] public float PlayShotDamage { get; set; } = 25f;
    [Export] public float PlayFireCooldown { get; set; } = 0.55f;
    /// <summary>Сколько секунд без урона до начала восстановления здоровья.</summary>
    [Export] public float PlayRegenDelay { get; set; } = 5f;
    [Export] public float PlayRegenPerSecond { get; set; } = 20f;
    /// <summary>Выстрелов в магазине (0 — без магазина); пустой магазин перезаряжается сам, F — вручную.</summary>
    [Export] public int PlayMagazine { get; set; } = 8;
    [Export] public float PlayReloadTime { get; set; } = 1.6f;

    private TacticalWorld _world = null!;
    private Squad _squad = null!;
    private readonly List<NpcAgent> _npcs = new();
    private Label _hud = null!;
    private bool _ready;
    private int _waitFrames;

    private TacticKind _tactic;
    private int _round;
    private float _roundTime;
    /// <summary>C3: момент последнего выстрела отряда, макс. окно тишины в engaged и engaged прошлого кадра.</summary>
    private float _lastSquadShotAt, _maxSilence, _engagedPrev;
    /// <summary>Волна 4: выстрелы/попадания отряда по 5-секундным окнам раунда (C4-амплитуда).</summary>
    private readonly List<int> _shotWin5 = new(), _hitWin5 = new();

    private void BumpWin5(List<int> buckets)
    {
        var idx = (int)(_roundTime / 5f);
        while (buckets.Count <= idx)
            buckets.Add(0);
        buckets[idx]++;
    }
    private bool _roundOver;
    private float _overDelay;
    private RoundStats _stats = new();
    private readonly List<RoundStats> _results = new();
    private PlayerBot? _bot;
    private readonly List<TacticKind> _queue = new();
    private int _score;
    private readonly List<StealthBrain> _brains = new();
    private readonly List<PatrolRoute> _routes = new();

    // ручная игра: исходные значения игрока (профиль замеров), наблюдатель, скорость времени
    private float _baseShotDamage, _baseFireCooldown;
    private float _sinceHit;
    private bool _observer;
    private static readonly float[] TimeScales = { 0.5f, 1f, 2f };
    private int _timeScaleIndex = 1;
    private int _savedAmmo = -1;
    /// <summary>H переключает чистый игровой HUD и демонстрацию поведения NPC.</summary>
    private NpcLabelMode _textMode = NpcLabelMode.Hidden;
    private Label? _hint;
    private PlayOverlay? _overlay;
    private static bool PresentationBuild => OS.HasFeature("presentation");

    private sealed class RoundStats
    {
        public TacticKind Tactic;
        public int Round;
        public string Outcome = "";
        public float Time;
        public int SquadShots, SquadHits, PlayerShots, PlayerHits, FriendlyHits, SquadDeaths;
        public float DamageToPlayer, DamageToSquad, Crossfire, Engaged, PlayerHpLeft;
        public float DetectedAt = -1f;
        public int Takedowns, TakedownsBeforeAlarm, SearchesStarted, SearchesSucceeded;
        public int PeekUp, PeekSide, CombatShots, SelfDefenseShots, Evades, Sorties, Flanks, Ambushes;
        public float FighterTime, OpenStillTime, CrowdTime, TooCloseTime;
        // B10: разрез по ролям (индексы — RolesTactic.Role: давящий, засадник, защитник)
        public float[] RoleFighterTime = new float[3], RoleGateTime = new float[3];
        public int[] RoleShots = new int[3], RoleHits = new int[3], RoleHitsTaken = new int[3], RoleDeaths = new int[3];
        public int FlankArrived, FlankFired, FlankDied, FlankEndTime, FlankEndRange, FlankEndLost, FlankEndWounded,
            FlankAbortTimeout, FlankAbortBlocked, FlankAbortNear, FlankAbortLeft, FlankAbortWounded, FlankAbortOther, FlankRoundOver;
        public int SortieFired, SortieDied, SortieEndTargetDead, SortieEndWounded, SortieEndTargetFar, SortieEndOther, SortieRoundOver;
        public int AmbushSeen, AmbushSeenPath, AmbushHit, AmbushNear, AmbushPassed;
        public int AmbushShotAt;
        // волна 1 (B1/B5): прикрывающий огонь мягкого гейта и макс. окно тишины отряда в engaged
        public int SupportShots, SupportHits;
        public float MaxSilence;
        // волна 2 (B4/B7/B2): парная вылазка, триггер давления, дистанции выстрелов по ролям
        public int SortiePartnerDied, PressureByNoShot;
        public float[] RoleShotDist = new float[3];
        // волна 3 (B3б/в/г): отказы постановки, тыловые точки, залпы пары, успешные засады
        public int AmbushNoPoint, AmbushRetreat, AmbushVolley, AmbushFired;
        // волна 4: 5-секундные окна выстрелов/попаданий отряда (C4-амплитуда)
        public int Win5Windows, Win5MaxShots, Win5Empty, Win5MaxHits;
    }

    public override void _Ready()
    {
        if (Mode == ArenaMode.Play)
        {
            NpcAgent.LabelMode = _textMode;
            NpcAgent.ShowNavigationRoutes = false;
            if (Player is not null)
                Player.ShowHealthOnly = true;
        }
        NavigationRegion?.BakeNavigationMesh(onThread: false);
        _world = new TacticalWorld(this);
        BuildHud();
        if (Mode == ArenaMode.Experiment)
            _queue.AddRange(OnlyTactic >= 0 ? new[] { (TacticKind)OnlyTactic } : Enum.GetValues<TacticKind>());
    }

    public override void _PhysicsProcess(double delta)
    {
        var dt = (float)delta;
        if (!_ready)
        {
            // навигационная карта синхронизируется не сразу
            if (NavigationServer3D.MapGetIterationId(GetWorld3D().NavigationMap) == 0 || ++_waitFrames < 3)
                return;
            Setup();
            _ready = true;
            return;
        }

        if (Mode == ArenaMode.Play)
            Regenerate(dt);
        if (!_roundOver)
        {
            _roundTime += dt;
            _squad.Update(dt);
            // C3: макс. окно без выстрелов отряда, пока цель под огнём (engaged растёт этот кадр)
            if (_squad.EngagedTime > _engagedPrev)
            {
                var gap = _roundTime - (_lastSquadShotAt >= 0f ? _lastSquadShotAt : 0f);
                if (gap > _maxSilence)
                    _maxSilence = gap;
            }
            _engagedPrev = _squad.EngagedTime;
            if (Stealth && _stats.DetectedAt < 0f && _brains.Any(b => b.AlarmedAt is not null))
                _stats.DetectedAt = _roundTime;
            var outcome = Player!.IsDead ? "отряд" : _npcs.All(n => n.IsDead) ? "игрок"
                : _roundTime >= RoundTimeout ? "ничья" : null;
            if (outcome is not null)
                EndRound(outcome);
        }
        else
        {
            _overDelay -= dt;
            if (_overDelay <= 0f)
                NextRound();
        }
        UpdateHud();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (Mode != ArenaMode.Play || !_ready || @event is not InputEventKey { Pressed: true, Echo: false } key)
            return;
        if (!PresentationBuild && key.Keycode >= Key.Key1 && key.Keycode < Key.Key1 + Enum.GetValues<TacticKind>().Length)
        {
            _tactic = (TacticKind)(key.Keycode - Key.Key1);
            StartRound();
        }
        else if (key.Keycode == Key.R)
        {
            StartRound();
        }
        else if (!PresentationBuild && key.Keycode == Key.P)
        {
            // отправить смельчака на штурм сейчас (заодно включает опцию)
            BraveFighters = true;
            _squad.BraveEnabled = true;
            _squad.ProvokeSortie = true;
        }
        else if (!PresentationBuild && key.Keycode == Key.B)
        {
            BraveFighters = !BraveFighters;
            _squad.BraveEnabled = BraveFighters;
        }
        else if (!PresentationBuild && key.Keycode == Key.T)
        {
            MaxShooters = MaxShooters == 0 ? 2 : 0;
            _squad.MaxShooters = MaxShooters;
        }
        else if (!PresentationBuild && key.Keycode == Key.F1)
        {
            PlayProfile = !PlayProfile;
            ApplyPlayProfile();
        }
        else if (key.Keycode == Key.F)
        {
            Player!.Reload();
        }
        else if (key.Keycode == Key.H)
        {
            SetHudMode(_textMode == NpcLabelMode.Hidden ? NpcLabelMode.RoleAndHealth : NpcLabelMode.Hidden);
        }
        else if (key.Keycode == Key.F2 && OS.HasFeature("editor"))
            SetHudMode(_textMode == NpcLabelMode.Full ? NpcLabelMode.Hidden : NpcLabelMode.Full);
        else if (key.Keycode == Key.G)
        {
            _observer = !_observer;
            Player!.Invulnerable = _observer;
        }
        else if (key.Keycode is Key.Bracketleft or Key.Bracketright)
        {
            _timeScaleIndex = Mathf.Clamp(_timeScaleIndex + (key.Keycode == Key.Bracketright ? 1 : -1), 0, TimeScales.Length - 1);
            Engine.TimeScale = TimeScales[_timeScaleIndex];
        }
    }

    public override void _ExitTree()
    {
        if (Mode == ArenaMode.Play)
        {
            Engine.TimeScale = 1.0;
            NpcAgent.LabelMode = NpcLabelMode.Full;
            NpcAgent.ShowNavigationRoutes = false;
            if (Player is not null)
                Player.ShowHealthOnly = false;
        }
    }

    private void SetHudMode(NpcLabelMode mode)
    {
        _textMode = mode;
        NpcAgent.LabelMode = mode;
        NpcAgent.ShowNavigationRoutes = mode is NpcLabelMode.RoleAndHealth or NpcLabelMode.Full;
        Player!.ShowHealthOnly = mode != NpcLabelMode.Full;
        if (_overlay is not null)
            _overlay.ShowAmmoText = true;
    }

    /// <summary>Игровой профиль включён — быстрое оружие; выключен — исходные значения игрока (как в замерах).</summary>
    private void ApplyPlayProfile()
    {
        if (Mode != ArenaMode.Play)
            return;
        Player!.ShotDamage = PlayProfile ? PlayShotDamage : _baseShotDamage;
        Player.FireCooldown = PlayProfile ? PlayFireCooldown : _baseFireCooldown;
        Player.ReloadTime = PlayReloadTime;
        // в профиле замеров магазина нет; переключение F1 туда и обратно патроны не добавляет
        if (PlayProfile)
            Player.ResizeMagazine(PlayMagazine, _savedAmmo >= 0 ? _savedAmmo : PlayMagazine);
        else
        {
            if (Player.MagazineSize > 0)
                _savedAmmo = Player.Ammo;
            Player.ResizeMagazine(0, 0);
        }
    }

    /// <summary>Восстановление здоровья игрока в игровом профиле: через паузу без урона, до максимума.</summary>
    private void Regenerate(float dt)
    {
        _sinceHit += dt;
        if (!PlayProfile || Player!.IsDead || _sinceHit < PlayRegenDelay || Player.Health >= Player.MaxHealth)
            return;
        Player.Heal(PlayRegenPerSecond * dt);
    }

    private void Setup()
    {
        LightField.Ambient = Stealth ? StealthAmbient : 1f;
        if (Stealth)
        {
            StealthBrain.Log = Mode == ArenaMode.Play || RoundsPerTactic <= 2;
            // ночь: приглушить солнце и фон (только картинка; для зрения NPC важен LightField)
            if (GetNodeOrNull<DirectionalLight3D>("Sun") is { } sun)
                sun.LightEnergy = 0.12f;
            if (GetNodeOrNull<WorldEnvironment>("WorldEnvironment")?.Environment is { } env)
                env.AmbientLightEnergy = 0.15f;
        }
        _world.BuildCoverPoints(this);
        // параметры боя для тактики «Роли»: сильные позиции из узлов сцены, а если их нет — разметка арены из кода
        var marks = GetTree().GetNodesInGroup(HardPointMarker.Group).OfType<HardPointMarker>().ToList();
        var encounter = EncounterParams.ForArena(SquadSize);
        EncounterParams.Current = marks.Count > 0
            ? encounter with { HardPoints = marks.Select(m => m.ToHardPoint()).ToList() }
            : encounter;
        GD.Print($"[арена] точек укрытий: {_world.CoverPoints.Count}");
        for (var i = 0; i < SquadSize; i++)
        {
            var npc = NpcScene!.Instantiate<NpcAgent>();
            npc.Name = $"Enemy{i + 1}";
            if (IncludeCasters && i is >= 4 and < 8)
                npc.GetNode<CharacterSkin>("Visual/Model").Skin = i % 2 == 0
                    ? CharacterSkin.SkinKind.Priest
                    : CharacterSkin.SkinKind.Witch;
            npc.Behaviour = NpcBehaviour.Idle;
            npc.Team = 1;
            AddChild(npc);
            _npcs.Add(npc);
            npc.Fired += _ =>
            {
                _stats.SquadShots++;
                _lastSquadShotAt = _roundTime;
                BumpWin5(_shotWin5);
                if (_squad.Tactic is RolesTactic rt)
                    rt.NoteShot(npc, Squad.FlatDistance(npc.GlobalPosition, Player!.GlobalPosition));
            };
            npc.Damaged += (a, amount, src) =>
            {
                _stats.DamageToSquad += amount;
                if (src is ActorBody { Team: 1 })
                    _stats.FriendlyHits++;
                else
                    _stats.PlayerHits++;
                if (_squad.Tactic is RolesTactic rt)
                    rt.NoteHitTaken(npc);
            };
            npc.Died += _ =>
            {
                _stats.SquadDeaths++;
                if (_squad.Tactic is RolesTactic rt)
                    rt.NoteDeath(npc);
            };
        }
        _squad = new Squad(_world, Player!) { Omniscient = !Stealth };
        foreach (var n in _npcs)
            _squad.Add(n);

        Player!.AutoRespawn = false;
        Player.TookDown += (_, _) =>
        {
            _stats.Takedowns++;
            if (_stats.DetectedAt < 0f)
                _stats.TakedownsBeforeAlarm++;
        };
        if (Stealth)
            BuildPatrolRoutes();
        Player.Fired += _ => _stats.PlayerShots++;
        Player.Damaged += (_, amount, src) =>
        {
            _sinceHit = 0f;
            _stats.DamageToPlayer += amount;
            if (src is ActorBody { Team: 1 })
            {
                _stats.SquadHits++;
                BumpWin5(_hitWin5);
                if (src is NpcAgent shooter && _squad.Tactic is RolesTactic rt)
                    rt.NoteHit(shooter);
            }
            _bot?.OnDamaged();
        };
        Player.ShotAt += (_, _) =>
        {
            _bot?.OnShotAt();
        };
        if (Mode == ArenaMode.Experiment)
        {
            Player.MaxHealth = BotHealth;
            Player.FireCooldown = BotFireCooldown;
            _tactic = _queue[0];
        }
        else
        {
            _tactic = PresentationBuild ? TacticKind.Roles : StartTactic;
            if (PresentationBuild)
            {
                BraveFighters = false; // встроенные ролевые вылазки остаются частью RolesTactic
                MaxShooters = 0; // право огня определяет RolesTactic
                PlayProfile = true;
                GD.Print("[демо] Тактика «Роли»; переключение тактик и отладочных параметров отключено.");
            }
            _baseShotDamage = Player.ShotDamage;
            _baseFireCooldown = Player.FireCooldown;
            ApplyPlayProfile();
            // кольцо перезарядки и затемнение при низком здоровье — только для живого игрока с окном
            if (DisplayServer.GetName() != "headless")
            {
                _overlay = new PlayOverlay(Player);
                AddChild(_overlay);
            }
        }
        StartRound();
    }

    private void StartRound()
    {
        foreach (var f in GetTree().GetNodesInGroup("fireball"))
            f.QueueFree();

        var rng = new Random(Seed * 1000 + _round);
        var px = (float)(rng.NextDouble() * 2 * SpawnJitterX - SpawnJitterX);
        var sx = (float)(rng.NextDouble() * 2 * SpawnJitterX - SpawnJitterX);
        Place(Player!, PlayerSpawnCenter + new Vector3(px, 0.05f, 0f));
        for (var i = 0; i < _npcs.Count; i++)
        {
            var start = Stealth
                ? _routes[i].Points[rng.Next(_routes[i].Points.Count)].GlobalPosition
                : SquadSpawnCenter + new Vector3(sx + (i - (_npcs.Count - 1) / 2f) * 2f, 0f, 0f);
            Place(_npcs[i], start + Vector3.Up * 0.05f);
        }

        if (Mode == ArenaMode.Experiment)
        {
            _bot = new PlayerBot(_world, () => _npcs, Seed * 1000 + _round)
            {
                Defensive = DefensiveBot,
                Stealthy = Stealth,
                AlarmRaised = () => _brains.Any(b => b.AlarmedAt is not null),
            };
            Player!.Bot = _bot;
        }
        _squad.MaxShooters = MaxShooters;
        _squad.BraveEnabled = BraveFighters;
        BraveLayer.SortiesStarted = 0;
        RolesTactic.FlanksStarted = 0;
        RolesTactic.AmbushesSprung = 0;
        // счётчики по ролям (B10) живут на экземпляре тактики: SetTactic ниже создаёт новый, сброс не нужен
        _squad.SetTactic(TacticFactory.Create(_tactic), Seed * 1000 + _round);
        if (Stealth)
        {
            _brains.Clear();
            foreach (var n in _npcs)
            {
                n.Alert = AlertState.Calm;
                var brain = new StealthBrain(_squad, n);
                _brains.Add(brain);
                n.Brain = brain;
            }
        }
        _stats = new RoundStats { Tactic = _tactic, Round = _round };
        CombatStats.Reset();
        _roundTime = 0f;
        _lastSquadShotAt = -1f;
        _maxSilence = 0f;
        _shotWin5.Clear();
        _hitWin5.Clear();
        _engagedPrev = 0f;
        _roundOver = false;
    }

    private static void Place(ActorBody a, Vector3 p)
    {
        a.GlobalPosition = p;
        a.Velocity = Vector3.Zero;
        a.StopMoving();
        a.ClearAim();
        a.SetCrouching(false);
        a.Revive();
    }

    /// <summary>Маршруты патруля для стелс-режима: у каждого NPC своя полоса в северной половине арены.</summary>
    private void BuildPatrolRoutes()
    {
        for (var i = 0; i < _npcs.Count; i++)
        {
            var cx = -12f + 24f * i / Mathf.Max(1, _npcs.Count - 1);
            var route = new PatrolRoute { Name = $"Route{i + 1}", Mode = PatrolMode.PingPong };
            AddChild(route);
            foreach (var p in new[] { new Vector3(cx, 0, -15f), new Vector3(cx + 2f, 0, -6f), new Vector3(cx - 2f, 0, 3f) })
            {
                var point = new PatrolPoint { WaitTime = 2f };
                route.AddChild(point);
                point.GlobalPosition = _world.SnapToNav(p);
            }
            _routes.Add(route);
            _npcs[i].Route = route;
        }
    }

    private void EndRound(string outcome)
    {
        _roundOver = true;
        _overDelay = Mode == ArenaMode.Experiment ? 0.2f : 3f;
        _stats.Outcome = outcome;
        _stats.Time = _roundTime;
        _stats.Crossfire = _squad.CrossfireTime;
        _stats.Engaged = _squad.EngagedTime;
        _stats.PlayerHpLeft = Player!.Health;
        _stats.SearchesStarted = _squad.SearchesStarted;
        _stats.SearchesSucceeded = _squad.SearchesSucceeded;
        _stats.PeekUp = CombatStats.PeekUp;
        _stats.PeekSide = CombatStats.PeekSide;
        _stats.CombatShots = CombatStats.Shots;
        _stats.SelfDefenseShots = CombatStats.SelfDefenseShots;
        _stats.Evades = CombatStats.Evades;
        _stats.Sorties = BraveLayer.SortiesStarted;
        _stats.Flanks = RolesTactic.FlanksStarted;
        _stats.Ambushes = RolesTactic.AmbushesSprung;
        _stats.SupportShots = CombatStats.SupportShots;
        _stats.SupportHits = CombatStats.SupportHits;
        _stats.MaxSilence = _maxSilence;
        // волна 4: амплитуда по 5-сек окнам — пик выстрелов/попаданий и число пустых окон за раунд
        _stats.Win5Windows = Mathf.Max(1, Mathf.CeilToInt(_roundTime / 5f));
        _stats.Win5MaxShots = _shotWin5.Count > 0 ? _shotWin5.Max() : 0;
        _stats.Win5MaxHits = _hitWin5.Count > 0 ? _hitWin5.Max() : 0;
        _stats.Win5Empty = Mathf.Max(0, _stats.Win5Windows - _shotWin5.Count);
        _stats.CrowdTime = CombatStats.CrowdTime;
        _stats.TooCloseTime = CombatStats.TooCloseTime;
        _stats.FighterTime = CombatStats.FighterTime;
        _stats.OpenStillTime = CombatStats.OpenStillTime;
        if (_squad.Tactic is RolesTactic roles)
        {
            roles.CloseEpisodes();
            var c = roles.Counters;
            _stats.RoleFighterTime = c.FighterTime;
            _stats.RoleGateTime = c.GateTime;
            _stats.RoleShots = c.Shots;
            _stats.RoleHits = c.Hits;
            _stats.RoleHitsTaken = c.HitsTaken;
            _stats.RoleDeaths = c.Deaths;
            _stats.RoleShotDist = c.ShotDist;
            _stats.FlankArrived = c.FlankArrived;
            _stats.FlankFired = c.FlankFired;
            _stats.FlankDied = c.FlankDied;
            _stats.FlankEndTime = c.FlankEndTime;
            _stats.FlankEndRange = c.FlankEndRange;
            _stats.FlankEndLost = c.FlankEndLost;
            _stats.FlankEndWounded = c.FlankEndWounded;
            _stats.FlankAbortTimeout = c.FlankAbortTimeout;
            _stats.FlankAbortBlocked = c.FlankAbortBlocked;
            _stats.FlankAbortNear = c.FlankAbortNear;
            _stats.FlankAbortLeft = c.FlankAbortLeft;
            _stats.FlankAbortWounded = c.FlankAbortWounded;
            _stats.FlankAbortOther = c.FlankAbortOther;
            _stats.FlankRoundOver = c.FlankRoundOver;
            _stats.SortieFired = c.SortieFired;
            _stats.SortieDied = c.SortieDied;
            _stats.SortieEndTargetDead = c.SortieEndTargetDead;
            _stats.SortieEndWounded = c.SortieEndWounded;
            _stats.SortieEndTargetFar = c.SortieEndTargetFar;
            _stats.SortieEndOther = c.SortieEndOther;
            _stats.SortieRoundOver = c.SortieRoundOver;
            _stats.SortiePartnerDied = c.SortiePartnerDied;
            _stats.PressureByNoShot = c.PressureByNoShot;
            _stats.AmbushSeen = c.AmbushSeen;
            _stats.AmbushSeenPath = c.AmbushSeenPath;
            _stats.AmbushHit = c.AmbushHit;
            _stats.AmbushShotAt = c.AmbushShotAt;
            _stats.AmbushNear = c.AmbushNear;
            _stats.AmbushPassed = c.AmbushPassed;
            _stats.AmbushNoPoint = c.AmbushNoPoint;
            _stats.AmbushRetreat = c.AmbushRetreat;
            _stats.AmbushVolley = c.AmbushVolley;
            _stats.AmbushFired = c.AmbushFired;
        }
        _results.Add(_stats);
        if (outcome == "отряд")
            _score++;
        GD.Print(string.Format(CultureInfo.InvariantCulture,
            "[раунд] {0} #{1}: победа — {2}, {3:0.0} с, отряд {4}/{5} попаданий, игрок {6}/{7}, потери отряда {8}, свои по своим {9}",
            _squad.Tactic!.Name, _stats.Round + 1, outcome, _stats.Time, _stats.SquadHits, _stats.SquadShots,
            _stats.PlayerHits, _stats.PlayerShots, _stats.SquadDeaths, _stats.FriendlyHits));
    }

    private void NextRound()
    {
        if (Mode == ArenaMode.Play)
        {
            StartRound();
            return;
        }
        _round++;
        if (_round >= RoundsPerTactic)
        {
            _round = 0;
            _queue.RemoveAt(0);
            if (_queue.Count == 0)
            {
                WriteReport();
                GetTree().CallDeferred(SceneTree.MethodName.Quit, 0);
                return;
            }
            _tactic = _queue[0];
        }
        StartRound();
    }

    private string Style => (Stealth ? "stealth" : DefensiveBot ? "defensive_bot" : "aggressive_bot") + ReportSuffix;

    // B10: колонки по ролям — строго в конце csv, чтобы старые парсеры не сломались
    private const string RolesCsvHeader =
        "roles_engager_time,roles_engager_gate,roles_engager_shots,roles_engager_hits,roles_engager_hits_taken,roles_engager_deaths," +
        "roles_ambusher_time,roles_ambusher_gate,roles_ambusher_shots,roles_ambusher_hits,roles_ambusher_hits_taken,roles_ambusher_deaths," +
        "roles_defender_time,roles_defender_gate,roles_defender_shots,roles_defender_hits,roles_defender_hits_taken,roles_defender_deaths," +
        "roles_flank_arrived,roles_flank_fired,roles_flank_died,roles_flank_end_time,roles_flank_end_range,roles_flank_end_lost,roles_flank_end_wounded," +
        "roles_flank_abort_timeout,roles_flank_abort_blocked,roles_flank_abort_near,roles_flank_abort_wounded,roles_flank_abort_other,roles_flank_round_over," +
        "roles_sortie_fired,roles_sortie_died,roles_sortie_end_target_dead,roles_sortie_end_target_far,roles_sortie_end_other,roles_sortie_round_over," +
        "roles_ambush_seen,roles_ambush_seen_path,roles_ambush_hit,roles_ambush_near,roles_ambush_passed," +
        "roles_support_shots,roles_support_hits,roles_max_silence," +
        "roles_sortie_end_wounded,roles_sortie_partner_died,roles_pressure_noshot,roles_flank_abort_left," +
        "roles_engager_shot_dist,roles_ambusher_shot_dist,roles_defender_shot_dist," +
        "roles_ambush_no_point,roles_ambush_retreat,roles_ambush_volley,roles_ambush_fired," +
        "roles_win5_windows,roles_win5_max_shots,roles_win5_empty,roles_win5_max_hits,roles_ambush_shot_at";

    private static string RolesCsvRow(RoundStats r, CultureInfo inv)
    {
        var parts = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            parts.Add(r.RoleFighterTime[i].ToString("0.0", inv));
            parts.Add(r.RoleGateTime[i].ToString("0.0", inv));
            parts.Add(r.RoleShots[i].ToString());
            parts.Add(r.RoleHits[i].ToString());
            parts.Add(r.RoleHitsTaken[i].ToString());
            parts.Add(r.RoleDeaths[i].ToString());
        }
        foreach (var v in new[]
                 {
                     r.FlankArrived, r.FlankFired, r.FlankDied, r.FlankEndTime, r.FlankEndRange, r.FlankEndLost, r.FlankEndWounded,
                     r.FlankAbortTimeout, r.FlankAbortBlocked, r.FlankAbortNear, r.FlankAbortWounded, r.FlankAbortOther, r.FlankRoundOver,
                     r.SortieFired, r.SortieDied, r.SortieEndTargetDead, r.SortieEndTargetFar, r.SortieEndOther, r.SortieRoundOver,
                     r.AmbushSeen, r.AmbushSeenPath, r.AmbushHit, r.AmbushNear, r.AmbushPassed, r.SupportShots, r.SupportHits,
                 })
            parts.Add(v.ToString());
        parts.Add(r.MaxSilence.ToString("0.0", inv));
        parts.Add(r.SortieEndWounded.ToString());
        parts.Add(r.SortiePartnerDied.ToString());
        parts.Add(r.PressureByNoShot.ToString());
        parts.Add(r.FlankAbortLeft.ToString());
        for (var i = 0; i < 3; i++)
            parts.Add(r.RoleShotDist[i].ToString("0.0", inv));
        parts.Add(r.AmbushNoPoint.ToString());
        parts.Add(r.AmbushRetreat.ToString());
        parts.Add(r.AmbushVolley.ToString());
        parts.Add(r.AmbushFired.ToString());
        parts.Add(r.Win5Windows.ToString());
        parts.Add(r.Win5MaxShots.ToString());
        parts.Add(r.Win5Empty.ToString());
        parts.Add(r.Win5MaxHits.ToString());
        parts.Add(r.AmbushShotAt.ToString());
        return string.Join(",", parts);
    }

    private void WriteReport()
    {
        var inv = CultureInfo.InvariantCulture;
        var csv = new StringBuilder("tactic,round,outcome,time,squad_shots,squad_hits,player_shots,player_hits,friendly_hits,squad_deaths,damage_to_player,damage_to_squad,crossfire,engaged,player_hp_left,detected_at,takedowns,takedowns_before_alarm,searches,searches_found,peek_up,peek_side,selfdefense_shots,evades,fighter_time,open_still_time,sorties,crowd_time,too_close_time,flanks,ambushes," + RolesCsvHeader + "\n");
        foreach (var r in _results)
            csv.AppendLine(string.Join(",", r.Tactic, r.Round + 1, r.Outcome, r.Time.ToString("0.0", inv),
                r.SquadShots, r.SquadHits, r.PlayerShots, r.PlayerHits, r.FriendlyHits, r.SquadDeaths,
                r.DamageToPlayer.ToString("0", inv), r.DamageToSquad.ToString("0", inv),
                r.Crossfire.ToString("0.0", inv), r.Engaged.ToString("0.0", inv), r.PlayerHpLeft.ToString("0", inv),
                r.DetectedAt.ToString("0.0", inv), r.Takedowns, r.TakedownsBeforeAlarm, r.SearchesStarted, r.SearchesSucceeded,
                r.PeekUp, r.PeekSide, r.SelfDefenseShots, r.Evades, r.FighterTime.ToString("0.0", inv),
                r.OpenStillTime.ToString("0.0", inv), r.Sorties, r.CrowdTime.ToString("0.0", inv),
                r.TooCloseTime.ToString("0.0", inv), r.Flanks, r.Ambushes) + "," + RolesCsvRow(r, inv));

        var md = new StringBuilder();
        md.AppendLine($"Бот-игрок ({(Stealth ? "подкрадывается, после тревоги — напористый бой" : DefensiveBot ? "обороняется у старта" : "напористый")}): HP {BotHealth:0}, перезарядка {BotFireCooldown:0.00} с; отряд: {SquadSize} × HP 100, " +
                      $"перезарядка 0.8 с; выстрел — хитскан с моделью промаха, урон 20; {RoundsPerTactic} раундов на тактику, таймаут {RoundTimeout:0} с.");
        md.AppendLine();
        md.AppendLine("| Тактика | Победы отряда | Ничьи | Время до победы, с | Потери отряда за раунд | Урон по игроку за раунд | Точность отряда | Точность игрока | Свои по своим | Перекрёстный огонь, % боя |");
        md.AppendLine("| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |");
        foreach (var g in _results.GroupBy(r => r.Tactic))
        {
            var n = g.Count();
            var wins = g.Where(r => r.Outcome == "отряд").ToList();
            var draws = g.Count(r => r.Outcome == "ничья");
            var shots = g.Sum(r => r.SquadShots);
            var pshots = g.Sum(r => r.PlayerShots);
            var engaged = g.Sum(r => r.Engaged);
            md.AppendLine(string.Format(inv,
                "| {0} | {1}/{2} | {3} | {4} | {5:0.0} | {6:0} | {7:0}% | {8:0}% | {9} | {10:0}% |",
                TacticFactory.Create(g.Key).Name, wins.Count, n, draws,
                wins.Count > 0 ? wins.Average(r => r.Time).ToString("0", inv) : "—",
                g.Average(r => r.SquadDeaths), g.Average(r => r.DamageToPlayer),
                shots > 0 ? 100.0 * g.Sum(r => r.SquadHits) / shots : 0,
                pshots > 0 ? 100.0 * g.Sum(r => r.PlayerHits) / pshots : 0,
                g.Sum(r => r.FriendlyHits),
                engaged > 0 ? 100.0 * g.Sum(r => r.Crossfire) / engaged : 0));
        }

        md.AppendLine();
        md.AppendLine("Поведение бойцов (уровень «боец в бою», одинаков для всех тактик):");
        md.AppendLine();
        md.AppendLine("| Тактика | Выглядываний вверх за раунд | Выглядываний вбок за раунд | Выстрелов в самообороне | Уходов из-под огня за раунд | Стоит на виду без дела, % времени | Вылазок за раунд | Обходов за раунд | Засад сработало за раунд | Толпятся (ближе 1,6 м к своему), % времени | Срезают обход мимо цели, % времени |");
        md.AppendLine("| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |");
        foreach (var g in _results.GroupBy(r => r.Tactic))
        {
            var ft = g.Sum(r => r.FighterTime);
            var cs = g.Sum(r => r.CombatShots);
            md.AppendLine(string.Format(inv, "| {0} | {1:0.0} | {2:0.0} | {3:0}% | {4:0.0} | {5:0}% | {6:0.0} | {9:0.0} | {10:0.0} | {7:0.0}% | {8:0.0}% |",
                TacticFactory.Create(g.Key).Name, g.Average(r => r.PeekUp), g.Average(r => r.PeekSide),
                cs > 0 ? 100.0 * g.Sum(r => r.SelfDefenseShots) / cs : 0, g.Average(r => r.Evades),
                ft > 0 ? 100.0 * g.Sum(r => r.OpenStillTime) / ft : 0, g.Average(r => r.Sorties),
                ft > 0 ? 100.0 * g.Sum(r => r.CrowdTime) / ft : 0, ft > 0 ? 100.0 * g.Sum(r => r.TooCloseTime) / ft : 0,
                g.Average(r => r.Flanks), g.Average(r => r.Ambushes)));
        }

        var roles = _results.Where(r => r.Tactic == TacticKind.Roles).ToList();
        if (roles.Count > 0)
        {
            var n = roles.Count;
            md.AppendLine();
            md.AppendLine("Роли — разрез по ролям (суммы за серию; право огня сэмплируется раз в такт планирования 0,4 с):");
            md.AppendLine();
            md.AppendLine("| Роль | Боец-секунды | Доля боец-времени | Секунды с правом огня | % времени роли с правом | Выстрелы | Попадания | Точность | Средняя дистанция выстрела, м | Получено попаданий | Потери |");
            md.AppendLine("| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |");
            var totalFt = roles.Sum(r => r.RoleFighterTime.Sum());
            string[] roleNames = { "Давящие", "Засадники", "Защитники" };
            for (var i = 0; i < 3; i++)
            {
                var ft = roles.Sum(r => r.RoleFighterTime[i]);
                var gt = roles.Sum(r => r.RoleGateTime[i]);
                var sh = roles.Sum(r => r.RoleShots[i]);
                var hi = roles.Sum(r => r.RoleHits[i]);
                var dist = roles.Sum(r => r.RoleShotDist[i]);
                md.AppendLine(string.Format(inv, "| {0} | {1:0} | {2:0}% | {3:0} | {4:0}% | {5} | {6} | {7:0}% | {8:0.0} | {9} | {10} |",
                    roleNames[i], ft, totalFt > 0 ? 100.0 * ft / totalFt : 0, gt, ft > 0 ? 100.0 * gt / ft : 0,
                    sh, hi, sh > 0 ? 100.0 * hi / sh : 0, sh > 0 ? dist / sh : 0,
                    roles.Sum(r => r.RoleHitsTaken[i]), roles.Sum(r => r.RoleDeaths[i])));
            }
            var totalTime = roles.Sum(r => r.Time);
            var totalGate = roles.Sum(r => r.RoleGateTime.Sum());
            md.AppendLine();
            md.AppendLine(string.Format(inv,
                "Среднее одновременных стрелков: {0:0.0} (сумма права огня / время раундов); суммарное время боёв: {1:0} с.",
                totalTime > 0 ? totalGate / totalTime : 0, totalTime));
            var supSh = roles.Sum(r => r.SupportShots);
            var supHi = roles.Sum(r => r.SupportHits);
            var squadSh = roles.Sum(r => r.SquadShots);
            md.AppendLine(string.Format(inv,
                "Прикрывающий огонь (мягкий гейт B1): {0} выстрелов ({1:0.0}% отряда), {2} попаданий, точность {3:0}%; " +
                "макс. окно тишины в engaged: среднее {4:0.0} с, худшее {5:0.0} с.",
                supSh, squadSh > 0 ? 100.0 * supSh / squadSh : 0, supHi, supSh > 0 ? 100.0 * supHi / supSh : 0,
                roles.Average(r => r.MaxSilence), roles.Max(r => r.MaxSilence)));
            md.AppendLine(string.Format(inv,
                "Давление по суммарному NoShotTime (B7, без таймера кемперства): {0} запусков ({1:0.00}/раунд); погибших напарников смельчака (B4): {2}.",
                roles.Sum(r => r.PressureByNoShot), roles.Sum(r => r.PressureByNoShot) / (double)n, roles.Sum(r => r.SortiePartnerDied)));

            md.AppendLine();
            md.AppendLine("Исходы обходов и вылазок (среднее за раунд; сумма исходов = начато, «дошёл» и «стрелял» — независимые отметки):");
            md.AppendLine();
            md.AppendLine("| Показатель | Обход | Вылазка |");
            md.AppendLine("| --- | --- | --- |");
            string Avg(Func<RoundStats, int> f) => (roles.Sum(f) / (double)n).ToString("0.00", inv);
            md.AppendLine($"| Начато | {Avg(r => r.Flanks)} | {Avg(r => r.Sorties)} |");
            md.AppendLine($"| Дошёл до точки | {Avg(r => r.FlankArrived)} | — |");
            md.AppendLine($"| Стрелял | {Avg(r => r.FlankFired)} | {Avg(r => r.SortieFired)} |");
            md.AppendLine($"| Погиб | {Avg(r => r.FlankDied)} | {Avg(r => r.SortieDied)} |");
            md.AppendLine($"| Финиш: время вышло (10 с) | {Avg(r => r.FlankEndTime)} | — |");
            md.AppendLine($"| Финиш: игрок ушёл от точки | {Avg(r => r.FlankEndRange)} | — |");
            md.AppendLine($"| Финиш: ранен (HP<30%) | {Avg(r => r.FlankEndWounded)} | — |");
            md.AppendLine($"| Финиш: позиция потеряна/прочее | {Avg(r => r.FlankEndLost)} | — |");
            md.AppendLine($"| Отбой: не дошёл за 20 с | {Avg(r => r.FlankAbortTimeout)} | — |");
            md.AppendLine($"| Отбой: маршрут заблокирован | {Avg(r => r.FlankAbortBlocked)} | — |");
            md.AppendLine($"| Отбой: игрок вплотную к точке | {Avg(r => r.FlankAbortNear)} | — |");
            md.AppendLine($"| Отбой: игрок ушёл по пути (перенацелка не помогла) | {Avg(r => r.FlankAbortLeft)} | — |");
            md.AppendLine($"| Отбой: ранен (HP<30%) | {Avg(r => r.FlankAbortWounded)} | {Avg(r => r.SortieEndWounded)} |");
            md.AppendLine($"| Отбой: прочее | {Avg(r => r.FlankAbortOther)} | {Avg(r => r.SortieEndOther)} |");
            md.AppendLine($"| Цель погибла | — | {Avg(r => r.SortieEndTargetDead)} |");
            md.AppendLine($"| Цель ушла далеко | — | {Avg(r => r.SortieEndTargetFar)} |");
            md.AppendLine($"| Раунд закончился раньше | {Avg(r => r.FlankRoundOver)} | {Avg(r => r.SortieRoundOver)} |");

            md.AppendLine();
            md.AppendLine("Причины срабатывания засад (всего за серию):");
            md.AppendLine();
            md.AppendLine("| Причина | Всего | За раунд |");
            md.AppendLine("| --- | --- | --- |");
            (string Name, Func<RoundStats, int> F)[] reasons =
            {
                ("игрок увидел засадника", r => r.AmbushSeen),
                ("заметили в пути", r => r.AmbushSeenPath),
                ("попали по засаднику", r => r.AmbushHit),
                ("выстрел рядом с засадником", r => r.AmbushShotAt),
                ("игрок подошёл ближе 9 м", r => r.AmbushNear),
                ("игрок прошёл мимо", r => r.AmbushPassed),
                ("залп напарника (B3г)", r => r.AmbushVolley),
            };
            foreach (var (name, f) in reasons)
            {
                var sum = roles.Sum(f);
                md.AppendLine(string.Format(inv, "| {0} | {1} | {2:0.00} |", name, sum, sum / (double)n));
            }
            var ambSprung = roles.Sum(r => r.Ambushes);
            var ambFired = roles.Sum(r => r.AmbushFired);
            md.AppendLine();
            md.AppendLine(string.Format(inv,
                "Постановка засад (волна 3): отказов без прострела/точки {0}; точек на пути отхода (B3б) {1}; " +
                "сработало и стреляло {2}/{3} ({4:0}%).",
                roles.Sum(r => r.AmbushNoPoint), roles.Sum(r => r.AmbushRetreat),
                ambFired, ambSprung, ambSprung > 0 ? 100.0 * ambFired / ambSprung : 0));
            var w5w = roles.Sum(r => r.Win5Windows);
            md.AppendLine(string.Format(inv,
                "Амплитуда по 5-сек окнам (волна 4, C4): пик выстрелов в окне — среднее {0:0.0}, худшее {1}; " +
                "пустых окон {2}/{3} ({4:0}%); пик попаданий в окне — среднее {5:0.0}.",
                roles.Average(r => r.Win5MaxShots), roles.Max(r => r.Win5MaxShots),
                roles.Sum(r => r.Win5Empty), w5w, w5w > 0 ? 100.0 * roles.Sum(r => r.Win5Empty) / w5w : 0,
                roles.Average(r => r.Win5MaxHits)));
        }

        if (Stealth)
        {
            md.AppendLine();
            md.AppendLine($"Стелс-фаза: ночь (фон {StealthAmbient:0.00}), отряд патрулирует и не знает об игроке.");
            md.AppendLine();
            md.AppendLine("| Тактика | Раундов с тревогой | Время до тревоги, с | Тихих устранений до тревоги за раунд | Поисков начато | Поисков с повторным обнаружением |");
            md.AppendLine("| --- | --- | --- | --- | --- | --- |");
            foreach (var g in _results.GroupBy(r => r.Tactic))
            {
                var det = g.Where(r => r.DetectedAt >= 0f).ToList();
                md.AppendLine(string.Format(inv, "| {0} | {1}/{2} | {3} | {4:0.0} | {5} | {6} |",
                    TacticFactory.Create(g.Key).Name, det.Count, g.Count(),
                    det.Count > 0 ? det.Average(r => r.DetectedAt).ToString("0", inv) : "—",
                    g.Average(r => r.TakedownsBeforeAlarm), g.Sum(r => r.SearchesStarted), g.Sum(r => r.SearchesSucceeded)));
            }
        }

        GD.Print("[итог арены]\n" + md);
        if (!SaveReport)
            return;
        var dir = ProjectSettings.GlobalizePath("res://docs/Результаты/runs");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, $"arena_rounds_{Style}.csv"), csv.ToString());
        File.WriteAllText(Path.Combine(dir, $"arena_summary_{Style}.md"), md.ToString());
    }

    private void BuildHud()
    {
        // слой выше затемнения при низком здоровье (PlayOverlay.EffectLayer)
        var layer = new CanvasLayer { Name = "ArenaHud", Layer = PlayOverlay.HudLayer };
        AddChild(layer);
        _hud = new Label { Position = new Vector2(16f, 40f) };
        _hud.AddThemeFontSizeOverride("font_size", 20);
        _hud.AddThemeColorOverride("font_outline_color", Colors.Black);
        _hud.AddThemeConstantOverride("outline_size", 6);
        layer.AddChild(_hud);
        if (Mode != ArenaMode.Play)
            return;
        _hint = new Label
        {
            AnchorLeft = 1f, AnchorRight = 1f, AnchorTop = 1f, AnchorBottom = 1f,
            OffsetLeft = -220f, OffsetTop = -34f, OffsetRight = -12f, OffsetBottom = -8f,
            HorizontalAlignment = HorizontalAlignment.Right, MouseFilter = Control.MouseFilterEnum.Ignore,
            Modulate = new Color(1f, 1f, 1f, 0.7f),
        };
        _hint.AddThemeFontSizeOverride("font_size", 14);
        _hint.AddThemeColorOverride("font_outline_color", Colors.Black);
        _hint.AddThemeConstantOverride("outline_size", 4);
        layer.AddChild(_hint);
    }

    private void UpdateHud()
    {
        if (_squad?.Tactic is null)
            return;
        if (_hint is not null)
        {
            _hint.Visible = _textMode == NpcLabelMode.Full;
            _hint.Text = "H — режим текста";
        }
        if (Mode == ArenaMode.Play && _textMode != NpcLabelMode.Full)
        {
            _hud.Text = "";
            return;
        }
        var alive = _npcs.Count(n => !n.IsDead);
        var head = Mode == ArenaMode.Play
            ? $"Тактика: {(int)_tactic + 1}. {_squad.Tactic.Name}   (1–5 — сменить, R — заново, T — токены огня: {(MaxShooters > 0 ? $"стреляют не больше {MaxShooters}" : "выкл")})"
            : $"Тактика: {_squad.Tactic.Name}, раунд {_round + 1}/{RoundsPerTactic}";
        var p = Player!;
        var enemies = string.Join("  ", _npcs.Select((n, i) => $"{i + 1}: {(n.IsDead ? "убит" : $"{n.Health:0}")}"));
        var pressure = Mode != ArenaMode.Play ? ""
            : $"\nСмельчаки (B): {(_squad.BraveOn ? "ВКЛ, " + _squad.Brave.Status(_squad) : "выкл")}   (P — смельчак идёт на штурм сейчас)" +
              (PlayProfile
                  ? $"\nПрофиль (F1): игровой — урон {PlayShotDamage:0}, выстрел {PlayFireCooldown:0.0#} с, реген через {PlayRegenDelay:0.#} с" +
                    (p.MagazineSize > 0
                        ? p.IsReloading ? $"   Перезарядка… {p.ReloadLeft:0.0} с" : $"   Магазин {p.Ammo}/{p.MagazineSize} (F — перезарядить)"
                        : "")
                  : $"\nПрофиль (F1): замеров — урон {_baseShotDamage:0}, выстрел {_baseFireCooldown:0.0#} с, без регена") +
              $"   Наблюдатель (G): {(_observer ? "ВКЛ — урон по вам не проходит" : "выкл")}" +
              $"   Скорость ([ ]): {TimeScales[_timeScaleIndex]:0.0#}×";
        _hud.Text = $"{head}\nВрагов: {alive}/{_npcs.Count}   время {_roundTime:0} с   побед отряда: {_score}" +
                    $"\nВаше здоровье: {p.Health:0}/{p.MaxHealth:0} ({100f * p.Health / Mathf.Max(1f, p.MaxHealth):0}%)   враги: {enemies}" +
                    pressure +
                    (_squad.Tactic is RolesTactic roles ? "\n" + roles.Status(_squad) : "") +
                    (_roundOver ? $"\nРаунд окончен: победа — {_stats.Outcome}" : "");
    }
}
