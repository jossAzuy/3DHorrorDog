# Stalker enemy (prototype)

An enemy that patrols, chases the dog relentlessly when it sees it, and searches hiding spots when it loses it.
Built to test the hiding and escape mechanics. The model is a placeholder block figure.

## How it behaves

| State | What it does | How it ends |
|---|---|---|
| **Patrol** | Walks to random reachable spots around where it started (or its Patrol Points), pauses and looks around. | Sees the dog → Chase. Hears it → Investigate. |
| **Investigate** | Walks to where it heard the dog running (9 m, through walls) or walking (2.5 m). | Arrives → Search. |
| **Chase** | Runs at the dog (4 m/s; the dog runs at 4.5). After losing sight it keeps tracking the dog's real position for 2.5 s, so just turning a corner isn't enough. | Catches it, or reaches the last known position → Search. |
| **Search** | Looks around where it lost the dog, then checks the 2 nearest hiding spots (40% chance to find the dog in the right one). Gives up after 15 s. | Finds the dog → Caught. Gives up → Patrol. |
| **Caught** | Pulls the dog out of its hiding spot if needed, the dog dies, the screen fades, the dog respawns and the stalker goes back to its start. 4 s of grace after respawning. | → Patrol. |

**Seeing:** 14 m, 110° cone from 1.7 m eye height, blocked by walls, cars, fences... Within 1.8 m it notices the
dog in any direction. Far away it takes a moment to react (the % above its head).

**Hiding:**
- If it **saw** the dog get in (within 0.6 s), it walks straight to that spot and pulls the dog out.
- If not, it only finds the dog by chance while searching.

**Escape gaps:** they're narrower than its NavMesh, so it can't follow.
- If it saw the dog squeeze through, it walks around to the other side if there's a way.
- If there's no way around, it searches where it is.
- Classroom 203 in the school can only be entered through a gap, so it's a safe room.

## Barking (lure)

- The dog barks with the **left mouse button** (`DogBark`, 2 s cooldown). It stops and plays the bite attack as the
  bark; the sound (`Assets/Audio/bark.wav`) and the noise happen when the bite starts.
- The stalker hears a bark within 20 m, even through walls. It hurries there (3 m/s) and searches the spot, so you can
  bark, then sneak past while it goes to check (like a flare).
- If it is still on the dog's trail in a chase, the bark changes nothing.
- A bark from a hiding spot gives the spot away (only if `canBarkWhileHidden` is on).

## Player feedback (ThreatFeedback, on the Dog)

- **Chase:** red pulsing screen edges, stronger and faster when the stalker is close. They fade out when the chase
  ends, so the player knows it stopped pursuing.
- **Hunting:** faint amber edges while it investigates or searches.
- **Instinct:** when it hears a bark, a soft flash and a marker over the stalker for 2.5 s, shown through walls and
  at the screen edge if it's off screen.
- **Sounds:** `enemy.wav` loops during a chase and fades in and out with the red; `instinct.wav` plays with the
  instinct cue.

## Scripts

- `Assets/Scripts/Enemies/Stalker.cs`: the AI (NavMeshAgent). Every number above is an Inspector setting with a tooltip.
  Events for future systems: `OnStateChanged`, `OnCaughtDog`, plus `CurrentState`, `CanSeeTarget`, `LastKnownPosition`.
- `Assets/Scripts/Editor/StalkerSetup.cs`: menus **Tools > Stalker > Add To Open Scene** and **Rebuild Prefab**.
- `Assets/Enemies/Stalker/`: prefab and materials.
- `DogHiding.ForceExit()` was added so the stalker can pull the dog out.

## Setup

- Run **Tools > Stalker > Add To Open Scene**, then save the scene.
  - It spawns at the far end of the corridor (school), down the main street (neighborhood), or 12 m in front of
    the dog in other scenes.
  - Rebuilding a greybox scene removes it, so run the menu again.
- No NavMesh baking needed. When Play starts it builds one from the scene's colliders (~50 ms), with a 0.4 m radius
  (escape gaps stay blocked) and a 0.3 m step (it can't climb onto tables or cars).
- To change the look, replace the children of `Model` in the prefab. Keep the root's collider and NavMeshAgent.

## Debug

- The state is shown above its head (`showDebugState`).
- `logStateChanges` prints transitions to the Console.
- Select it in the Scene view to see its view cone, its close-sense radius and its hearing radius.

## Ideas for later

- Real model and animations (walk/run, look around, grab), footsteps, breathing, chase music.
- Smell trail for the dog; a real bark sound and animation.
- Peeking: right now it can see through an escape gap's opening if the angle lines up.
- Doors it can bash, more than one stalker, patrol routes per level.
