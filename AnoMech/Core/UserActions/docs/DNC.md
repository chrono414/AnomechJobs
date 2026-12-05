# Dancer (DNC)

| Area | Simulated behavior |
| --- | --- |
| Standard Step and Technical Step | Two or four distinct steps, with gauge progress only for the correct next step. Start and finish use a 1.5s GCD, and each step uses a 1s GCD. Finishes use the action variant and buff strength for the number of successful steps. Technical Finish applies its party effect about 0.53s after the finish. |
| Weaponskills and Flourish | Cascade → Fountain and Windmill → Bladeshower. Independent Silken and Flourishing procs, with Silken spent first. Feather and fan procs, Tillana, Starfall Dance, Last Dance, Finishing Move, and Dance of the Dawn follow their level unlocks. |
| Esprit | With Esprit active, landed base weaponskills give 5, and landed proc weaponskills give 10 from level 84. Tillana grants 50. Saber Dance and Dance of the Dawn cost 50. A party member with Esprit from both dances gets one roll per eligible action. |
| Dance partner | Closed Position and Ending set and release the partner. Standard Finish, Finishing Move, and Devilment share their effects with a partner in range. |
| Curing Waltz | Two healing circles centered on the Dancer and the partner. Overlapping circles can both heal the same target. |
| Shield Samba | Party mitigation in 30 yalms for 15s. Mitigates 10%, or 15% from level 98. |
| Improvisation | Applies a 15s regen, builds Rising Rhythm every 3s, and ends on movement, turning, or another action. Improvised Finish shields nearby party members for 5%, 6%, 7%, 8%, or 10% of max HP. |
| En Avant | Uses the native dash and charges. |

Party and partner Esprit use an estimated 20% chance to gain 10 per eligible action. Bots that have no observed offensive GCDs use a staggered 2.5s cadence while in combat with a targetable enemy. Waltz and regen use percentages of max HP because the simulator does not calculate healing from gear and stats.

Job Settings can seed Feathers, Esprit, a basic combo, cooldowns, carry-in buffs, Closed Position, and a Standard or Technical dance already in progress. The rotation also runs with the default starting state.
