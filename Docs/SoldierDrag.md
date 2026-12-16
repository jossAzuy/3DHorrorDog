# Dragging the wounded soldier (prototype)

The dog grabs a wounded soldier by the collar and drags him, walking backward like real rescue dogs. Carrying is not
realistic for a dog, and the dog pack has no carry/drag animation, so the drag is built from existing pieces.
Scripts: `Assets/Scripts/Dog/Abilities/DogDrag.cs` (on the Dog), `Assets/Scripts/Interactables/Draggable.cs` (on the body),
`Assets/Scripts/Editor/WoundedSoldierSetup.cs` (builds the soldier). Test setup: `Neighborhood_Greybox`, soldier on the
side street (33.5, 0, 21).

## How it plays

- Near the soldier's collar, in front of the dog: **E** (`[E] Drag the soldier`). Hiding and escaping win when
  one of them is in range.
- The dog lunges to the collar (0.3 s) and bites it; the camera swings around (0.75 s) to look over the soldier
  toward where the dog is going.
- **W** + mouse: the dog walks backward, facing the soldier, at 55% walk speed. No running or jumping; hiding and
  escaping are off. Neck bent down (body stays level), mouth slightly open.
- **E** lets go (also on death, or if the body gets stuck more than 1.2 m from the mouth).

## How it works

- **Reverse walk:** `Assets/DogAnimation/Animation_Dog_Game.controller` is a copy of the Synty controller (the
  original is untouched) with a `LocomotionSpeed_f` parameter (default 1) as the speed multiplier of the
  Locomotion state. DogDrag sets it to -1, so the walk plays backward. Only the neighborhood Dog uses the copy.
- **Pose:** DogDrag bends only the four neck bones down in LateUpdate (`headDownAngle`, 45 deg). The pack's
  `Advanced_Head` layer is NOT used: its head-down clip also bends the spine and legs, so the dog leaned forward.
  The mouth uses the pack's additive `Advanced_Mouth` layer.
- **Slope tilt:** `DogSlopeAlignment.IgnoreGroundUnder` = the dragged body, so its colliders never count as ground.
- **Backward movement:** `DogController.ExternalReverseFacing` (the dog faces away from where it moves;
  `TravelForward` = its back). `ThirdPersonCamera.TargetYawOffset` = 180 makes "behind the dog" mean in front of
  its face; `IgnoreCollisionsWith` stops the body from pushing the camera in.
- **Physics:** a kinematic Rigidbody follows the dog's jaw bone; a ConfigurableJoint (position locked, rotation free)
  holds the soldier's collar at it. The dog's CharacterController ignores the body's colliders while dragging.
- **Soldier:** the Kevin Iglesias male soldier (Human Soldier Animations FREE) in green, without the rifle, with a full
  ragdoll from Unity's Ragdoll Wizard (11 bodies, 65 kg; joints with projection, 16 solver iterations), low-friction
  physics material. Starts on his back in the T-pose with the arms lowered 35 deg (joint limits count from the starting
  pose). The dog pulls the chest body by a collar point at the base of the neck; the rest trails behind.
  Tools > Wounded Soldier > Add To Open Scene / Rebuild Prefab. Prefab in `Assets/Characters/WoundedSoldier/`.
- `DogController.ScriptedMoveInput` (world direction) replaces the keyboard for tests and cutscenes.
- In the test scene everything else is switched off (Dog: DogHiding, DogEscape, DogBark, ThreatFeedback, DogSmell
  components disabled; Stalker and ScentTrail_Owner objects inactive). Tick them back on to combine.

## Ideas to tune next

- Pull the camera back / higher while dragging; dog breathing hard, pauses to re-grip.
- Effort: slower uphill, over rubble; noise that attracts enemies; the soldier groans.
- Blood/wound details on the model; groaning; the head lolling more when pulled fast.
