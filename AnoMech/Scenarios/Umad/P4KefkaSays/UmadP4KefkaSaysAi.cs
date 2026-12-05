using System;
using System.Numerics;
using AnoMech.Core;
using AnoMech.Core.Game.Ai;
using AnoMech.Core.SimObjects;

namespace AnoMech.Scenarios.Umad.P4KefkaSays;

public sealed class UmadP4KefkaSaysAi(UmadP4KefkaSaysAi.GazeLayout gazeLayout) : IScenarioAi<UmadP4KefkaSaysState>
{
    public enum GazeLayout { CentreLane, SupportsNorthDpsSouth }

    public string Name => gazeLayout switch
    {
        GazeLayout.SupportsNorthDpsSouth => "Kefka Says, gazes: supports N / DPS S",
        _ => "Kefka Says",
    };

    public void Run(UmadP4KefkaSaysState state, SimWorld world)
    {
        var ai = new AiManager(world);

        ai.Move(9.87f, () => Stack(new Vector2(0f, 0f)), jitter: 2f, arrivalTime: 16.87f);
        ai.Move(19.47f, () => Stack(SafeSpot(state.Mystery[0])), jitter: 0.8f, arrivalTime: 23.27f);
        ai.Move(34.27f, () => Stack(SafeSpot(state.Mystery[1])), jitter: 0.8f, arrivalTime: 38.17f);
        ai.Move(49.37f, () => Stack(SafeSpot(state.Mystery[2])), jitter: 0.8f, arrivalTime: 53.27f);

        ai.Move(65.47f, () => FloodOfNaught(state), jitter: 2.5f, arrivalTime: 70.07f);
        ai.Move(70.87f, () => ResolveElements(state.ElemRoles[0], state.ElemTrue[0]), arrivalTime: 78.37f);
        ScheduleWave1Gaze(ai, state, world);

        ai.Move(88.87f, () => Stack(new Vector2(0f, 0f)), jitter: 1f, arrivalTime: 94.37f);
        ai.Move(95.87f, () => StrayFlames(state.InfernoMystery), jitter: 0.5f, arrivalTime: 99.87f);

        ai.Move(100.37f, () => ResolveElementsUnderBlizzard(state.ElemRoles[1], state.ElemTrue[1], state.Mystery[3]), arrivalTime: 103.87f);

        ScheduleWave2Gaze(ai, state, world);

        ai.Move(113.87f, () => Stack(new Vector2(0f, 0f)), jitter: 0.8f, arrivalTime: 117.37f);
        ai.Move(118.87f, () => StraySprayAndMystery(state.TsunamiMystery, state.Mystery[4]), jitter: 0.3f, arrivalTime: 122.37f);

        ScheduleAccelerationBombDodge(state, world);
    }

    private static void ScheduleAccelerationBombDodge(UmadP4KefkaSaysState state, SimWorld world)
    {
        var role = world.Party.PlayerRole;
        var w1 = Array.IndexOf(state.Wave1.List, role) % 4;
        var w2 = Array.IndexOf(state.Wave2.List, role) % 4;

        (float resolveTime, bool real)? bomb =
            w2 == 0 ? (104.15f, state.Wave2True) :
            w2 == 1 ? (79.15f, state.Wave2True) :
            w1 == 0 ? (79.23f, state.Wave1True) :
            w1 == 1 ? (104.23f, state.Wave1True) :
            null;

        DiagnosticLog.Info($"[AccelerationBombDodge] role={role} w1={w1} w2={w2} bomb={(bomb is { } b ? $"resolve={b.resolveTime:F2} real={b.real}" : "none")}.");

        if (bomb is not ({ } resolveTime, false)) return; // no bomb this run, or a real one -- already handled

        world.Events.Add(resolveTime - 0.6f, () =>
        {
            var member = world.Party.Get(role);
            if (member == null || !member.IsAlive())
            {
                DiagnosticLog.Info($"[AccelerationBombDodge] wiggle skipped (member null or dead) at scheduled t={resolveTime - 0.6f:F2}.");
                return;
            }
            DiagnosticLog.Info($"[AccelerationBombDodge] wiggle firing at t={resolveTime - 0.6f:F2} (resolve at {resolveTime:F2}) from ({member.Position.X:F1},{member.Position.Z:F1}).");
            var toDestination = (member.MoveDestination ?? member.Position) - member.Position;
            var step = toDestination.Length() > 0.05f ? Vector3.Normalize(toDestination) : Vector3.UnitX;
            member.MoveTo(member.Position + step * 0.3f, speed: 0.4f);
        });
    }

    private void ScheduleWave1Gaze(AiManager ai, UmadP4KefkaSaysState state, SimWorld world)
    {
        if (gazeLayout == GazeLayout.SupportsNorthDpsSouth)
        {
            ai.Move(79.87f, () => SupportsNorthAlongThunderEdge(state.Wave1, state.Mystery[3], 0f), jitter: 0, arrivalTime: 83.87f);
            ai.Move(86.37f, () => SupportsNorthAlongThunderEdge(state.Wave1, state.Mystery[3], GazeFacingStep(state.Wave1True)), jitter: 0);
            return;
        }
        ai.Move(79.87f, () => ResolveGaze(state.Wave1, state.Mystery[3]), jitter: 0, arrivalTime: 83.87f);
        ai.Move(86.37f, () => ResolveGazeLook(world, state.Mystery[3], state.Wave1True), jitter: 0);
    }

    private void ScheduleWave2Gaze(AiManager ai, UmadP4KefkaSaysState state, SimWorld world)
    {
        if (gazeLayout == GazeLayout.SupportsNorthDpsSouth)
        {
            ai.Move(105.87f, () => SupportsNorthAroundBoss(state.Wave2, 0f), jitter: 0, arrivalTime: 109.37f);
            ai.Move(110.37f, () => SupportsNorthAroundBoss(state.Wave2, GazeFacingStep(state.Wave2True)), jitter: 0);
            return;
        }
        ai.Move(105.87f, () => ResolveGazeCentre(state.Wave2), jitter: 0, arrivalTime: 109.37f);
        ai.Move(110.37f, () => ResolveGazeCentreLook(world, state.Wave2True), jitter: 0);
    }

    private const float ThunderEdgeInset = 1.25f;
    private const float ThunderEdgeProbe = 2f;
    private const float GazeHolderAlongEdge = 2.2f;
    private static readonly float[] NonGazeAlongEdge = [7.5f, 8.7f, 9.9f];
    private static readonly Vector2[] NorthNonGazeAroundBoss = [new(-1.3f, -7.5f), new(1.3f, -7.5f), new(0f, -9f)];
    private const float FacingStep = 0.6f;

    private static float GazeFacingStep(bool lookAway) => lookAway ? FacingStep : -FacingStep;

    private static IAiMove SupportsNorthAlongThunderEdge(RoleList wave, MysteryCast thunder, float outwardStep)
    {
        var rot = LineBaseRotation * thunder.LightningOrientation;
        var lane = new Vector2(MathF.Sin(rot), MathF.Cos(rot));
        var north = lane.Y > 0f ? -lane : lane;
        var across = new Vector2(north.Y, -north.X);
        var safeSide = LineClearance(across * ThunderEdgeProbe, thunder) > LineClearance(-across * ThunderEdgeProbe, thunder) ? across : -across;
        var edge = safeSide * ThunderEdgeInset;

        var coords = new Vector2?[8];
        coords[(int)wave[0]] = edge + north * (GazeHolderAlongEdge + outwardStep);
        coords[(int)wave[4]] = edge - north * (GazeHolderAlongEdge + outwardStep);
        for (var k = 0; k < NonGazeAlongEdge.Length; k++)
        {
            coords[(int)wave[1 + k]] = edge + north * (NonGazeAlongEdge[k] + outwardStep);
            coords[(int)wave[5 + k]] = edge - north * (NonGazeAlongEdge[k] + outwardStep);
        }
        return AiMove.Create(coords).NaturalOrder();
    }

    private static IAiMove SupportsNorthAroundBoss(RoleList wave, float outwardStep)
    {
        var coords = new Vector2?[8];
        coords[(int)wave[0]] = StepFromBoss(new Vector2(0f, -GazePairOffset), outwardStep);
        coords[(int)wave[4]] = StepFromBoss(new Vector2(0f, GazePairOffset), outwardStep);
        for (var k = 0; k < NorthNonGazeAroundBoss.Length; k++)
        {
            coords[(int)wave[1 + k]] = StepFromBoss(NorthNonGazeAroundBoss[k], outwardStep);
            coords[(int)wave[5 + k]] = StepFromBoss(-NorthNonGazeAroundBoss[k], outwardStep);
        }
        return AiMove.Create(coords).NaturalOrder();
    }

    private static Vector2 StepFromBoss(Vector2 p, float outwardStep) => p + Vector2.Normalize(p) * outwardStep;

    private IAiMove ResolveGaze(RoleList wave, MysteryCast thunder)
    {
        var rot = LineBaseRotation * thunder.LightningOrientation;
        var lane = new Vector2(MathF.Sin(rot), MathF.Cos(rot));
        var safeSpot = ThunderSafeSpot(thunder);
        var pairCentre = safeSpot * 0.5f;

        var coords = new Vector2?[8];
        coords[(int)wave[0]] = pairCentre + lane * 0.5f;
        coords[(int)wave[4]] = pairCentre - lane * 0.5f;

        int[] others = [1, 2, 3, 5, 6, 7];
        for (var k = 0; k < others.Length; k++)
        {
            var along = (k - (others.Length - 1) / 2f) * 1.5f;
            coords[(int)wave[others[k]]] = safeSpot + lane * along;
        }
        return AiMove.Create(coords).NaturalOrder();
    }

    private IAiMove ResolveGazeLook(SimWorld world, MysteryCast thunder, bool lookAway)
    {
        var scale = lookAway ? 1.2f : 0.8f;
        var coords = new Vector2?[8];
        for (var i = 0; i < 8; i++)
        {
            var member = world.Party.Get(i);
            if (member == null || !member.IsAlive()) continue;
            var p = new Vector2(member.Position.X, member.Position.Z);
            coords[i] = ThunderSafeNudge(p, scale, thunder);
        }
        return AiMove.Create(coords).NaturalOrder();
    }

    private static Vector2 ThunderSafeNudge(Vector2 p, float scale, MysteryCast thunder)
    {
        for (var t = 1f; t > 0f; t -= 0.2f)
        {
            var q = p * (1f + (scale - 1f) * t);
            if (LineClearance(q, thunder) > 1f) return q;
        }
        return p;
    }

    private const float GazePairOffset = 2f;
    private const float GazeRingRadius = 6f;

    private IAiMove ResolveGazeCentre(RoleList wave)
    {
        var coords = new Vector2?[8];
        coords[(int)wave[0]] = new Vector2(0f, -GazePairOffset);
        coords[(int)wave[4]] = new Vector2(0f, GazePairOffset);

        int[] others = [1, 2, 3, 5, 6, 7];
        for (var k = 0; k < others.Length; k++)
        {
            var th = (k + 0.5f) * (MathF.PI / 3f); // 6 spokes, offset off the N/S pair axis
            coords[(int)wave[others[k]]] = new Vector2(MathF.Sin(th), MathF.Cos(th)) * GazeRingRadius;
        }
        return AiMove.Create(coords).NaturalOrder();
    }

    private static IAiMove ResolveGazeCentreLook(SimWorld world, bool lookAway)
    {
        var scale = lookAway ? 1.2f : 0.8f;
        var coords = new Vector2?[8];
        for (var i = 0; i < 8; i++)
        {
            var member = world.Party.Get(i);
            if (member == null || !member.IsAlive()) continue;
            coords[i] = new Vector2(member.Position.X, member.Position.Z) * scale;
        }
        return AiMove.Create(coords).NaturalOrder();
    }

    private IAiMove ResolveElements(RoleList roleList, bool isTrue) =>
        ElementFormation(roleList, isTrue, ElementCardinals);

    private const float BlizzardNudge = 1f;
    private IAiMove ResolveElementsUnderBlizzard(RoleList roleList, bool isTrue, MysteryCast blizzard)
    {
        var s = blizzard.BlizzardOffset == 0 ? BlizzardNudge : -BlizzardNudge;
        return ElementFormation(roleList, isTrue, ElementCardinals, p =>
        {
            p.AddX(0, s); p.AddX(1, s); p.AddX(2, s);    // N stack -> NE (offset 0)
            p.AddY(3, s);                                // W solo  -> SW
            p.AddX(4, -s); p.AddX(5, -s); p.AddX(6, -s); // S stack -> SW
            p.AddY(7, -s);                               // E solo  -> NE
        });
    }

    private static IAiMove ElementFormation(RoleList roleList, bool isTrue, Vector2?[] coords,
                                            Action<IAiPositions>? adjust = null)
    {
        var move = AiMove.Create(coords)
                         .Assignments([
                             roleList[0],
                             roleList[1],
                             isTrue ? roleList[3] : roleList[2],
                             isTrue ? roleList[2] : roleList[3],
                             roleList[4],
                             roleList[5],
                             isTrue ? roleList[7] : roleList[6],
                             isTrue ? roleList[6] : roleList[7]
                         ]);
        return adjust is null ? move : move.ApplyPositions(adjust);
    }

    private static readonly Vector2?[] ElementCardinals =
    {
        new(0f, -12f), new(0f, -12f), new(0f, -12f), new(-12f, 0f),
        new(0f, 12f), new(0f, 12f), new(0f, 12f), new(12f, 0f),
    };

    private static IAiMove Stack(Vector2 spot) => AiMove.All(spot);

    private static IAiMove StrayFlames(ChaosMystery inferno)
    {
        if (!inferno.SolutionIsChariot) // Donut: the middle (inside r=6) is safe — stay stacked.
            return AiMove.All(new Vector2(0f, 0f));

        const float radius = 11f;
        var coords = new Vector2?[8];
        for (var i = 0; i < 8; i++)
        {
            var th = i * MathF.PI / 4f;
            coords[i] = new Vector2(MathF.Sin(th) * radius, MathF.Cos(th) * radius);
        }
        return AiMove.Create(coords).NaturalOrder();
    }

    private static IAiMove StraySprayAndMystery(ChaosMystery water, MysteryCast mystery) =>
        AiMove.All(water.SolutionIsChariot ? FarSafeSpot(mystery) : SafeSpot(mystery));


    private const float ConeHalfAngle = MathF.PI / 4f;

    private const float LineHalfWidth = 5f;
    private const float LineLength = 40f;
    private const float LineBaseRotation = -MathF.PI / 4f;
    private static readonly Vector2[] LineAnchors =
    {
        new(24.75f, -3.54f),
        new(17.68f, -10.61f),
        new(10.61f, -17.68f),
        new(3.54f, -24.75f),
    };

    private static Vector2 SafeSpot(MysteryCast mystery)
    {
        const float wantClearance = 1.5f;
        Vector2 best = new(0f, 0f);
        var bestClear = float.NegativeInfinity;
        for (var radius = 2f; radius <= 6f; radius += 0.5f)
        {
            for (var deg = 0; deg < 360; deg += 2)
            {
                var th = deg * MathF.PI / 180f;
                var q = new Vector2(MathF.Sin(th) * radius, MathF.Cos(th) * radius);
                var clear = Clearance(q, mystery);
                if (clear > bestClear) { bestClear = clear; best = q; }
            }
            if (bestClear >= wantClearance) break; // a close-in spot is roomy enough
        }
        return best;
    }

    private static Vector2 FarSafeSpot(MysteryCast mystery)
    {
        Vector2 best = new(0f, 10f);
        var bestClear = float.NegativeInfinity;
        for (var radius = 8f; radius <= 12f; radius += 0.5f)
        {
            for (var deg = 0; deg < 360; deg += 2)
            {
                var th = deg * MathF.PI / 180f;
                var q = new Vector2(MathF.Sin(th) * radius, MathF.Cos(th) * radius);
                var clear = Clearance(q, mystery);
                if (clear > bestClear) { bestClear = clear; best = q; }
            }
        }
        return best;
    }

    private static float Clearance(Vector2 q, MysteryCast mystery)
    {
        var min = LineClearance(q, mystery);
        var r = q.Length();
        var qBearing = MathF.Atan2(q.X, q.Y);

        for (var i = 0; i < 4; i++)
        {
            if ((i + mystery.BlizzardOffset) % 2 != 0) continue; // fake cone — harmless
            var coneBearing = MathF.PI / 2f * i + MathF.PI / 4f;
            var d = AngleDiff(qBearing, coneBearing);
            min = MathF.Min(min, r * MathF.Sin(d - ConeHalfAngle)); // < 0 when inside the cone
        }
        return min;
    }

    private static float LineClearance(Vector2 q, MysteryCast mystery)
    {
        var min = float.PositiveInfinity;
        for (var i = 0; i < 4; i++)
        {
            if ((i + mystery.LightningOffset) % 2 != 0) continue; // fake line — harmless
            var anchor = new Vector2(LineAnchors[i].X * mystery.LightningOrientation, LineAnchors[i].Y);
            var rot = LineBaseRotation * mystery.LightningOrientation;
            var fwd = new Vector2(MathF.Sin(rot), MathF.Cos(rot));
            var right = new Vector2(MathF.Cos(rot), -MathF.Sin(rot));
            var rel = q - anchor;
            var along = Vector2.Dot(rel, fwd);
            if (along < 0f || along > LineLength) continue; // beyond the strip's length
            min = MathF.Min(min, MathF.Abs(Vector2.Dot(rel, right)) - LineHalfWidth); // < 0 inside the strip
        }
        return min;
    }

    private static Vector2 ThunderSafeSpot(MysteryCast thunder)
    {
        const float radius = 5f;
        Vector2 best = new(0f, radius);
        var bestClear = float.NegativeInfinity;
        for (var deg = 0; deg < 360; deg += 2)
        {
            var th = deg * MathF.PI / 180f;
            var q = new Vector2(MathF.Sin(th) * radius, MathF.Cos(th) * radius);
            var clear = LineClearance(q, thunder);
            if (clear > bestClear) { bestClear = clear; best = q; }
        }
        return best;
    }

    private static float AngleDiff(float a, float b)
    {
        var d = MathF.Abs(a - b) % (2f * MathF.PI);
        return d > MathF.PI ? 2f * MathF.PI - d : d;
    }

    private const float AntilightLocalX = 8f; // off the Edge of Death, inside the side rect
    private static IAiMove FloodOfNaught(UmadP4KefkaSaysState state)
    {
        var coords = new Vector2?[8];
        for (var i = 0; i < 8; i++)
        {
            var role = state.Wave3[i];
            var rightSide = (i % 2 == 0) ^ state.Wounds[i] ^ (state.Antilights[0].Antilight == Antilight.White);
            var local = new Vector3(rightSide ? -AntilightLocalX : AntilightLocalX, 0f, 0f);
            var world = state.NeoExdeathDirection.Apply(local);
            coords[(int)role] = new Vector2(world.X, world.Z);
        }
        return AiMove.Create(coords).NaturalOrder();
    }
}
