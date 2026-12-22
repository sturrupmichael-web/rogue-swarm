# Rogue Swarm

A 3D swarm roguelite built in Unity 6 (URP), using monsters and spells from the D&D 5e SRD.

Design: [docs/DESIGN.md](docs/DESIGN.md). Plan: [docs/ROADMAP.md](docs/ROADMAP.md).

## Play it

Press **Play** in any scene. `GameBootstrap` builds everything in code, so there are no prefabs or scene setup yet.

You start in a sealed, randomly generated dungeon room. After 2 seconds goblins arrive in groups, then the rest surge in. Beat them all and the doors open. Each door says what kind of room is behind it, what you get for clearing it and how dangerous it is. Walk through one to go on. Every room holds more goblins than the last, and you keep your health, level and upgrades.

Room types only differ in danger and reward so far. Event, Shrine and Vault rooms are empty and just hand over their reward. The chain has no end yet.

- **Move:** WASD or arrow keys (or gamepad left stick), relative to the camera
- **Jump:** Space (or A / Cross). Clears goblins and floor cracks, but not orcs
- **Dash:** Shift (or right trigger). 5 units through enemies without taking damage. 2 charges, 2.5 seconds each
- **Slam:** dash while in the air. Drops you fast and knocks nearby enemies back
- **Perfect dodge:** dash just before a hit lands. Slows time and gives the charge back, at most once every 3 seconds
- **Cracks:** falling in costs 5 HP and puts you back on the last safe spot
- **Look:** mouse (or gamepad right stick). Esc frees the mouse, click to grab it again
- **Magic Missile** casts on its own at the nearest enemies you can see. Walls and pillars stop it
- Pick up **XP gems**; on level-up, choose 1 of 3 upgrades (click, press 1/2/3, or left / right and A on a gamepad)
- **R** (or Start / Menu) after dying or clearing a room: start the same run over from room 1
- **N** (or Select / View on a gamepad) at any time: rebuild with a new seed. This is a debug key
- **F1** (or d-pad down): turn enemies off or on, to just move around. Also a debug key
- **F2** (or d-pad up): beat the current room at once. Also a debug key

The seed is on the HUD. The same seed always gives the same rooms and doors.

## How it works

Scripts live in `Assets/Scripts/`.

- `Core/RunRng.cs`: all seeded randomness, with separate streams for layout, spawns, rewards and doors. Damage dice are not seeded.
- `Rooms/RoomShape.cs`: the walls of the room being played, from its `RoomGeometry`. `Distance(x, z)` is the single source of truth for walls. Positive is inside, negative is in a wall. `CrackDistance` does the same for floor cracks. There are no physics colliders.
- `Rooms/RoomBuilder.cs`: rolls a layout, checks every door can be reached, builds the walls, pillars and sealed doors.
- `Rooms/RoomChain.cs`: opens the doors and swaps in the next room while you are in the corridor. The next room is prepared on another thread.
- `Rooms/DoorOffer.cs`: what is behind each door, with the odds, rewards and danger.
- `Rooms/FlowField.cs`: guides the swarm to the player around walls.
- `Core/WorldTerrain.cs`: `Height(x, z)` is the floor height.
- `Enemies/EnemySpawner.cs`: runs the room's fight and moves the whole swarm in one loop.
- `Player/PlayerController.cs`: running, jump, dash, slam, falls and hits, with all the movement numbers at the top.
- `Core/TimeControl.cs`: the only place that changes `Time.timeScale`. Use it for anything that pauses or slows the game.
- `Core/Pool.cs`: enemies, missiles and gems are reused instead of destroyed.

Four checks are in the **Rogue Swarm** menu: **Check 20 Rooms** tests the generator, and **Play Test Bot** plays by itself for about 1.5 minutes, looks for anything crossing a wall or getting stuck, and measures frame time. **Movement Test Bot** tries every move on keyboard and gamepad in about 30 seconds. **Room Chain Test Bot** plays 24 rooms in a row and looks for slowdown, leaks and visible jumps at the room swap.

## Monster and spell data

Monsters and spells are data files you can edit in the Inspector, no code needed.

- `Assets/Data/Monsters/` holds one file per monster: its SRD 5.1 stat block (CR, AC, hit dice, speed, attack and damage dice) plus gameplay numbers (move speed, size, color, XP). Max HP is the hit dice average, contact damage is the attack's average.
- `Assets/Data/Spells/Magic Missile.asset` sets the spell's damage dice (1d4+1), cooldown, darts, range and speed.
- `Assets/Resources/MonsterDatabase.asset` lists the monsters and spells. If it's missing, the game falls back to the built-in SRD numbers.
- Menu **Rogue Swarm > Generate SRD Assets** (re)creates the files. It also runs by itself the first time.

Right now a room only uses the database's **Horde Monster** (Goblin). The other ten (Kobold, Giant Rat, Wolf, Skeleton, Zombie, Orc, Hobgoblin, Gnoll, Bugbear, Ogre) are ready but don't appear yet, and their Unlock Time, Spawn Weight and Is Boss settings do nothing for now.

**Add a monster:** in `Assets/Data/Monsters`, select one, press Ctrl+D to duplicate, rename it and edit its numbers. Then select `Assets/Resources/MonsterDatabase` and drag the new file into its Monsters list.

## Credits

This work includes material taken from the System Reference Document 5.1 ("SRD 5.1") by Wizards of the Coast LLC, available at https://dnd.wizards.com/resources/systems-reference-document. The SRD 5.1 is licensed under the Creative Commons Attribution 4.0 International License, available at https://creativecommons.org/licenses/by/4.0/legalcode.
