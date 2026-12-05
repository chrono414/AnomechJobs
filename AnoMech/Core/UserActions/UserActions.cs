using System;
using System.Collections.Generic;
using System.Linq;
using AnoMech.Core.Native.Implementations;
using AnoMech.Core.Native.Implementations.Pointers;
using AnoMech.Core.Native.Interfaces;
using AnoMech.Core.SimObjects;
using AnoMech.Core.UserActions.Jobs;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;

namespace AnoMech.Core.UserActions;

// Optional, self-contained module: resolves the local player's own actions
// client-side, filling in the server responses the sim firewall blocks. Handlers run only
// while Enabled, unless they declare RunsWhenDisabled. Nothing in the engine depends on it.
public sealed unsafe class UserActions : IUserActions
{
    private readonly ILocalPlayerInput hooks;
    private readonly BlackMageStateHandler blackMage = new();
    private readonly WhiteMageStateHandler whiteMage = new();
    private readonly ReaperStateHandler reaper = new();
    private readonly MachinistStateHandler machinist = new();
    private readonly PaladinStateHandler paladin = new();
    private readonly SummonerStateHandler summoner = new();
    private readonly DancerStateHandler dancer = new();
    private readonly HasteHandler haste = new();
    private readonly TimedGaugeHandler timedGauges = new();

    // OnAction is the action's RESOLUTION â€” immediately for an instant cast, on completion for a hard
    // cast, and not at all if the cast is interrupted (a spell resolves when its cast bar finishes, not
    // when it starts). In order: ResetHandler first so every other handler's OnScenarioStart lands on
    // the reset; CastTimeHandler before JobActionHandler, which clears the statuses it checks; and
    // JobActionHandler and the state handlers before ActionEffectHandler so their combo-gated logic reads the
    // pre-advance combo state.
    private readonly List<IUserActionHandler> handlers;

    private List<IUserActionHandler> CreateHandlers() =>
    [
        new ResetHandler(),
        new CastTimeHandler(),
        blackMage,
        new ManaHandler(),
        reaper,
        machinist,
        paladin,
        summoner,
        new JobActionHandler(),
        new LimitBreakHandler(),
        new SamuraiStateHandler(),
        new AstrologianStateHandler(),
        new MonkStateHandler(),
        new PictomancerStateHandler(),
        dancer,
        new ViperStateHandler(),
        new SageStateHandler(),
        whiteMage,
        new NinjaStateHandler(),
        new BardStateHandler(),
        new ActionEffectHandler(),
        timedGauges,
        new CastInterruptHandler(),
        haste,
        new AutoAttackHandler(haste),
    ];

    // A hard cast whose effects are deferred until it completes.
    private LocalActionExecution? pendingCast;
    private float pendingTotal, pendingMax;

    // Both native hooks can report the same execution when UseAction calls UseActionLocation.
    private ushort processedSeq;

    // Unlike statuses (cleared on the SimPlayer's Despawn), the job gauge survives a scenario
    // teardown and would leave the player's real gauge in the simulated state after they leave,
    // so the one the sim zone loaded with is sent back when the session ends.
    private ActorGaugePacket? gaugeSnapshot;

    public bool Enabled { get; private set; }

    public event Action<PlayerAction>? Acted;

    // The module only acts while the sim zone is loaded â€” never in a real duty / open
    // world, where the client is server-connected and our synthetic packets/writes
    // would be harmful.
    private static bool SimActive => Plugin.Game?.World.Map.IsInInstance ?? false;

    public UserActions(ILocalPlayerInput hooks)
    {
        this.hooks = hooks;
        handlers = CreateHandlers();
        hooks.ActionExecuted += OnActionExecuted;
        hooks.AdjustActionId = AdjustActionId;
        hooks.AdjustCastTime = AdjustCastTime;
        hooks.AdjustActionStatus = AdjustActionStatus;
        hooks.AdjustActionHighlight = AdjustActionHighlight;
        // The server shows a swing to the party as it would any action.
        foreach (var autoAttacks in handlers.OfType<AutoAttackHandler>())
            autoAttacks.Swung += (actionId, targetId) => Acted?.Invoke(new PlayerAction(PlayerActionStep.Resolved, ActionType.Action, actionId, targetId));
    }

    private bool Runs(IUserActionHandler handler) => Enabled || handler.RunsWhenDisabled;

    public void Enable() => Enabled = true;
    public void Disable()
    {
        Enabled = false;
        haste.OnSessionEnd();
        blackMage.OnSessionEnd();
        whiteMage.OnSessionEnd();
        machinist.OnSessionEnd();
        paladin.OnSessionEnd();
        summoner.OnSessionEnd();
        dancer.OnSessionEnd();
        reaper.OnSessionEnd();
    }

    // Called by Game at scenario start.
    public void OnScenarioStart()
    {
        pendingCast = null;
        if (!SimActive) return;
        foreach (var handler in handlers) if (Runs(handler)) handler.OnScenarioStart();
        if (Enabled && Plugin.Game?.Zone is { } zone)
            JobStartingState.Apply(zone, blackMage, timedGauges, summoner, dancer);
    }

    // Called by Game when the sim zone first loads (a true session start, not a restart within
    // an already-loaded zone). Snapshots unconditionally, so the restore stays correct even if the
    // module is enabled/disabled part-way through the session.
    public void OnSessionStart()
    {
        // The lift rewinds the sequence to here, so a number the last session processed comes again.
        var am = ActionManager.Instance();
        if (am != null) processedSeq = am->LastUsedActionSequence;
        gaugeSnapshot = JobGaugeEdit.Capture();
    }

    // Called by Game when the player leaves the sim zone.
    public void OnSessionEnd()
    {
        dancer.OnSessionEnd();
        if (gaugeSnapshot is { } snapshot) JobGaugeEdit.Restore(snapshot);
        gaugeSnapshot = null;
        pendingCast = null;
        foreach (var handler in handlers) handler.OnSessionEnd();
    }

    // Called each frame by Plugin.OnFrameworkUpdate.
    public void Tick(float deltaSeconds)
    {
        if (!SimActive) return;
        foreach (var handler in handlers) if (Runs(handler)) handler.OnTick(deltaSeconds);
        ResolvePendingCast();
    }

    public void OnEnemyDefeated(SimEnemy enemy)
    {
        if (Enabled && SimActive) ReaperStateHandler.OnEnemyDefeated(enemy);
    }

    public void OnDamageTaken(SimCharacter target)
    {
        if (!Enabled || !SimActive) return;
        whiteMage.OnDamageTaken(target);
        SummonerStateHandler.CheckRekindle(target);
    }

    public void OnStatusExpired(SimCharacter target, ushort statusId)
    {
        if (!Enabled || !SimActive) return;
        if (statusId == 3903) WhiteMageStateHandler.ApplyDivineAura(target);
        if (statusId == SummonerStateHandler.RekindleStatus) SummonerStateHandler.OnRekindle(target);
        whiteMage.OnStatusExpired(target, statusId);
    }

    public void OnPartyAction(SimCharacter member, uint actionId)
    {
        if (!Enabled || !SimActive) return;
        reaper.OnPartyAction(member, actionId);
        dancer.OnPartyAction(member, actionId);
    }

    private void OnActionExecuted(LocalActionExecution action)
    {
        if (!SimActive) return;
        var am = ActionManager.Instance();
        if (am == null) return;
        var (actionType, actionId, targetId, _, seq) = action;
        if (seq == processedSeq) return; // queued press / re-entrant fire â€” already handled
        processedSeq = seq;

        // Effects resolve when the cast finishes. Instant (or made instant) â†’ now; a real cast bar
        // this action started â†’ deferred to completion (see ResolvePendingCast). The ActionId match
        // keeps oGCDs woven during another cast from being mistaken for a hard cast.
        var bc = (BattleChara*)(Plugin.ObjectTable.LocalPlayer?.Address ?? 0);
        bool hardCast = bc != null && bc->CastInfo.IsCasting && bc->CastInfo.TotalCastTime > 0.1f
                        && bc->CastInfo.ActionId == actionId;
        if (hardCast)
        {
            pendingCast = action;
            pendingTotal = bc->CastInfo.TotalCastTime;
            pendingMax = bc->CastInfo.CurrentCastTime;
            Acted?.Invoke(new PlayerAction(PlayerActionStep.CastStarted, actionType, actionId, targetId, pendingTotal));
            foreach (var handler in handlers) if (Runs(handler)) handler.OnCastStart(actionType, actionId);
        }
        else
        {
            ResolveAction(action);
        }
    }

    // Fires the deferred hard-cast effects once the cast completes; drops them if it was interrupted.
    private void ResolvePendingCast()
    {
        if (pendingCast is not { } action) return;
        var bc = (BattleChara*)(Plugin.ObjectTable.LocalPlayer?.Address ?? 0);
        if (bc == null) { pendingCast = null; return; }

        if (bc->CastInfo.IsCasting && bc->CastInfo.ActionId == action.ActionId)
        {
            if (bc->CastInfo.CurrentCastTime > pendingMax) pendingMax = bc->CastInfo.CurrentCastTime;
            return;
        }

        pendingCast = null;
        // Cast ended: apply only if it reached the slidecast window, which an interrupt never does.
        if (pendingMax >= pendingTotal - Plugin.Config.CastInterruptThreshold)
        {
            ResolveAction(action);
        }
        else
        {
#if DEBUG
            DiagnosticLog.Info($"[CastTiming] {action.ActionId} ended at {pendingMax:F3}/{pendingTotal:F3}s " +
                $"(god mode={Plugin.Game?.GodMode}, actions locked={Plugin.Game?.Player?.ActionsLocked}).");
#endif
            Acted?.Invoke(new PlayerAction(PlayerActionStep.Interrupted, action.Type, action.ActionId, action.TargetId));
            foreach (var handler in handlers) if (Runs(handler)) handler.OnCastInterrupted(action.Type, action.ActionId);
        }
    }

    private void ResolveAction(LocalActionExecution action)
    {
#if DEBUG
        KefkaActionTrace.Record("resolve-before", action, includeStatuses: true);
#endif
        Acted?.Invoke(new PlayerAction(PlayerActionStep.Resolved, action.Type, action.ActionId, action.TargetId));
        foreach (var handler in handlers) if (Runs(handler)) handler.OnAction(action);
#if DEBUG
        KefkaActionTrace.Record("resolve-after", action, includeStatuses: true);
#endif
    }

    public void Dispose()
    {
        haste.OnSessionEnd();
        blackMage.OnSessionEnd();
        whiteMage.OnSessionEnd();
        paladin.OnSessionEnd();
        reaper.OnSessionEnd();
        dancer.OnSessionEnd();
        summoner.Dispose();
        hooks.ActionExecuted -= OnActionExecuted;
        hooks.AdjustActionId = null;
        hooks.AdjustCastTime = null;
        hooks.AdjustActionStatus = null;
        hooks.AdjustActionHighlight = null;
    }

    // Each takes the first handler's answer, and none outside the sim.
    private uint? AdjustActionId(uint actionId)
    {
        if (!SimActive) return null;
        foreach (var handler in handlers)
            if (Runs(handler) && handler.AdjustActionId(actionId) is { } adjusted) return adjusted;
        return null;
    }

    private int? AdjustCastTime(ActionType actionType, uint actionId)
    {
        if (!SimActive) return null;
        foreach (var handler in handlers)
            if (Runs(handler) && handler.AdjustCastTime(actionType, actionId) is { } adjusted) return adjusted;
        return null;
    }

    private bool? AdjustActionHighlight(ActionType actionType, uint actionId)
        => Enabled && SimActive ? summoner.AdjustHighlight(actionType, actionId) : null;

    private uint? AdjustActionStatus(ActionType actionType, uint actionId, bool checkRecast, uint native)
    {
        if (!SimActive) return null;
        if (Enabled && summoner.AdjustStatus(actionType, actionId, checkRecast, native) is { } summonStatus)
            return summonStatus;
        if (Enabled && dancer.AdjustStatus(actionType, actionId, checkRecast, native) is { } dancerStatus)
            return dancerStatus;
        if (native == 0) return null;
        foreach (var handler in handlers)
            if (Runs(handler) && handler.AdjustActionStatus(actionType, actionId, checkRecast) is { } adjusted) return adjusted;
        return null;
    }
}
