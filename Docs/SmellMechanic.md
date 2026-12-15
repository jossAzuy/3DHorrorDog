# Smell (prototype)

The dog's sense of smell: follow scent trails to things the owner left behind, and see where the enemy has been.
Scripts: `Assets/Scripts/Dog/Abilities/DogSmell.cs` (on the Dog), `Assets/Scripts/Interactables/ScentTrail.cs` (one per trail). Set up only in
`Neighborhood_Greybox` for now.

## How it plays

- Hold **right mouse** to sniff (`holdToSniff` off = press to toggle).
- **Smell vision:** the world dims, loses most of its color and gets a dark vignette (a URP Volume made at runtime,
  priority 100, blended in 0.35 s).
- **Scent trails:** glowing wisps appear along the part of each trail within 16 m of the dog, at nose height. They
  drift toward the source, so the direction is readable, and fade with distance. They linger ~2 s after you stop.
- **Source plume:** a column of wisps rises from the end of each trail, shown up to 45 m away.
- **Found:** walking within 1.5 m of the source shows "Found: <name>" and hides the trail
  (`ScentTrail.OnFound` / `ScentTrail.OnAnyFound` for scripts).
- **Enemy scent:** where each Stalker walked in the last 25 s shows as red wisps (older = fainter), drifting the way
  it went. Works while hidden, so the dog can sniff from under a car.
- The dog walks at 55% speed and can't run while sniffing. A sniff sound plays every 1.1 s (generated at runtime if
  `sniffClip` is empty).

## Setup

1. Add `DogSmell` to the Dog.
2. Make an empty object, add `ScentTrail`, and add child objects as points in order (Point_0, Point_1, ...).
   The last point is the source. Put a visible object there (the test scene uses a red "scarf").
3. Set the trail's name, color and strength. The gizmo shows the path and the find radius.

The test trail in the neighborhood (`Smell/ScentTrail_Owner`) starts next to the dog spawn, goes east along the
sidewalk, south down the side street and west into the alley, to `Owner_Scarf`.

## Notes

- Smell vision desaturates everything, the wisps too. Each scent color gets its own particle material with the
  color pushed away from gray by the same amount, so gold and red still read on screen (`saturation`, `glow`).
- Wisps and the vision volume are separate scene objects (not children of the Dog), because DogHiding hides every
  renderer under the Dog.
- Needs the URP "Particles/Unlit" shader; in a build, make sure it isn't stripped (reference it from a material).

## Ideas to tune next

- Sniff animation (head down) and a camera dip while sniffing.
- Scent that fades over time (old trails weaker), wind, scent blocked by water.
- Stalker reacts to the dog sniffing nearby (snuffling noise).
- Hint toward the nearest trail when nothing is in range.
