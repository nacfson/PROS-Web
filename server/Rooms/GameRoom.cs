using System.Threading.Channels;
using Pros.Server.Maps;
using Pros.Server.Protocol;
using Pros.Server.Simulation;
using Pros.Server.Simulation.Modes;

namespace Pros.Server.Rooms;

public sealed class RoomMember
{
    public string Id { get; }
    public string NickName { get; set; }
    public string Color { get; set; }
    public bool IsBot { get; }
    public bool Ready { get; set; }
    public int Score { get; set; }
    public ClientSession? Session { get; }

    public RoomMember(string id, string nickName, string color, bool isBot, ClientSession? session)
    {
        Id = id;
        NickName = nickName;
        Color = color;
        IsBot = isBot;
        Ready = isBot;
        Session = session;
    }
}

public sealed class GameRoom : IAsyncDisposable
{
    private const int MaxPlayers = 4;
    private static readonly string[] BotNames = ["BOT_REX", "BOT_KAI", "BOT_NOVA", "BOT_ZAP"];
    private static readonly string[] BotColors = ["#ffca3a", "#00bbf9", "#f15bb5", "#8ac926"];

    private readonly MapRepository _maps;
    private readonly Action<GameRoom> _onRoomChanged;
    private readonly Action<GameRoom> _onRoomEmpty;
    private readonly Random _rng = new();

    private readonly Channel<Func<TaskCompletionSource<bool>?, bool>> _commands =
        Channel.CreateUnbounded<Func<TaskCompletionSource<bool>?, bool>>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false,
        });

    private readonly List<RoomMember> _members = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _actorTask;

    private MatchSimulation? _simulation;
    private int? _lastMapId;
    private int _roundNumber = 1;
    private float _roundWinnerTimer;
    private int _botCounter;
    private bool _disposed;

    public string RoomId { get; }
    public string Name { get; }
    public GameMode Mode { get; }
    public RoomPhase Phase { get; private set; } = RoomPhase.Waiting;
    public string HostId { get; private set; }

    private volatile RoomSummaryDto _cachedSummary;

    public GameRoom(
        string roomId,
        string name,
        GameMode mode,
        ClientSession host,
        MapRepository maps,
        Action<GameRoom> onRoomChanged,
        Action<GameRoom> onRoomEmpty)
    {
        RoomId = roomId;
        Name = name;
        Mode = mode;
        HostId = host.PlayerId;
        _maps = maps;
        _onRoomChanged = onRoomChanged;
        _onRoomEmpty = onRoomEmpty;

        var hostMember = new RoomMember(host.PlayerId, host.NickName, host.Color, isBot: false, host);
        _members.Add(hostMember);
        host.SetRoom(RoomId);

        _cachedSummary = BuildSummary();
        _actorTask = Task.Run(RunActorLoopAsync);

        host.Send(new RoomStateMsg(BuildDetail()));
    }

    public RoomSummaryDto GetSummarySnapshot() => _cachedSummary;

    public Task<bool> TryJoinAsync(ClientSession session)
    {
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_commands.Writer.TryWrite(_ =>
        {
            if (Phase != RoomPhase.Waiting || _members.Count >= MaxPlayers)
            {
                session.Send(new ErrorMsg("room_unavailable", Phase != RoomPhase.Waiting ? "Match already in progress." : "Room is full."));
                tcs.TrySetResult(false);
                return false;
            }
            if (_members.Any(m => m.Id == session.PlayerId))
            {
                tcs.TrySetResult(true);
                return false;
            }

            foreach (var m in _members.Where(m => !m.IsBot))
            {
                m.Ready = false;
            }

            _members.Add(new RoomMember(session.PlayerId, session.NickName, session.Color, isBot: false, session));
            session.SetRoom(RoomId);
            SyncSummaryAndNotify();
            Broadcast(new RoomStateMsg(BuildDetail()));
            tcs.TrySetResult(true);
            return false;
        }))
        {
            tcs.TrySetResult(false);
        }
        return tcs.Task;
    }

    public Task LeaveAsync(ClientSession session, string reason = "left")
    {
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_commands.Writer.TryWrite(_ =>
        {
            var removed = RemoveMemberInternal(session.PlayerId);
            if (session.CurrentRoomId == RoomId)
            {
                session.SetRoom(null);
            }
            if (removed)
            {
                session.Send(new LeftRoomMsg(reason));
            }
            tcs.TrySetResult(true);
            return _members.All(m => m.IsBot);
        }))
        {
            if (session.CurrentRoomId == RoomId)
            {
                session.SetRoom(null);
            }
            tcs.TrySetResult(false);
        }
        return tcs.Task;
    }

    public void EnqueueToggleReady(string playerId, bool? explicitReady)
    {
        _commands.Writer.TryWrite(_ =>
        {
            if (Phase != RoomPhase.Waiting) return false;
            var member = _members.FirstOrDefault(m => m.Id == playerId && !m.IsBot);
            if (member is null) return false;

            member.Ready = explicitReady ?? !member.Ready;
            Broadcast(new RoomStateMsg(BuildDetail()));

            if (_members.Count >= 2 && _members.All(m => m.IsBot || m.Ready))
            {
                StartNewMatch();
            }
            return false;
        });
    }

    public void EnqueueAddBot(string requesterId)
    {
        _commands.Writer.TryWrite(_ =>
        {
            if (Phase != RoomPhase.Waiting) return false;
            if (requesterId != HostId)
            {
                SendTo(requesterId, new ErrorMsg("forbidden", "Only the room host can add bots."));
                return false;
            }
            if (_members.Count >= MaxPlayers)
            {
                SendTo(requesterId, new ErrorMsg("room_full", "Room already has 4 players."));
                return false;
            }

            var idx = _botCounter++;
            var botId = $"bot-{idx + 1}";
            var usedNames = _members.Select(m => m.NickName).ToHashSet();
            var botName = BotNames.FirstOrDefault(n => !usedNames.Contains(n)) ?? $"BOT_{idx + 1}";
            var botColor = BotColors[idx % BotColors.Length];
            _members.Add(new RoomMember(botId, botName, botColor, isBot: true, null));

            SyncSummaryAndNotify();
            Broadcast(new RoomStateMsg(BuildDetail()));
            return false;
        });
    }

    public void EnqueueRemoveBot(string requesterId, string? botId)
    {
        _commands.Writer.TryWrite(_ =>
        {
            if (Phase != RoomPhase.Waiting) return false;
            if (requesterId != HostId)
            {
                SendTo(requesterId, new ErrorMsg("forbidden", "Only the room host can remove bots."));
                return false;
            }

            var bot = botId is not null
                ? _members.FirstOrDefault(m => m.IsBot && m.Id == botId)
                : _members.LastOrDefault(m => m.IsBot);

            if (bot is null) return false;

            _members.Remove(bot);
            SyncSummaryAndNotify();
            Broadcast(new RoomStateMsg(BuildDetail()));
            return false;
        });
    }

    public void EnqueuePlayAgain(string requesterId)
    {
        _commands.Writer.TryWrite(_ =>
        {
            if (Phase != RoomPhase.MatchWinner) return false;
            if (_members.All(m => m.Id != requesterId)) return false;

            _simulation = null;
            _roundNumber = 1;
            _lastMapId = null;
            Phase = RoomPhase.Waiting;

            foreach (var m in _members)
            {
                m.Score = 0;
                m.Ready = m.IsBot;
            }

            SyncSummaryAndNotify();
            Broadcast(new RoomStateMsg(BuildDetail()));
            return false;
        });
    }

    public void EnqueueInput(string playerId, InputCmd cmd)
    {
        _commands.Writer.TryWrite(_ =>
        {
            if (Phase != RoomPhase.Playing || _simulation is null) return false;
            var player = _simulation.Players.FirstOrDefault(p => p.Id == playerId);
            if (player is null) return false;

            player.Input.MoveX = Math.Clamp(cmd.MoveX, -1f, 1f);
            if (cmd.Jump) player.Input.JumpPressed = true;
            if (cmd.Dash) player.Input.DashPressed = true;
            if (cmd.Defend) player.Input.DefendPressed = true;
            player.Input.AimX = cmd.AimX;
            player.Input.AimY = cmd.AimY;
            player.Input.LastSeq = cmd.Seq;
            return false;
        });
    }

    public void EnqueueUpdateProfile(ClientSession session)
    {
        _commands.Writer.TryWrite(_ =>
        {
            var member = _members.FirstOrDefault(m => m.Id == session.PlayerId);
            if (member is null) return false;
            member.NickName = session.NickName;
            member.Color = session.Color;
            if (Phase == RoomPhase.Waiting)
            {
                Broadcast(new RoomStateMsg(BuildDetail()));
            }
            return false;
        });
    }

    private async Task RunActorLoopAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1.0 / SimConstants.TickRate));
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                while (_commands.Reader.TryRead(out var work))
                {
                    var shouldClose = work(null);
                    if (shouldClose)
                    {
                        _onRoomEmpty(this);
                        return;
                    }
                }

                if (Phase == RoomPhase.Playing && _simulation is not null)
                {
                    StepPlayingTick();
                }
                else if (Phase == RoomPhase.RoundWinner)
                {
                    _roundWinnerTimer -= SimConstants.FixedDt;
                    if (_roundWinnerTimer <= 0f)
                    {
                        _roundNumber++;
                        StartRound();
                    }
                }

                if (!await timer.WaitForNextTickAsync(_cts.Token))
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void StartNewMatch()
    {
        _roundNumber = 1;
        _lastMapId = null;
        foreach (var m in _members)
        {
            m.Score = 0;
        }
        StartRound();
    }

    private void StartRound()
    {
        var map = _maps.GetRandomMap(_rng, _lastMapId);
        _lastMapId = map.Id;

        var entities = _members.Select(m => new PlayerEntity(m.Id, m.NickName, m.Color, m.IsBot)
        {
            Score = m.Score,
        }).ToList();

        _simulation = new MatchSimulation(map, Mode, entities, _rng);
        Phase = RoomPhase.Playing;
        SyncSummaryAndNotify();

        Broadcast(new RoundStartMsg(_roundNumber, Mode, map, BuildMemberDtos()));
        BroadcastSnapshot();
    }

    private void StepPlayingTick()
    {
        if (_simulation is null) return;

        var outcome = _simulation.Step(SimConstants.FixedDt);
        var hasEvents = _simulation.Events.Count > 0;

        if (hasEvents || _simulation.Tick % SimConstants.SnapshotEveryTicks == 0 || outcome.HasValue)
        {
            BroadcastSnapshot();
        }

        if (!outcome.HasValue) return;

        var res = outcome.Value;
        RoomMember? winner = null;
        if (!res.IsDraw && res.WinnerId is not null)
        {
            winner = _members.FirstOrDefault(m => m.Id == res.WinnerId);
            if (winner is not null)
            {
                winner.Score++;
            }
        }

        var standings = BuildMemberDtos();
        if (winner is not null && winner.Score >= SimConstants.TargetWinScore)
        {
            Phase = RoomPhase.MatchWinner;
            SyncSummaryAndNotify();
            Broadcast(new MatchWinnerMsg(winner.Id, winner.NickName, winner.Color, standings));
        }
        else
        {
            Phase = RoomPhase.RoundWinner;
            _roundWinnerTimer = SimConstants.RoundWinnerDuration;
            SyncSummaryAndNotify();
            Broadcast(new RoundWinnerMsg(winner?.Id, winner?.NickName, winner?.Color, res.IsDraw, _roundNumber, standings));
        }
    }

    private void BroadcastSnapshot()
    {
        if (_simulation is null) return;

        var dm = _simulation.ModeRule as DeathMatchModeRule;
        var occ = _simulation.ModeRule as OccupationModeRule;

        var playersDto = _simulation.Players.Select(p =>
        {
            var kills = dm is not null && dm.Kills.TryGetValue(p.Id, out var k) ? k : 0;
            var score = _members.FirstOrDefault(m => m.Id == p.Id)?.Score ?? p.Score;
            var buffs = p.ActiveBuffs
                .Select(kv => new BuffDto(kv.Key, MathF.Round(kv.Value, 2)))
                .ToList();

            return new SnapshotPlayerDto(
                p.Id,
                MathF.Round(p.Position.X, 3),
                MathF.Round(p.Position.Y, 3),
                MathF.Round(p.Velocity.X, 2),
                MathF.Round(p.Velocity.Y, 2),
                p.FacingDir,
                MathF.Round(p.AimDir.X, 3),
                MathF.Round(p.AimDir.Y, 3),
                p.LifeState,
                p.IsGrounded,
                p.IsWallSliding,
                p.IsDashing,
                p.IsDefending,
                MathF.Round(p.DefendCooldownTimer, 2),
                Math.Max(0, p.MaxAirDashes - p.AirDashesUsed),
                score,
                kills,
                buffs);
        }).ToList();

        var platsDto = _simulation.Platforms
            .Where(pl => pl.Def.Kind is PlatformKind.MovingBox or PlatformKind.MovingCircle or PlatformKind.Obstacle)
            .Select(pl => new SnapshotPlatformDto(
                pl.Def.Id,
                MathF.Round(pl.Position.X, 3),
                MathF.Round(pl.Position.Y, 3),
                MathF.Round(pl.RotationRad, 4)))
            .ToList();

        var itemsDto = _simulation.Items.Select(it => new SnapshotItemDto(
            it.Id,
            it.BuffType,
            MathF.Round(it.Position.X, 3),
            MathF.Round(it.Position.Y, 3),
            it.CurrentHits,
            it.RequiredHits)).ToList();

        var windDto = new SnapshotWindDto(
            _simulation.WindEvent.Active,
            _simulation.WindEvent.Direction,
            MathF.Round(_simulation.WindEvent.RemainingTime, 2));

        var trainDto = new SnapshotTrainDto(
            _simulation.TrainEvent.Phase,
            MathF.Round(_simulation.TrainEvent.X, 2),
            MathF.Round(_simulation.TrainEvent.Y, 2),
            _simulation.TrainEvent.Direction,
            MathF.Round(_simulation.TrainEvent.Timer, 2));

        SnapshotOccupationDto? occDto = occ is null
            ? null
            : new SnapshotOccupationDto(
                MathF.Round(occ.ZonePosition.X, 2),
                MathF.Round(occ.ZonePosition.Y, 2),
                occ.ZoneRadius,
                occ.OwnerId,
                MathF.Round(occ.Progress, 3),
                occ.Contested);

        SnapshotDeathMatchDto? dmDto = dm is null
            ? null
            : new SnapshotDeathMatchDto(MathF.Round(dm.TimeRemaining, 2), dm.SuddenDeath);

        var snapshot = new SnapshotDto(
            _simulation.Tick,
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            playersDto,
            platsDto,
            itemsDto,
            windDto,
            trainDto,
            occDto,
            dmDto,
            _simulation.Events.ToList());

        Broadcast(new SnapshotMsg(snapshot));
    }

    private bool RemoveMemberInternal(string playerId)
    {
        var member = _members.FirstOrDefault(m => m.Id == playerId);
        if (member is null) return false;

        _members.Remove(member);
        _simulation?.RemovePlayer(playerId);

        if (_members.All(m => m.IsBot))
        {
            _cachedSummary = BuildSummary();
            return true;
        }

        if (HostId == playerId)
        {
            var nextHost = _members.FirstOrDefault(m => !m.IsBot);
            if (nextHost is not null)
            {
                HostId = nextHost.Id;
            }
        }

        // If fewer than 2 members remain mid-match, return cleanly to waiting room so lone player is never softlocked
        if (Phase != RoomPhase.Waiting && _members.Count < 2)
        {
            _simulation = null;
            Phase = RoomPhase.Waiting;
            foreach (var m in _members)
            {
                m.Score = 0;
                m.Ready = m.IsBot;
            }
        }

        SyncSummaryAndNotify();
        Broadcast(new RoomStateMsg(BuildDetail()));
        return true;
    }

    private void SyncSummaryAndNotify()
    {
        _cachedSummary = BuildSummary();
        _onRoomChanged(this);
    }

    private RoomSummaryDto BuildSummary() =>
        new(RoomId, Name, Mode, _members.Count, MaxPlayers, Phase);

    private RoomDetailDto BuildDetail() =>
        new(RoomId, Name, Mode, Phase, HostId, MaxPlayers, BuildMemberDtos());

    private IReadOnlyList<RoomMemberDto> BuildMemberDtos() =>
        _members.Select(m => new RoomMemberDto(m.Id, m.NickName, m.Color, m.Ready, m.Id == HostId, m.IsBot, m.Score)).ToList();

    private void Broadcast(ServerMessage msg)
    {
        var json = System.Text.Json.JsonSerializer.Serialize<ServerMessage>(msg, ProtocolJson.Options);
        foreach (var m in _members)
        {
            m.Session?.SendSerialized(json);
        }
    }

    private void SendTo(string playerId, ServerMessage msg)
    {
        var m = _members.FirstOrDefault(x => x.Id == playerId);
        m?.Session?.Send(msg);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        await _cts.CancelAsync();
        _commands.Writer.TryComplete();
        try
        {
            await _actorTask;
        }
        catch (OperationCanceledException)
        {
        }
        _cts.Dispose();
    }
}
