# UserActions coverage — overview

How completely the `UserActions` module resolves each job's **client-observable, non-damage**
behaviour (job gauges, status grants/procs, combo advancement, button swaps, cast interrupts).
Outgoing player damage and healing numbers are out of scope. Some defensive statuses feed the sim's incoming-hit survival check.

Sprint, Arm's Length, Surecast, and Provoke resolve even when job simulation is off. The shared
action table also resolves Esuna and the Warden's Paean. Multiplayer reports mitigation when the
status is applied, including the White Mage Temperance aura.

Two layers resolve a player's own actions client-side:
- **Data table** (`JobActions.cs`) — per-action scalar gauge writes, status grants, linear-combo
  gates, proc chances, status clears, gauge spends (`CostGauges`, keyed on `(job, costType)`), and
  passive/decay gauges (`TimedGauges`).
- **Per-job state handlers** (`Jobs/<Job>StateHandler.cs`, one `IUserActionHandler` each) — the
  non-scalar gauge state a scalar can't hold: bitfields, packed bytes, enums, arrays. Present for
  SAM (Sen/Kaeshi), BLM (elemental gauge), SMN (trance/attunement), AST (cards), MNK (beast
  chakra/nadi), PCT (canvas/motifs), DNC (dance steps), VPR (serpent/dread combos).

One doc per job in this folder lists every action with a ✅/⚠️/❌/➖ mark and a short list of what
doesn't work. Marks: ✅ works · ⚠️ partial · ❌ not simulated · ➖ nothing to simulate.

## Per-job state

| Job | Remaining gaps |
|-----|----------------|
| DRG | none (fully simulated) |
| GNB | Bloodfest temporary cartridge cap→6 not modelled (cosmetic) |
| BLM | See BLM.md for native gauge, cast and movement verification |
| DNC | Improvisation → Rising Rhythm status |
| PCT | Rainbow Bright never granted |
| SMN | Arcanum (Ifrit/Titan/Garuda-Ready) summon-select bits |
| VPR | Twinfang/Twinblood reciprocal venom grants; Ready-to-Reawaken over-charges SO |
| RDM | unbalanced-mana coupling; Magicked Swordplay free-cast |
| PLD | Holy Spirit/Circle double-consume Divine Might + a Requiescat stack |
| SGE | Shield-break Addersting generation is partial. Unlimited Toxikon is available in Job Settings. |
| WHM | none (fully simulated) |
| SAM | Meditate's channeled Meditation/Kenki build; Hagakure adds no Kenki |
| WAR | Lv96 Burgeoning Fury → Wrathful → Primal Wrath chain; Defiance icon |
| MCH | Flamethrower channel; Hypercharge over-drains Heat; Full Metal Field clears Reassembled |
| DRK | Blood Weapon never generates Blood; Dark Arts is a status only, not the gauge flag |
| MNK | Fury gauge unwritten; blitz-window encoding unverified |
| BRD | Repertoire/Soul Voice/Song-Gauge economy unmodelled |
| RPR | Shadow/Whorl of Death KO-gated Soul over-generates; Plentiful Harvest unreachable solo (party mechanic) |
| SCH | Emergency Tactics/Protraction/Expedient/Dissipation self-buffs; Faerie Gauge unmodelled |
| AST | card set per draw unverified; Synastry/Collective Unconscious/Horoscope self-buff icons |
| NIN | Ten Chi Jin doesn't grey out a spent mudra |

## Recurring open gaps

- **Party-dependent resources** - SGE Addersting depends on barrier absorption. RPR Plentiful Harvest
  depends on party members contributing Sacrifice stacks.
- **Cast-time enablers** — Swiftcast (all casters/healers), BLM Triplecast, and RDM Acceleration are
  granted and consumed by `CastTimeHandler`; cast time is client-side, so the granted status makes the
  next cast instant. One enabler is consumed per spell in priority order Acceleration → Dualcast →
  Swiftcast. **RDM Dualcast** is granted (on cast completion) and consumed like the others, but the
  client ignores a granted Dualcast status for cast time, so `CastTimeHandler` answers the client's
  cast-time query (`GetAdjustedCastTime`) with 0 for the next spell itself. Duration cast-time
  reductions use native statuses. Black Mage's Circle of Power follows the player’s position relative to Ley Lines.
- **Healer utility gates** - The Sage handler synchronizes the Eukrasia gauge with its status.
  SCH Seraphism, WHM Divine Caress, and AST Neutral Sect / Earthly Star / Macrocosmos are also wired.
- **NIN mudras are tracked by the plugin** — the native Ten/Chi/Jin → Ninjutsu selector reads an
  internal ordered-sequence value FFXIVClientStructs never exposes, so `NinjaStateHandler` keeps the
  sequence and answers the client's action-id query (`GetAdjustedActionId`) with the jutsu.
- **Handler gauge encodings unverified in-game** — the state handlers write documented CS fields, but
  the exact packed-bit/enum constants the game's `GetAdjustedActionId` reads can't be confirmed without
  running the client (SMN attunement type codes, AST card sets, BLM Polyglot timer and hotbar gates,
  MNK blitz window, VPR `SerpentComboState` layout, PCT creature-cycle, DNC step-array HUD write).
