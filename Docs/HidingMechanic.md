# Hiding mechanic

Status: **working prototype** (branch `feature/hiding-spots`, December 2026).
Inspired by hiding in lockers and under beds in horror games: since the player is a dog,
the hiding spots are low places like **under cars**.

---

## 1. How it works now

1. The dog walks near a hiding spot. A prompt appears at the bottom of the screen: `[E] Hide under the car`.
2. The player presses **E**:
   - The screen fades to black (0.35 s).
   - While black: the dog is moved to the spot's **Hide Point**, its controls and CharacterController
     are switched off, and its model is hidden.
   - The camera switches to the spot's **View Point** (dog eye level, looking out from under the car).
   - The screen fades back in (0.45 s).
3. While hidden, the mouse looks around a little (default 50° left/right, 15° up/down).
   The prompt shows `[E] Leave`.
4. The player presses **E** again: fade to black, the dog appears at the **Exit Point**,
   controls and the normal camera come back, fade in.

There is **no crouch animation**: the fade covers the moment of getting in and out.

## 2. Scripts

| Script | Goes on | Job |
|---|---|---|
| `Assets/Scripts/Interactables/HidingSpot.cs` | Each hiding place (car, bed, bench...) | Defines the spot: prompt text, range, Hide/View/Exit points, look limits. Draws gizmos in the Scene view. |
| `Assets/Scripts/Dog/Abilities/DogHiding.cs` | The `Dog` | Finds the nearest free spot, handles the key, the fade, moving the dog, and the hidden camera. |

### For enemies (later)
`DogHiding` exposes:
- `IsHidden` (true while fully hidden), `IsTransitioning` (true while fading in/out)
- `CurrentSpot` (where the dog is hiding)
- events `OnHide(HidingSpot)` and `OnUnhide(HidingSpot)`

## 3. Setting up a new hiding spot

1. Add `HidingSpot` to the object (or an empty next to it).
2. Create three empty children and assign them:
   - **HidePoint**: where the dog lies; its blue arrow = the direction the dog faces.
   - **ViewPoint**: camera position and look direction while hidden (about 0.3 m high, near the edge
     of the car so the player sees out).
   - **ExitPoint**: where the dog comes out; its blue arrow = the direction it faces afterwards.
     Make sure it's outside every collider.
3. Set **Interact Radius** so the yellow circle covers the side(s) the dog can enter from.
4. Press Play and test with **E**.

Every point is optional: without them the spot uses its own position and forward direction,
and the dog comes back out where it went in.

### Scene gizmos
- Yellow circle: interact range
- Green sphere + line: Hide Point
- Blue sphere + lines: View Point and the look limits
- Red sphere + line: Exit Point

## 4. Placeholder to replace

`HidingSpot_TestCar` in `MainGameScene` is a **grey block car** built from cubes (Body, Cabin, 4 Wheels).
To replace it with a real car model:
- Keep the `HidingSpot` component and the HidePoint / ViewPoint / ExitPoint children (or recreate them).
- Delete the cube children and add the car model as a child.
- Check the ground clearance: the dog's capsule is ~0.56 m tall, so with a real collider under
  0.56 m the dog can't walk under the car on its own (good, it should only get under by hiding).
- Re-check the View Point: the camera should see out from under the car, not into the wheels.

## 5. Ideas to improve the feel (to do)

### Getting in and out
- [ ] Replace the instant swap with a short **crawl**: the dog walks/slides to the Hide Point
      during the fade, or use the **Sleep_b** (lying down) animation so the dog visibly lies under the car.
- [ ] Shorter fade, or a fade that starts **on the camera move** (dip to black while the camera
      flies down to the View Point) instead of a full black cut.
- [ ] Option to **keep the dog's model visible** (paws in front of the camera) instead of hiding it.
- [ ] Only allow hiding when the dog **faces** the spot (not just being in range).

### While hidden
- [ ] **Audio**: muffle the world (low-pass filter), add the dog's breathing/panting,
      heartbeat-style tension when an enemy is near.
- [ ] Slow **breathing sway** on the camera; a darker **vignette** around the view.
- [ ] **Peek**: lean left/right or slightly forward to see more.
- [ ] Limit how long the dog can stay hidden, or make it whimper if it stays too long (risk/reward).

### UI and input
- [ ] Replace the `OnGUI` prompt and fade with proper UI (icon + text, uGUI or UI Toolkit).
- [ ] Move the hide key to the new **Input System** and support a gamepad button.
- [ ] Show the prompt only when no enemy has line of sight (or show it in red as a warning).

### Exits
- [ ] Several Exit Points per spot (front/back of the car); pick the one closest to where the camera looks.
- [ ] Check the exit is **free** before leaving (an enemy or object standing there).

### Enemies (when they exist)
- [ ] If an enemy **sees the dog going in**, the spot is not safe: the enemy searches it / drags the dog out.
- [ ] Barking while hidden gives away the position.
- [ ] Enemies ignore the dog while `IsHidden` unless they saw it enter.

## 6. Known limitations

- While hidden, the dog's CharacterController is off (so the car doesn't push it), and `DogController`
  is disabled; both come back on exit.
- The project uses **Enter Play Mode Options without domain/scene reload**: if a hiding test leaves
  something odd on the second run, restart Play mode or reload the scene.
- Only one spot can be occupied by the dog at a time (there is only one dog).
