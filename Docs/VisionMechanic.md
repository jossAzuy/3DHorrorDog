# Vision (prototype)

The dog's eyes, based on how dogs really see. Scripts: `Assets/DogVision.cs` (on the Dog) and
`Assets/MotionTarget.cs` (on anything whose movement the dog should notice; every Stalker gets one at runtime).
Set up only in `Neighborhood_Greybox` for now.

## How it plays

- **Dog colors (always on):** dogs see blue and yellow, not red/green. A channel mixer turns reds and greens
  brownish/olive, blues stay. The stalker's red eyes look yellowish to the dog.
- **Distance blur (always on):** dogs see less sharply; things past 12 m get soft, fully blurry at 35 m.
- **Motion (always on):** dogs notice movement very well. A moving `MotionTarget` in view (in front of the camera,
  within 25 m, not behind a wall) lights up with a pulsing pale-yellow glow; standing still, it fades away after
  0.8 s. A still stalker blends into the scene - the horror is in not seeing it until it moves.
- **Focus (hold V):** the dog stops and stares. Eyes adapt to the dark (+0.8 exposure), the blur moves out to
  35 m, a tighter vignette, and it notices slower movements (0.05 m/s instead of 0.35) up to 45 m.

## How it works

- Two runtime URP Volumes: "DogEyes" (priority 90, always weight 1: channel mixer + Gaussian depth of field) and
  "DogFocus" (priority 95, weight = focus: exposure, contrast, sharper depth of field, vignette). Smell vision
  (priority 100) still goes on top.
- Glow: `MotionTarget.BuildShells` copies each MeshRenderer as a slightly bigger child ("MotionShell") with an
  additive URP Unlit material; DogVision sets its color/strength each frame. Only MeshRenderers (not skinned meshes).
- `MotionTarget`: color, sensitivity (2 = small movements show), shell scale. `DogVision.OnNoticedMotion` fires
  when the dog starts noticing a target. `DogVision.SetFocus(bool)` focuses from scripts.
- Focus and smell both slow the dog through `DogController.ExternalSpeedMultiplier`; focus wins while held and
  hands the speed back to smell when released.

## Ideas to tune next

- Wider field of view, or motion seen at the screen edges first (dogs' wide peripheral vision).
- Better night vision than people: darker levels (the metro) brighter for the dog, plus eye-shine on animals.
- A sound or ear twitch when the dog notices motion; the dog's head turning toward it.
- Motion glow strength by how far into the periphery the target is.
