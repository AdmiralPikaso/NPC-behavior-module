using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Zero.Actors;
using Zero.Ai.Nodes;

namespace Zero.Ai.Tactics;

/// <summary>
/// Сильная позиция уровня (hard point из Uncharted 4): область, которую размечает дизайнер, с минимумом
/// и максимумом бойцов. Это не точка, а площадка размером с комнату: укрытие внутри неё боец выбирает сам.
/// </summary>
public sealed record HardPoint
{
    public string Name { get; init; } = "точка";
    /// <summary>Центр области (на уровне пола).</summary>
    public Vector3 Center { get; init; }
    /// <summary>Половины размеров области по X и Z.</summary>
    public Vector2 HalfSize { get; init; } = new(4f, 4f);
    /// <summary>Сколько бойцов обязаны держать точку (заполняется раньше всех остальных ролей).</summary>
    public int Min { get; init; }
    /// <summary>Сколько бойцов точка может принять.</summary>
    public int Max { get; init; } = 1;
    public bool Enabled { get; init; } = true;

    public bool Contains(Vector3 p) =>
        Mathf.Abs(p.X - Center.X) <= HalfSize.X && Mathf.Abs(p.Z - Center.Z) <= HalfSize.Y;
}

/// <summary>
/// Параметры боя (global combat params из Uncharted 4): числа, которыми дизайнер настраивает конкретный бой,
/// не трогая код тактики. Значения по умолчанию взяты со слайда лекции; расстояния засады уменьшены под
/// арену 40×40 м (в лекции 20 м по навмешу).
/// </summary>
public sealed record EncounterParams
{
    /// <summary>Сколько бойцов давят на игрока (engagers).</summary>
    public int Engagers { get; init; } = 2;
    /// <summary>Сколько бойцов ждут в засаде на пути отхода игрока (ambushers).</summary>
    public int Ambushers { get; init; } = 1;
    /// <summary>Пауза перед заменой выбывшего давящего, с (B8: при гибели двух восполняются сразу оба).</summary>
    public float EngagerReplacementDelay { get; init; } = 3f;
    /// <summary>Сколько бойцов стреляют одновременно: не меньше и не больше.</summary>
    public int MinShooters { get; init; } = 2;
    public int MaxShooters { get; init; } = 3;
    /// <summary>Сколько секунд стрелок держит право огня до «перезарядки» (если его есть кому сменить).</summary>
    public float ShooterHoldTime { get; init; } = 4f;
    /// <summary>Пауза стрелка после того, как он отдал право огня, с (B5: было 1,5).</summary>
    public float ShooterRestTime { get; init; } = 0.8f;
    /// <summary>B1: множитель точности прикрывающего огня без права гейта (приказ «Давящий: прикрывает»).</summary>
    public float SupportAccuracy { get; init; } = 0.5f;
    /// <summary>B1: множитель темпа прикрывающего огня без права гейта (0,5 — вдвое реже).</summary>
    public float SupportRate { get; init; } = 0.5f;
    /// <summary>B5: задержка отдачи права огня после попадания по стрелку, с; право сохраняется, пока нет замены лучше.</summary>
    public float HitReleaseDelay { get; init; } = 1f;
    /// <summary>B4: сколько секунд фланговый имеет приоритет права огня по прибытии на точку.</summary>
    public float FlankFirePriorityTime { get; init; } = 3f;
    /// <summary>B4: отбой вылазки при HP смельчака ниже этой доли (модель фланга, 0 смертей).</summary>
    public float SortieAbortHealth { get; init; } = 0.3f;
    /// <summary>B7: суммарный NoShotTime бойцов с приказом «огонь» выше этого — форсировать обход/вылазку.</summary>
    public float PressureNoShotSum { get; init; } = 8f;
    /// <summary>B2: защитник получает приоритет права огня, когда цель ближе этого и есть линия выстрела.</summary>
    public float DefenderPriorityRange { get; init; } = 14f;
    /// <summary>Игрок сидит на месте дольше этого — отряд давит: фланговый или смельчак (wait-to-flank-time).</summary>
    public float CampTime { get; init; } = 6f;
    /// <summary>Игрок сместился дальше этого — таймер сидения сбрасывается (move-…-distance-reset), м.</summary>
    public float CampResetDistance { get; init; } = 6f;
    /// <summary>Минимальная оценка маршрута обхода 0..1 (доля пути, скрытая от игрока). Ниже — обхода нет.</summary>
    public float MinFlankPathRating { get; init; } = 0.3f;
    /// <summary>Игрок подошёл ближе этого к засаде — она срабатывает, м.</summary>
    public float AmbushTriggerDistance { get; init; } = 9f;
    /// <summary>Волна 3: сколько секунд засадник бьёт после срабатывания, оставаясь засадником (было 6).
    /// Волна 4: ветка укорочения отклонена — ep10 = 30/7/63 вне зоны, ep8 = 44/5/51 в зоне, но точность
    /// защитника 11,0% (&lt;12%) и C5 падает (1,11→1,00); канон остаётся 12 с.</summary>
    public float AmbushEpisodeTime { get; init; } = 12f;
    /// <summary>Ближе этого к игроку давящие укрытий не берут, м. Волна 3 итерация 3: тест 7 м отклонён
    /// (винрейт 35/2/63 вне зоны, потери 6,7/р, темп/DPS без роста) — откат к 8 м.</summary>
    public float EngageStopLine { get; init; } = 8f;
    /// <summary>Дальняя граница полосы, в которой давящий держит укрытие, м.</summary>
    public float EngageMaxRange { get; init; } = 13f;
    public IReadOnlyList<HardPoint> HardPoints { get; init; } = Array.Empty<HardPoint>();

    /// <summary>Параметры текущего боя: задаёт сцена (арена), читает тактика «Роли».</summary>
    public static EncounterParams Current { get; set; } = new();

    /// <summary>
    /// Разметка тестовой арены 40×40 м: отряд стартует на севере. «Северные ворота» — условный выход,
    /// его всегда держит один боец; две боковые площадки принимают лишних бойцов большого отряда.
    /// </summary>
    public static EncounterParams ForArena(int squadSize) => new()
    {
        Engagers = squadSize <= 4 ? 2 : 3,
        Ambushers = squadSize <= 4 ? 1 : 2,
        HardPoints = new[]
        {
            new HardPoint { Name = "северные ворота", Center = new Vector3(0f, 0f, -10f), HalfSize = new Vector2(6.5f, 4.5f), Min = 1, Max = 2 },
            new HardPoint { Name = "западная площадка", Center = new Vector3(-12f, 0f, -9f), HalfSize = new Vector2(4.5f, 5.5f), Min = 0, Max = 1 },
            new HardPoint { Name = "восточная площадка", Center = new Vector3(12f, 0f, -9f), HalfSize = new Vector2(4.5f, 5.5f), Min = 0, Max = 1 },
        },
    };
}

/// <summary>
/// 5. Роли (Uncharted 4, доклад «Authored vs. Systemic», GDC 2017). Отряд не выбирает одну тактику на всех:
/// бойцы одновременно получают разные роли, а числа задаёт <see cref="EncounterParams"/>.
///
/// Основные роли (слои боя по удалению от игрока):
/// — <b>давящие</b> идут к игроку от укрытия к укрытию по одному, остальные в это время прикрывают огнём;
/// — <b>засадники</b> молча занимают укрытие сбоку от игрока и стреляют, когда он подошёл, прошёл мимо или обстрелял их;
/// — <b>защитники</b> держат сильную позицию и ищут укрытие внутри её области, а не вокруг игрока.
///
/// Раздача ролей (пять шагов из лекции): минимумы сильных позиций, затем давящие, затем засадники, затем
/// остальные по позициям до максимума, лишние становятся давящими (и на экране появляется предупреждение).
/// Давящего, который выбыл, заменяют не сразу, а через <see cref="EncounterParams.EngagerReplacementDelay"/>.
///
/// Роли поверх основных:
/// — <b>стрелок</b>: одновременно стреляют не больше <see cref="EncounterParams.MaxShooters"/>; право огня получает
///   ближний к игроку и отдаёт его, когда потерял выстрел, получил попадание или «перезаряжается»;
/// — <b>фланговый</b> и <b>смельчак</b>: когда игрок засиделся на месте (<see cref="EncounterParams.CampTime"/> с
///   в радиусе <see cref="EncounterParams.CampResetDistance"/> м), один боец идёт в обход или на штурм.
///   Фланговым берут того, кто сидит без дела, и только если есть скрытый маршрут и остальные давят.
/// </summary>
public sealed class RolesTactic : PeriodicTactic
{
    public override string Name => "Роли (Uncharted 4)";

    /// <summary>Сколько обходов начато за раунд (для отчёта).</summary>
    public static int FlanksStarted;

    public enum Role { Engager, Ambusher, Defender }
    private enum LostCheck { None, Full }

    /// <summary>
    /// Счётчики по ролям за раунд (B10: инструментация, боевую логику не меняет). Живут на экземпляре
    /// тактики: каждый раунд создаёт новую тактику (<see cref="TacticFactory"/>), отдельный сброс не нужен.
    /// Индексы массивов — <see cref="Role"/>: давящий, засадник, защитник.
    /// </summary>
    public sealed class RoleCounters
    {
        /// <summary>Боец-секунды участия в бою: такт планирования на каждого живого бойца с ролью.</summary>
        public readonly float[] FighterTime = new float[3];
        /// <summary>Секунды с правом огня; сэмпл раз в такт планирования (покрывает все пути отзыва права).</summary>
        public readonly float[] GateTime = new float[3];
        public readonly int[] Shots = new int[3];
        /// <summary>Попадания по игроку.</summary>
        public readonly int[] Hits = new int[3];
        /// <summary>Попадания, полученные бойцом.</summary>
        public readonly int[] HitsTaken = new int[3];
        public readonly int[] Deaths = new int[3];
        /// <summary>Сумма дистанций выстрелов (м): средняя = ShotDist/Shots — проверка «дальних выстрелов» защитника (B2).</summary>
        public readonly float[] ShotDist = new float[3];

        // исходы обходов: сумма исходов = числу начатых; «дошёл» и «стрелял» — независимые отметки
        public int FlankArrived, FlankFired, FlankDied;
        public int FlankEndTime, FlankEndRange, FlankEndLost, FlankEndWounded;
        public int FlankAbortTimeout, FlankAbortBlocked, FlankAbortNear, FlankAbortLeft, FlankAbortWounded, FlankAbortOther;
        public int FlankRoundOver;

        // исходы вылазок
        public int SortieFired, SortieDied;
        public int SortieEndTargetDead, SortieEndWounded, SortieEndTargetFar, SortieEndOther, SortieRoundOver;
        /// <summary>B4: гибель прикрывающего напарника смельчака (цена парной вылазки).</summary>
        public int SortiePartnerDied;

        // причины срабатывания засад
        // AmbushSeen/AmbushSeenPath оставлены для совместимости со старой схемой CSV.
        public int AmbushSeen, AmbushSeenPath, AmbushHit, AmbushNear, AmbushPassed;
        public int AmbushShotAt;
        /// <summary>B3г: срабатываний «залп напарника» (синхронно с другим засадником).</summary>
        public int AmbushVolley;
        /// <summary>B3в: отказов от постановки точки (нет укрытия с прострелом/скрытым маршрутом).</summary>
        public int AmbushNoPoint;
        /// <summary>B3б: точек поставлено на путь отхода игрока.</summary>
        public int AmbushRetreat;
        /// <summary>B3: сработавших засад, где засадник стрелял (успешные).</summary>
        public int AmbushFired;

        /// <summary>B7: запусков давления по суммарному NoShotTime (без таймера кемперства).</summary>
        public int PressureByNoShot;
    }

    public RoleCounters Counters { get; } = new();

    private EncounterParams P = new();

    // основные роли
    private readonly Dictionary<NpcAgent, Role> _role = new();
    private readonly Dictionary<NpcAgent, HardPoint> _post = new();
    private float _replaceAt;

    /// <summary>Сколько засад сработало за раунд (для отчёта).</summary>
    public static int AmbushesSprung;
    private const float AmbushCooldown = 15f;

    /// <summary>Засада одного засадника: точка сбоку от пути игрока к давящим и её состояние.</summary>
    private sealed class AmbushState
    {
        public Vector3? Spot;
        /// <summary>Линия пути на момент выбора точки: откуда шёл игрок и куда (к давящим).</summary>
        public Vector3 Origin, Dir;
        public float Side;
        public float RetreatTime;
        public float InactiveTime;
        public float LastDistance = float.MaxValue;
        public Vector3? RejectedSpot;
        public float RejectedUntil;
        public float ChosenAt;
        public float RetryAt;
        public bool Sprung;
        public float SprungAt;
        public string Reason = "";
        /// <summary>B3б: точка поставлена на путь отхода игрока (а не на линию к давящим).</summary>
        public bool Retreat;
        /// <summary>B3: засадник стрелял после срабатывания («успешная» засада).</summary>
        public bool Fired;
    }

    private readonly Dictionary<NpcAgent, AmbushState> _amb = new();
    private float _noAmbusherUntil;
    private int _overflow;

    // позиции
    private readonly Dictionary<NpcAgent, Vector3> _spot = new();
    private readonly Dictionary<NpcAgent, float> _spotAt = new();

    // давление, когда игрок сидит на месте
    private Vector3 _campAnchor;
    private float _campTime;
    private float _pressureRestUntil;
    private float _nextFlankOpportunity;
    private string _flankSearchStatus = "ожидание";
    private bool _preferFlank = true;
    private NpcAgent? _flanker;
    private Vector3 _flankDest;
    private Vector3[] _flankPath = Array.Empty<Vector3>();
    private Vector3 _flankTargetAt;
    private int _flankWaypoint;
    private readonly List<(Vector3 Point, float Until)> _unsafeFlankAreas = new();
    private readonly Dictionary<NpcAgent, (Vector3 Spot, float Until)> _flankRecovery = new();
    private float _flankReadyAt = -1f;
    private float _flankFirstShotAt = -1f;
    private bool _flankRepositioned;
    private Vector3 _lastTargetPosition;
    private float _retreatEvidenceUntil;
    private Vector3? _partnerCover;
    private Vector3? _partnerYield;
    private float _partnerYieldUntil;
    private Vector3 _lastSortiePosition;
    private float _sortieStallTime;
    private float _sortieLastShotAt;
    private readonly Dictionary<NpcAgent, float> _sortieBlockedUntil = new();
    private float _flankStartedAt;
    private float _flankArrivedAt = -1f;
    private bool _flankFired;
    /// <summary>B4: одна перенацелка обхода за эпизод, если игрок ушёл от точки по пути.</summary>
    private bool _flankRetargeted;
    private NpcAgent? _brave;
    /// <summary>B4: напарник смельчака, прикрывает штурм через мягкий гейт.</summary>
    private NpcAgent? _bravePartner;
    private bool _sortieFired;
    private float _braveAbortFar = BraveLayer.AbortDistance;
    private readonly AssaultRun _assault = new(push: true, shortPush: true);
    private Vector3 _sortieTargetAt;

    // стрелки
    private readonly HashSet<NpcAgent> _shooters = new();
    private readonly Dictionary<NpcAgent, float> _shooterSince = new();
    private readonly Dictionary<NpcAgent, float> _shooterRestUntil = new();
    private readonly Dictionary<NpcAgent, float> _lastHp = new();
    /// <summary>B5: срок отложенной отдачи права огня после попадания (пока ждёт — право сохраняется).</summary>
    private readonly Dictionary<NpcAgent, float> _hitReleaseAt = new();

    // огонь игрока и удержание точек
    private Squad? _sq;
    private ActorBody? _target;
    private float _playerShotAt = -99f;
    private readonly Dictionary<NpcAgent, float> _hpSeen = new();
    private readonly Dictionary<NpcAgent, float> _hitAt = new();
    private readonly Dictionary<NpcAgent, float> _badSide = new();
    private readonly Dictionary<NpcAgent, float> _arrivedAt = new();
    private readonly Dictionary<NpcAgent, (Vector3 P, float Until)> _abandoned = new();

    public override void Begin(Squad s)
    {
        // выстрелы игрока: по ним видно, кто под огнём (подписка одна на цель)
        _sq = s;
        if (!ReferenceEquals(_target, s.Target))
        {
            if (_target is not null)
                _target.Fired -= OnPlayerFired;
            _target = s.Target;
            _target.Fired += OnPlayerFired;
        }
        // в стелс-режиме отряд зовёт Begin при каждой смене состава бойцов: тогда состояние боя сохраняем
        // и только пристраиваем новичков; полный сброс — в начале раунда
        if (s.Time > 0.01f && _role.Count > 0)
        {
            s.ShooterGate = MayShoot;
            base.Begin(s);
            return;
        }
        P = EncounterParams.Current;
        _role.Clear();
        _post.Clear();
        _amb.Clear();
        _noAmbusherUntil = 0f;
        _spot.Clear();
        _spotAt.Clear();
        _shooters.Clear();
        _shooterSince.Clear();
        _shooterRestUntil.Clear();
        _lastHp.Clear();
        _hitReleaseAt.Clear();
        _playerShotAt = -99f;
        _hpSeen.Clear();
        _hitAt.Clear();
        _badSide.Clear();
        _arrivedAt.Clear();
        _abandoned.Clear();
        _assault.Clear();
        _replaceAt = 0f;
        _overflow = 0;
        _campAnchor = Flat(s.TargetPos);
        _campTime = 0f;
        _pressureRestUntil = 0f;
        _nextFlankOpportunity = 4f;
        _flankSearchStatus = "ожидание";
        _preferFlank = true;
        _flanker = null;
        _flankPath = Array.Empty<Vector3>();
        _flankWaypoint = 0;
        _unsafeFlankAreas.Clear();
        _flankRecovery.Clear();
        _flankReadyAt = -1f;
        _flankFirstShotAt = -1f;
        _flankRepositioned = false;
        _lastTargetPosition = Flat(s.TargetPos);
        _retreatEvidenceUntil = 0f;
        _partnerCover = null;
        _partnerYield = null;
        _sortieStallTime = 0f;
        _sortieBlockedUntil.Clear();
        _flankArrivedAt = -1f;
        _flankFired = false;
        _flankRetargeted = false;
        _brave = null;
        _bravePartner = null;
        _sortieFired = false;
        s.ShooterGate = MayShoot;
        Assign(s, s.Fighters.ToList());
        base.Begin(s);
    }

    private bool MayShoot(NpcAgent m) => _shooters.Contains(m);

    // ───────────── счётчики по ролям (B10, только для отчёта) ─────────────

    /// <summary>Роль бойца сейчас; null — боец без роли. Для атрибуции событий в отчёте арены.</summary>
    public Role? RoleOf(NpcAgent m) => _role.TryGetValue(m, out var r) ? r : null;

    /// <summary>Выстрел бойца: счётчик по роли, дистанция выстрела и отметка «стрелял» для обхода/вылазки.</summary>
    public void NoteShot(NpcAgent m, float distToTarget)
    {
        if (RoleOf(m) is { } r)
        {
            Counters.Shots[(int)r]++;
            Counters.ShotDist[(int)r] += distToTarget;
        }
        if (m == _flanker)
        {
            _flankFired = true;
            if (_flankArrivedAt >= 0f && _flankFirstShotAt < 0f)
                _flankFirstShotAt = _sq?.Time ?? _flankArrivedAt;
        }
        if (m == _brave)
        {
            _sortieFired = true;
            _sortieLastShotAt = _sq?.Time ?? _sortieLastShotAt;
        }
        if (_amb.TryGetValue(m, out var ast) && ast.Sprung)
            ast.Fired = true; // B3: успешная засада — стрелял после срабатывания
    }

    /// <summary>Попадание бойца по игроку.</summary>
    public void NoteHit(NpcAgent m)
    {
        if (RoleOf(m) is { } r)
            Counters.Hits[(int)r]++;
    }

    /// <summary>Попадание по бойцу.</summary>
    public void NoteHitTaken(NpcAgent m)
    {
        if (RoleOf(m) is { } r)
            Counters.HitsTaken[(int)r]++;
    }

    /// <summary>Гибель бойца: счётчик по роли и отметка «погиб» для обхода/вылазки.</summary>
    public void NoteDeath(NpcAgent m)
    {
        if (RoleOf(m) is { } r)
            Counters.Deaths[(int)r]++;
        if (m == _flanker)
            Counters.FlankDied++;
        if (m == _brave)
            Counters.SortieDied++;
        if (m == _bravePartner)
            Counters.SortiePartnerDied++;
        // B3: сработавшая засада, которая стреляла и погибла до конца эпизода — засчитываем успех здесь
        if (_amb.TryGetValue(m, out var ast) && ast.Sprung && ast.Fired)
            Counters.AmbushFired++;
    }

    /// <summary>
    /// Закрыть незавершённые обход/вылазку в конце раунда: отчёт считает исход каждого эпизода.
    /// Вызывается из арены до снятия счётчиков; на бой не влияет (раунд уже закончен).
    /// </summary>
    public void CloseEpisodes()
    {
        if (_flanker is { } f)
        {
            if (_flankFired)
                Counters.FlankFired++;
            if (_flankArrivedAt >= 0f)
                Counters.FlankArrived++;
            if (!f.IsDead) // гибель уже отмечена в NoteDeath
                Counters.FlankRoundOver++;
            _flanker = null;
        }
        if (_brave is { } b)
        {
            if (_sortieFired)
                Counters.SortieFired++;
            if (!b.IsDead)
            {
                if (_sq is { } s && s.Target.IsDead)
                    Counters.SortieEndTargetDead++;
                else
                    Counters.SortieRoundOver++;
            }
            _brave = null;
        }
        _bravePartner = null;
        // B3: сработавшие засады, которые стреляли и ещё сидят в эпизоде на конец раунда
        foreach (var (x, ast) in _amb)
            if (!x.IsDead && ast.Sprung && ast.Fired)
                Counters.AmbushFired++;
    }

    // ───────────── раздача ролей ─────────────

    private List<HardPoint> ActivePoints => P.HardPoints.Where(h => h.Enabled && h.Max > 0).ToList();

    private int CountAt(HardPoint h) => _post.Count(kv => kv.Value == h && !kv.Key.IsDead);

    private int CountOf(Role r) => _role.Count(kv => kv.Value == r && !kv.Key.IsDead);

    /// <summary>Минимумы позиций соблюдаются, пока после них остаётся хотя бы один боец для атаки.</summary>
    private bool MinimumsApply(int alive) => alive > ActivePoints.Sum(h => h.Min);

    /// <summary>Чем осторожнее боец и чем ближе он к позиции, тем охотнее его ставят защитником; назад не гоняют.</summary>
    private float DefenderCost(Squad s, NpcAgent m, HardPoint h)
    {
        var back = Mathf.Max(0f, Squad.FlatDistance(h.Center, s.TargetPos) - TacticUtil.DistToTarget(s, m));
        return Squad.FlatDistance(m.GlobalPosition, h.Center) + s.Brave.Bravery(m) * 8f + back * 0.5f;
    }

    /// <summary>Давящим охотнее становится ближний к игроку и смелый.</summary>
    private static float EngagerCost(Squad s, NpcAgent m) => TacticUtil.DistToTarget(s, m) - s.Brave.Bravery(m) * 6f;

    private void SetRole(Squad s, NpcAgent m, Role role, HardPoint? post = null)
    {
        _role[m] = role;
        if (post is not null)
            _post[m] = post;
        else
            _post.Remove(m);
        Forget(m);
        // сторону и точку засады выбирают позже, по линии пути игрока (см. ChooseAmbush), а не по месту спавна
        if (role == Role.Ambusher)
            _amb[m] = new AmbushState();
        else
            _amb.Remove(m);
    }

    private void Forget(NpcAgent m)
    {
        _spot.Remove(m);
        _spotAt.Remove(m);
    }

    /// <summary>Пять шагов раздачи ролей из лекции.</summary>
    private void Assign(Squad s, List<NpcAgent> alive)
    {
        var pool = new List<NpcAgent>(alive);
        var points = ActivePoints;
        // 1) минимумы сильных позиций
        if (MinimumsApply(alive.Count))
            foreach (var h in points)
                for (var i = 0; i < h.Min && pool.Count > 0; i++)
                {
                    var m = pool.OrderBy(x => DefenderCost(s, x, h)).First();
                    pool.Remove(m);
                    SetRole(s, m, Role.Defender, h);
                }
        // 2) давящие
        for (var i = 0; i < P.Engagers && pool.Count > 0; i++)
        {
            var m = pool.OrderBy(x => EngagerCost(s, x)).First();
            pool.Remove(m);
            SetRole(s, m, Role.Engager);
        }
        // 3) засадники
        for (var i = 0; i < P.Ambushers && pool.Count > 0; i++)
        {
            var m = pool.OrderBy(x => TacticUtil.DistToTarget(s, x)).First();
            pool.Remove(m);
            SetRole(s, m, Role.Ambusher);
        }
        // 4) остальные — по позициям до максимума; 5) лишние — давящие
        _overflow = 0;
        foreach (var m in pool)
            PlaceSpare(s, m);
    }

    private void PlaceSpare(Squad s, NpcAgent m)
    {
        var free = ActivePoints.Where(h => CountAt(h) < h.Max).OrderBy(h => DefenderCost(s, m, h)).FirstOrDefault();
        if (free is not null)
        {
            SetRole(s, m, Role.Defender, free);
            return;
        }
        SetRole(s, m, Role.Engager);
        _overflow++;
    }

    /// <summary>Состав изменился: убрать выбывших, пристроить новичков, восполнить роли.</summary>
    private void Maintain(Squad s, List<NpcAgent> alive)
    {
        foreach (var m in _role.Keys.Where(m => m.IsDead || !alive.Contains(m)).ToList())
        {
            if (_role[m] == Role.Engager && m.IsDead)
                _replaceAt = s.Time + P.EngagerReplacementDelay;
            _role.Remove(m);
            _post.Remove(m);
            _amb.Remove(m);
            _shooters.Remove(m);
            _hitReleaseAt.Remove(m);
            Forget(m);
        }
        if (_flanker is { } f && !_role.ContainsKey(f))
            EndFlank(s, rest: true);
        if (_brave is { } b && !_role.ContainsKey(b))
            EndSortie(s);
        if (_bravePartner is { } p && !_role.ContainsKey(p))
            _bravePartner = null; // напарник выбыл — смельчак продолжает один

        var useMins = MinimumsApply(alive.Count);
        // новички (в стелсе бойцы поднимают тревогу по одному)
        foreach (var m in alive.Where(m => !_role.ContainsKey(m)).ToList())
        {
            var need = useMins ? ActivePoints.FirstOrDefault(h => CountAt(h) < h.Min) : null;
            if (need is not null)
                SetRole(s, m, Role.Defender, need);
            else if (CountOf(Role.Engager) < P.Engagers)
                SetRole(s, m, Role.Engager);
            else if (CountOf(Role.Ambusher) < P.Ambushers && s.Time >= _noAmbusherUntil)
                SetRole(s, m, Role.Ambusher);
            else
                PlaceSpare(s, m);
        }

        if (!useMins)
        {
            // бойцов осталось не больше, чем нужно позициям: держать их некем — все давят
            foreach (var m in _role.Where(kv => kv.Value != Role.Engager).Select(kv => kv.Key).ToList())
                SetRole(s, m, Role.Engager);
            return;
        }

        // минимум позиции важнее всего: защитника заменяют сразу — засадником, а если его нет, давящим
        foreach (var h in ActivePoints)
            while (CountAt(h) < h.Min)
            {
                var m = Free(Role.Ambusher).OrderBy(x => DefenderCost(s, x, h)).FirstOrDefault()
                        ?? Free(Role.Engager).OrderBy(x => DefenderCost(s, x, h)).FirstOrDefault();
                if (m is null)
                    break;
                SetRole(s, m, Role.Defender, h);
            }

        // давящего заменяют с задержкой и по одному; B8: выбыли сразу двое — восполнить обоих за такт.
        // Волна 3: очередь пополнения — сначала избыточные защитники боковых площадок (Min=0), потом
        // сверх минимума у ворот; засадник — последний резерв (иначе конверсия гасит засады за ~20 с)
        var deficit = P.Engagers - CountOf(Role.Engager);
        if (deficit > 0 && (deficit >= 2 || s.Time >= _replaceAt))
        {
            var take = deficit >= 2 ? 2 : 1;
            for (var i = 0; i < take; i++)
            {
                var m = Free(Role.Defender).Where(x => _post[x].Min == 0)
                            .OrderBy(x => EngagerCost(s, x)).FirstOrDefault()
                        ?? Free(Role.Defender).Where(x => CountAt(_post[x]) > _post[x].Min)
                            .OrderBy(x => EngagerCost(s, x)).FirstOrDefault()
                        ?? Free(Role.Ambusher).OrderBy(x => EngagerCost(s, x)).FirstOrDefault();
                if (m is null)
                    break;
                SetRole(s, m, Role.Engager);
            }
            _replaceAt = s.Time + P.EngagerReplacementDelay;
        }

        // засадник после срабатывания стал давящим; через паузу лишнего давящего снова сажают в засаду
        if (_noAmbusherUntil > 0f && s.Time >= _noAmbusherUntil && CountOf(Role.Ambusher) < P.Ambushers
            && CountOf(Role.Engager) > P.Engagers)
        {
            var m = Free(Role.Engager).OrderByDescending(x => TacticUtil.DistToTarget(s, x)).FirstOrDefault();
            if (m is not null)
                SetRole(s, m, Role.Ambusher);
        }
    }

    /// <summary>Бойцы с этой ролью, которых можно переназначить (не на обходе, не на штурме и не напарники).</summary>
    private IEnumerable<NpcAgent> Free(Role r) =>
        _role.Where(kv => kv.Value == r && !kv.Key.IsDead && kv.Key != _flanker && kv.Key != _brave
                          && kv.Key != _bravePartner).Select(kv => kv.Key);

    // ───────────── план ─────────────

    /// <summary>Фронт: направление от игрока на давящих (или на весь отряд, если давящих нет).</summary>
    private Vector3 Front(Squad s)
    {
        var target = Flat(s.TargetPos);
        var group = _role.Where(kv => kv.Value == Role.Engager && !kv.Key.IsDead).Select(kv => kv.Key).ToList();
        if (group.Count == 0)
            group = s.Fighters.ToList();
        var sum = Vector3.Zero;
        foreach (var m in group)
            sum += Flat(m.GlobalPosition) - target;
        return sum.LengthSquared() > 0.01f ? sum.Normalized() : Vector3.Forward;
    }

    protected override void Replan(Squad s)
    {
        var alive = s.Fighters.ToList();
        if (alive.Count == 0)
            return;
        TrackHits(s, alive);
        Maintain(s, alive);
        // B10: боец-секунды по ролям и секунды с правом огня (сэмпл раз в такт планирования)
        foreach (var m in alive)
            if (_role.TryGetValue(m, out var r))
            {
                Counters.FighterTime[(int)r] += Period;
                if (_shooters.Contains(m))
                    Counters.GateTime[(int)r] += Period;
            }
        var front = Front(s);
        var targetPosition = Flat(s.TargetPos);
        if ((targetPosition - _lastTargetPosition).Dot(front) < -0.15f)
            _retreatEvidenceUntil = s.Time + 4f;
        _lastTargetPosition = targetPosition;
        _unsafeFlankAreas.RemoveAll(x => x.Until <= s.Time);
        foreach (var m in _flankRecovery.Where(x => x.Key.IsDead).Select(x => x.Key).ToList())
            _flankRecovery.Remove(m);

        UpdatePressure(s, alive, front);

        // давящие перебегают по одному: пока один бежит, остальные прикрывают
        var engagers = alive.Where(m => _role.GetValueOrDefault(m) == Role.Engager && m != _flanker && m != _brave
                                        && m != _bravePartner && !s.Brave.IsOut(m)).ToList();
        var someoneMoving = engagers.Any(m => _spot.TryGetValue(m, out var p) && !TacticUtil.Arrived(m, p));
        var covering = someoneMoving || _brave is not null || s.Brave.Active;
        foreach (var m in engagers.OrderBy(m => TacticUtil.DistToTarget(s, m)))
            someoneMoving |= Engage(s, m, someoneMoving, covering);

        foreach (var m in alive)
        {
            if (m == _flanker || m == _brave || m == _bravePartner || s.Brave.IsOut(m))
                continue;
            switch (_role.GetValueOrDefault(m))
            {
                case Role.Ambusher:
                    Ambush(s, m);
                    break;
                case Role.Defender:
                    Defend(s, m);
                    break;
            }
        }

        if (_flanker is { } f)
            OrderFlanker(s, f);
        if (_brave is { } b)
        {
            var order = _assault.Next(s, b, Period, "Смельчак");
            Give(s, b, order);
            // B4: напарник идёт за смельчаком и прикрывает штурм через мягкий гейт (вблизи — самооборона в полную)
            if (_bravePartner is { } p && !p.IsDead)
            {
                var supportSpot = PartnerCover(s, b, p, order.Destination ?? b.GlobalPosition);
                Give(s, p, new Order
                {
                    Role = _partnerYield is not null ? "Прикрывающий: уступает" : "Прикрывающий: вылазка",
                    Destination = supportSpot, YieldForAlly = _partnerYield is not null,
                    Stance = _partnerYield is null && s.World.IsCoveredFrom(supportSpot, s.TargetEye)
                        ? Stance.Peek : Stance.Stand,
                    FireWhileMoving = true, PeekTime = 2.8f, PeekPause = 0.9f,
                    SupportFire = true, SupportAccuracy = P.SupportAccuracy, SupportRate = P.SupportRate,
                });
            }
        }

        UpdateShooters(s, alive);
    }


    // ───────────── позиции ─────────────

    /// <summary>
    /// Держать выбранную точку и менять её только по причине: точки нет, приказано сменить, место занято
    /// или позиция потеряна (обошли, нет выстрела). Возвращает точку и признак, что она сменилась.
    /// </summary>
    private Vector3 Keep(Squad s, NpcAgent m, PositionWeights w, float maxTravel, Func<Vector3, bool>? allow,
        bool force, Vector3 fallback, LostCheck lost, float minHold, out bool changed)
    {
        changed = false;
        var has = _spot.TryGetValue(m, out var spot);
        var arrived = has && TacticUtil.Arrived(m, spot);
        var held = s.Time - _spotAt.GetValueOrDefault(m, -99f);
        Vector3? avoid = null;
        var need = !has || force;
        if (has && !arrived && TacticUtil.Blocked(s, m))
        {
            need = true;
            avoid = spot;
        }
        else if (has && arrived && lost == LostCheck.Full && held > minHold && TacticUtil.PositionLost(s, m, out _))
        {
            need = true;
            avoid = spot;
            if ((s.CombatOf(m)?.NoShotTime ?? 0f) > 3.5f)
                allow = And(allow, p => Squad.FlatDistance(p, m.GlobalPosition) <= maxTravel
                    && s.World.CombatPeekSpot(p, s.Target, m.GetRid(), Array.Empty<Vector3>()) is not null);
        }
        if (!need)
            return spot;
        // под огнём новую точку ищут только назад или вбок
        var best = TacticalQuery.FindBest(s.World, m.GlobalPosition, s.TargetPos, s.TargetEye, w,
            Claimed(s, m, avoid), maxTravel, And(allow, NotCloser(s, m)));
        var p = best ?? (has ? spot : fallback);
        changed = !has || Squad.FlatDistance(p, spot) > 0.5f;
        if (changed && avoid is { } abandoned)
            _abandoned[m] = (abandoned, s.Time + 5f);
        _spot[m] = p;
        _spotAt[m] = s.Time;
        return p;
    }

    /// <summary>Давящий: укрытие с выстрелом в полосе перед игроком; издалека подходит перебежками.</summary>
    private bool Engage(Squad s, NpcAgent m, bool someoneMoving, bool covering)
    {
        if (_flankRecovery.TryGetValue(m, out var recovery))
        {
            if (s.Time < recovery.Until && !TacticUtil.InCloseFight(s, m))
            {
                Give(s, m, new Order
                {
                    Role = "Давящий: отходит", Destination = recovery.Spot,
                    Stance = s.World.IsCoveredFrom(recovery.Spot, s.TargetEye) ? Stance.Peek : Stance.Stand,
                    FireWhileMoving = false,
                });
                return !TacticUtil.Arrived(m, recovery.Spot);
            }
            _flankRecovery.Remove(m);
        }
        var has = _spot.TryGetValue(m, out var cur);
        var arrived = has && TacticUtil.Arrived(m, cur);
        var far = arrived && Squad.FlatDistance(cur, s.TargetPos) > P.EngageMaxRange + 1.5f;
        // перебежка вперёд под огнём — верная смерть: только когда игрок занят другим, перезаряжается или молчит
        var underFire = UnderFire(s, m);
        var advance = far && !someoneMoving && !underFire && s.Time - _spotAt.GetValueOrDefault(m) > 1.5f;
        var w = new PositionWeights
        {
            Cover = 3f, LineOfFire = 2f, Range = 1.5f, MinRange = P.EngageStopLine + 1f, MaxRange = P.EngageMaxRange,
            HardMinRange = P.EngageStopLine, Advance = 1.5f, Travel = 1f, Spacing = 2f,
            RequireCover = true, RequireShot = true, RequireOwnSide = true,
        };
        var spot = Keep(s, m, w, 14f, null, advance, m.GlobalPosition, LostCheck.Full, 2f, out _);
        // начатую перебежку вперёд под огнём прервать в ближайшее укрытие (если до цели ещё далеко)
        if (underFire && !TacticUtil.Arrived(m, spot) && Squad.FlatDistance(m.GlobalPosition, spot) > 4f
            && Squad.FlatDistance(spot, s.TargetPos) < TacticUtil.DistToTarget(s, m) - 0.5f
            && NearestCorrectCover(s, m, null, 8f) is { } stop)
            spot = SetSpot(s, m, stop);
        if (Recheck(s, m, spot, null, out var moved))
            spot = SetSpot(s, m, moved);
        var there = TacticUtil.Arrived(m, spot);
        var supporting = there && covering;
        Give(s, m, new Order
        {
            Role = !there ? "Давящий: перебежка" : supporting ? "Давящий: прикрывает" : "Давящий: огонь",
            Destination = spot, Stance = Stance.Peek, FireWhileMoving = true, KeepAway = P.EngageStopLine,
            PeekTime = supporting ? 2.8f : 1.9f, PeekPause = supporting ? 0.85f : 1.0f,
            // B1: прикрывающий стреляет без права гейта с пониженной точностью и темпом; право гейта — в полную силу.
            // Волна 1, итерация 3: возврат к приказу «прикрывает» — расширение на всех давящих на позиции (итерация 2)
            // прироста не дало: огонь с позиции лимитирован выглядыванием под подавлением, а не флагом приказа.
            SupportFire = supporting, SupportAccuracy = P.SupportAccuracy, SupportRate = P.SupportRate,
        });
        return !there;
    }

    /// <summary>Защитник: укрытие внутри области своей позиции (центр поиска — позиция, а не игрок).</summary>
    private void Defend(Squad s, NpcAgent m)
    {
        if (!_post.TryGetValue(m, out var h))
            return;
        var w = new PositionWeights
        {
            // B2 (волна 2): укрытие внутри позиции, но не дальше 18 м от игрока — дальние выстрелы (19+ м)
            // давали защитнику худшую точность; удержание области первично (allow = h.Contains)
            Cover = 3f, LineOfFire = 2f, Range = 0.5f, MinRange = 8f, MaxRange = 18f, Travel = 1.5f, Spacing = 2f,
            RequireCover = true, RequireShot = true, RequireOwnSide = true,
        };
        // Только точки укрытий внутри области и с дальней от игрока стороны препятствия (RequireOwnSide).
        var fallback = s.World.CoverPoints.Where(c => h.Contains(c.Position))
            .OrderBy(c => Squad.FlatDistance(c.Position, m.GlobalPosition))
            .Select(c => (Vector3?)c.Position).FirstOrDefault(p => OwnSide(s, p!.Value))
            ?? s.World.CoverPoints.Where(c => h.Contains(c.Position))
                .OrderBy(c => Squad.FlatDistance(c.Position, m.GlobalPosition))
                .Select(c => (Vector3?)c.Position).FirstOrDefault()
            ?? s.World.SnapToNav(h.Center);
        var spot = Keep(s, m, w, 80f, h.Contains, false, fallback, LostCheck.Full, 5f, out _);
        if (Recheck(s, m, spot, h.Contains, out var moved))
            spot = SetSpot(s, m, moved);
        var there = TacticUtil.Arrived(m, spot);
        Give(s, m, new Order
        {
            Role = there ? "Защитник: держит" : "Защитник: идёт",
            Destination = spot, Stance = Stance.Peek, FireWhileMoving = true, PeekTime = 1.7f, PeekPause = 1.4f,
        });
    }

    // ───────────── сторона укрытия и огонь игрока ─────────────

    /// <summary>Точку закрывает от игрока её собственное препятствие (боец с дальней от игрока стороны).</summary>
    private static bool OwnSide(Squad s, Vector3 p) => s.World.IsOwnSideCover(p, s.TargetPos, s.TargetEye);

    /// <summary>Все приказы «Ролей» — с флагом «под огнём прятаться, а не отбиваться на месте».</summary>
    private static void Give(Squad s, NpcAgent m, Order o) => s.Give(m, o with { HideWhenHit = true });

    private void OnPlayerFired(ActorBody _) => _playerShotAt = _sq?.Time ?? 0f;

    /// <summary>Отметить попадания по бойцам (раз за такт планирования).</summary>
    private void TrackHits(Squad s, List<NpcAgent> alive)
    {
        foreach (var m in alive)
        {
            var hp = m.Health;
            if (_hpSeen.TryGetValue(m, out var was) && hp < was - 0.5f)
                _hitAt[m] = s.Time;
            _hpSeen[m] = hp;
        }
    }

    private bool HitWithin(Squad s, NpcAgent m, float seconds) => s.Time - _hitAt.GetValueOrDefault(m, -99f) < seconds;

    /// <summary>
    /// Боец под огнём: по нему попали за последние 4 с, или игрок стрелял за последние 1,5 с, видит бойца
    /// и целится в его сторону (угол меньше 30°; без направления прицела — достаточно линии видимости).
    /// Перезаряжающийся игрок не держит под огнём никого: это окно для перебежек.
    /// </summary>
    private bool UnderFire(Squad s, NpcAgent m)
    {
        var t = s.Target;
        if (t.IsReloading)
            return false;
        if (HitWithin(s, m, 4f))
            return true;
        if (s.Time - _playerShotAt >= 1.5f || !s.World.ClearLine(t.EyePosition, m.CenterMass))
            return false;
        if (t.AimPoint is not { } aim)
            return true;
        var a = Flat(aim) - Flat(t.GlobalPosition);
        var b = Flat(m.GlobalPosition) - Flat(t.GlobalPosition);
        return a.LengthSquared() < 0.01f || b.LengthSquared() < 0.01f || Mathf.RadToDeg(a.AngleTo(b)) < 30f;
    }

    /// <summary>Под огнём позицию меняют только назад или вбок: не ближе к игроку, чем сейчас.</summary>
    private Func<Vector3, bool>? NotCloser(Squad s, NpcAgent m)
    {
        if (!UnderFire(s, m))
            return null;
        var d = TacticUtil.DistToTarget(s, m) - 0.5f;
        return p => Squad.FlatDistance(p, s.TargetPos) >= d;
    }

    private static Func<Vector3, bool>? And(Func<Vector3, bool>? a, Func<Vector3, bool>? b) =>
        a is null ? b : b is null ? a : p => a(p) && b(p);

    /// <summary>Занятые точки и точка, брошенная этим бойцом недавно (на неё не возвращаются 5 с).</summary>
    private List<Vector3> Claimed(Squad s, NpcAgent m, Vector3? avoid)
    {
        var list = TacticUtil.ClaimedPlus(s, m, avoid);
        if (_abandoned.TryGetValue(m, out var ab) && s.Time < ab.Until)
            list.Add(ab.P);
        return list;
    }

    private Vector3 SetSpot(Squad s, NpcAgent m, Vector3 p)
    {
        _spot[m] = p;
        _spotAt[m] = s.Time;
        return p;
    }

    /// <summary>
    /// Ближайшее корректное укрытие: своя сторона, не ближе к игроку, чем боец сейчас, свободное,
    /// не брошенное недавно, в пределах <paramref name="maxTravel"/> м.
    /// </summary>
    private Vector3? NearestCorrectCover(Squad s, NpcAgent m, Func<Vector3, bool>? area, float maxTravel, Vector3? avoid = null)
    {
        var claimed = Claimed(s, m, avoid);
        var minDist = TacticUtil.DistToTarget(s, m) - 0.5f;
        foreach (var c in s.World.CoverPoints.OrderBy(c => Squad.FlatDistance(c.Position, m.GlobalPosition)))
        {
            var p = c.Position;
            if (Squad.FlatDistance(p, m.GlobalPosition) > maxTravel)
                break;
            if (Squad.FlatDistance(p, s.TargetPos) < minDist || (area is not null && !area(p))
                || claimed.Any(q => Squad.FlatDistance(q, p) < 2.5f))
                continue;
            if (OwnSide(s, p))
                return p;
        }
        return null;
    }

    /// <summary>
    /// Проверка точки на месте: укрытие не защищает, пора в другое. Причины: (а) своя сторона нарушена
    /// дольше 0,6 с (игрок обошёл; боец просидел на точке не меньше 1,5 с); (б) по нему попали, пока он сидел
    /// не выглядывая. Попадания во время добровольного выглядывания не считаются потерей укрытия.
    /// Новая точка — ближайшее корректное укрытие не ближе к игроку, а если
    /// такого нет — отход к любому укрытию своей стороны в пределах 12 м подальше от игрока.
    /// Брошенная точка запрещена на 5 с.
    /// </summary>
    private bool Recheck(Squad s, NpcAgent m, Vector3 spot, Func<Vector3, bool>? area, out Vector3 next)
    {
        next = spot;
        if (!TacticUtil.Arrived(m, spot))
        {
            _arrivedAt.Remove(m);
            _badSide.Remove(m);
            return false;
        }
        if (!_arrivedAt.ContainsKey(m))
            _arrivedAt[m] = s.Time;
        var bad = OwnSide(s, spot) ? 0f : _badSide.GetValueOrDefault(m) + Period;
        _badSide[m] = bad;
        var hitNow = HitWithin(s, m, 0.01f);
        // Состояние фиксируется в момент попадания, до реакции бойца на урон.
        var hitHidden = hitNow && (s.CombatOf(m)?.LastHitWhileHidden ?? false);
        var flanked = bad > 0.6f && s.Time - _arrivedAt[m] >= 1.5f;
        // цель вплотную — укрытие не меняют: драться до конца (обошли на дистанции — перебежать можно)
        if ((!flanked && !hitHidden) || TacticUtil.InCloseFight(s, m))
            return false;
        var p = NearestCorrectCover(s, m, area, 12f, spot) ?? (area is null ? RetreatCover(s, m, 12f) : null);
        if (p is null)
            return false;
        _abandoned[m] = (spot, s.Time + 5f);
        _badSide.Remove(m);
        _arrivedAt.Remove(m);
        next = p.Value;
        return true;
    }

    /// <summary>Отход: любое укрытие своей стороны в пределах <paramref name="maxTravel"/> м дальше от игрока, чем боец.</summary>
    private Vector3? RetreatCover(Squad s, NpcAgent m, float maxTravel)
    {
        var d = TacticUtil.DistToTarget(s, m);
        var claimed = s.ClaimedExcept(m);
        foreach (var c in s.World.CoverPoints.OrderBy(c => Squad.FlatDistance(c.Position, m.GlobalPosition)))
        {
            var p = c.Position;
            if (Squad.FlatDistance(p, m.GlobalPosition) > maxTravel)
                break;
            if (Squad.FlatDistance(p, s.TargetPos) > d + 1f && !claimed.Any(q => Squad.FlatDistance(q, p) < 1.2f)
                && OwnSide(s, p))
                return p;
        }
        return null;
    }

    /// <summary>
    /// Засада «сбоку от пути». Игрок идёт к давящим, значит его путь — отрезок от игрока к их центру;
    /// B3б: точка ставится и на путь отхода игрока (назад, к его тылу). Засадник заранее и скрытно садится
    /// в укрытие с прострелом (B3в: <see cref="TacticalWorld.PeekSpot"/> обязателен) и не двигается, пока
    /// игрок не придёт. Срабатывает: игрок рядом, стреляет в засадника или рядом с ним, либо прошёл мимо.
    /// B3г: при срабатывании второй засадник (жив, с линией огня) срабатывает синхронно — залп пары.
    /// После срабатывания засадник <see cref="EncounterParams.AmbushEpisodeTime"/> с бьёт из укрытия
    /// с приоритетом права огня, оставаясь засадником, затем становится давящим; нового засадника
    /// не назначают <see cref="AmbushCooldown"/> с.
    /// </summary>
    private void Ambush(Squad s, NpcAgent m)
    {
        if (!_amb.TryGetValue(m, out var a))
            _amb[m] = a = new AmbushState();

        if (a.Sprung)
        {
            if (s.Time - a.SprungAt > P.AmbushEpisodeTime)
            {
                if (a.Fired)
                    Counters.AmbushFired++; // B3: эпизод завершён, засадник стрелял
                _noAmbusherUntil = s.Time + AmbushCooldown;
                SetRole(s, m, Role.Engager);
                Engage(s, m, true, true);
                return;
            }
            if (a.Spot is { } held && Recheck(s, m, held, null, out var moved))
                a.Spot = moved;
            GiveSprung(s, m, a);
            return;
        }

        // точку выбирают один раз; кандидатов нет — боец давит и пробует снова раз в 2 с
        if (a.Spot is null)
        {
            if (s.Time >= a.RetryAt)
            {
                a.Spot = ChooseAmbush(s, m, a, false, null) ?? ChooseAmbush(s, m, a, true, null);
                if (a.Spot is null)
                {
                    a.RetryAt = s.Time + 2f;
                    Counters.AmbushNoPoint++; // B3в: подходящей точки нет — явный давящий, не статуя
                }
                else
                {
                    Forget(m);
                    a.RetreatTime = 0f;
                }
            }
            if (a.Spot is null)
            {
                Engage(s, m, true, true);
                return;
            }
        }
        var spot = a.Spot.Value;
        var there = TacticUtil.Arrived(m, spot);
        var distance = Squad.FlatDistance(spot, s.TargetPos);
        a.InactiveTime = distance < a.LastDistance - 0.4f ? 0f : a.InactiveTime + Period;
        if (distance < a.LastDistance - 0.4f || distance > a.LastDistance + 0.8f)
            a.LastDistance = distance;

        // Раскрытие только попаданием игрока или его реальным близким выстрелом.
        // Видимость корпуса и направление взгляда сами по себе не раскрывают засаду.
        var combat = s.CombatOf(m);
        var hit = combat is not null && combat.LastTargetHitAt >= a.ChosenAt;
        var shotAt = combat is not null && combat.LastTargetShotAt >= a.ChosenAt;
        var progress = (Flat(s.TargetPos) - a.Origin).Dot(a.Dir);
        string? why = null;
        if (hit)
            why = "попали";
        else if (shotAt)
            why = "обстрел";
        else if (TacticUtil.DistToTarget(s, m) < P.AmbushTriggerDistance)
            why = "игрок рядом";
        else if (progress > (Flat(spot) - a.Origin).Dot(a.Dir))
            why = "игрок прошёл мимо";
        if (why is not null)
        {
            a.Sprung = true;
            a.SprungAt = s.Time;
            a.Reason = why;
            if (!there)
                a.Spot = NearestCorrectCover(s, m, null, 8f) ?? m.GlobalPosition; // раскрыт в пути: бьёт из ближайшего укрытия
            AmbushesSprung++;
            if (why == "попали") Counters.AmbushHit++;
            else if (why == "обстрел") Counters.AmbushShotAt++;
            else if (why == "игрок рядом") Counters.AmbushNear++;
            else Counters.AmbushPassed++;
            GiveSprung(s, m, a);
            // B3г: синхронный залп — второй засадник (жив, не сработал, имеет линию огня) бьёт вместе с первым
            foreach (var (x, st) in _amb)
            {
                if (x == m || x.IsDead || st.Sprung || _role.GetValueOrDefault(x) != Role.Ambusher || !s.CanHit(x))
                    continue;
                st.Sprung = true;
                st.SprungAt = s.Time;
                st.Reason = "залп напарника";
                if (!TacticUtil.Arrived(x, st.Spot ?? x.GlobalPosition))
                    st.Spot = NearestCorrectCover(s, x, null, 8f) ?? x.GlobalPosition;
                AmbushesSprung++;
                Counters.AmbushVolley++;
                GiveSprung(s, x, st);
            }
            return;
        }

        // удержание: точку не пересчитывают; сменить, только если игрок 6 с отступает (точка дальше 20 м)
        // или до точки не дойти
        a.RetreatTime = progress < -1f && Squad.FlatDistance(spot, s.TargetPos) > 20f ? a.RetreatTime + Period : 0f;
        var blocked = !there && TacticUtil.Blocked(s, m);
        var stale = distance > 18f || a.InactiveTime > 9f;
        if (a.RetreatTime > 6f || blocked || stale)
        {
            Vector3? avoid = blocked || stale ? spot : null;
            if (avoid is not null)
            {
                a.RejectedSpot = avoid;
                a.RejectedUntil = s.Time + 10f;
            }
            var maxDistance = stale ? Mathf.Min(17f, distance - 2f) : 17f;
            var next = ChooseAmbush(s, m, a, false, avoid, maxDistance)
                ?? ChooseAmbush(s, m, a, true, avoid, maxDistance);
            a.RetreatTime = 0f;
            a.InactiveTime = 0f;
            a.LastDistance = float.MaxValue;
            if (next is { } nx)
                spot = (a.Spot = nx).Value;
            else if (blocked || stale)
            {
                a.Spot = null;
                a.RetryAt = s.Time + (stale ? 5f : 2f);
                Counters.AmbushNoPoint++; // B3в: переставить некуда — боец давит явно
                Engage(s, m, true, true);
                return;
            }
            there = TacticUtil.Arrived(m, spot);
        }
        // Видимую, но ещё не раскрытую засаду не переставляем только из-за линии взгляда игрока.
        Give(s, m, new Order
        {
            Role = there ? "Засада: ждёт" : "Засада: идёт", Destination = spot,
            Stance = Stance.Crouch, FireAllowed = false, SilentAmbush = true, KeepAway = 12f,
        });
    }

    private void GiveSprung(Squad s, NpcAgent m, AmbushState a) =>
        Give(s, m, new Order
        {
            Role = "Засада: огонь", Destination = a.Spot ?? m.GlobalPosition,
            Stance = Stance.Peek, FireWhileMoving = true, PeekTime = 2.6f, PeekPause = 0.75f,
        });

    private bool IsSprungAmbusher(NpcAgent m) =>
        _role.GetValueOrDefault(m) == Role.Ambusher && _amb.TryGetValue(m, out var a) && a.Sprung;

    /// <summary>Путь игрока: от него к центру давящих (если давящих нет — к остальному отряду).</summary>
    private bool PathLine(Squad s, out Vector3 origin, out Vector3 dir, out float length)
    {
        origin = Flat(s.TargetPos);
        dir = Vector3.Zero;
        length = 0f;
        var group = _role.Where(kv => kv.Value == Role.Engager && !kv.Key.IsDead).Select(kv => kv.Key).ToList();
        if (group.Count == 0)
            group = s.Fighters.Where(x => _role.GetValueOrDefault(x) != Role.Ambusher).ToList();
        if (group.Count == 0)
            return false;
        var e = Vector3.Zero;
        foreach (var x in group)
            e += Flat(x.GlobalPosition);
        e /= group.Count;
        var v = e - origin;
        length = v.Length();
        if (length < 6f)
            return false;
        dir = v / length;
        return true;
    }

    /// <summary>
    /// Точка засады из точек укрытий: проекция на путь игрока в доле 0,3–0,7 от игрока, сбоку 4–8 м,
    /// от дистанции срабатывания + 1 м до 17 м, укрыта от игрока, с линией огня из точки (B3в: обязателен
    /// <see cref="TacticalWorld.PeekSpot"/> — молчаливых статуй не ставим), маршрут бойца к ней скрыт хотя
    /// бы на 60%. <paramref name="relaxed"/>: доля 0,2–0,8, сбоку 3–10 м, маршрут скрыт на 40%.
    /// Два засадника садятся по разные стороны пути, одиночный — туда, где лучшая точка.
    /// Точку ищут к давящим; если игрок действительно отступает, допустима одна тыловая засада.
    /// </summary>
    private Vector3? ChooseAmbush(Squad s, NpcAgent m, AmbushState a, bool relaxed, Vector3? avoid,
        float maxDistance = 17f)
    {
        if (!PathLine(s, out var origin, out var dir, out var len))
            return null;
        float tMin = relaxed ? 0.2f : 0.3f, tMax = relaxed ? 0.8f : 0.7f;
        float latMin = relaxed ? 3f : 4f, latMax = relaxed ? 10f : 8f, hideMin = relaxed ? 0.4f : 0.6f;
        float? side = null;
        var retreatTaken = false;
        foreach (var (x, st) in _amb)
            if (x != m && !x.IsDead && _role.GetValueOrDefault(x) == Role.Ambusher && st.Spot is not null && !st.Sprung)
            {
                side = -st.Side;
                retreatTaken |= st.Retreat;
            }
        var claimed = TacticUtil.ClaimedPlus(s, m, avoid);
        if (a.RejectedSpot is { } rejected && s.Time < a.RejectedUntil)
            claimed.Add(rejected);
        // линии: вперёд — к давящим (бонус предпочтения), назад — путь отхода игрока (не больше одной)
        var lines = retreatTaken || s.Time >= _retreatEvidenceUntil
            ? new[] { (Dir: dir, Bonus: 0.4f, Retreat: false) }
            : new[] { (Dir: dir, Bonus: 0.4f, Retreat: false), (Dir: -dir, Bonus: 0f, Retreat: true) };
        var cands = new List<(Vector3 P, float Lat, float S, Vector3 D, bool Retreat)>();
        foreach (var c in s.World.CoverPoints)
        {
            var rel = Flat(c.Position) - origin;
            if (rel.Length() < P.AmbushTriggerDistance + 1f || rel.Length() > maxDistance)
                continue;
            if (claimed.Any(q => Squad.FlatDistance(q, c.Position) < 2.5f))
                continue;
            foreach (var (d, bonus, retreat) in lines)
            {
                var perp = d.Cross(Vector3.Up);
                var t = rel.Dot(d) / len;
                var lat = rel.Dot(perp);
                if (t < tMin || t > tMax || Mathf.Abs(lat) < latMin || Mathf.Abs(lat) > latMax)
                    continue;
                if (side is { } sd && Mathf.Sign(lat) != sd)
                    continue;
                var travel = Squad.FlatDistance(c.Position, m.GlobalPosition);
                var score = -Mathf.Abs(t - 0.4f) * 4f - Mathf.Abs(Mathf.Abs(lat) - 5f) * 0.3f
                    - travel / 15f - (rel.Length() - P.AmbushTriggerDistance) * 0.25f + bonus;
                cands.Add((c.Position, lat, score, d, retreat));
            }
        }
        var map = m.GetWorld3D().NavigationMap;
        var checks = 0;
        foreach (var (p, lat, _, d, retreat) in cands.OrderByDescending(x => x.S))
        {
            if (!s.World.IsCoveredFrom(p, s.TargetEye) || !OwnSide(s, p))
                continue;
            if (s.World.CombatPeekSpot(p, s.Target, m.GetRid(), Array.Empty<Vector3>()) is null)
                continue; // B3в: из точки нет выстрела — не ставим
            if (++checks > 15)
                break;
            if (HiddenPathShare(s, map, m.GlobalPosition, p) < hideMin)
                continue;
            a.Origin = origin;
            a.Dir = d;
            a.ChosenAt = s.Time;
            a.Side = Mathf.Sign(lat);
            a.Retreat = retreat;
            if (retreat)
                Counters.AmbushRetreat++;
            return p;
        }
        return null;
    }

    /// <summary>Доля точек маршрута по навмешу, скрытых от игрока (за препятствием или дальше 18 м).</summary>
    private static float HiddenPathShare(Squad s, Rid map, Vector3 from, Vector3 to)
    {
        var path = NavigationServer3D.MapGetPath(map, from, to, true);
        if (path.Length < 2)
            return 0f;
        var total = 0f;
        for (var i = 1; i < path.Length; i++)
            total += path[i - 1].DistanceTo(path[i]);
        if (total < 0.5f)
            return 1f;
        const int n = 7;
        var hidden = 0;
        for (var k = 1; k <= n; k++)
        {
            var want = total * k / n;
            var p = path[^1];
            for (var i = 1; i < path.Length; i++)
            {
                var seg = path[i - 1].DistanceTo(path[i]);
                if (want <= seg)
                {
                    p = path[i - 1].Lerp(path[i], seg > 0.001f ? want / seg : 0f);
                    break;
                }
                want -= seg;
            }
            p.Y = 0f;
            if (Squad.FlatDistance(p, s.TargetPos) > 18f || s.World.IsCoveredFrom(p, s.TargetEye))
                hidden++;
        }
        return hidden / (float)n;
    }

    // ───────────── давление: игрок сидит на месте ─────────────

    private void UpdatePressure(Squad s, List<NpcAgent> alive, Vector3 front)
    {
        // B4: вылазка парой; отбой — цель мертва/ушла далеко; раненый смельчак (HP<30%) отходит,
        // и если напарник цел — принимает штурм на себя (вылазка продолжается, давление не прерывается)
        if (_brave is { } b)
        {
            var progressed = Squad.FlatDistance(b.GlobalPosition, _lastSortiePosition) >= 1f;
            if (progressed)
                _lastSortiePosition = b.GlobalPosition;
            _sortieStallTime = !progressed && s.Time - _sortieLastShotAt > 1.5f
                ? _sortieStallTime + Period : 0f;
            if (s.Target.IsDead || TacticUtil.DistToTarget(s, b) > _braveAbortFar
                || Squad.FlatDistance(_sortieTargetAt, s.TargetPos) > 7f)
                EndSortie(s);
            else if (_sortieStallTime > 5f)
            {
                _sortieBlockedUntil[b] = s.Time + 10f;
                if (_bravePartner is { } stuckPartner)
                    _sortieBlockedUntil[stuckPartner] = s.Time + 6f;
                EndSortie(s);
                _preferFlank = true;
            }
            else if (b.Health < b.MaxHealth * P.SortieAbortHealth)
            {
                if (_bravePartner is { } p && p.Health > p.MaxHealth * 0.5f
                    && AssaultRun.CanStartShortAttack(s, p))
                {
                    _assault.Forget(b);
                    Forget(b);
                    _brave = p;
                    _bravePartner = null;
                    _partnerCover = null;
                    _partnerYield = null;
                    _lastSortiePosition = p.GlobalPosition;
                    _sortieStallTime = 0f;
                    _sortieLastShotAt = s.Time;
                    _braveAbortFar = BraveLayer.AbortFrom(TacticUtil.DistToTarget(s, p));
                    _assault.Forget(p);
                    Forget(p);
                }
                else
                    EndSortie(s);
            }
        }
        if (_bravePartner is { } p2 && p2.Health < p2.MaxHealth * P.SortieAbortHealth)
            _bravePartner = null; // раненый напарник отходит, смельчак продолжает
        // фланговый: вышел на место — бьёт оттуда ограниченное время; не дошёл за 20 с — отбой
        if (_flanker is { } f)
        {
            if (_flankArrivedAt < 0f && (UnderFire(s, f)
                || (s.CombatOf(f)?.RecentlyHit ?? false)
                || ((s.CombatOf(f)?.Suppressed ?? false) && s.World.ClearLine(s.TargetEye, f.CenterMass))))
            {
                AbortExposedFlank(s, f);
                return;
            }
            while (_flankWaypoint < _flankPath.Length - 1
                && TacticUtil.Arrived(f, _flankPath[_flankWaypoint], 0.6f))
                _flankWaypoint++;
            if (_flankArrivedAt < 0f && TacticUtil.Arrived(f, _flankDest))
                _flankArrivedAt = s.Time;
            if (_flankArrivedAt >= 0f && _flankReadyAt < 0f && HasFireOpportunity(s, f))
                _flankReadyAt = s.Time;
            if (_flankArrivedAt >= 0f && _flankFirstShotAt < 0f && !_flankRepositioned
                && (s.CombatOf(f)?.NoShotTime ?? 0f) > 2.5f)
            {
                _flankRepositioned = true;
                var previous = _flankDest;
                var claimed = Claimed(s, f, previous);
                var alternative = TacticalQuery.FindBest(s.World, f.GlobalPosition, s.TargetPos, s.TargetEye,
                    new PositionWeights { Cover = 3f, LineOfFire = 3f, Range = 1f, MinRange = 6f, MaxRange = 12f,
                        Travel = 2f, Spacing = 2f, RequireCover = true, RequireShot = true, RequireOwnSide = true },
                    claimed, 7f, p => s.World.PeekSpot(p, s.TargetPos) is not null
                        && s.World.IsOwnSideCover(p, s.TargetPos, s.TargetEye));
                if (alternative is { } point)
                {
                    _flankDest = point;
                    _flankReadyAt = -1f;
                }
            }
            var range = Squad.FlatDistance(_flankDest, s.TargetPos);
            // B4: игрок ушёл от точки, пока фланговый в пути — один раз перенацелить обход
            var shifted = _flankArrivedAt < 0f && Squad.FlatDistance(_flankTargetAt, s.TargetPos) > 3f;
            var routeUnsafe = false;
            if (shifted)
            {
                var remaining = new[] { f.GlobalPosition }.Concat(_flankPath.Skip(_flankWaypoint)).ToArray();
                routeUnsafe = remaining.Length > 1 && FlankRating(s, remaining) < 0f;
            }
            if (_flankArrivedAt < 0f && (range > 17f || routeUnsafe) && !_flankRetargeted)
            {
                _flankRetargeted = true;
                if (FlankDest(s, f, front) is { } nd)
                {
                    _flankDest = nd;
                    range = Squad.FlatDistance(_flankDest, s.TargetPos);
                    routeUnsafe = false;
                }
            }
            if (_flankArrivedAt < 0f && routeUnsafe)
            {
                AbortExposedFlank(s, f, rememberDanger: false);
                return;
            }
            var done = _flankArrivedAt >= 0f
                ? s.Time - _flankArrivedAt > 10f || range > 17f || range < 4f
                  || (TacticUtil.Arrived(f, _flankDest) && s.Time - _flankArrivedAt > 2f
                      && TacticUtil.PositionLost(s, f, out _) && (_flankFired || _flankRepositioned))
                : s.Time - _flankStartedAt > 20f || TacticUtil.Blocked(s, f) || range < 4f
                  || (range > 17f && _flankRetargeted);
            if (done || f.Health < f.MaxHealth * 0.3f)
                EndFlank(s, rest: true);
        }

        // После ухода из-под огня можно продолжить обход по другому маршруту.
        // Опасный участок остаётся запрещённым для всего отряда.
        foreach (var (recovering, recovery) in _flankRecovery.ToList())
        {
            if (s.Time < recovery.Until)
                continue;
            _flankRecovery.Remove(recovering);
            if (_flanker is not null || !alive.Contains(recovering) || recovering == _brave
                || recovering == _bravePartner || s.Brave.IsOut(recovering)
                || _role.GetValueOrDefault(recovering) != Role.Engager
                || recovering.Health <= recovering.MaxHealth * 0.4f || UnderFire(s, recovering)
                || !TacticUtil.Arrived(recovering, recovery.Spot)
                || !alive.Any(x => x != recovering && _role.GetValueOrDefault(x) == Role.Engager
                    && x != _brave && x != _bravePartner))
                continue;
            if (FlankDest(s, recovering, front) is { } newDest)
            {
                StartFlank(s, recovering, newDest);
                _campTime = 0f;
            }
        }

        // таймер «игрок сидит на месте»: сбрасывается, когда игрок сместился или пропал из виду
        var tp = Flat(s.TargetPos);
        if (s.TimeSinceSeen > 2f || Squad.FlatDistance(tp, _campAnchor) > P.CampResetDistance)
        {
            _campAnchor = tp;
            _campTime = 0f;
        }
        else
            _campTime += Period;
        // B7: второй триггер — бойцы с приказом «огонь» стоят и не могут достать (суммарный NoShotTime);
        // засадники в ожидании и фланговые в пути не считаются: им нельзя стрелять по приказу, а не «не достают»
        var campReady = _campTime >= P.CampTime;
        var noShotSum = alive.Where(m => s.OrderFor(m).FireAllowed).Sum(m => s.CombatOf(m)?.NoShotTime ?? 0f);
        var byNoShot = noShotSum > P.PressureNoShotSum;
        // Пока фронт держит игрока, можно искать обход и без долгого кемпинга.
        // Не повторять дорогостоящий поиск на каждом такте.
        if (!campReady && !byNoShot && _flanker is null && s.Time >= _pressureRestUntil
            && s.Time >= _nextFlankOpportunity && alive.Any(m => _role.GetValueOrDefault(m) == Role.Engager
                && m != _brave && m != _bravePartner && HasFireOpportunity(s, m)))
        {
            _nextFlankOpportunity = s.Time + 4f;
            if (TryFlank(s, alive, front))
            {
                _campTime = 0f;
                _preferFlank = false;
                return;
            }
        }
        if ((!campReady && !byNoShot) || s.Time < _pressureRestUntil)
            return;

        var launched = false;
        var wasFlank = false;
        if (_preferFlank && _flanker is null)
            launched = wasFlank = TryFlank(s, alive, front);
        if (!launched && _brave is null && !s.Brave.Active)
            launched = TrySortie(s, alive);
        if (!launched && !_preferFlank && _flanker is null)
            launched = wasFlank = TryFlank(s, alive, front);
        if (launched)
        {
            _preferFlank = !wasFlank; // в следующий раз — другое средство
            _campTime = 0f;
            if (byNoShot && !campReady)
                Counters.PressureByNoShot++;
        }
        else
        {
            _campTime = P.CampTime * 0.5f; // некого послать — повторить через полсрока
            _pressureRestUntil = Mathf.Max(_pressureRestUntil, s.Time + 2f);
        }
    }

    /// <summary>Отправить в обход одного бойца: того, кто сидит без дела, и только по скрытому маршруту.</summary>
    private bool TryFlank(Squad s, List<NpcAgent> alive, Vector3 front)
    {
        // засадник сидит на своей точке и в обход не идёт; боец под огнём в обход не выходит
        var candidates = alive.Where(m => _role.GetValueOrDefault(m) is not (Role.Defender or Role.Ambusher)
                                          && m != _brave && m != _bravePartner && !s.Brave.IsOut(m) && !UnderFire(s, m)
                                          && !_flankRecovery.ContainsKey(m)
                                          && !(s.CombatOf(m)?.RecentlyHit ?? false)
                                          && (!(s.CombatOf(m)?.Suppressed ?? false)
                                              || !s.World.ClearLine(s.TargetEye, m.CenterMass))
                                          && m.Health > m.MaxHealth * 0.4f).ToList();
        _flankSearchStatus = "нет свободного давящего";
        foreach (var m in candidates.OrderByDescending(m => Boredom(s, m)))
        {
            // обход имеет смысл, только если кто-то другой продолжает давить на игрока с фронта
            if (!alive.Any(x => x != m && _role.GetValueOrDefault(x) == Role.Engager && x != _brave && x != _bravePartner))
                continue;
            _flankSearchStatus = "нет безопасного маршрута";
            if (FlankDest(s, m, front) is not { } p)
                continue;
            StartFlank(s, m, p);
            return true;
        }
        return false;
    }

    private void StartFlank(Squad s, NpcAgent m, Vector3 dest)
    {
        _flanker = m;
        _flankSearchStatus = "обход начат";
        _flankDest = dest;
        _flankStartedAt = s.Time;
        _nextFlankOpportunity = s.Time + 8f;
        _flankArrivedAt = -1f;
        _flankFired = false;
        _flankRetargeted = false;
        _flankReadyAt = -1f;
        _flankFirstShotAt = -1f;
        _flankRepositioned = false;
        _shooters.Remove(m);
        _hitReleaseAt.Remove(m);
        Forget(m);
        FlanksStarted++;
    }

    /// <summary>
    /// Точка обхода: сбоку от боевого вектора (≥65°), с защитой и предпочтением скрытого маршрута.
    /// Используется и при старте обхода, и при перенацелке (B4), если игрок ушёл от точки.
    /// </summary>
    private Vector3? FlankDest(Squad s, NpcAgent m, Vector3 front)
    {
        var target = Flat(s.TargetPos);
        var from = m.GlobalPosition;
        var claimed = Claimed(s, m, null);
        var weights = new PositionWeights
        {
            Cover = 2f, LineOfFire = 1f, Range = 1f, MinRange = 7f, MaxRange = 12f,
            HardMinRange = 6f, Travel = 1f, Spacing = 1f,
        };
        var candidates = s.World.CoverPoints
            .Select(c => c.Position)
            .Where(p => Squad.FlatDistance(p, target) is >= 6f and <= 16.5f
                && Mathf.RadToDeg(front.AngleTo((Flat(p) - target).Normalized())) >= 65f)
            .Select(p => (Point: p, Score: TacticalQuery.Score(s.World, p, from, target, s.TargetEye, weights, claimed, 60f)))
            .Where(x => x.Score > float.MinValue)
            .GroupBy(x => front.SignedAngleTo((Flat(x.Point) - target).Normalized(), Vector3.Up) >= 0f)
            .SelectMany(side => side.OrderByDescending(x => x.Score).Take(12));
        Vector3? best = null;
        Vector3[]? bestPath = null;
        var bestScore = float.MinValue;
        foreach (var (point, score) in candidates)
        {
            // Игрок может быть за собственным укрытием. Отсутствие выстрела прямо сейчас
            // не отменяет смысл захода сбоку; пригодность огневой позиции оценим по прибытии.
            if (!s.World.IsCoveredFrom(point, s.TargetEye))
                continue;
            var shotBonus = s.World.CombatPeekSpot(point, s.Target, m.GetRid(), Array.Empty<Vector3>()) is not null ? 2f
                : s.World.PeekSpot(point, s.TargetPos) is not null ? 0.75f : 0f;
            var coverBonus = s.World.IsOwnSideCover(point, target, s.TargetEye) ? 0.75f : 0f;
            foreach (var path in FlankPaths(s, m, point))
            {
                var rating = FlankRating(s, path);
                var total = score + rating + shotBonus + coverBonus;
                if (rating < 0f || total <= bestScore)
                    continue;
                bestScore = total;
                best = point;
                bestPath = path;
            }
        }
        if (bestPath is not null)
        {
            _flankPath = bestPath;
            _flankWaypoint = 1;
            _flankTargetAt = Flat(s.TargetPos);
        }
        return best;
    }

    /// <summary>Насколько боец «без дела»: давно нет выстрела, сидит в засаде, не стреляет.</summary>
    private float Boredom(Squad s, NpcAgent m) =>
        (s.CombatOf(m)?.NoShotTime ?? 0f)
        + (_role.GetValueOrDefault(m) == Role.Ambusher ? 3f : 0f)
        + (_shooters.Contains(m) ? 0f : 2f);

    /// <summary>
    /// Варианты реального пути по навигационной сетке: прямой и через промежуточную точку по сторонам игрока.
    /// </summary>
    private IEnumerable<Vector3[]> FlankPaths(Squad s, NpcAgent m, Vector3 dest)
    {
        var map = m.GetWorld3D().NavigationMap;
        var from = m.GlobalPosition;
        var target = Flat(s.TargetPos);
        var direct = NavigationServer3D.MapGetPath(map, from, dest, true);
        if (direct.Length >= 2 && Squad.FlatDistance(direct[^1], dest) < 0.6f)
            yield return direct;
        var a = (Flat(from) - target).Normalized();
        var b = (Flat(dest) - target).Normalized();
        var bisector = (a + b).Normalized();
        if (bisector.LengthSquared() < 0.01f)
            bisector = a.Cross(Vector3.Up);
        var shortest = Squad.FlatDistance(from, dest);
        var coveredWaypoints = s.World.CoverPoints.Select(c => c.Position)
            .Where(p => Squad.FlatDistance(p, from) > 3f && Squad.FlatDistance(p, dest) > 3f
                && Squad.FlatDistance(p, target) >= 8f)
            .Select(p => (Point: p, Distance: Squad.FlatDistance(p, from) + Squad.FlatDistance(p, dest)))
            .Where(x => x.Distance < shortest + 15f)
            .OrderBy(x => x.Distance).Take(12)
            .Where(x => s.World.IsCoveredFrom(x.Point, s.TargetEye))
            .Take(3).Select(x => x.Point);
        var waypoints = new[] { target + bisector * (FlankKeepAway + 3f),
            target - bisector * (FlankKeepAway + 3f) }.Concat(coveredWaypoints);
        foreach (var waypoint in waypoints)
        {
            var via = waypoint;
            if (!s.World.IsOnNavmesh(via, 1.2f))
                continue;
            via = s.World.SnapToNav(via);
            var first = NavigationServer3D.MapGetPath(map, from, via, true);
            var second = NavigationServer3D.MapGetPath(map, via, dest, true);
            if (first.Length < 2 || second.Length < 2 || Squad.FlatDistance(first[^1], via) > 0.6f
                || Squad.FlatDistance(second[^1], dest) > 0.6f)
                continue;
            yield return first.Concat(second.Skip(1)).ToArray();
        }
    }

    // Проверяем фактические отрезки навигационного пути, в том числе длинные открытые пролёты.
    private float FlankRating(Squad s, Vector3[] path)
    {
        float length = 0f, hidden = 0f, openRun = 0f, worstOpen = 0f;
        var minRange = Mathf.Min(8.5f, Mathf.Min(Squad.FlatDistance(path[0], s.TargetPos),
            Squad.FlatDistance(path[^1], s.TargetPos))) - 0.4f;
        for (var i = 1; i < path.Length; i++)
        {
            var segment = Squad.FlatDistance(path[i - 1], path[i]);
            var samples = Mathf.Max(1, Mathf.CeilToInt(segment / 1.5f));
            var step = segment / samples;
            for (var k = 0; k < samples; k++)
            {
                var p = path[i - 1].Lerp(path[i], (k + 0.5f) / samples);
                if (Squad.FlatDistance(p, s.TargetPos) < minRange
                    || _unsafeFlankAreas.Any(x => Squad.FlatDistance(p, x.Point) < 4f))
                    return -1f;
                length += step;
                if (!s.World.ClearLine(s.TargetEye, p + Vector3.Up * 1.4f)
                    && !s.World.ClearLine(s.TargetEye, p + Vector3.Up * 0.8f))
                {
                    hidden += step;
                    openRun = 0f;
                }
                else
                {
                    openRun += step;
                    worstOpen = Mathf.Max(worstOpen, openRun);
                }
            }
        }
        // На небольшом открытом участке возможна короткая перебежка между укрытиями.
        // Длинный полностью открытый переход или шаг в недавно прострелянный сектор всё ещё запрещён.
        if (length < 0.5f || length > 65f || worstOpen > 12f || (length > 12f && hidden / length < 0.2f))
            return -1f;
        var hiddenShare = hidden / length;
        return 4f * hiddenShare + 2f * (1f - worstOpen / 12f) + 1f / (1f + length / 15f)
            - Mathf.Max(0f, P.MinFlankPathRating - hiddenShare) * 2f;
    }

    private void AbortExposedFlank(Squad s, NpcAgent f, bool rememberDanger = true)
    {
        if (rememberDanger)
            _unsafeFlankAreas.Add((f.GlobalPosition, s.Time + 10f));
        var cover = NearestCorrectCover(s, f, null, 12f) ?? RetreatCover(s, f, 12f) ?? f.GlobalPosition;
        EndFlank(s, rest: true);
        _flankSearchStatus = rememberDanger ? "обход сорван огнём" : "маршрут устарел";
        _flankRecovery[f] = (cover, s.Time + 5f);
        SetSpot(s, f, cover);
    }

    private const float FlankKeepAway = 10f;

    private void OrderFlanker(Squad s, NpcAgent f)
    {
        if (_flankArrivedAt >= 0f && Recheck(s, f, _flankDest, null, out var moved))
            _flankDest = moved;
        if (_flankArrivedAt < 0f)
            Give(s, f, new Order
            {
                // волна 4 итерация 2 (огонь в пути) отклонена: «дошёл» 67→50%, C5 1,11→1,06 —
                // огонь в пути раскрывает флангового, точка обхода устаревает; канон — молчаливый обход
                Role = "Фланговый: обход",
                Destination = _flankWaypoint < _flankPath.Length ? _flankPath[_flankWaypoint] : _flankDest,
                FireAllowed = false, Stance = Stance.Crouch,
            });
        else
            Give(s, f, new Order
            {
                Role = "Фланговый: огонь", Destination = _flankDest, FireWhileMoving = true,
                Stance = Stance.Peek, PeekTime = 2.4f, PeekPause = 0.9f,
                // волна 3, итерация 2: прибывший фланговый бьёт и без права гейта (залп засадников
                // занимает очередь) — приоритет гейта сохраняет полную силу, мягкий гейт — половину
                SupportFire = true, SupportAccuracy = P.SupportAccuracy, SupportRate = P.SupportRate,
            });
    }

    private void EndFlank(Squad s, bool rest)
    {
        if (_flanker is { } f)
        {
            // B10: исход эпизода; гибель уже отмечена в NoteDeath, здесь — причины отбоя для живых
            if (_flankFired)
                Counters.FlankFired++;
            if (_flankArrivedAt >= 0f)
            {
                Counters.FlankArrived++;
                if (!f.IsDead)
                {
                    var range = Squad.FlatDistance(_flankDest, s.TargetPos);
                    if (s.Time - _flankArrivedAt > 10f)
                        Counters.FlankEndTime++;
                    else if (range > 17f || range < 4f)
                        Counters.FlankEndRange++;
                    else if (f.Health < f.MaxHealth * 0.3f)
                        Counters.FlankEndWounded++;
                    else
                        Counters.FlankEndLost++; // позиция потеряна или сменился состав
                }
            }
            else if (!f.IsDead)
            {
                if (s.Time - _flankStartedAt > 20f)
                    Counters.FlankAbortTimeout++;
                else if (TacticUtil.Blocked(s, f))
                    Counters.FlankAbortBlocked++;
                else if (Squad.FlatDistance(_flankDest, s.TargetPos) < 4f)
                    Counters.FlankAbortNear++;
                else if (Squad.FlatDistance(_flankDest, s.TargetPos) > 17f)
                    Counters.FlankAbortLeft++; // B4: игрок ушёл от точки, перенацелка не помогла
                else if (f.Health < f.MaxHealth * 0.3f)
                    Counters.FlankAbortWounded++;
                else
                    Counters.FlankAbortOther++;
            }
            Forget(f);
            if (!f.IsDead && _flankArrivedAt >= 0f && TacticUtil.Arrived(f, _flankDest)
                && OwnSide(s, _flankDest) && HasFireOpportunity(s, f))
                SetSpot(s, f, _flankDest);
        }
        _flanker = null;
        _flankSearchStatus = "обход завершён";
        _flankArrivedAt = -1f;
        _flankRetargeted = false;
        _flankPath = Array.Empty<Vector3>();
        _flankWaypoint = 0;
        _flankReadyAt = -1f;
        _flankFirstShotAt = -1f;
        if (rest)
            _pressureRestUntil = Mathf.Max(_pressureRestUntil, s.Time + P.EngagerReplacementDelay * 0.5f);
    }

    /// <summary>
    /// Отправить на штурм смелого бойца (личная черта «смелость» из слоя «Смельчак») с напарником (B4):
    /// напарник прикрывает штурм через мягкий гейт; отбой при ранении смельчака — в UpdatePressure.
    /// </summary>
    private bool TrySortie(Squad s, List<NpcAgent> alive)
    {
        var c = alive.Where(m => _role.GetValueOrDefault(m) == Role.Engager && m != _flanker
                                 && !s.Brave.IsOut(m) && !_flankRecovery.ContainsKey(m))
            .OrderBy(m => TacticUtil.DistToTarget(s, m)).Take(3)
            .Where(m => TacticUtil.DistToTarget(s, m) <= AssaultRun.ShortStartRange
                && !UnderFire(s, m) && s.Time >= _sortieBlockedUntil.GetValueOrDefault(m)
                && s.Brave.Bravery(m) >= BraveLayer.BraveFrom && m.Health >= m.MaxHealth * 0.5f)
            .OrderBy(m => TacticUtil.DistToTarget(s, m) - 3f * s.Brave.Bravery(m)
                - (s.CanHit(m) || (s.CombatOf(m)?.HasPeekOpportunity ?? false) ? 2f : 0f))
            .FirstOrDefault(m => AssaultRun.CanStartShortAttack(s, m));
        if (c is null)
            return false;
        _brave = c;
        _sortieFired = false;
        _lastSortiePosition = c.GlobalPosition;
        _sortieStallTime = 0f;
        _sortieLastShotAt = s.Time;
        _sortieTargetAt = s.TargetPos;
        // B4: напарник — ближний к смельчаку давящий, не под огнём; нет кандидата — вылазка одиночная
        _bravePartner = alive.Where(m => m != c && m != _flanker && _role.GetValueOrDefault(m) == Role.Engager
                                         && !_flankRecovery.ContainsKey(m) && !s.Brave.IsOut(m) && !UnderFire(s, m)
                                         && s.Time >= _sortieBlockedUntil.GetValueOrDefault(m)
                                         && Squad.FlatDistance(m.GlobalPosition, c.GlobalPosition) <= 7f
                                         && TacticUtil.DistToTarget(s, m) <= BraveLayer.AbortDistance
                                         && m.Health > m.MaxHealth * 0.5f)
            .OrderBy(m => Squad.FlatDistance(m.GlobalPosition, c.GlobalPosition)).FirstOrDefault();
        _braveAbortFar = BraveLayer.AbortFrom(TacticUtil.DistToTarget(s, c));
        _partnerCover = null;
        _partnerYield = null;
        _assault.Forget(c);
        Forget(c);
        if (_bravePartner is { } p)
            Forget(p);
        BraveLayer.SortiesStarted++;
        return true;
    }

    private Vector3 PartnerCover(Squad s, NpcAgent leader, NpcAgent partner, Vector3 attack)
    {
        // Если бойцы сошлись в проходе, прикрывающий освобождает путь.
        // Удерживаем промежуточную точку до прибытия, чтобы не менять направление каждый такт.
        if (_partnerYield is { } yielding && s.Time < _partnerYieldUntil
            && !TacticUtil.Arrived(partner, yielding, 0.45f))
            return yielding;
        var oldYield = _partnerYield;
        _partnerYield = null;
        var separation = Squad.FlatDistance(leader.GlobalPosition, partner.GlobalPosition);
        if (separation < 1.4f || separation < 2.8f
            && (Squad.FlatDistance(leader.GlobalPosition, attack) > 1.5f || TacticUtil.Blocked(s, leader)))
        {
            _partnerYield = FindPartnerYield(s, leader, partner, attack, oldYield);
            if (_partnerYield is { } step)
            {
                _partnerYieldUntil = s.Time + 2.5f;
                _partnerCover = null;
                return step;
            }
        }
        bool Fits(Vector3 point) =>
            Squad.FlatDistance(point, leader.GlobalPosition) is >= 3f and <= 7f
            && Squad.FlatDistance(point, attack) >= 2.8f
            && Squad.FlatDistance(point, s.TargetPos) >= TacticUtil.DistToTarget(s, leader) - 0.5f
            && s.World.IsOwnSideCover(point, s.TargetPos, s.TargetEye)
            && PartnerPathClear(leader, partner, point)
            && s.World.CombatPeekSpot(point, s.Target, partner.GetRid(), Array.Empty<Vector3>()) is not null;
        if (_partnerCover is { } held && Fits(held)
            && (s.CombatOf(partner)?.NoShotTime ?? 0f) < 3.5f && !TacticUtil.Blocked(s, partner))
            return held;
        var claimed = Claimed(s, partner, _partnerCover);
        claimed.Add(attack);
        _partnerCover = TacticalQuery.FindBest(s.World, partner.GlobalPosition, s.TargetPos, s.TargetEye,
            new PositionWeights
            {
                Cover = 3f, LineOfFire = 2f, Range = 1f, MinRange = 7f, MaxRange = 16f,
                Travel = 2f, Spacing = 2f, RequireCover = true, RequireShot = true, RequireOwnSide = true,
            }, claimed, maxTravel: 14f, allow: Fits);
        // Без отдельной позиции продолжает прикрывать с места.
        return _partnerCover ?? partner.GlobalPosition;
    }

    private static bool PartnerPathClear(NpcAgent leader, NpcAgent partner, Vector3 point)
    {
        if (Squad.FlatDistance(partner.GlobalPosition, point) < 0.45f)
            return true;
        var path = NavigationServer3D.MapGetPath(partner.GetWorld3D().NavigationMap, partner.GlobalPosition, point, true);
        if (path.Length < 2 || Squad.FlatDistance(path[^1], point) > 0.6f)
            return false;
        var lead = Flat(leader.GlobalPosition);
        for (var i = 1; i < path.Length; i++)
        {
            var start = Flat(path[i - 1]);
            var segment = Flat(path[i]) - start;
            var t = segment.LengthSquared() > 0.001f
                ? Mathf.Clamp((lead - start).Dot(segment) / segment.LengthSquared(), 0f, 1f) : 0f;
            if (Squad.FlatDistance(lead, start + segment * t) < 1f)
                return false;
        }
        return true;
    }

    private static Vector3? FindPartnerYield(Squad s, NpcAgent leader, NpcAgent partner, Vector3 attack, Vector3? avoid)
    {
        var from = Flat(partner.GlobalPosition);
        var lead = Flat(leader.GlobalPosition);
        var toAttack = Flat(attack) - lead;
        var map = partner.GetWorld3D().NavigationMap;
        var allies = s.Fighters.Where(m => m != partner && m != leader).ToList();
        Vector3? best = null;
        var bestScore = float.MinValue;
        foreach (var radius in new[] { 1.5f, 2.5f, 3.5f })
        {
            for (var i = 0; i < 12; i++)
            {
                var angle = Mathf.Tau * i / 12;
                var point = from + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                if (!s.World.IsOnNavmesh(point, 0.25f))
                    continue;
                point = s.World.SnapToNav(point);
                var gap = Squad.FlatDistance(point, lead);
                if (gap < 2.1f || gap < Squad.FlatDistance(from, lead) + 0.4f
                    || (avoid is { } previous && Squad.FlatDistance(point, previous) < 0.8f)
                    || allies.Any(m => Squad.FlatDistance(m.GlobalPosition, point) < 1.1f))
                    continue;
                var movement = point - from;
                if (movement.Dot(lead - from) > 0.05f
                    || !s.World.ClearLine(from + Vector3.Up * 0.5f, point + Vector3.Up * 0.5f)
                    || !s.World.ClearLine(from + Vector3.Up, point + Vector3.Up))
                    continue;
                var path = NavigationServer3D.MapGetPath(map, partner.GlobalPosition, point, true);
                if (path.Length < 2 || Squad.FlatDistance(path[^1], point) > 0.4f)
                    continue;
                var pathLength = 0f;
                for (var j = 1; j < path.Length; j++)
                    pathLength += Squad.FlatDistance(path[j - 1], path[j]);
                if (pathLength > radius + 1f)
                    continue;
                var projection = toAttack.LengthSquared() > 0.01f
                    ? Mathf.Clamp((point - lead).Dot(toAttack) / toAttack.LengthSquared(), 0f, 1f) : 0f;
                var laneGap = Squad.FlatDistance(point, lead + toAttack * projection);
                var score = Mathf.Min(laneGap, 3f) * 2f + Mathf.Min(gap, 4f) - pathLength
                    + (s.World.IsCoveredFrom(point, s.TargetEye) ? 1f : 0f);
                if (score <= bestScore)
                    continue;
                best = point;
                bestScore = score;
            }
        }
        return best;
    }

    private void EndSortie(Squad s)
    {
        if (_brave is { } b)
        {
            // B10: исход эпизода; гибель уже отмечена в NoteDeath
            if (_sortieFired)
                Counters.SortieFired++;
            if (!b.IsDead)
            {
                if (s.Target.IsDead)
                    Counters.SortieEndTargetDead++;
                else if (b.Health < b.MaxHealth * P.SortieAbortHealth)
                    Counters.SortieEndWounded++; // B4: отбой по ранению
                else if (TacticUtil.DistToTarget(s, b) > _braveAbortFar
                    || Squad.FlatDistance(_sortieTargetAt, s.TargetPos) > 7f)
                    Counters.SortieEndTargetFar++;
                else
                    Counters.SortieEndOther++;
            }
            _assault.Forget(b);
            Forget(b);
        }
        if (_bravePartner is { } p)
            Forget(p);
        _brave = null;
        _bravePartner = null;
        _partnerCover = null;
        _partnerYield = null;
        _sortieStallTime = 0f;
        _pressureRestUntil = Mathf.Max(_pressureRestUntil, s.Time + P.EngagerReplacementDelay);
    }

    // ───────────── стрелки ─────────────

    /// <summary>
    /// Реальная возможность вести огонь из текущей позиции или из достижимой точки выглядывания.
    /// </summary>
    private static bool HasFireOpportunity(Squad s, NpcAgent m)
    {
        if (s.CanHit(m))
            return true;
        var order = s.OrderFor(m);
        return order.Stance == Stance.Peek && order.Destination is { } spot
            && (TacticUtil.Arrived(m, spot, 1.2f) || (s.CombatOf(m)?.Peeking ?? false))
            && (s.CombatOf(m)?.HasPeekOpportunity ?? false);
    }

    private bool FlankPriority(Squad s, NpcAgent m) => m == _flanker && _flankArrivedAt >= 0f
        && _flankReadyAt >= 0f && HasFireOpportunity(s, m)
        && (_flankFirstShotAt < 0f ? s.Time - _flankReadyAt <= 5f
            : s.Time - _flankFirstShotAt <= P.FlankFirePriorityTime);

    private void UpdateShooters(Squad s, List<NpcAgent> alive)
    {
        var eligible = new List<NpcAgent>();
        foreach (var m in alive)
        {
            var hp = m.Health;
            var hit = hp < _lastHp.GetValueOrDefault(m, hp) - 0.5f;
            _lastHp[m] = hp;
            // Не занимать право огня вслепую: нужна реальная линия выстрела сейчас
            // или достижимая точка выглядывания из текущего укрытия.
            var pending = _hitReleaseAt.ContainsKey(m);
            var ok = s.OrderFor(m).FireAllowed && (HasFireOpportunity(s, m) || pending);
            if (ok)
                eligible.Add(m);
            if (!_shooters.Contains(m))
                continue;
            if (!ok)
            {
                _shooters.Remove(m);
                _hitReleaseAt.Remove(m);
            }
            else if (hit)
                _hitReleaseAt[m] = s.Time + P.HitReleaseDelay; // B5: попадание не гасит огонь мгновенно
        }
        _shooters.RemoveWhere(m => m.IsDead || !alive.Contains(m));

        // B5: срок отложенной отдачи вышел — отдаём право, только если есть замена с лучшим выстрелом;
        // иначе стрелок держит право (пригнулся после попадания — выглянет и продолжит бой)
        foreach (var m in _shooters.Where(m => _hitReleaseAt.TryGetValue(m, out var t) && s.Time >= t).ToList())
        {
            _hitReleaseAt.Remove(m);
            var better = eligible.FirstOrDefault(x => !_shooters.Contains(x)
                && s.Time >= _shooterRestUntil.GetValueOrDefault(x, -1f)
                && ShooterCost(s, x) < ShooterCost(s, m));
            if (better is not null || !HasFireOpportunity(s, m))
                Release(s, m);
        }

        // B4/B2: приоритет права огня — сработавшая засада, фланговый по прибытии (первые 3 с), напарник
        // смельчака на вылазке (полновесное прикрытие штурма) и защитник, когда цель близко и есть линия
        // огня (без понижающих). При полном составе стрелков право отдаёт самый давний; события выше защитника.
        bool Priority(NpcAgent m) => IsSprungAmbusher(m)
            || FlankPriority(s, m)
            || (m == _bravePartner && _brave is not null)
            || (_role.GetValueOrDefault(m) == Role.Defender && s.CanHit(m)
                && TacticUtil.DistToTarget(s, m) <= P.DefenderPriorityRange);
        bool EventPriority(NpcAgent m) => IsSprungAmbusher(m)
            || FlankPriority(s, m)
            || (m == _bravePartner && _brave is not null);
        foreach (var m in eligible.Where(m => Priority(m) && !_shooters.Contains(m)).ToList())
        {
            if (_shooters.Count >= P.MaxShooters)
            {
                var drop = _shooters.Where(x => !EventPriority(x) && x != _brave)
                    .OrderBy(x => _shooterSince.GetValueOrDefault(x)).FirstOrDefault();
                if (drop is null)
                    break;
                Release(s, drop);
            }
            Grant(s, m);
        }

        var waiting = eligible.Where(m => !_shooters.Contains(m) && s.Time >= _shooterRestUntil.GetValueOrDefault(m, -1f))
            .OrderBy(m => ShooterCost(s, m)).ToList();
        // «перезарядка»: кто держит право дольше срока, уступает, если есть кому; защитник от ротации
        // не освобождается — приоритет даёт право первым, а не монополию (B2: позиция первична)
        if (waiting.Count > 0 && _shooters.Count >= P.MaxShooters)
        {
            var next = waiting[0];
            var tired = _shooters.Where(m => m != _brave && !EventPriority(m)
                    && (s.Time - _shooterSince.GetValueOrDefault(m) > P.ShooterHoldTime
                        || (s.Time - _shooterSince.GetValueOrDefault(m) > 1f
                            && ShooterCost(s, m) - ShooterCost(s, next) > 4f)))
                .OrderByDescending(m => ShooterCost(s, m)).FirstOrDefault();
            if (tired is not null)
                Release(s, tired);
        }
        foreach (var m in waiting)
        {
            if (_shooters.Count >= P.MaxShooters)
                break;
            Grant(s, m);
        }
        // стрелков меньше минимума — отдых не соблюдается, чтобы огонь не затихал
        if (_shooters.Count < P.MinShooters)
            foreach (var m in eligible.Where(m => !_shooters.Contains(m)).OrderBy(m => ShooterCost(s, m)).ToList())
            {
                if (_shooters.Count >= P.MinShooters)
                    break;
                Grant(s, m);
            }
    }

    private float ShooterCost(Squad s, NpcAgent m) =>
        TacticUtil.DistToTarget(s, m) - (s.CanHit(m) ? 5f : 0f) - (m == _brave ? 10f : 0f);

    private void Grant(Squad s, NpcAgent m)
    {
        _shooters.Add(m);
        _shooterSince[m] = s.Time;
        _hitReleaseAt.Remove(m);
    }

    private void Release(Squad s, NpcAgent m)
    {
        _shooters.Remove(m);
        _shooterRestUntil[m] = s.Time + P.ShooterRestTime;
        _hitReleaseAt.Remove(m);
    }

    // ───────────── экран арены ─────────────

    /// <summary>Строка для экрана арены: роли, таймер сидения игрока, фланговый, смельчак, стрелки.</summary>
    public string Status(Squad s)
    {
        string Num(NpcAgent m) => (s.Members.ToList().IndexOf(m) + 1).ToString();
        string Who(Role r)
        {
            var l = _role.Where(kv => kv.Value == r && !kv.Key.IsDead).Select(kv => Num(kv.Key)).OrderBy(x => x).ToList();
            return l.Count > 0 ? string.Join(",", l) : "—";
        }
        var text = $"Роли: давят {Who(Role.Engager)}; засада {Who(Role.Ambusher)}; держат позиции {Who(Role.Defender)}" +
                   $"\nИгрок на месте {Mathf.Min(_campTime, P.CampTime):0}/{P.CampTime:0} с; " +
                   $"фланговый: {(_flanker is { } f ? Num(f) : _flankSearchStatus)} (начато {FlanksStarted}); смельчак: {(_brave is { } b ? Num(b) : "—")}; " +
                   $"стреляют: {(_shooters.Count > 0 ? string.Join(",", _shooters.Select(m => Num(m)).OrderBy(x => x)) : "—")} (не больше {P.MaxShooters})";
        var amb = _amb.Where(kv => !kv.Key.IsDead && _role.GetValueOrDefault(kv.Key) == Role.Ambusher)
            .Select(kv => $"{Num(kv.Key)} " + (kv.Value.Sprung ? $"сработала ({kv.Value.Reason})"
                : kv.Value.Spot is not { } sp ? "нет точки, давит"
                : TacticUtil.Arrived(kv.Key, sp) ? "ждёт" : "идёт"))
            .ToList();
        text += $"\nЗасада: {(amb.Count > 0 ? string.Join("; ", amb) : "—")}" +
                (s.Time < _noAmbusherUntil ? $" (новая через {_noAmbusherUntil - s.Time:0} с)" : "");
        if (_overflow > 0)
            text += $"\nВНИМАНИЕ: {_overflow} бойцам не хватило ролей, они давят сверх нормы. Увеличьте максимум у позиций.";
        return text;
    }
}
