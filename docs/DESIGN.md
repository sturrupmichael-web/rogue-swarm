# SwarmRogue design

## Pitch
A 3D swarm roguelite in a dungeon with no last floor. Fight through sealed rooms, choose the next door, beat a boss, then leave with your loot or go deeper. PC only, mouse and keyboard or gamepad.

## Pillars
- Combat rooms last 60-90 seconds and end in a decision.
- Doors show room type, reward and danger before you commit.
- Enemies eventually outgrow the player, so every run ends.
- Main weapons auto-fire. Player skill is moving, dodging and one aimed ability.
- Events use a visible d20 roll.

## Run structure
- Floor = 7 rooms: opening fight, 4 chosen rooms, rest or merchant, boss.
- After a boss: take the stairs to the next floor, or move on, which ends the run and keeps 100% of shards. Dying keeps 50%.
- Combat room phases: Seal (2 s) > Wave (60% of budget) > Twist (one change to the room) > Surge (the rest) > Clear (gems fly in, reward, doors open).
- A room ends when its monster budget is dead, not on a timer.
- Bosses change behavior at 66% health (summon) and 33% (reshape the arena).

## Floor themes, repeating in order
1. Goblin Warrens: goblins, wolves, hobgoblins. Boss: bugbear chief
2. Crypt: skeletons, zombies, ghouls. Boss: wight
3. Orc Stronghold: orcs, worgs, ogres. Boss: minotaur
4. Dragon's Vault: kobolds, animated armor. Boss: young red dragon

From floor 5, and every 4th floor after, add a permanent dungeon rule (elites in pairs, healing halved, dead enemies explode).

## Rooms (weights for the 4 chosen rooms)
Swarm 40, Elite 15, Event 15, Cursed 10, Shrine 10, Vault 10. Merchant or Rest is room 6. Boss is room 7.
- Never show the same type twice in one set of doors.
- At least one door is always a fight.
- Never two non-combat rooms in a row before room 6.

## Movement
- Dash: 5 units, through enemies but not walls, no damage taken. 2 charges, 2.5 s each.
- Jump: clears goblins, cracks and low rubble, but not orcs or ogres.
- Slam: dash while airborne. Drops down, knocks enemies back, costs a dash charge.
- Aimed ability: fires at screen center, then recharges.
- Perfect dodge: dash just before a hit. Slows time for 0.5 s and refunds the charge.

## Characters
- Wizard: Magic Missile, aimed Fireball. Dash becomes a longer teleport that crosses pits.
- Barbarian: sweeping greataxe, aimed returning axe. Higher jump, heavy slam damage.
- Rogue: short-range daggers, aimed fan of knives. 3 dash charges; a perfect dodge makes the next hit critical.

## Scaling (starting values, untested)
- Enemy HP x 1.2^(floor-1). Enemy damage x 1.1^(floor-1).
- Max alive: 60 + 30 per floor after the first, capped at 400.
- Room budget: 30 + 6 x (rooms already entered). Monster cost = its XP value.
- Upgrade caps: weapon cooldown no lower than 0.35 s, move speed no higher than 9.

## Between runs
Shards unlock variety (spells, boons, events, rooms, characters), not raw power. A daily seed gives everyone the same dungeon.

## Generation
- Only one room exists at a time, built at the world origin. A short corridor hides the swap.
- Same run seed + floor + room number = same room.
- Rooms are smooth, never blocky.

## Licensing
Only use monsters and spells from SRD 5.1. Keep the README attribution.
