# Combat zone greybox (rescue test)

Block-only test level for the rescue loop: find the wounded soldier and drag him back to the extraction point.
Scene `Assets/Scenes/CombatZone_Greybox.unity`, built by `Assets/Scripts/Editor/CombatZoneGreyboxBuilder.cs`
(**Tools > Combat Zone Greybox > Build Scene**, from a scene with the Dog, e.g. Neighborhood_Greybox: the Dog, Main
Camera, light and volume are copied from it). Rebuilding overwrites the scene: change the layout in the builder.
Materials in `Assets/Greybox/CombatZone/`.

## Layout (48 x 44 m, walled in; X west to east, Z south to north)

- **Safe zone** (south-west, x 0..16, z 0..12): sandbag walls with one exit north (x 11..14), tent, crates and the
  **extraction pad** (7, 6.5), radius 3 m, with a green beacon column visible over the ruins. The dog starts here.
- **Rubble street** (x 17..27) north from the cross street: car wrecks (burning), a sandbag barricade with a single
  gap on the west side (x 17..21.5, z 23.5), a debris heap, concrete barriers, tank traps.
- **Ruins**: two on the west side, a warehouse south-east, and the **soldier's building** north-east (x 30..46,
  z 27..42): west door (z ~34) -> front room -> inner door (x 37, z ~35) -> back room, where the soldier lies
  (41, 0, 35), head toward the door. Walls are broken pieces of random height (seeded, same every rebuild),
  rubble heaps block holes, collapsed slabs lean inside.
- **Yard** between the eastern ruins: a tank-trap field, a crater, a wrecked truck.
- Linear fog (10..55 m), orange fire lights at the wrecks and in the soldier's building.

Route back (tested): soldier -> inner door -> west door -> street -> barricade gap -> past the wreck -> cross street
-> safe-zone exit -> pad. About 50 m; ~60 s of dragging at 55% walk speed.

## ExtractionPoint.cs

On the pad. Completes when the target Draggable's grip point is inside `radius` (`mustBeDragged` off by default).
On completion the dog lets go, the body can't be grabbed again (`lockBodyOnExtract`) and "SOLDIER EXTRACTED" shows.
A small objective line at the top: "Find the wounded soldier" -> "Drag him to the extraction point (N m)" ->
"Soldier extracted". Events `OnExtracted` / static `OnAnyExtracted`, `IsComplete`, `ResetObjective()`.

## The Dog in this scene

Copied from Neighborhood_Greybox: DogDrag on, the other systems off (DogHiding, DogEscape, DogBark, ThreatFeedback,
DogSmell). No enemies yet.

## Ideas next

- Threat: a stalker / patrol that hears the drag; dragging is slow and loud, the dog can't hide while dragging.
- Smell to find the soldier (blood scent trail), hearing (his groans) instead of knowing where he is.
- Effort: slower over rubble, rests; the soldier's condition (time limit, bleeding).
- Real art: ruined building kit, soldier model with a ragdoll.
