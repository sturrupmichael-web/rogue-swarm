# Rogue Swarm

A 3D swarm roguelite built in Unity 6 (URP), using monsters and spells from the D&D 5e SRD.

## Phase 1: gray-box loop

Press **Play** in any scene. `GameBootstrap` builds the whole test level in code, so there are no prefabs or scene setup yet.

- **Move:** arrow keys (or WASD / gamepad left stick), relative to the camera
- **Look:** mouse (or gamepad right stick). Esc frees the mouse, click to grab it again
- **Magic Missile** casts on its own at the nearest enemies
- Pick up **XP gems**; on level-up, choose 1 of 3 upgrades (click, or press 1/2/3)
- **R** restarts after you die
Scripts live in `Assets/Scripts/`.

## Phase 2: SRD data layer

Monsters and spells are data files you can edit in the Inspector, no code needed.

- `Assets/Data/Monsters/` holds one file per monster: its SRD 5.1 stat block (CR, AC, hit dice, speed, attack and damage dice) plus gameplay numbers (move speed, size, color, XP, unlock time, spawn weight, boss flag). Max HP is the hit dice average, contact damage is the attack's average.
- `Assets/Data/Spells/Magic Missile.asset` sets the spell's damage dice (1d4+1), cooldown, darts, range and speed.
- `Assets/Resources/MonsterDatabase.asset` lists which monsters and spells the game uses. If it's missing, the game falls back to the built-in SRD numbers.
- Menu **Rogue Swarm > Generate SRD Assets** (re)creates the files. It also runs by itself the first time.
- Monster lineup: Goblin (0:00), Kobold (1:00), Giant Rat (2:00), Wolf (3:00), Skeleton (4:00), Zombie (5:00), Orc (6:00), Hobgoblin (7:00), Gnoll (8:00), Bugbear (9:00). An **Ogre** boss arrives every 5 minutes, and a goblin ring-horde every 2 minutes.

**Add a monster:** in `Assets/Data/Monsters`, select one, press Ctrl+D to duplicate, rename it and edit its numbers. Then select `Assets/Resources/MonsterDatabase` and drag the new file into its Monsters list.

## Credits

This work includes material taken from the System Reference Document 5.1 ("SRD 5.1") by Wizards of the Coast LLC, available at https://dnd.wizards.com/resources/systems-reference-document. The SRD 5.1 is licensed under the Creative Commons Attribution 4.0 International License, available at https://creativecommons.org/licenses/by/4.0/legalcode.
