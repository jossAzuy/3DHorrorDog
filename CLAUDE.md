# 3DHorrorDog - project notes for Claude

Third-person horror game (PSX look) in **Unity 6**: you play a dog searching for its owner,
starting in a neighborhood and going down into an abandoned metro. Planned demo mechanics:
smell (tracking, prototype in), hearing (detect threats), bark (distract / gives you away); later digging and camouflage.

Dog model and animations: **Synty POLYGON Dog Pack** (Animator params: `Movement_f` 0/0.5/1 = idle/walk/run,
`TurnAngle_int`, `Jump_tr`, `Sit_b`, `Sleep_b`, `ActionType_int` (4 = dig, 8 = pee, 9 = poop, 10 = shake),
`AttackReady_b`, `AttackType_int`, `Death_b`, `Blink_tr`).

## Conventions (keep these)
- **No namespaces** in gameplay scripts, no `AddComponentMenu` paths.
- Scripts use **CRLF** line endings.
- Input: legacy `Input` in DogController (Active Input Handling = Both); the camera reads the new Input System when available.
- Each feature gets an Inspector toggle/setting with a tooltip; defaults should work without editing the scene.
- Remember: changing a default value in code does NOT change values already saved on scene objects - tell the user.
- The Polygon demo scripts (`POLYGON_DogAnimationController`, dog switcher with arrow keys) should not be in the scene.

## Git conventions
- Commit messages follow **Conventional Commits**: `type(scope): short summary` - imperative, lowercase, no period, ~70 chars.
  Optional body after a blank line explains what and why.
- Types: `feat` (new mechanic/content), `fix` (bug fix), `level` (scenes, greyboxes, level layout), `art` (models,
  materials, textures, animation, audio), `refactor` (code change without behavior change), `perf`, `docs`,
  `chore` (packages, project settings, tooling).
- Scope (optional) = the system touched: `dog`, `camera`, `hiding`, `escape`, `slope`, `school`, `neighborhood`, `editor`...
  Examples: `feat(hiding): add hiding spots under cars`, `fix(camera): stop judder when panning`,
  `level(school): add furniture and escape gaps`, `art(dog): change Labrador texture tiling`.
- **`develop`** = day-to-day testing branch; **`main`** = builds and major releases only.
- Branches: `feature/...`, `fix/...`, `chore/...`, `level/...`, `docs/...` from `develop`; merge into `develop` through a
  pull request (`--base develop`; title = the main commit's summary). `develop` goes into `main` only for a build or
  release, when the user asks.

## Unity Editor bridge (use it)
- The Unity CLI (`C:\Users\jossc\AppData\Local\Unity\bin\unity.exe`) + `com.unity.pipeline` package let Claude drive the
  **open Editor** directly: read the Console, check compiles, enter/exit Play mode, inspect or change scene objects
  (`unity command script eval '...'`). Prefer this over hand-editing scene/prefab YAML and over asking the user to report.
- Always pass `--project-path "C:/Users/jossc/Documents/GitHub/3DDogHorror"` and `--caller plugin --skill unity-cli`.
- Start with `unity status` (state must be `ready`) and `unity command console status` (save the cursor; never `console clear`).
- If it reports `STATUS_PIPELINE_LOAD_PENDING` / not ready: ask the user to click into the Unity window, then
  `unity status --until-ready`. Compile errors put the Editor in Safe Mode, where the bridge can't connect.
- Input (WASD, mouse) still needs the user; the bridge can't play the game for them.

## Scene setup
`Dog` (root, **scale 0.7**: CharacterController, DogController, DogSlopeAlignment, Animator with **Apply Root Motion ON**)
- CharacterController: Height 0.8, Radius 0.3, Center Y 0.44 (values are local, scaled by 0.7). Capsule bottom = Center Y - Height/2;
  a LOWER Center Y puts the capsule further below the pivot, so the dog stands HIGHER. Measured: Center Y 0.5/Height 0 ->
  sank 0.11 m; 0.36 -> floats 0.06 m; 0.28 -> floats 0.11 m. Feet on the ground: Center Y ~0.44
  (= Height/2 + SkinWidth/scale). Snap To Ground hides small floats but uses up Max Snap Down.
- `base_joint` -> `root_joint` -> spine / legs / tail bones (skeleton)
- `mesh` (skinned mesh), `Mouth` (empty)
`Main Camera`: ThirdPersonCamera (target = Dog).

## Scripts layout (`Assets/Scripts/`)
- `Dog/Core`: DogController, DogRootMotionRelay, DogSlopeAlignment, DogTailWag (movement, animation, body).
- `Dog/Abilities`: DogBark, DogSmell, DogListen, DogHiding, DogEscape, DogDrag, DogCrouch, DogPlayDead (one script per mechanic).
- `Camera`: ThirdPersonCamera. `Enemies`: Stalker, StalkerProfile, EnemySoldierAnimator, EnemySleepVisual. `UI`: ThreatFeedback, RescueHud.
  `Audio`: Footsteps, GameAudio (mixer routing/volumes).
- `Interactables` (placed in the level): HidingSpot, EscapePassage, Draggable, ScentTrail, ExtractionPoint.
- `Level` (mission flow): MissionDirector, Checkpoint, SafeZone, OneWayGate, DogDeath; RuinedWall + RuinedWallKit (ruins tool). `Hazards`: ShellingZone,
  MachineGunNest, HazardFx (generated sounds, effect material).
- `Editor`: greybox builders and setup menus (must stay in a folder named `Editor`).
- New scripts go in the matching folder. Move scripts **inside Unity** (or with their `.meta`), never alone: the `.meta`
  GUID is what scenes and prefabs reference.
- Mechanics are set up and tested only in the scene open in the Editor (`CombatZone_Greybox`; the vertical slice
  `VerticalSlice_Greybox` is generated from it, see below), not in every scene.

## Scripts and current behavior

### DogController.cs
- CharacterController movement, gravity, jump with coyote time, slide on slopes steeper than Slope Limit, pushes Rigidbodies, `AddImpulse` knockback, `Die` / `Respawn` / `Teleport`.
- Step edges (curbs) are not steep slopes: when the ground sphere cast hits an edge with a steep normal, `IsStepEdge` raycasts
  just past it; a flat surface there = ground (before this fix the slide pushed the dog back off 0.12 m curbs).
- Direction: camera-relative. **AD Input Mode**: Turn Camera (A/D rotate the camera, the dog follows) / Camera Relative / Disabled (user uses **Disabled**: mouse steers).
- **S is disabled** (`enableBackwardInput = false`).
- **Recenter on start**: on every fresh press of W, if the camera isn't behind the dog (Recenter Angle = 0 -> any angle), the camera swings behind the dog and the dog walks straight. The dog must **never turn its body to start walking** - the user explicitly wants camera repositioning instead of body rotation.
- **Body probes** (`bodyProbes`, on; added 2026-12-17): the capsule (radius 0.21 m world) leaves the head ~0.4 m
  outside it, so the snout sank into walls/enemies. Spheres on `Mouth` (0.09), `neck_C0_2_joint` (0.12) and
  `tail_C0_0_joint` (0.1), swept from the capsule axis to the bone after each Move, push the dog back out (ignores
  triggers, ground-like normals, loose props < 20 kg and the dragged body); a push against the travel direction
  counts as a wall ahead (idle animation). Measured: snout 0.26 m inside a wall / the sentry before, 0.09 m short after.
- **Turn away when blocked** (`turnAwayWhenBlocked`, on; added 2026-12-17): if a fresh W press would recenter the
  camera but something solid is within `blockedCheckDistance` (1.2 m, capsule cast; ignores triggers, the ground,
  loose props under 20 kg and the dragged body) straight ahead, and the camera looks at least `turnAwayMinAngle`
  (45 deg) away from the dog's facing, the dog turns toward the camera instead (at `turnAwaySpeed` 0.15 of walk
  speed until within 20 deg), so the player can back away from a sleeping enemy or a wall. Elsewhere the recenter
  rule above still applies. Tested: blocked 0.9 m in front of the sentry and 0.7 m from a wall, clear at 1.6 / 1.4 m.
- **Ledge support** (`keepBodyOnLedges`, on; 2026-12-18): the capsule (radius 0.21 m) sits under the middle of a ~1 m
  dog, so it stood on edges with half the body in the air. After each Move, rays under the front paws, middle and rear
  paws (`pawReach` 0.27 / 0.23 m) look for ground within `ledgeDropTolerance` 0.25 m below the feet (above step
  height: stairs, curbs, ramps don't count). Still dog with one end over a drop: steps back at `ledgeStepBackSpeed`
  0.9 m/s. Nothing under the middle, or both ends over a drop: slips off at `ledgeSlipSpeed` 1.8 m/s, counted as
  airborne (`_slippingOffEdge`, so gravity acts), same direction until it has dropped 0.15 m (else it flip-flopped
  with the step back), 1 s safety. The push is a velocity added to the main Move (a separate tiny Move couldn't get
  the capsule off a rim). Moving dogs aren't stopped at edges (they walk off). Hooks: `FrontSupported`,
  `MiddleSupported`, `RearSupported`. Tested on runtime boxes: front / rear over the edge -> back on (front paws at
  the edge); middle past the edge, crosswise on a 0.3 m wall -> falls off; along the 0.3 m wall, box middle, 20 deg
  ramp, 0.12 m curb, open-street walk/run -> untouched.
- **Slide along walls** (`slideAlongWalls`, on; 2026-12-18): walking into a wall at an angle, the snout probe pushed
  the dog back and counted as a wall ahead (idle animation): it looked stuck (30 deg: 0.24 m/s, idle 92%; 45+ deg
  ~0). Now a capsule cast along the wanted direction (`wallSlideDistance` 0.5 m, from step height up, ignores ground,
  triggers, props < 20 kg) bends it along the wall, fully within the first third of the distance, so the dog turns
  parallel and walks beside it; speed x `wallSlideSpeedLoss` (0.5) of the lost component. Steeper than
  `wallSlideMaxAngle` (70 deg) it stops as before. Off while dragging (reverse facing) or airborne.
  `WallSlideAmount` 0..1. Measured on a straight wall: walk 15/30/45/60 deg -> 1.38/1.46/1.33/1.16 m/s (walk 1.6),
  run 30/60 -> 4.08/3.27 m/s, idle 0%, facing parallel, snout never in the wall; 75 deg still stops.
- `minSpeedWhileTurning` (0.5): the dog keeps walking in an arc while turning, so it never looks frozen.
- `BlockActions(owner, bool)` / `ActionsBlocked`: a mechanic that owns the dog (sniffing) stops every other mechanic
  from starting; each ability checks it in its start condition, DogController in sit/sleep/actions. New abilities
  must check it too.
- Root motion: Apply Root Motion stays ON; `OnAnimatorMove` (via `DogRootMotionRelay` if the Animator is on a child) reads `animator.deltaPosition` without applying it. **Root Motion Mode**: Code Driven (Walk/Run Speed) or Animation Driven (speed from the clip, smoothed by `rootMotionSmoothing`, falls back to code speed if clips report no root motion).
- `Movement_f` is driven by the **wanted** speed (not actual velocity - that deadlocked Animation Driven mode). A wall check sets it to idle only for head-on walls **taller than Step Offset**.
- `showDebugInfo` overlay (top-left).
- **Jump animation sync** (`syncJumpAnimation`, on): the physics jump starts at once, so the jump clip (Standing / Walking /
  Running_Jump, picked by Movement_f) starts at its takeoff frame, skipping the 0.4 s crouch; its in-air part is scaled
  with `JumpSpeed_f` (speed parameter on the jump states, only in `Animation_Dog_Game.controller`) to last as long as the
  physics jump; near touchdown it holds until the dog lands; landing early (onto a box) skips to the touchdown.
  Airborne times per clip: `standingJumpAirborne` / `movingJumpAirborne`. `RequestJump()` jumps from scripts.
- Falls (walking off a ledge, or still airborne after a jump): the Walking_Jump clip held on its legs-tucked frame
  (`fallPoseTime`), then its landing. The pack's Falling / Landing_* clips are NOT used: they rely on vertical root
  motion (which DogController ignores), so here they sink into or float above the ground. `Grounded_b` is kept true.
  With the original Synty controller (no `JumpSpeed_f`) jumps still sync their start/landing but not the duration, and
  there is no falling pose.
- **Landing recovery** (`waitForLandingAnimation`, on; 2026-12-18): no new jump while the dog is on the ground and the
  animator is still in (or blending into) a Jump state, i.e. the landing of the jump/fall clip is playing; capped at
  `landingRecoveryMaxTime` 0.5 s after touchdown. The running jump clip blends out to Locomotion 0.13 s after
  touchdown (over 0.45 s), so the blend out counts as landing until `landingBlendOutPortion` (0.6) of it is done.
  `jumpBufferTime` 0.3 s: a press during the landing (or just before touchdown) jumps as soon as it's allowed.
  Measured (next jump after touchdown, before -> after): standing 0 -> 0.29 s, 3 m fall 0 -> 0.30 s, walking
  0 -> 0.50 s (cap), running 0 / 0.14 -> 0.41 s. `ScriptedRun` (with `ScriptedMoveInput`) runs from scripts/tests.
- **Landing on contact** (`landOnContact`, on; 2026-12-18): the ground check reaches ~0.25 m below the dog (it mixes
  the controller's local sizes with the 0.7 scale; that reach keeps the dog glued to stairs/slopes while walking, so
  it was left alone). Coming down from the air, the dog now lands only on `controller.isGrounded`; before, the landing
  started 0.24 m up and the body slid down at the grounded -2 m/s while the landing clip already played.
  `InJumpAnimation` = the animator is in / blending with a Jump state.

### ThirdPersonCamera.cs
- Orbit around a pivot above the dog; optional mouse-wheel zoom (`enableZoom`); sphere-cast collision.
- Smoothing: rotation sharpness, `lookInputAveraging` (0.04 s, fixed pan judder), **horizontal follow 0 / vertical follow 0.1** (horizontal lag caused wobble while walking).
- `AddYaw`, `RecenterBehindTarget` (eased speed, ends only when fully aligned; mouse can't interrupt by default: `mouseCanInterruptRecenter = false`).
- **Tight spaces** (fixed 2026-12-17): the shoulder offset (0.25 m) and squeeze rise move the collision cast's start
  away from the pivot; next to a wall (on the shoulder side, ~0.4 m) that start touched the wall, the cast missed it,
  the camera collapsed to 0.3 m, rose, faded the dog and cut into the wall. Now the offset is shrunk to what fits
  (sphere cast from the pivot, `_offsetScale`, eases back at 2/s). The camera's near clip is set to `nearClipPlane`
  0.05 on start (0.3 made the screen corners reach ~0.46 m, past the 0.2 m collision sphere). The squeeze rise
  stops at `squeezeMaxPitch` 55 deg (it used to add 30 to any pitch, up to near top-down).
  Running past a corner/block with the camera on its side pulled the camera to 0.6-0.8 m, which set off the rise
  (40 deg) and the fade (up to 100%): the rise now needs a slow dog (`squeezeMaxDogSpeed` 0.8 m/s) squeezed for
  `squeezeDelay` 0.3 s, and the fade starts closer (0.75 -> 0.4 m; scene values updated). Measured: corner runs keep
  pitch 12, fade <= 0.37; standing nose to a wall still rises to 42 deg (fade 0.64).
- **Climb over low obstacles** (`climbOverObstacles`, 2026-12-17): when the camera doesn't fit (or can't see the
  dog's chest) at the current angle, it tries tilting up in 8 deg steps (up to `climbMaxPitch` 65) with the orbit
  point rising `climbLiftPerDegree` 0.012 m per degree above 10, and takes the angle with the most room (up to
  `climbMinDistance` 1.1 m) and a clear view; tilts up fast (`climbSharpness` 20), holds `climbReleaseDelay` 0.5 s,
  settles slowly. `collisionRecoveryDelay` 0.3 s before moving back out (no pumping past edges). The shoulder
  offset now keeps a 0.25 m margin from walls (it left the cast scraping the wall). Tested in an inner corner
  (wreck 1.4 m + wall 1.1 m, dog 0.45 m from both), 360 deg sweeps at pitch -10/12/30/45: before, 1.2 m jumps,
  0.3 m, dog fully faded; after, no jumps, >= 0.83 m, no fade. Known: some angles show the dog partly behind an
  obstacle edge; stopping at the tightest angle can still pull the camera in. Tall walls still use the squeeze rise.
  New camera fields keep their old in-memory value in an open scene: set them on the camera when changing defaults.
  **Only over low obstacles** (`climbOnlyOverLowObstacles`, on; fix 2026-12-20): turning into a hallway left the
  camera diagonal behind the dog, the cast toward it hit the side wall and the climb tilted it to 60 deg pitch (a
  steeper angle "fits" because the cast travels less sideways), and it stayed there down the hallway. Now the climb
  only starts if something blocking the camera (the cast back, or the line of sight to the chest) is lower than the
  highest the camera could rise (orbit point + climb lift + `climbMinDistance` at `climbMaxPitch`, ~2.4 m): the
  blocker must not fill that height just behind where it was hit. Tall walls pull the camera in (Cinemachine) and
  the squeeze rise still works for a still dog. Measured (dog turning into a hallway, 3 m walls): 1.4 m wide climb
  48 -> 0-7 deg, pitch avg 30-46 -> 12-13; with doorways 48 -> 0; 2 m wide 3 -> 0. Low corner (1.4 + 1.1 m) sweeps
  unchanged (climb 48, >= 1.1 m); tall 3 m corner climbs ~16 instead of 48 (squeeze rise to 55 deg, 0.5 m).
  **Shoulder offset near openings** (fix 2026-12-20): running into a short narrow opening (e.g. 1.3 m beside a
  pillar) the shoulder offset snapped to 0 the frame the opening's side came within the 0.25 m margin: a sideways
  jerk of 0.12-0.25 m. Now only the part that would put the offset point inside the wall goes at once; the margin
  part shrinks at `offsetShrinkSpeed` (3/s, margin `offsetWallMargin` 0.25), and walls `offsetLookAhead` (0.3 s)
  ahead along the dog's movement start it early. Measured (running in, 1.3 m opening): 0.12-0.25 -> 0.03-0.11 m per
  frame; walking any opening <= 0.18; corner sweeps unchanged. Known: a 0.9 m opening entered off-center while
  running still pulls the camera in (0.5-0.8 m, jumps up to 0.7 m): the collision sphere doesn't fit behind the dog.
  **Hold the offset while blocked** (`holdOffsetWhileBlocked`, on; 2026-12-20): running out of a very short narrow
  gap (the user's test: 0.52 m between two 2.1-3 m pillars, 0.35-0.6 m deep, at the spawn of CombatZone_Extended)
  the offset grew back as soon as the pivot was clear, while the camera was still in the gap: the cast hit a pillar,
  the pillars counted as "low" (below the ~2.4 m the climb can reach) and the climb tilted the camera to 40-55 deg
  within a few frames (jumps 0.76 m). Now the offset only grows while that doesn't shorten the cast back. Measured
  (3 runs + 1 walk each): off = climb 28-43 in 2 of 3 runs; on = pitch 12, climb 0, <= 0.06 m/frame.
  **Ignore brief blocks** (`ignoreBriefBlocks`, on; 2026-12-20, the user asked the camera to "ignore" such spots):
  while the dog moves faster than `briefBlockMinSpeed` (0.8 m/s), a block of the normal angle has to last
  `briefBlockTime` (0.6 s) before the climb starts, and the Deoccluder's Minimum Occlusion Time is raised to it
  (set every frame). A still dog reacts as before. Trade-off: the camera may pass through a thin obstacle for a
  moment. Measured in the user's pillar gap, running from 5 camera angles x (no steering / mouse swaying): off =
  7/15 runs tilted > 20 deg (climb up to 48, jumps 1.07 m); on = 1/15 (climb 11), jumps <= 0.23 m, camera inside a
  pillar 4% of frames (off 0.4%).
- **Cinemachine hybrid** (`useCinemachine`, on; prototype 2026-12-18; package `com.unity.cinemachine` 3.1.8):
  ThirdPersonCamera still computes the wanted pose (orbit, recenter, drag/crouch offsets, idle framing, bank, climb,
  squeeze rise, shoulder fit) and hands it to a runtime `CM Dog Camera` (CinemachineCamera, no Body/Aim, LookAt =
  runtime `CM Look Target` at the orbit point) with a **CinemachineDeoccluder** (`cmStrategy` Pull Camera Forward,
  `cmMinimumOcclusionTime` 0.1, `cmSmoothingTime` 0.4, `cmDamping` 0.6, `cmDampingWhenOccluded` 0.05). The
  CinemachineBrain is added to the Main Camera at runtime in ManualUpdate mode: ThirdPersonCamera calls
  `ManualUpdate()` right after setting the pose (exact order, no execution-order changes), then the dog fade reads
  the final distance. The brain is disabled while ThirdPersonCamera is disabled (DogHiding drives the camera then)
  and `PreviousStateIsValid = false` on SnapBehindTarget / re-enable. The Deoccluder ignores the tag `Player`: the
  dog's colliders get it at setup, the dragged body (`IgnoreCollisionsWith`) while dragged (old tags restored).
  Off = our own collision (instant snap in). Measured (inner corner sweeps, walls): Preserve Camera Height /
  Distance alone swung the camera to -88..86 deg pitch and 0.12 m in tight corners; Pull Forward alone was smooth
  but dove into the dog (fade 1); with our climb first, both modes score alike (no jumps > 0.27 m, >= 0.88 m, no
  fade, dog visible); Cinemachine moves in damped instead of snapping. Hiding in/out tested with it on.
- **Squeeze rise** (`raiseWhenSqueezed`, added 2026-12-17): when walls push the camera closer than
  `squeezeStartDistance` (1.4 m, measured at the normal angle so it doesn't oscillate), it rises (`squeezeHeight`
  0.35 m) and looks down (`squeezePitch` +30 deg) over the dog, full at `squeezeFullDistance` 0.5 m. Measured: dog
  nose to a wall, camera on the wall side -> 0.53 m, pitch 12 -> 42 deg, back to normal when swung behind.
- **Dog fade** (`fadeTargetWhenClose`): from `fadeStartDistance` 0.75 m to `fadeHiddenDistance` 0.4 m the dog's
  materials are swapped for copies of `Assets/Shaders/DitherFade.shader` (Hidden/DogHorror/DitherFade: URP PBR
  lighting with the same _BaseMap/_BaseColor, 4x4 Bayer screen dither, dithered depth passes, Lit's shadow pass so
  the shadow stays), restored when the camera backs off. `ditherShader` must be assigned (done on CombatZone_Extended's
  Main Camera) so builds include it. `TargetFade` 0..1.
- Dynamic effects (each toggleable): idle framing (after 1 s still: closer, narrower FOV, look toward where the dog looks, lower), recenter arc (rises and pulls back mid-swing), pan bank (slight roll when turning).

### DogSlopeAlignment.cs  (working)
- Goal: tilt the visible dog (`base_joint`) to match slopes while the CharacterController stays upright; lower it so paws touch the slope.
- Method: 5 down-rays (center, front, back, left, right), pitch/roll applied to `base_joint` in LateUpdate (after the Animator), undone in Update.
- **Status: working** (verified 2026-12-14: 14 deg ramp -> 14 deg body pitch, nothing overrides the bone).
- What was wrong: (1) Body Root was set to the Dog object itself, so the whole Dog (CharacterController included) was tilted
  and fought DogController's rotation -> looked level. Body Root must be `base_joint`; the script now auto-switches to it
  (with a warning) if Body Root is the Dog. (2) The CharacterController size made the legs sink (see Scene setup).
- **Paws above ground on landing** (`keepPawsAboveGround`, on; 2026-12-18): the jump clips' landing crouches as if the
  body moved down (vertical root motion, ignored here) and their legs reach below the body before touchdown, so the
  paws went 8-12 cm into the ground. During jump clips (`DogController.InJumpAnimation`) the body is lifted at once by
  the lowest paw's depth below the ground (+ `pawClearance` 0.01, ground probed under each paw; paws = leaf bones
  named foot/paw/toe) and comes back down at `pawLiftReleaseSpeed` 3 m/s (an eased release left the paws floating
  ~10 cm). Measured after touchdown (lowest paw): standing -0.087 -> +0.009, walking -0.124 -> +0.010, running
  -0.077 -> +0.005, 2.5 m fall -> +0.010; no floating except the gallop's own all-paws-up phase.
- Diagnostics: `showDebugInfo` overlay (top-right), `forceTestPitch` (forces a fixed 20 deg nose-up and disables roll/lowering -
  diagnostic only, keep off), `logToConsole` + `logInterval` (`[SlopeLog]` lines + a setup report listing Animators and scripts
  on the Dog; also reports "bone moved after LateUpdate" to detect anything overriding the tilt). Keep logging off normally.
- Debugging workflow: Claude reads `[SlopeLog]` lines through the Editor bridge (`console get`), or from
  `%LOCALAPPDATA%\Unity\Editor\Editor.log` if the bridge is down - cheaper and more precise than screenshots.
- Later: foot IK may be needed for steep slopes.

### HidingSpot.cs + DogHiding.cs  (working prototype)
- Hide under cars etc. (horror-game locker/bed style). Near a `HidingSpot`, **E** fades to black, moves the dog to
  Hide Point (DogController + CharacterController off, model hidden), camera looks out from View Point with limited
  mouse look. **E** again: fade, dog appears at Exit Point, normal camera snaps back.
- No crouch animation: the fade covers getting in/out. Enemies can use `IsHidden`, `OnHide`, `OnUnhide`.
- `HidingSpot_TestCar` in the scene is a cube placeholder; the user will replace it with a real car.
- Full notes, setup steps and the to-do list for improving the feel: `Docs/HidingMechanic.md`.

### EscapePassage.cs + DogEscape.cs  (prototype)
- Narrow spaces only the dog fits through (made narrower than the dog's 0.42 m capsule, so it can't just walk in;
  model is ~0.24 m wide). Near either end, **E** (shared with hiding; hiding wins if both are in range).
- **Iris** mode (default, meant for running away): a soft black circle closes on the dog while it keeps its momentum
  into the opening, the dog is moved to the far end (controls back, camera snapped behind), the circle opens.
  **Crawl** mode (alternative): the dog visibly walks the path - the follow camera ends up inside very narrow walls.
- Passage: End A / End B, optional waypoints, one-way option, crawl speed. Events for enemies: `IsEscaping`,
  `OnEscapeStart`, `OnEscapeEnd`. `EscapePassage_TestGap` in the scene is a cube placeholder (crack 0.35 x 0.9 m).

### School greybox (Scripts/Editor/SchoolGreyboxBuilder.cs + SchoolGreyboxFurniture.cs)
- Block-only greybox of the demo level's upper floor (school) in `Assets/Scenes/School_Greybox.unity`, to test scale and feel.
  Menu **Tools > School Greybox > Build Scene** regenerates it (overwrites the scene: change layouts in the scripts, not by hand).
- Scale: classrooms 8 x 8 m, corridor 4 m, floor 88 x 20 m, walls 3.2 m, doors 1.2 x 2.2 m. Copies Dog, Main Camera,
  light and volume from the open scene. Materials in `Assets/Greybox/`.
- Blue furniture = HidingSpot (hide under desks/tables, 20 spots). 8 EscapePassage cracks (0.35 x 0.9 m) between rooms;
  Art -> 203 is the only way into the sealed classroom. Furniture stays ~1.2 m clear of crack ends.

### Neighborhood greybox (Scripts/Editor/NeighborhoodGreyboxBuilder.cs)
- Block-only neighborhood in `Assets/Scenes/Neighborhood_Greybox.unity` to test hiding/escaping outdoors. Menu
  **Tools > Neighborhood Greybox > Build Scene** (build from a scene with the Dog; overwrites the scene). Self-contained.
- 70 x 60 m walled map: main street (W-E) + side street (S-N), 7 m roads, 2 m sidewalks, 0.12 m curbs. Four blocks with
  3 houses each, fenced backyards, and a 3 m alley along the back wall (open to the side street).
- 25 HidingSpots: all 13 cars (look out toward the road), 8 porches, 4 doghouses (blue). 12 EscapePassage fence gaps
  (0.35 x 0.7 m): between backyards, and middle backyard -> alley (other backyards have open gates).
  Materials in `Assets/Greybox/Neighborhood/`.

### Stalker.cs + Scripts/Editor/StalkerSetup.cs  (prototype enemy)
- NavMeshAgent AI: Patrol -> Investigate (hears running 9 m / walking 2.5 m) -> Chase (sees 14 m / 110 deg; keeps tracking
  2.5 s after losing sight) -> Search (checks nearest hiding spots, 40% find chance; none nearby = sweeps 3 points around) -> Caught (pulls the dog out with
  `DogHiding.ForceExit()`, Die, fade, Respawn, stalker returns home, 4 s grace). Saw the dog hide (0.6 s window) =
  goes straight to that spot. Saw it escape = goes around if possible. Chase 4 m/s vs dog run 4.5.
- Builds a runtime NavMesh from colliders if none exists (radius 0.4 keeps escape gaps blocked, step 0.3 keeps it off
  tables/cars). The prefab's NavMeshAgent is saved disabled on purpose (enabled once a NavMesh exists).
- **Tools > Stalker > Add To Open Scene** places the prefab (`Assets/Enemies/Stalker/`); both greybox scenes have one
  (rebuilding a greybox removes it). Notes: `Docs/StalkerEnemy.md`.

### StalkerProfile.cs  (difficulty profiles, ScriptableObject)
- A Stalker's **Profile** field (DIFFICULTY header) overrides its difficulty settings at Awake: movement speeds, sight,
  hearing, chase, search (incl. sweep points), play-dead reactions, ranged attack and burst values. Enemy-type switches
  (canShoot, shootWhileChasing, NavMesh, debug, catch fades) stay on the Stalker. Empty = the Stalker's own values.
- Values are copied **by field name** (reflection): a profile field must have the same name and type as a Stalker
  field (a mismatch logs a warning). `ApplyProfile(p)` switches at runtime (speeds apply on the next state change).
- Create: Assets > Create > Stalker Profile, or the Stalker's context menu > Save Settings To New Profile.
- `Assets/Enemies/Profiles/`: **Stalker_Normal** (the red soldier's settings as of 2026-12-16, incl. chaseSpeed 3)
  and **Stalker_Easy** (the user assigned Easy to the soldier in CombatZone_Greybox) (slightly easier, mostly hearing/search:
  hearRun 9 -> 7.5, hearWalk 2.5 -> 2, barkInvestigateSpeed 3 -> 2.7; searchRadius 9 -> 7.5, checkTime 1.6 -> 1.4,
  findChance 0.4 -> 0.3, searchDuration 15 -> 11, sweepPoints 3 -> 2, sweepDistance 3-7 -> 3-6; detectionTime
  0.5 -> 0.6, trackingAfterLostSight 2.5 -> 2.1, chaseHitChance 0.08 -> 0.07). Bark range is unchanged (the lure
  keeps working). Tested: a dog running past at 8.3 m is heard on Normal, not on Easy.
- With a profile assigned, editing those fields on the soldier does nothing: edit the profile asset instead.

### Enemy soldier (Enemies/EnemySoldierAnimator.cs + Editor/EnemySoldierSetup.cs)  (prototype, CombatZone_Greybox)
- Red enemy to test the dog's mechanics against: the **Stalker AI** (patrol, hearing, sight, chase, search, catch;
  already reacts to crouch, bark, hiding) on the male rifle soldier from **Human Soldier Animations FREE**
  (Kevin Iglesias, imported to `Assets/Kevin Iglesias/`). Prefab + materials + controller in `Assets/Enemies/Soldier/`.
- Body and helmet use `EnemySoldier_Red` (URP Lit, the pack's palette tinted red); the rifle `EnemySoldier_Weapon`.
  The pack's own materials use a Built-in shader (pink in URP) and are not used.
- Patrols 4 points around the wounded soldier's building (`EnemySoldier_Patrol`: back room next to the soldier,
  front room, outside the west door, south-west corner), 1.3 m/s, chases at 4. Catching the dog kills it (respawn).
- `EnemySoldier.controller`: Base = idle / walk / run blend on `Speed` (thresholds 0 / 1.9 / 3.8 = the clips' real
  speeds), `AnimRate` slows the walk clip below 1.9 m/s so the feet don't slide; `Rifle Arms` layer (arms mask) holds
  the rifle; `Aim` layer (upper body) raises it while chasing/catching (weight set by EnemySoldierAnimator).
- **Tools > Enemy Soldier > Add To Open Scene** (replaces an existing one) / **Rebuild Prefab**. The builder reuses the
  controller asset: deleting and recreating it breaks the prefab's reference.
- **Shooting** (Stalker `canShoot`, on for the soldier, off for the old Stalker): while chasing, with the dog in sight
  and within `shootRange` (15 m), if the dog is unreachable (no complete NavMesh path to it, e.g. on a ledge or ramp)
  for `unreachableTime` (0.4 s) or the soldier is stuck (barely moving) for `stuckTime` (1 s), it stops, turns and aims
  for `aimTime` (1 s) with a red laser (the warning), then fires (muzzle flash light + generated gunshot, or
  `gunshotClip`). Hit (`hitChance` 1) = same death/fade/respawn as a catch. Breaking line of sight, hiding or escaping
  during the aim cancels it (`shootCooldown` 1.5 s). A dog that just outruns it in the open is not "stuck".
  Hooks: `IsAiming`, `OnAim`, `OnShot(hit)`. Gun tip = end of `gunRenderer`'s bounds toward the dog.
- **Shooting while chasing** (Stalker `shootWhileChasing`, needs `canShoot`; on for the soldier, untick it on the prefab
  to compare with the run-only chase): with the dog in sight, between `catchDistance` + 1 and `chaseShootRange` (18 m),
  after `firstBurstDelay` (1.2 s) and then every `burstInterval` (2.5-4.5 s), it stops (`stopToShoot`), aims
  `burstAimTime` (0.5 s, faint laser) and fires `shotsPerBurst` (3) every `timeBetweenShots` (0.2 s). Each shot hits
  with `chaseHitChance` (0.08) x distance factor (down to `farHitFactor` 0.35) x running factor (`movingHitFactor`
  0.45): ~2-4% per shot on a fleeing dog. A hit kills (no health system). Misses show a tracer and a dust puff where
  they land (`showTracers`); cover stops them. Losing sight, hiding, escaping or playing dead cancels the burst.
  Measured: 6 street chases -> 9 bursts, 23 shots, 2 kills (one on a dog that had stopped). Event `OnBurst`.
  The soldier's Aim layer has a `Shoot` state (Rifle_Aim01_Shoot01) that EnemySoldierAnimator replays on every shot.
- **Play dead reactions** (Stalker `reactToPlayDead`, both enemies): never catches or shoots a dog playing dead
  (an aim in progress is cancelled). On seeing it lying (chase, patrol or search) it enters **Inspect**: walks to
  `inspectDistance` (2 m), stops, faces and aims at the body for `inspectTime` (3 s). Dog gets up during it = chase
  (at 2 m, usually caught). Stays down = **fooled**: back to patrol, ignores the body as long as the dog keeps lying
  (per drop: `DogPlayDead.DropCount`). If it **saw the drop** (dog in sight up to `sawDropWindow` 0.5 s before it)
  there is `seeThroughChance` (0.25) it isn't fooled and kills the dog (shoots if it can). A body found without
  seeing the drop always fools it. Event `OnInspectEnded(fooled)`. ThreatFeedback shows Inspect as amber.

### DogBark.cs + ThreatFeedback.cs  (prototype, on the Dog in Neighborhood_Greybox and CombatZone_Greybox)
- **Left mouse** = bark (2 s cooldown, not while hidden/escaping unless `canBarkWhileHidden`). Static event
  `DogBark.OnBark(position, range)`, range 20 m through walls. Sound `Assets/Audio/bark.wav` (generated at runtime if
  `barkClip` is empty).
- Bark animation (`barkAnimation`): Attack (default: dog stops via `DogController.ExternalMovementLock`, AttackReady_b +
  AttackType_int 1 = bite at 1.5x; the sound/noise fire when the bite starts, ~0.5 s after the click; ~1.7 s total),
  StandingBark (the pack's own bark, 2.9 s) or None. The animator only enters attacks below Movement_f 0.25.
- Stalker hears barks in range: raises `OnHeardBark`, hurries (3 m/s) to the bark, then searches there (lure, like a
  flare). Ignored while it is still on the dog's trail in a chase. A bark from a hiding spot gives the spot away.
- ThreatFeedback: red pulsing vignette while any stalker chases (stronger/faster when close, fades out when the chase
  ends), faint amber while it investigates/searches, and "instinct" (soft flash + marker over the stalker, clamped to
  the screen edge) when a stalker hears the bark, and (`instinctOnChaseStart`, on) when a stalker spots the dog and
  starts chasing it (once per stalker per `chaseInstinctCooldown` 6 s, so a chase that drops and resumes doesn't
  repeat it). Drawn with OnGUI at GUI.depth 10 (under the other fades).
  **Chase end** (`notifyChaseEnd`): when the last chasing stalker loses the dog, a soft blue edge flash, one fading
  ring over the stalker and `chaseEndSound` (`Assets/Audio/chase_end.wav`, generated: falling D4 -> A3 tone over a
  breathy exhale). Not on a catch, an Inspect (dog playing dead) or a Search of a spot it saw the dog hide in
  (`Stalker.KnowsHidingSpot`).
  Chase edges were made subtler on user feedback (2026-12-16): `chaseAlphaFar/Near` 0.12 / 0.3, `pulseStrength` 0.2,
  `vignetteStart` 0.55 (only the outer edges darken).
  The scenes' saved colors differ from the code defaults: black chase edges, green instinct marker.
  Enabled on the Dog in Neighborhood_Greybox and CombatZone_Greybox (there only the chase feedback matters: no bark).
  The neighborhood Dog still has the old strong values (0.3 / 0.7) and no chase-end sound.
  Sounds: `chaseLoop` (`enemy.wav`, loops during a chase, fades with the red) and `instinctSound` (`instinct.wav`).
- `POLYGON_DogAnimationController` on the Dog overwrites AttackReady_b/AttackType_int/Movement_f every frame and breaks
  the bark - keep it out of the scenes.
- Not on the Dog in MainGameScene / School_Greybox; rebuilding the neighborhood copies the Dog from the open scene,
  so re-add them after a rebuild.
- No bark while dragging (the mouth holds the collar).
- Combat zone (tested 2026-12-16 against the red soldier): bark 11.6 m away behind a wall -> heard, Investigate,
  walked around the wall to ~2 m of the bark, then searched ~12 s; a bark from 25 m is ignored (range 20).
  The level has no hiding spots, so the search uses the Stalker's **sweep points** (`sweepPoints` 3 reachable NavMesh
  points `sweepDistance` 3-7 m around the search center) instead of looking around once (~1.6 s) and leaving. This
  also lengthens searches after a lost chase there.

### RescueHud.cs  (Scripts/UI; demo objective HUD, 2026-12-21)
- `style` **Compact** (default; the user asked for something less intrusive than the reference panel): a slim
  translucent pill top-left, "RESCUED" + one small icon per survivor (person glyph, green = rescued) + "1/3"
  (`compactOpacity` 0.45). **Full**: the panel from the user's reference (English): "SOLDIERS RESCUED", icons with
  "Rescued" / "Pending", divider, "Progress x/y". **Idle fade** (`fadeWhenIdle`): `idleDelay` 6 s after the start
  or the last rescue it fades to `idleAlpha` 0.45; a rescue lights it up fully again. Drawn with OnGUI (textures
  made at runtime, glyph with mipmaps; rounded via GUI.DrawTexture's border radius), sizes in px at 1080p scaled by
  screen height; `corner`, `margin`, `scale`, `panelWidth`, opacities, texts and colors are fields.
- Survivors = the MissionDirector's Extract steps in order (else every ExtractionPoint, sorted by name). On
  `ExtractionPoint.OnAnyExtracted`: the icon pops (`popTime` 0.8 s), the panel glows green briefly and a chime
  plays (`rescueClip`, empty = generated soft G5 -> D6 bell, 1.3 s; routed to GameAudio UI). Hides
  `hideAfterMissionEnd` 1.5 s after the mission ends (end card). Hooks: `RescuedCount`, `TotalCount`,
  `OnRescueCounted`, `PlayConfirm()`.
- **Auto-install** (`autoInstall`): adds itself at runtime (on the MissionDirector) to any scene with
  ExtractionPoints and no RescueHud, so no scene was edited; add it by hand to change settings.
  Tested 2026-12-21 in CombatZone_Extended (forced extraction of survivor 1): 0/3 -> 1/3, chime on UI, 0 errors.

### DogSmell.cs + ScentTrail.cs  (prototype, in Neighborhood_Greybox and CombatZone_Greybox)
- Hold **right mouse** to sniff: smell vision (runtime URP Volume: desaturate, darken, vignette), slower walk, no run.
- `ScentTrail`: children = points in order, last = source. Wisps along the trail within 16 m drift toward the source,
  plume at the source (45 m), "Found: <name>" within 1.5 m (`OnAnyFound`). Test trail `Smell/ScentTrail_Owner` ->
  `Owner_Scarf` in the alley.
- Enemy scent: Stalker positions of the last 25 s as red wisps. Hooks used: `DogController.ExternalSpeedMultiplier`,
  `ExternalBlockRunning`. One particle system + material per scent color (boosted against the desaturation).
- Notes and tuning ideas: `Docs/SmellMechanic.md`.
- Combat zone: `Smell/ScentTrail_WoundedSoldier` (13 points along the NavMesh path, 44 m) from the dog's spawn to the
  wounded soldier ("Found: Wounded soldier"); the red soldier leaves enemy scent. A found trail hides itself
  (`hideWhenFound`) for the rest of the session.
- Sniffing and listening (DogListen) exclude each other: one sense at a time.
- The combat zone Dog's smell vision has `saturation` 0 (user's choice: no color drain there; the neighborhood keeps
  -65); it still dims (`exposure` -0.6) and tints.
- **Sniff pose** (`sniffPose`, 2026-12-21; no sniff clip in the pack; the user asked for the whole body to "track"):
  in LateUpdate (DogSmell execution order 55, after slope tilt and crouch). **Body** (`bodyPose`, off while
  crouching): `spine_C0_hip_joint` pitched nose-down `bodyPitch` 6 deg around itself and lowered `bodyDrop` 0.02 m,
  turned with `bodyFollowsSway` 0.35 of the head's search; all four legs re-solved to where the animation put the
  hock/wrist (`DogCrouch.SolveTwoBone`, now internal) so the paws stay planted and the front legs bend; tail down
  `tailDownAngle` 22 (+ the pitch). **Head**: upper neck bones arch `neckCurve` 4, head tipped back UP
  `headTipAngle` -25 (positive curls the snout into the chest: tested), then the neck base pivots down by the angle
  that brings the jaw to `noseHeight` 0.1 m above the ground (solved each frame, capped at `maxHeadDownAngle` 50,
  which decides on this dog). Nods with each sniff sound (`sniffNod` 3, `sniffNodRate` 7/s), Perlin `searchSway`
  10 deg, blends in `poseBlendTime` 0.3 s. Measured standing (normal -> sniffing): shoulders 0.38 -> 0.32 m, hips
  0.42 -> 0.41, jaw 0.53 -> 0.27 (walking 0.25), paws unchanged (0.031). Heavier settings (pitch 9, neck 60) folded
  the front legs and tucked the head (rejected by screenshots). Not while dragging (DogDrag bends the neck), hidden,
  escaping, dead or playing dead. `PoseAmount`, `ScriptedSniff` (tests).
- **Only walking while sniffing** (`exclusiveWhileSniffing`, on): `DogController.BlockActions(owner, bool)` /
  `ActionsBlocked` (new, generic): while sniffing nothing else can START: bark, hide, escape, grab, crouch, play
  dead, listen, sit, sleep, dig/other actions; jumping blocked through the sniff move modifier (re-applied every
  frame now, so it survives Respawn). Ending what the dog already does still works (leaving a hiding spot).
  Tested: jump 0 m while sniffing / 0.83 m after; CanBark/CanPlayDead/CanListen false while sniffing, true after.


### DogListen.cs + Shaders/ListenSilhouette.shader  (prototype, on the Dog in CombatZone_Greybox)
- Hearing mode: hold **V** (`holdToListen`; F is Dig). The dog walks at x0.4 (no run/jump), the world dims and
  desaturates (runtime URP Volume, priority 101), the ears lift (`earLift` 25; the lift axis of each ear bone is found
  from the rest pose), and enemies the dog HEARS glow through walls.
- Sound-based, not sight: running enemy heard up to `hearingRange` 35 m, walking x`walkLoudness` 0.5 (~18 m), standing
  still only within `stillHearingRange` 5 m; a shot makes the shooter fully loud for 1.5 s at 2x range. The glow
  fades with distance and pulses with the enemy's footsteps (`footstepPulse`). Not while sniffing, dead, playing dead
  or escaping; allowed while hidden.
- Silhouette = an extra material slot (`Assets/Materials/ListenSilhouette.mat`, ZTest Always, additive rim + fill)
  added to the enemy's renderers while it glows (works because each enemy mesh has one submesh). The material must
  be assigned on the component so builds include the shader.
- Hooks: `IsListening`, `ListenAmount`, `ScriptedListen` (tests), `GetLoudness(stalker)`, `OnListenStart/End`.
  Tested: soldier behind a wall 8 m away -> walking 0.5, running 1.0, still at 8.5 m 0.

### Footsteps.cs  (Scripts/Audio; on the Dog and the enemy soldier prefab, CombatZone_Greybox)
- Footstep sounds synced to the animation: each foot bone's height (relative to the character) is tracked; a step
  plays when the foot drops back into the lowest `contactThreshold` (25%) of its swing. The swing range forgets old
  extremes at `rangeForgetRate` (1/s) so it follows walk/run/crawl. Feet auto-found: humanoid Left/RightFoot, or
  bones named `...Foot...` not starting with `IK_` (the dog's 4 paws). No feet = one step every `fallbackStepDistance`.
- Volume from `walkVolume` to `runVolume` by the measured speed (`walkSpeed`..`runSpeed`), random clip/pitch/volume,
  `minInterval` 0.06 s merges paws landing together. Dog: x`lowPostureVolume` 0.45 while crouching/crawling, silent
  while airborne/hidden/dead/playing dead, landing thud after >= 0.2 s in the air. Event `OnStep(volume)`, `StepCount`.
- Clip sets: `clips` (walk), optional `runClips` (from halfway between walkSpeed and runSpeed) and `landingClips`
  (else two quick steps); `basePitch` shifts every step (above 1 = lighter).
- Dog: real recordings from the user's **Footsteps - Essentials** pack (`Assets/Footsteps - Essentials/Footsteps_Grass`:
  50 walk, 15 run, 10 Jump_Land), `basePitch` 1.15 (human steps made lighter), walk 0.3 / run 0.55 / landing 0.6,
  `minInterval` 0.15 (fewer, paired paw sounds), spatialBlend 0.5. Four generated versions were rejected (pitched
  thump = drums, claw clicks, dirt, "cat on sand"): use recordings for the dog.
- Soldier: generated `Assets/Audio/Footsteps/soldier_step_01..06` (boot heel/toe + gravel crunch + faint gear rattle;
  the user liked them), walk 0.55 / run 1, fully 3D, 2-30 m; also set by EnemySoldierSetup's prefab build.
- Measured: dog walk 2.4 steps/s, run 3.9/s, one landing sound per jump; soldier walk 1.7/s, run 3.3/s.

### GameAudio.cs + GameMixer + Scripts/Editor/GameMixerSetup.cs  (audio mixer, CombatZone_Greybox)
- `Assets/Audio/GameMixer.mixer`: Master > Music (chase tension loop), SFX > Player (dog: footsteps, bark, sniff) /
  Enemies (enemy footsteps, gunshots) / World (empty, for level sounds), Ambience (empty), UI (instinct, chase-end).
  Each group's volume is exposed as `<Group>Volume` (dB).
- **Tools > Audio > Create Game Mixer** builds/completes it (never recreates it: scenes reference it by GUID; uses
  Unity's internal AudioMixerController by reflection and writes the group view itself, since a new mixer has none).
  **Tools > Audio > Add Game Audio To Open Scene** adds the `GameAudio` object linked to the mixer.
- `GameAudio` (one per scene): scripts call `GameAudio.Route(source, AudioCategory.X)` when they create an
  AudioSource (DogBark/DogSmell = Player, Stalker gun = Enemies, ThreatFeedback chase loop = Music / instinct = UI,
  Footsteps = its `category` field: dog Player, soldier Enemies). No GameAudio in a scene = nothing routed, sounds
  play as before. New sound scripts must call Route too.
- Options menu API (not built yet): `GameAudio.SetVolume(category, 0..1)` / `GetVolume`, saved in PlayerPrefs
  `Volume_<Category>`; applied in Start (mixer SetFloat in Awake can be ignored).
- **Listening boost**: while the dog listens (DogListen), the `boostedCategories` (Enemies, World) get
  `listenBoostDb` (4 dB) louder, faded with `DogListen.ListenAmount`. Tested: 0 -> +4 dB while listening, back to 0.

### DogTailWag.cs  (on the Dog in Neighborhood_Greybox and CombatZone_Greybox)
- Idle tail wag: after `idleDelay` (1 s) standing still with no button pressed, the tail lifts (`liftAngle` 30) and
  wags (`frequency` 2.2/s, `swingAngle` 50, `waveLag` = whip down the tail, Perlin `variation`); fades in/out.
  Stops while moving, airborne, sleeping, dead, dragging, hidden, escaping, barking or sniffing. `WagAmount` (0..1).
- Rotates the tail bones (`tail_C0_0..4_joint`) in LateUpdate. The pack's `Advanced_Tail` layer is NOT used: its
  "tail up" clip moves 63 other bones too (same problem as the head layer).

### DogCrouch.cs  (prototype, on the Dog in Neighborhood_Greybox and CombatZone_Greybox; both set to Crawl for testing)
- **C** toggles the low posture (`holdToCrouch` = hold instead; Left Ctrl is Sit). Two versions to compare, `mode`:
  **Crouch** (walk x0.5, body -0.12 m, camera -0.2 m) and **Crawl** (belly ~5 cm off the ground: walk x0.3,
  body -0.26 m, lower legs laid down, camera -0.32 m). Each has its own `Posture` block. No run/jump; ends on
  sit/sleep/death/drag/hide/escape. Camera via `ThirdPersonCamera.PivotHeightOffset`.
- No crouch/crawl clip in the pack: the pose is layered on the idle/walk animation in LateUpdate (execution order 50,
  after slope tilt): hip lowered `bodyDrop`, legs re-solved with two-bone IK so the paws stay where the clip put them
  (Crouch keeps the hock/wrist; Crawl puts it near the ground behind the paw at `lowerLegAngle`, then aims the lower
  leg at the paw). Neck down / head back up, tail down. Tail wag is off while low.
- Crawl uses `fullStride`: the slowed walk still plays the full walk gait (otherwise Movement_f blends toward idle and
  the steps shrink to ~10 cm), with the clip slowed via `LocomotionSpeed_f` (`animationSpeed` 0.3). DogDrag now writes
  `LocomotionSpeed_f` only while dragging, so both can use it.
- Stealth: `NoiseMultiplier` scales the Stalker's walk-hearing radius (crouch 0.3 / crawl 0.15), `VisibilityMultiplier`
  its view distance (0.6 / 0.35).
- Speed/blocks go through `DogController.SetMoveModifier(owner, speed, blockRun, blockJump, fullStride)` /
  `ClearMoveModifier`: modifiers combine (speeds multiply), unlike the single `ExternalSpeedMultiplier`.
  `IsRunning` now means actually running.
- **Pending (user feedback 2026-12-15):** Crawl is closer to what the user wants than Crouch, but its animation
  looks very choppy (it's the walk clip slowed to 0.3 under a code pose). Future update: a real crawl clip, or
  smoother procedural motion (body sway/bob, paws planted without sliding, less abrupt steps). Keep Crouch for now.

### DogPlayDead.cs  (prototype, on the Dog in Neighborhood_Greybox and CombatZone_Greybox)
- **G** drops the dog with the pack's death animation (`Death_b`, Death_Stand); **G** again or **W** gets up (after
  `minDuration` 1 s; then `getUpTime` 0.5 s movement lock). The pack has no get-up clip: standing up is the animator's
  quick Death_Stand -> Locomotion blend.
- Breathing in LateUpdate after `breathDelay` (1.6 s): spine_C0_2 moves up and spine_C0_4 back down, so only the ribs
  rise (~1.1 cm, `breathRate` 0.35/s, Perlin `breathVariation`); head and legs stay still. `BreathAmount` is public.
- `DogController.IsPlayingDead` (separate from `IsDead`): no move/jump/sit/actions/blink; bark, sniff, hide, escape,
  drag, crouch and tail wag all check it. A real `Die()` while playing dead takes over.
- Enemies react to it (Stalker Inspect state, see Enemy soldier). Hooks: `IsPlayingDead`, `TimePlayingDead`,
  `DropCount`, `BreathAmount` (unused so far), `OnPlayDeadStart/End`.
- **Pending (user feedback 2026-12-15):** the mechanic works in general; the user has a few details to polish
  later (not listed yet). Ask before changing its feel.

### DogDrag.cs + Draggable.cs + Scripts/Editor/WoundedSoldierSetup.cs  (prototype, only in Neighborhood_Greybox)
- **E** near a Draggable's collar: the dog bites it and drags it walking backward (walk clip reversed through
  `LocomotionSpeed_f` in `Assets/DogAnimation/Animation_Dog_Game.controller`, a copy of the Synty controller).
  Neck bent down in code (`headDownAngle`; the pack's head layer bends the whole body, don't use it), mouth open via
  the pack's additive layer. E again lets go. 55% speed, no run/jump/hide/escape. Slope tilt ignores the body.
- In Neighborhood_Greybox all other systems are off for this test (DogHiding/DogEscape/DogBark/ThreatFeedback/DogSmell
  disabled on the Dog, Stalker and ScentTrail_Owner inactive) - re-enable them to combine.
- **Drag force** (DogDrag `dragForce`, 0.2-1.5, default 1 = walking speed) x the body's `dragSpeedMultiplier`.
  Uses `fullStride` and sets `LocomotionSpeed_f` to the real speed / walk speed (clamped 0.3-1.5, negative when
  walking backward), so the reversed walk's steps match any drag speed.
- Drag and sniff slow the dog through `SetMoveModifier` (they stack: dragging while sniffing = x0.55 of the drag
  speed). They used to share `ExternalSpeedMultiplier`, so ending a sniff mid-drag restored full speed and running.
- Hooks: `DogController.ExternalReverseFacing` / `TravelForward` / `ExternalBlockJump` / `ScriptedMoveInput`,
  `ThirdPersonCamera.TargetYawOffset` (180 while dragging) and `IgnoreCollisionsWith`.
- Wounded soldier: the Kevin Iglesias male soldier (no rifle) in `WoundedSoldier_Green` (URP Lit, the pack's palette
  tinted green) with a full ragdoll built by Unity's Ragdoll Wizard (11 bodies, 65 kg: hips, chest, head, upper/lower
  arms and legs; CharacterJoints with projection). He starts lying on his back in the T-pose with the arms lowered 35 deg:
  joint limits are measured from the starting pose, so a bent death-clip pose would let the joints over-bend. Grip =
  the chest body, collar point at the base of the neck. Animator off (the physics drives the bones).
  Tools > Wounded Soldier > Rebuild Prefab / Add To Open Scene. Unity 6's RagdollBuilder is a plain internal class:
  the builder calls its `OnWizardUpdate` + `OnWizardCreate` by reflection (may need updating in a future Unity).
  Tested: dragged 6.3 m with a turn, joints held (max gap 3 cm), never lost the grip. Notes: `Docs/SoldierDrag.md`.
- The neighborhood Dog wears the war/medic vest (`SK_Chr_Attach_Vest_War_Labrador_01` on).

### Combat zone greybox (Scripts/Editor/CombatZoneGreyboxBuilder.cs + ExtractionPoint.cs)
- Rescue test level `Assets/Scenes/CombatZone_Greybox.unity`: **Tools > Combat Zone Greybox > Build Scene** (build
  from Neighborhood_Greybox; copies its Dog/camera/light/volume; overwrites the scene). 48 x 44 m: safe zone with the
  extraction pad (SW, dog spawn), rubble street with wrecks/barricade, ruins, tank-trap yard; soldier in the NE ruin.
- **Hiding** (DogHiding enabled on the Dog, E): **Tools > Combat Zone Greybox > Add Hiding Spots**
  (`Editor/CombatZoneHidingSpots.cs`) (re)creates the `HidingSpots` group without rebuilding the level: 10 spots.
  In the wounded soldier's building: a blue desk and open crate in each room, a van wreck by the west door, the
  truck wreck to the south; elsewhere: hide under Wreck_A/B/C, desk in the west ruin. Wrecks reuse the level's
  geometry (spot object only). The tool checks that props don't overlap the level and exits are clear.
  Tested 2026-12-16: patrol loop, drag route and all spots still reachable; seen hiding -> pulled out; unseen ->
  the search checks the 2 nearest spots (find chance from the profile). Rebuilding the level removes the group:
  run the menu again.
- `ExtractionPoint`: body's grip point inside the radius -> dog lets go, body locked, "SOLDIER EXTRACTED";
  objective line at the top of the screen. Notes: `Docs/CombatZone.md`.

### Vertical slice "Rescue Operation" (Scripts/Editor/VerticalSliceBuilder.cs, Level/, Hazards/)
- The demo level, layout proposal B (field hospital hub) from `Docs/Layouts/VerticalSlice_MapProposals.html`, built
  block-only in `Assets/Scenes/VerticalSlice_Greybox.unity` (in Build Settings). **Tools > Vertical Slice > Build
  Scene** regenerates it from a scene with the Dog set up (CombatZone_Greybox: copies Dog, camera, light, volume,
  GameAudio; turns every dog mechanic on). Overwrites the scene: change the layout in the builder.
- 130 x 110 m, X east / Z north (same numbers as the map page). Spawn on the south road (61, 3). Hub = walled field
  hospital x 44..78, z 38..68 (SafeZone, checkpoint, evac pad at (61, 53), both ExtractionPoints, radius 5). West:
  bombed houses, survivor 1 at (12, 92). North: walled compound x 40..84, z 76..108, Easy soldier patrol, 5 hiding
  spots, fallen-soldier props (play dead), tin shutter (bark lure, decoration only), barricade on its gate until
  survivor 1 is safe, 0.35 x 0.9 m crack in its east wall at z 92 (the only way to the front line). East (x > 84):
  front line behind a 3.2 m fence: two trenches (0.75 m sandbag parapets), craters, two wrecks + two crates to hide
  in, 4 sandbag covers along the drag route (square to the MG's line of fire), Normal soldier patrol in the south,
  survivor 2 at (110, 24), MG nest at (124, 104) aimed at yaw 212, shelling over x 88..128, and the one-way wire gate
  at x 84, z 52..60 (opens from the east only).
- **MissionDirector**: steps in order (Reach / FindScent / Extract), objective line at the top, objects switched
  on/off and checkpoints set per step. Steps: reach the hospital -> find survivor 1 by scent (grabbing him also
  counts) -> drag him home (opens the compound, wakes its soldier) -> cross the compound and the crack (front-line
  checkpoint, wakes the front soldier) -> find survivor 2 -> drag him home. Then shelling, MG and soldiers switch off,
  "The guns fall silent." for `quietMomentTime` 4 s, fade to the end card (time, survivors x / 2, deaths); Return
  reloads. `ForceCompleteStep()` for tests.
- **Checkpoint**: within `radius` (or `Activate()`) -> `DogController.SetSpawnPoint`; every later death respawns there.
  **DogDeath.Kill(dog, cause)**: shared death for hazards (drop, fade, `Respawn`); the Stalker keeps its own routine.
- **SafeZone**: box; `Stalker.SeesDog` and its hearing ignore a dog inside (chases end at the hospital gate).
- **ShellingZone**: while the dog is in the box, a shell every 2.5-5 s: whistle + red ring closing in for
  `warningTime` 2.2 s, then blast (kill radius 2.4 m, push to 5.5 m). 45% aim 1.5-4.5 m from where the dog is going.
  5 s grace after a respawn; `keepClear` points (survivor 2, checkpoint, gate). Distant booms while the dog is
  outside (atmosphere). Hidden/escaping dogs are safe. Sounds route to World (louder while listening).
- **MachineGunNest**: bursts of `burstTime` 2.6 s that sweep the 40 deg cone once (alternating), `pauseTime` 3.6 s,
  red muzzle glint 1 s before. The dog dies after 0.12 s inside the beam (4 deg) with a clear line of fire; cover
  (any collider but the dragged body) blocks. Ignores hidden / escaping / playing-dead / safe-zone dogs.
- **OneWayGate**: opens for good when the dog is within `openRadius` on its forward side; a hint on the other side.
- Generated sounds (HazardFx): shell whistle, explosion, MG round, distant boom; any can be replaced by a clip field.
- Tested 2026-12-16 (scripted): drag 1 through the house door and between houses (~70 m) completes the rescue and
  opens the compound; Easy soldier patrols, can't path to the front line; crack detected; front-line checkpoint;
  a still dog in the open is shelled within 20 s and respawns at the checkpoint; MG hits an exposed dog 1.4 s into a
  burst, misses one behind Cover_3 for 3 bursts; gate stays shut from the west, opens from the east during the drag;
  rescue 2 -> quiet moment -> end card. 0 Console errors. Not yet played with real input (pacing, difficulty).

### Snowy forest (Scripts/Editor/SnowForestBuilder.cs)  (level from the user's own layout, 2026-12-16)
- `Assets/Scenes/SnowForest_Greybox.unity`, **Tools > Snow Forest > Build Scene** (from CombatZone_Greybox; copies
  Dog, camera, light (tinted cold), volume, GameAudio; adds falling snow on the camera). The user's drawing is
  `Docs/Layouts/SnowForest_Layout.webp`: **1 grid square = 1 m**, X east / Z north from its bottom-left; ~67 x 35 m.
  White marks in its walls = normal openings (1.6 m; the barricade's is 2 m so soldiers fit).
- Route: west clearing (spawn (6.5, 11) facing east, burnt car to hide under, start of the dead soldier's trail) ->
  corridor (fallen trunk 0.5 m at x 22.2 to jump: soldiers can't cross it; rocks; hollow rock at (46.5, 9.1);
  checkpoint (44.6, 9.3)) -> dead soldier's cabin (x 29..35.5): the trail's end, tracking tutorial, his Draggable is
  removed -> north corridor: barricade at z 13.5, sleeping soldier in the nook at (48.8, 16.7), start of the
  survivor's trail at (47.2, 19.5) -> patrol clearing (x 37.4..54, z 24.5..35): Easy patrol, logs/rocks (1-1.3 m),
  hollow rock at (46.4, 30.1); the trail runs along the north edge behind the logs (a dog-width lane) -> survivor's
  cabin (x 54..59.1, z 27..35, doors west and south) -> safe zone strip (x 54..67, z 24.5..27; SafeZone,
  ExtractionPoint radius 4.2). The NE corner by the cabin's west door is out of the patrol's NavMesh reach.
- Edges = solid tree line (3 m, dark green) with 247 stylized pines outside (no colliders); cabins, barricade and
  the safe-zone fence are wood. Hiding spots: the car and two "hollow rocks" (5 rocks + roof, open on one side).
- MissionDirector: find the dead soldier by scent -> find the survivor's scent (grabbing him also counts) -> drag
  him to the safe zone -> end card "SNOWY FOREST".
- **Stalker sleep** (`startAsleep`, SLEEP header): no patrol, sight or footstep hearing. Wakes on touch
  (`wakeTouchDistance` 1.1 m), the dog running within `wakeRunRadius` 3 m (walking never wakes it) or a bark in
  range; gets up for `wakeUpTime` 1.2 s, then investigates the noise (chases if it sees the dog). After a catch it
  goes home and sleeps again (`sleepAgainAfterCatch`). `IsAsleep`, `OnWoke(touched)`, `FallAsleep()`, `WakeUp()`.
  Debug label shows ASLEEP / STIRRING (+ meter %) / WAKING.
- **Noise meter** (Stalker `useNoiseMeter`, on by default since 2026-12-17; off = the old instant run rule): the
  dog's noise fills `Disturbance` (0..1) x proximity (1 next to it, 0 at `disturbanceRadius` 7 m): walk 0.12/s
  (x DogCrouch NoiseMultiplier), run 0.9/s, drag 0.5/s, each jump landing +0.35; standing still / playing dead = 0.
  Drains 0.15/s after 1.5 s of quiet. **Stirs** at `stirThreshold` 0.6 (settles below 0.45): EnemySleepVisual lifts
  the head halfway, twitches, breathes faster, stops the "z z" and plays a mumble (`stirClip`, generated if empty,
  routed to Enemies); wakes at 1. Touch and barks still wake at once. Hooks: `Disturbance`, `IsStirring`, `OnStir`.
  **Feedback** (EnemySleepVisual): the "z z" rise faster as the meter fills (`zSpeedAsleep` 0.35 -> `zSpeedAwake`
  1.8 rises/s) and stay visible while it stirs; looping snore while asleep (`snoreClip` = the user's
  `Assets/Audio/Enemy/snore_loop.wav`, trimmed from `snore.wav`: 2.95-15.3 s, 3 snores, seamless; random start per
  sleeper; 3D up to 14 m; fades out while stirring unless `snoreWhileStirring`); `growlClip` (`growl.wav`) once on
  waking; `stirClip` = `snore_loud.wav` (the loudest snore of `snore.wav`, 7.08-8.6 s) when it starts stirring.
  **Restless body** as the meter fills (before stirring): weight shifts / shoulder rolls (`restlessSway` 12 deg at
  full), head rises (`restlessHeadLift`), breathing speeds up (`breathRate` 0.22 -> 0.55 breaths/s), and a small
  flinch each time noise reaches it (`flinchAngle` 10). Measured: head sway 1 deg at rest -> 13 deg at 50%. All routed to Enemies (louder while listening). Assigned on both CombatZone_Extended sleepers (and by its
  builder); the snowy forest sleeper has no clips yet.
  Status label: Stalker `showStatusLabel` (was `showDebugState`, renamed with FormerlySerializedAs);
  **Tools > Enemies > Toggle Status Labels** flips it on every enemy in the open scene.
  Sleep values live on the Stalker, not in StalkerProfile. Gizmo (always drawn for sleepers with the meter): ground
  ring at `disturbanceRadius` (blue -> red as it fills in Play mode) + orange touch radius. Tested (CombatZone_Extended, scripted): walking the
  scent trail past the sentry peaks at 17%; pacing 3-4 m from him stirs at ~15 s, wakes at ~32 s; freezing once
  it stirs lets it settle; dragging survivor 1 away from the area 1 guard barely registers (the drag starts 6 m
  from him), dragging toward him reached 56%. Running not tested (scripted movement can't run). **EnemySleepVisual**: no sleep clip in the soldier pack, so the chest and
  head slump over the idle pose (with slow breathing) and a "z z" TextMesh rises above the head.
- **ScentTrail discovery** (`requireDiscovery`, DISCOVERY header; on for both forest trails): hidden until the
  sniffing dog comes within `discoverRadius` 2.5 m of the first point ("Picked up a scent: ..."); while hidden, a
  faint puff rises from the start when sniffing nearby (`showStartHint`). `Discovered`, `Discover()`, events.
- Tested 2026-12-16 (scripted, 0 Console errors): trail hidden at 5.6 m, discovered at 1.4 m; finding the dead
  soldier completes step 1, he can't be grabbed; walking past the sleeper at ~2 m doesn't wake him; touching does
  (investigate -> chase -> catch), then he sleeps at his spot again; a bark wakes him; patrol loop all reachable;
  drag from the survivor's cabin through its south door completes the level. Waking by running not tested
  (scripted movement can't run).

### Combat zone extended (Scripts/Editor/CombatZoneExtendedBuilder.cs)  (proposal A + user change, 2026-12-17)
- `Assets/Scenes/CombatZone_Extended_Greybox.unity`, **Tools > Combat Zone Extended > Build Scene**: opens
  CombatZone_Greybox, saves it under the new name and adds two areas north along the street (48 x 140 m). Area 1 is
  the original level unchanged except: north wall opened at x 17..30, and its patrol soldier is now a **sleeping
  guard** leaning on the east wall of the soldier's room (45.4, 35), 4 m from the wounded soldier (`startAsleep`,
  no patrol, `EnemySleepVisual.leanBack` 10, a new option: hips lean back). The proposals page:
  `Docs/Layouts/CombatZone_NorthProposals.html`. Change area 1 in CombatZone_Greybox, the rest in the builder.
- Area 2 (z 48..92, market quarter): forward aid post by the south gate (SafeZone, checkpoint, extraction for
  survivor 2), schoolhouse + shop row (W), 5 market stalls you hide under + church ruin with survivor 2 (E),
  sandbag barricade across the street at z 71 (gap x 17..20) with a sleeping sentry behind it (22, 72.3), Easy
  patrol around the market, fallen soldiers, tin shutter, wreck. Trail 2 passes 3.5 m from the sentry (walk).
- Area 3 (z 96..140, front line): MG at (22, 137.5) firing down the street (cone 16, range 38), sandbag covers
  across the street at z 121 with a 3 m gap (cross between bursts), trench open at both ends, craters, shelling
  over z 98..126, Normal patrol around the bunker with survivor 3, evac helipad NW (8.5, 132.5).
- User changes 2026-12-17: shelling off (`Shelling_FrontLine` inactive; switch it on to bring the bombs back),
  survivors dragged at walking speed (`dragSpeedMultiplier` 1 on the three survivors; the WoundedSoldier prefab keeps
  0.55 for the other scenes), survivor 1 moved to (42.3, 35) so his head is just past the trail's last point.
- MissionDirector: find S1 -> drag to the pad -> find S2 -> drag to the aid post (checkpoint) -> find S3 (MG and
  front patrol switch on) -> drag to the helipad -> end card. Builder helpers of VerticalSliceBuilder /
  CombatZoneGreyboxBuilder are `internal` for it; prefab-instance edits are saved with
  `PrefabUtility.RecordPrefabInstancePropertyModifications`.
- Tested 2026-12-17 (scripted, 0 Console errors): all 6 steps complete; guard and sentry stay asleep through the
  drags/walks; patrol loops and paths between areas complete; MG kills in the gap (~3 s), not behind cover (14 s).
  One unexplained dog death near the sentry in 1 of 5 walks (not reproduced, no kill event logged).

### Ruined walls (Level/RuinedWall.cs, RuinedWallKit.cs, Editor/RuinedWallEditor.cs, RuinsPackSetup.cs)  (2026-12-21)
- **The pack is not in the repo** (paid asset, public repo; user decision 2026-12-23): after cloning, import it from the
  Asset Store into the same folder, then run **Tools > Ruins** > Convert Pack Materials To URP, Make Pack Models
  Readable and Remove LODs From Pack Prefabs. The kit asset finds its prefabs by GUID.
- Art pack **Stylized World War 1 - Western front** (`Assets/Stylized World War 1 - Western front/`, imported by the
  user): real-scale broken house walls (doors ~2.2 m), props, trenches, vehicles. Its materials were Built-in
  (pink): **Tools > Ruins > Convert Pack Materials To URP** switched the Amplify "Dirt" ones (walls) to
  `Assets/Shaders/RuinsDirt.shader` (DogHorror/RuinsDirt: same property names, color atlas x world triplanar dirt,
  depth/normals passes for the charcoal effect) and the Standard/particle ones through URP's upgraders.
- Wall pieces (`Bld_House_Destroyed_*`): one slab along local X, outside face +Z, ~0.3 m thick, pivot on the ground,
  foundation 1.82 m below it. Straight: 04 (5 m, 1.3-2.9 m tall), 05 (doorway), 06 (4 m, 0.7-1.8, window notch),
  Shard_01/02 (2.7/1.6 m). With a corner at +X: 07, 08, 09 (two storeys). T (cross wall): 02, 03. U (gable): 01.
- **RuinedWall** component: `length`, `height`, `heightVariation`, `seed`, `openings` (center/width along the wall),
  fills each solid run along its +Z with the kit's straight segments, overlap 0.35 m, alternate +/-0.025 m (no
  z-fighting), ~half flipped. **No stretching** (user feedback: the texture stretched with length/height): segments
  are only scaled evenly (`minPieceScale` 0.75 .. `maxPieceScale` 1.5, natural 0.92-1.08); a lower top is made by
  setting the segment into the ground (foundation 1.82 m, keeps >= 0.5 m above ground), a taller one by scaling up
  (reachable max = tallest segment x maxPieceScale, ~4.4 m: the Inspector warns above it); segments are picked by
  how well their height fits; the last one of a run is sized to end exactly (never a sliver, never into an
  opening). Rubble at the foot (no colliders, `rubbleHeight` 0.22: the dog's step
  offset is 0.25). Collision: a mesh collider per segment (LOD0) + an invisible **solid core** box up to
  `solidCoreHeight` 1.1 m along each run, so dips in the broken top never let the dog (jump ~0.83 m) through.
  Regenerates when edited (inspector: Regenerate / New Seed / Clear; undo-aware). Segments are plain copies.
- **RuinedWallKit** `Assets/Ruins/RuinedWallKit_WW1.asset` (**Tools > Ruins > Create Wall Kit** re-measures): 04, 06
  (weight 1), Shard_01 0.6, Shard_02 0.25, 05 weight 0 (its doorway would look open while the core blocks it);
  6 rubble prefabs. Also turns on Read/Write for the kit's models: enemies build their NavMesh at runtime from
  colliders, which can't read non-readable meshes in a build. **Tools > Ruins > Make Pack Models Readable** does it
  for all 327 pack models (done 2026-12-21; needed for any pack prefab with colliders placed by hand).
- **No LODs** (user request 2026-12-21: hard to prototype with): **Tools > Ruins > Remove LODs From Pack Prefabs**
  stripped the LOD groups from all 341 pack prefabs (333 edited, 3 presets updated through their nested prefabs;
  1290 lower-LOD renderers removed): only LOD0 (+ its colliders) stays, objects keep their `_LOD0` names.
  RuinedWall's `removeLods` (on) does the same to generated segments/rubble (`RuinedWall.StripLods`).
- **Tools > Ruins > Convert Selected Greybox Walls**: each greybox `Wall` group (rows of `Piece` boxes) under the
  selection becomes `Wall_Ruined` on the same line with the same gaps and height range (core capped at the lowest
  greybox piece); the greybox group is only switched off. **Restore Selected Greybox Walls** reverses it.
  **New Ruined Wall** places one at the Scene view's focus.
- Tried on `Ruin_Soldier` (CombatZone_Extended, area 1): 5 walls, openings kept exactly (west door 2.6, inner door
  2.6, south breach 1.8). Tested: NavMesh paths street -> guard, survivor 1 -> extraction pad (48 m), front ->
  back room complete; the dog walks through both doors both ways; 0/27 jumps at the north/east/south walls get
  over (re-tested after the no-stretch change).
- Next ideas: corner pieces (07-09) at wall corners, door openings with the pack's door frames, boarded doors.

### On hold
- Dog vision (DogVision / MotionTarget: motion glow, focus): parked as draft PR #10 (branch `feature/dog-vision`, notes in its `Docs/VisionMechanic.md`). It conflicts with main (DogController changed a lot since: drag hooks, jump sync): rebase it onto main and resolve the DogController conflicts before reviving it.
- Option: A/D only orbit the camera while the dog stands still.
