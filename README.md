# Rogue Swarm

A 3D swarm roguelite built in Unity 6 (URP), using monsters and spells from the D&D 5e SRD.

## Phase 1: gray-box loop

Press **Play** in any scene. `GameBootstrap` builds the whole test level in code, so there are no prefabs or scene setup yet.

- **Move:** WASD, arrow keys, or a gamepad left stick
- **Magic Missile** casts on its own at the nearest enemies
- Pick up **XP gems**; on level-up, choose 1 of 3 upgrades (click, or press 1/2/3)
- **R** restarts after you die
- Goblins from the start, Skeletons at 1:00, Zombies at 2:00, Orcs at 4:00, plus a goblin horde every minute

Scripts live in `Assets/Scripts/`.

## Credits

This work includes material taken from the System Reference Document 5.1 ("SRD 5.1") by Wizards of the Coast LLC, available at https://dnd.wizards.com/resources/systems-reference-document. The SRD 5.1 is licensed under the Creative Commons Attribution 4.0 International License, available at https://creativecommons.org/licenses/by/4.0/legalcode.
