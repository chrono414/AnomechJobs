using System;
using System.Linq;
using System.Numerics;
using AnoMech.Core.Native.Implementations;
using AnoMech.Core.Native.Interfaces;
using AnoMech.Core.SimObjects;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Gauge;

namespace AnoMech.Core.UserActions.Jobs;

internal sealed unsafe class SummonerStateHandler : IUserActionHandler
{
    private const uint Carbuncle = 25798, Aegis = 25799, Aethercharge = 25800, Dreadwyrm = 3581;
    private const uint Bahamut = 7427, Phoenix = 25831, Solar = 36992;
    private const uint AstralFlow = 25822, EnkindleBahamut = 7429;
    private const uint Cyclone = 25835, Strike = 25885, MountainBuster = 25836, Slipstream = 25837;
    private const uint Deathflare = 3582, Rekindle = 25830, Sunflare = 36996;
    private const uint EnkindlePhoenix = 16516, EnkindleSolar = 36998, LuxSolaris = 36997;
    internal const uint SlipstreamAction = Slipstream, LuxSolarisAction = LuxSolaris, SearingLightAction = 25801;
    internal const uint RadiantAegisAction = Aegis;
    internal const uint SunflareAction = Sunflare, SolarEnkindleAction = EnkindleSolar;
    private const uint SlipstreamAreaObject = 691;
    private const uint NotEnoughMp = 568, CannotUseYet = 572, NoPet = 635, WrongPet = 636, NotReady = 579;
    private const ushort FurtherRuin = 2701, RadiantAegis = 2702;
    private const ushort AetherflowStatus = 304;
    private const ushort IfritFavor = 2724, GarudaFavor = 2725, TitanFavor = 2853, StrikeReady = 4403;
    private const ushort DreadwyrmTrance = 3228, FirebirdTrance = 3229, RefulgentLux = 3874, RubyGlimmer = 3873;
    internal const ushort RekindleStatus = 2704;
    private const AetherFlags Gems = AetherFlags.IfritReady | AetherFlags.TitanReady | AetherFlags.GarudaReady;

    private readonly SummonerPet pet = new();
    private readonly SummonerRotation rotation = new();
    private readonly SummonerGaugeHud gaugeHud = new();
    private bool initialized;
    private IDisposable? slipstreamField;
    private float slipstreamRemaining;

    private static bool IsSummoner => PlayerJob.Current is JobId.Summoner or JobId.Arcanist;

    public void OnScenarioStart()
    {
        OnSessionEnd();
        if (IsSummoner && Plugin.Game?.Player is { Dead: false })
        {
            rotation.Reset(carbuncleSummoned: true);
            initialized = true;
            WriteGauge();
        }
    }

    public void OnSessionEnd()
    {
        pet.Clear();
        ClearSlipstream();
        rotation.Reset(carbuncleSummoned: false);
        gaugeHud.SetCountdown(0, 0, 0);
        initialized = false;
    }

    public void Dispose()
    {
        OnSessionEnd();
        gaugeHud.Dispose();
    }

    internal void ApplyStartingState(SummonerStartingState state, int level, int aetherflow)
    {
        if (!IsSummoner || Plugin.Game is not { Player: { Dead: false } player } game) return;
        rotation.Seed(state, level, aetherflow);
        initialized = true;
        player.AddStatus(AetherflowStatus, stacks: rotation.Aetherflow, overrideStacks: true)?.ShownAsFrom(player);
        if (rotation.ActiveDemi is { } demi)
        {
            if (demi == SummonerDemi.Bahamut) Refresh(player, DreadwyrmTrance, rotation.MainRemaining);
            if (demi == SummonerDemi.Phoenix) Refresh(player, FirebirdTrance, rotation.MainRemaining);
            if (level >= 70)
                pet.StartDemi(game.World, player, (byte)level, demi, null, rotation.MainRemaining, carryIn: true);
        }
        WriteGauge();
    }

    public void OnTick(float deltaSeconds)
    {
        if (!IsSummoner || Plugin.Game is not { Player: { } player } game)
        {
            if (initialized) OnSessionEnd();
            return;
        }
        if (player.Dead)
        {
            if (initialized)
            {
                OnSessionEnd();
                ClearFavors(player);
                player.RemoveStatus(AetherflowStatus);
                WriteGauge();
            }
            return;
        }
        if (!initialized) initialized = true;
        if (game.Paused) return;

        var dt = game.SimulationDelta(deltaSeconds);
        rotation.Tick(dt);
        if (slipstreamRemaining > 0f && (slipstreamRemaining -= dt) <= 0f) ClearSlipstream();
        pet.Tick(game.World, player, (byte)PlayerJob.Level, rotation.CarbuncleAvailable, dt);
        WriteGauge();
    }

    public void OnAction(ActionType type, uint actionId, ulong targetId)
    {
        if (type != ActionType.Action || !IsSummoner || Plugin.Game is not { Player: { Dead: false } player } game)
            return;

        var level = PlayerJob.Level;
        if (Refusal(actionId, player, level) != 0) return;
        var enemy = rotation.ActiveDemi != null || MainAction(actionId) || SummonedElement(actionId) != null || actionId is Cyclone or Slipstream
            ? game.World.Children.OfType<SimEnemy>().FirstOrDefault(e => e.IsActive && e.Targetable &&
                !e.Dead && e.SpawnConfig.IsHostile && (ulong)e.GameObjectId == targetId)
            : null;

        if (MainAction(actionId))
        {
            ClearFavors(player);
            rotation.StartMain(level, actionId);
            if (actionId is Bahamut or Dreadwyrm) Refresh(player, DreadwyrmTrance, 15f);
            if (actionId == Phoenix) Refresh(player, FirebirdTrance, 15f);
            if (actionId == Solar) Refresh(player, RefulgentLux, 30f);
            if (level >= 70 && rotation.ActiveDemi is { } demi)
                pet.StartDemi(game.World, player, (byte)level, demi, enemy);
        }
        else if (SummonedElement(actionId) is { } summoned)
        {
            ClearFavors(player);
            rotation.SummonElement(summoned, level);
            if (level >= 86)
            {
                if (summoned == SummonerElement.Fire) Refresh(player, IfritFavor);
                if (summoned == SummonerElement.Wind) Refresh(player, GarudaFavor);
            }
            pet.StartPrimal(game.World, player, (byte)level, summoned, rotation.PetAway, enemy);
        }
        else if (UsedElement(actionId) is { } spent)
        {
            rotation.SpendAttunement();
            if (spent == SummonerElement.Earth && level >= 86) Refresh(player, TitanFavor);
        }
        else
        {
            switch (actionId)
            {
                case Carbuncle:
                    ClearFavors(player);
                    rotation.CarbuncleSummoned = true;
                    pet.Tick(game.World, player, (byte)level, carbuncleAvailable: true, delta: 0f);
                    break;
                case Aegis:
                    Refresh(player, RadiantAegis, 30f);
                    pet.Command(25841, player);
                    break;
                case 16508 or 16510:
                    rotation.Aetherflow = 2;
                    player.AddStatus(AetherflowStatus, stacks: rotation.Aetherflow, overrideStacks: true)?.ShownAsFrom(player);
                    break;
                case 181 or 3578 or 36990:
                    rotation.Aetherflow--;
                    player.AddStatus(AetherflowStatus, stacks: rotation.Aetherflow, overrideStacks: true);
                    break;
                case Cyclone:
                    player.RemoveStatus(IfritFavor);
                    Refresh(player, StrikeReady);
                    if (enemy != null) CloseGap(player, enemy);
                    break;
                case Strike:
                    player.RemoveStatus(StrikeReady);
                    break;
                case MountainBuster:
                    player.RemoveStatus(TitanFavor);
                    break;
                case Slipstream:
                    player.RemoveStatus(GarudaFavor);
                    Refresh(player, 2706, 15f);
                    if (enemy != null)
                    {
                        ClearSlipstream();
                        slipstreamRemaining = 15f;
                        slipstreamField = AreaObjects.Spawn(SlipstreamAreaObject, player.EntityId, 5f,
                            game.World.Coordinates.ToGlobal(enemy.Position));
                    }
                    break;
                case Rekindle:
                    var recipient = ActionTargets.FriendlyWithin(player, 30f)
                        .FirstOrDefault(member => !member.Dead && (ulong)member.GameObjectId == targetId) ?? player;
                    Refresh(recipient, RekindleStatus, 30f);
                    break;
                case EnkindleBahamut or EnkindlePhoenix or EnkindleSolar:
                    if (enemy != null) pet.CommandEnkindle(enemy);
                    break;
            }
        }

        if (enemy != null && rotation.ActiveDemi is not null &&
            !MainAction(actionId) && actionId is not (EnkindleBahamut or EnkindlePhoenix or EnkindleSolar))
            pet.Attack(enemy);
        WriteGauge();
    }

    internal static void OnRekindle(SimCharacter target)
    {
        if (!target.Dead) Refresh(target, 2705, 15f);
    }

    internal static void CheckRekindle(SimCharacter target)
    {
        if (!target.HasStatus(RekindleStatus) || target.Proxy is not { MaxHealth: > 0 } chara ||
            chara.Health >= chara.MaxHealth * 0.75f) return;
        target.RemoveStatus(RekindleStatus);
        OnRekindle(target);
    }

    private static void CloseGap(SimPlayer player, SimEnemy enemy)
    {
        var toEnemy = enemy.Position - player.Position;
        var distance = new Vector2(toEnemy.X, toEnemy.Z).Length() - enemy.HitboxRadius - 0.5f;
        if (distance > 0f)
            player.Push(MathF.Atan2(toEnemy.X, toEnemy.Z), distance, 0.25f);
    }

    private void ClearSlipstream()
    {
        slipstreamField?.Dispose();
        slipstreamField = null;
        slipstreamRemaining = 0f;
    }

    public uint? AdjustActionId(uint actionId)
    {
        if (!IsSummoner || Plugin.Game?.Player is not { Dead: false } player) return null;
        var level = PlayerJob.Level;
        return actionId switch
        {
            Aethercharge or Dreadwyrm or Bahamut or Phoenix or Solar => rotation.MainButton(level),
            25802 or 25805 or 25838 => level >= 90 ? 25838u : level >= 30 ? 25805u : 25802u,
            25803 or 25806 or 25839 => level >= 90 ? 25839u : level >= 35 ? 25806u : 25803u,
            25804 or 25807 or 25840 => level >= 90 ? 25840u : level >= 45 ? 25807u : 25804u,
            163 or 172 or 3579 => rotation.ActiveDemi switch
            {
                SummonerDemi.Bahamut => 25820u,
                SummonerDemi.Phoenix => 16514u,
                SummonerDemi.Solar or SummonerDemi.SecondSolar => 36994u,
                _ => null,
            },
            16511 or 25826 => rotation.ActiveDemi switch
            {
                SummonerDemi.Bahamut => 25821u,
                SummonerDemi.Phoenix => 16515u,
                SummonerDemi.Solar or SummonerDemi.SecondSolar => 36995u,
                _ => null,
            },
            25883 => GemSpell(level, aoe: false),
            25884 => GemSpell(level, aoe: true),
            AstralFlow => FlowAction(player),
            EnkindleBahamut => rotation.ActiveDemi switch
            {
                SummonerDemi.Phoenix => EnkindlePhoenix,
                SummonerDemi.Solar or SummonerDemi.SecondSolar => EnkindleSolar,
                _ => EnkindleBahamut,
            },
            25801 when level >= 96 && player.HasStatus(RubyGlimmer) => 36991u,
            181 when level >= 92 => 36990u,
            _ => null,
        };
    }

    internal bool? AdjustHighlight(ActionType type, uint actionId)
    {
        if (type != ActionType.Action || !IsSummoner || Plugin.Game?.Player is not { Dead: false })
            return null;
        return SummonedElement(actionId) is { } element ? rotation.HasGem(element) : null;
    }

    internal uint? AdjustStatus(ActionType type, uint actionId, bool checkRecast, uint native)
    {
        if (type != ActionType.Action || !IsSummoner || Plugin.Game?.Player is not { Dead: false } player)
            return null;
        var adjusted = AdjustActionId(actionId) ?? actionId;
        var refusal = Refusal(adjusted, player, PlayerJob.Level);
        if (refusal != 0) return refusal;
        if (native is not (NoPet or WrongPet or NotReady or CannotUseYet) || !UsesSimulatedPetOrTrance(adjusted)) return null;
        if (Natives.Data.Action(adjusted) is not { ClassJobLevel: > 0 } row || row.ClassJobLevel > PlayerJob.Level)
            return null;
        if (Natives.BattleCharas.LocalPlayer.Mana < ManaHandler.ActionMpCost(PlayerJob.Current, adjusted))
            return NotEnoughMp;
        if (adjusted is (Aethercharge or Dreadwyrm) && !Plugin.Condition[ConditionFlag.InCombat])
            return null;
        var manager = ActionManager.Instance();
        if (manager == null) return null;
        if (!checkRecast) return 0u;
        var ready = adjusted == Aegis ? manager->GetCurrentCharges(Aegis) > 0 : !manager->IsRecastTimerActive(type, adjusted);
        return ready ? 0u : null;
    }

    private uint Refusal(uint actionId, SimPlayer player, int level)
    {
        if (UsesCarbuncle(actionId) && !rotation.CarbuncleAvailable)
            return rotation.CarbuncleSummoned ? WrongPet : NoPet;
        if (MainAction(actionId) && (actionId != rotation.MainButton(level) || rotation.MainRemaining > 0f))
            return NotReady;
        if (SummonedElement(actionId) is { } summon && (!rotation.HasGem(summon) || rotation.MainRemaining > 0f))
            return NotReady;
        if (UsedElement(actionId) is { } spend && (rotation.Element != spend || rotation.Stacks == 0))
            return NotReady;

        return actionId switch
        {
            25883 or 25884 or AstralFlow => NotReady,
            Carbuncle when rotation.PetAway > 0f => WrongPet,
            181 or 3578 or 36990 when rotation.Aetherflow == 0 => NotReady,
        7426 when level < 62 || !player.HasStatus(FurtherRuin) => NotReady,
            36991 when level < 96 || !player.HasStatus(RubyGlimmer) => NotReady,
            LuxSolaris when level < 100 || !player.HasStatus(RefulgentLux) => NotReady,
            Cyclone or Strike or MountainBuster or Slipstream when level < 86 || FlowAction(player) != actionId => NotReady,
            Deathflare when level < 60 || rotation.ActiveDemi != SummonerDemi.Bahamut => NotReady,
            25820 or 25821 when rotation.ActiveDemi != SummonerDemi.Bahamut => NotReady,
            16514 or 16515 or Rekindle or EnkindlePhoenix when rotation.ActiveDemi != SummonerDemi.Phoenix => NotReady,
            36994 or 36995 or Sunflare or EnkindleSolar when rotation.ActiveDemi is not (SummonerDemi.Solar or SummonerDemi.SecondSolar) => NotReady,
            EnkindleBahamut when level < 70 || rotation.ActiveDemi != SummonerDemi.Bahamut => NotReady,
            _ => 0,
        };
    }

    private uint FlowAction(SimPlayer player) => rotation.ActiveDemi switch
    {
        SummonerDemi.Solar or SummonerDemi.SecondSolar => Sunflare,
        SummonerDemi.Phoenix => Rekindle,
        SummonerDemi.Bahamut => Deathflare,
        _ when player.HasStatus(StrikeReady) => Strike,
        _ when player.HasStatus(IfritFavor) => Cyclone,
        _ when player.HasStatus(TitanFavor) => MountainBuster,
        _ when player.HasStatus(GarudaFavor) => Slipstream,
        _ => AstralFlow,
    };

    private uint? GemSpell(int level, bool aoe)
    {
        if (rotation.Element is not { } element || rotation.Stacks == 0 || (aoe && level < 26)) return null;
        var first = aoe ? level >= 82 ? 25832u : level >= 74 ? 25827u : 25814u
            : level >= 72 ? 25823u : level >= 54 ? 25817u : level >= 30 ? 25811u : 25808u;
        return first + (uint)element;
    }

    private static bool MainAction(uint action) => action is Aethercharge or Dreadwyrm or Bahamut or Phoenix or Solar;
    private static bool UsesCarbuncle(uint action) => action == Aegis || MainAction(action) || SummonedElement(action) != null;
    private static bool UsesSimulatedPetOrTrance(uint action) => UsesCarbuncle(action) || action is
        Deathflare or 25820 or 25821 or EnkindleBahamut or
        16514 or 16515 or Rekindle or EnkindlePhoenix or
        36994 or 36995 or Sunflare or EnkindleSolar;

    private static SummonerElement? SummonedElement(uint action) => action switch
    {
        25802 or 25805 or 25838 => SummonerElement.Fire,
        25803 or 25806 or 25839 => SummonerElement.Earth,
        25804 or 25807 or 25840 => SummonerElement.Wind,
        _ => null,
    };

    private static SummonerElement? UsedElement(uint action) => action switch
    {
        25808 or 25811 or 25814 or 25817 or 25823 or 25827 or 25832 => SummonerElement.Fire,
        25809 or 25812 or 25815 or 25818 or 25824 or 25828 or 25833 => SummonerElement.Earth,
        25810 or 25813 or 25816 or 25819 or 25825 or 25829 or 25834 => SummonerElement.Wind,
        _ => null,
    };

    private static void ClearFavors(SimPlayer player)
    {
        player.RemoveStatus(IfritFavor);
        player.RemoveStatus(TitanFavor);
        player.RemoveStatus(GarudaFavor);
        player.RemoveStatus(StrikeReady);
    }

    private static void Refresh(SimCharacter member, ushort status, float duration = 0f)
    {
        member.RemoveStatus(status);
        member.AddStatusParam(status, 0, duration);
    }

    private void WriteGauge()
    {
        var summonTimer = (ushort)MathF.Ceiling(rotation.MainRemaining * 1000f);
        gaugeHud.SetCountdown(PlayerJob.Level >= 70 ? rotation.DemiHudPhase : 0, summonTimer,
            SummonerRotation.TranceDurationSeconds * 1000);
        using var edit = JobGaugeEdit.Begin();
        if (edit.Gauge == null) return;
        ref var gauge = ref edit.Gauge->Summoner;
        gauge.SummonTimer = summonTimer;
        gauge.AttunementTimer = (ushort)MathF.Ceiling(rotation.AttunementRemaining * 1000f);
        gauge.AttunementCount = rotation.Stacks;
        gauge.AttunementType = rotation.Element is { } element ? (byte)((int)element + 1) : (byte)0;
        gauge.ReturnSummon = rotation.CarbuncleSummoned ? (byte)23 : (byte)0;
        gauge.AetherFlags = (gauge.AetherFlags & ~(Gems | AetherFlags.Aetherflow |
            AetherFlags.SolarBahamutSecondPrimed)) | rotation.GaugeFlags(PlayerJob.Level);
    }
}

public enum SummonerElement { Fire, Earth, Wind }
internal enum SummonerDemi { Solar, Bahamut, SecondSolar, Phoenix }

internal sealed class SummonerRotation
{
    internal const int TranceDurationSeconds = 15;
    private int next;
    private AetherFlags arcanum;
    public SummonerElement? Element { get; private set; }
    public byte Stacks { get; private set; }
    public byte Aetherflow { get; set; }
    public float MainRemaining { get; private set; }
    public float AttunementRemaining { get; private set; }
    public float PetAway { get; private set; }
    public bool CarbuncleSummoned { get; set; }
    public bool CarbuncleAvailable => CarbuncleSummoned && PetAway <= 0f;
    public SummonerDemi? ActiveDemi { get; private set; }
    public int DemiHudPhase => ActiveDemi switch
    {
        SummonerDemi.Bahamut => 4,
        SummonerDemi.Phoenix => 6,
        SummonerDemi.Solar or SummonerDemi.SecondSolar => 8,
        _ => 0,
    };

    public void Reset(bool carbuncleSummoned)
    {
        next = 0;
        arcanum = 0;
        Aetherflow = 0;
        MainRemaining = PetAway = 0f;
        ActiveDemi = null;
        CarbuncleSummoned = carbuncleSummoned;
        ClearAttunement();
    }

    internal void Seed(SummonerStartingState draft, int level, int aetherflow)
    {
        var state = draft.Normalize(level);
        Reset(state.CarbuncleSummoned);
        Aetherflow = (byte)(level >= 10 ? Math.Clamp(aetherflow, 0, 2) : 0);
        next = state.Opening switch
        {
            SummonerOpening.Bahamut when level >= 100 => 1,
            SummonerOpening.SecondSolarBahamut => 2,
            SummonerOpening.Phoenix => level >= 100 ? 3 : 1,
            _ => 0,
        };
        if (state.TranceSeconds > 0)
        {
            StartMain(level, MainButton(level));
            MainRemaining = state.TranceSeconds;
            if (level >= 70) PetAway = MainRemaining;
            return;
        }

        if (state.RubyArcanum) arcanum |= AetherFlags.IfritReady;
        if (state.TopazArcanum) arcanum |= AetherFlags.TitanReady;
        if (state.EmeraldArcanum) arcanum |= AetherFlags.GarudaReady;
        Element = state.Element;
        Stacks = (byte)state.AttunementStacks;
        AttunementRemaining = state.AttunementSeconds;
    }

    public uint MainButton(int level) => level switch
    {
        < 58 => 25800,
        < 70 => 3581,
        < 80 => 7427,
        < 100 => next == 0 ? 7427u : 25831u,
        _ => next switch { 1 => 7427u, 3 => 25831u, _ => 36992u },
    };

    public void StartMain(int level, uint action)
    {
        MainRemaining = TranceDurationSeconds;
        ActiveDemi = action switch
        {
            3581 or 7427 => SummonerDemi.Bahamut,
            25831 => SummonerDemi.Phoenix,
            36992 => next == 2 ? SummonerDemi.SecondSolar : SummonerDemi.Solar,
            _ => null,
        };
        if (level >= 70) PetAway = MainRemaining;
        next = level >= 100 ? (next + 1) % 4 : level >= 80 ? 1 - next : 0;
        arcanum = AetherFlags.IfritReady;
        if (level >= 15) arcanum |= AetherFlags.TitanReady;
        if (level >= 22) arcanum |= AetherFlags.GarudaReady;
        ClearAttunement();
    }

    public AetherFlags GaugeFlags(int level)
    {
        var cycleFlags = ActiveDemi ?? (level >= 100 ? (SummonerDemi)next
            : level >= 80 && next == 1 ? SummonerDemi.Phoenix : SummonerDemi.Bahamut);
        var summon = cycleFlags switch
        {
            SummonerDemi.Solar => AetherFlags.SolarBahamutFirstPrimed,
            SummonerDemi.SecondSolar => AetherFlags.SolarBahamutSecondPrimed,
            SummonerDemi.Phoenix => AetherFlags.PhoenixPrimed,
            _ => AetherFlags.None,
        };
        return arcanum | summon | (Aetherflow switch
        {
            2 => AetherFlags.Aetherflow2,
            1 => AetherFlags.Aetherflow1,
            _ => AetherFlags.None,
        });
    }

    private static AetherFlags Gem(SummonerElement element) => element switch
    {
        SummonerElement.Fire => AetherFlags.IfritReady,
        SummonerElement.Earth => AetherFlags.TitanReady,
        _ => AetherFlags.GarudaReady,
    };

    public bool HasGem(SummonerElement element) => (arcanum & Gem(element)) != 0;

    public void SummonElement(SummonerElement element, int level)
    {
        arcanum &= ~Gem(element);
        Element = element;
        Stacks = element == SummonerElement.Fire ? (byte)2 : (byte)4;
        AttunementRemaining = 30f;
        PetAway = level >= 90 ? 6.5f : 3f;
    }

    public void SpendAttunement()
    {
        if (--Stacks == 0) ClearAttunement();
    }

    public void Tick(float delta)
    {
        MainRemaining = Math.Max(0f, MainRemaining - delta);
        AttunementRemaining = Math.Max(0f, AttunementRemaining - delta);
        PetAway = Math.Max(0f, PetAway - delta);
        if (MainRemaining <= 0f) ActiveDemi = null;
        if (AttunementRemaining <= 0f) ClearAttunement();
    }

    private void ClearAttunement()
    {
        Element = null;
        Stacks = 0;
        AttunementRemaining = 0f;
    }
}
