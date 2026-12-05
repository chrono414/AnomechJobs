#if DEBUG
using System;
using System.Linq;
using AnoMech.Core.Native.Interfaces;
using AnoMech.Core.SimObjects;
using AnoMech.Scenarios.Umad;

namespace AnoMech.Core.UserActions;

internal static class KefkaActionTrace
{
    internal static Action<string>? WriteLine { get; set; }

    internal static void Record(string stage, LocalActionExecution action, bool includeStatuses = false, ulong? inputTargetId = null)
    {
        if (WriteLine is not { } write || Plugin.Game is not { ActiveScenario: not null } game) return;

        var kefka = game.World.Children.OfType<SimEnemy>().FirstOrDefault(enemy =>
            enemy.BNpcBaseId is UmadConstants.BNpcBaseId.Kefka or UmadConstants.BNpcBaseId.KefkaP3);
        if (kefka == null) return;

        var selected = Plugin.TargetManager.Target?.GameObjectId ?? 0;
        var statusText = includeStatuses
            ? " statuses=[" + string.Join(", ", kefka.ActiveStatuses.Select(s =>
                FormattableString.Invariant($"{s.StatusId}@{(ulong)s.SourceObject:X}:{s.RemainingTime:F2}s"))) + "]"
            : "";
        var inputText = inputTargetId is { } input ? $" input={input:X}" : "";
        write(FormattableString.Invariant($"KEFKA_ACTION {stage} t={game.Events.Elapsed:F3} seq={action.Sequence} action={action.ActionId} type={action.Type} recorded={action.TargetId:X} selected={selected:X} kefka={(ulong)kefka.GameObjectId:X} active={kefka.IsActive} dead={kefka.Dead} simTargetable={kefka.Targetable} clientTargetFlags=0x{kefka.Proxy?.TargetableStatus ?? 0:X2}") + inputText + statusText);
    }
}
#endif
