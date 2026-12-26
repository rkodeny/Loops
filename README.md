# LOOPS — Complete adventure edition
**The world resets. ECHO remembers.**

[🎮 Play Loops in your browser](https://rkodeny.itch.io/loops)

A lightweight Unity 6 cooperative sci-fi puzzle adventure with four missions, a
persistent tabular reinforcement learning agent, a title screen, level briefings,
pause screen, mission completion, final ending, practice mode and learning metrics.
All game geometry and UI are generated locally in C# (no downloaded asset packs,
Python environment, network connections, or ML-Agents dependency).

## Import into your existing Loops project
This package deliberately has its own namespace and named asset folder; it does not
replace your original Prototype scene, RobotLearner, LoopManager or PlayerController.

1. In Unity, stop Play mode and save your current Prototype.
2. Unzip this archive in Finder. In the extracted `Loops/Assets` folder,
   copy the entire **Loops** folder.
3. In Finder, open your existing project's **Assets** folder (for example
   `/Users/aurko/Loops/Assets`) and paste the folder. It should look like:
   `YourUnityProject/Assets/Loops/Runtime/LoopCore.cs`.
   Do not copy the outer Assets folder into Assets.
4. Return to Unity and wait for scripts to compile. Check the Console for red errors.
5. In the macOS top menu choose **Loops > 1. Create or Open Complete Game**.
   Unity will create a separate scene at `Assets/Loops/Loops.unity`.
   It may look empty outside Play mode; the station is built by the game on startup.
6. Press Play, open the Game tab, and click **Begin Expedition**. Maximize the Game tab
   if necessary. Press Enter on the mission briefing.

If updating a previously imported copy, stop Play, save the scene, ensure there is
only one folder containing these three scripts (named **Loops**), and merge/replace
the source files while preserving Unity-generated .meta files. Do not delete an
existing scene. The Create or Open menu renames an existing LoopsComplete.unity
inside Assets/Loops to Loops.unity while retaining its asset GUID. The internal
namespace and saved-memory keys are unchanged for compatibility.

## Play
- WASD or arrows: move your explorer (blue suit).
- Walk onto amber circuit pads to restore their power. A and B open matching bulkheads.
- ECHO (white/cyan robot) autonomously explores. It must reach the cyan switch.
- Once all required circuits and ECHO's terminal are active, the escape pad turns
  green. Walk onto it to clear the mission.
- R: rewind now. The level's player, robot, circuits and timer reset, but ECHO retains
  its Q-table. Watch it get better.
- T: run 60 accelerated simulator rehearsals with circuits already powered. This is
  explicitly optional training, not a scripted path or an automatic mission win.
  It is useful if a mission's first learning loops are slow.
- B: benchmark the current frozen greedy Q policy against random actions (50 trials
  each, same starting cell, all required circuits on, 160 decisions maximum);
  neither policy is updated during the benchmark.
- F6: export the current session's live, rehearsal and benchmark results to CSV.
  The Unity Console logs the actual output location in Application.persistentDataPath.
- Esc: pause. Pause menu also offers practice, benchmark and export buttons.
- ECHO's Q-table is saved locally per mission. Continue resumes an unlocked mission.
  Begin Expedition starts at mission 1, keeping previously learned memory.
  Use the title-screen erase option to start fresh; it asks for confirmation.

Blue lanes are player-only, cyan lanes robot-only; red temporal fractures return
the player to spawn and subtract four seconds, or return ECHO to spawn with a
negative reward. The exit does not clear a mission simply because the player
arrives early.

## Campaign
1. The Airlock — learn the basics of simultaneous exploration and escaping.
2. The Divide — the player opens a bulkhead by powering circuit A.
3. The Reactor — ECHO cannot complete the route before both circuits open.
4. Last Transmission — two circuits, access lanes, and temporal fractures.
   Complete the final escape to reveal the ending.

## Implementation
- `LoopCore.cs`: maps, explicit grid transition rules, Q-learning, training
  rollouts and metrics. State = position + two-bit circuit mask; actions = N/S/W/E.
  Reward combines terminal success, a step cost, blocked-action penalty,
  potential-based Manhattan shaping, and hazard cost.
  Alpha 0.24, gamma 0.96, exponential exploration decay with a 0.08 minimum.
  ECHO uses the learned Q values, not a pathfinder. There is a separate policy
  for each mission. This is tabular RL, not PPO or a generalizing neural policy.
- `LoopsGame.cs`: world generation, 3D visuals, controls, circuit mechanics,
  resets, screen flow, HUD, local memory and CSV export.
- `LoopsInstaller.cs`: editor menus for scene setup, validation and macOS build.

The position-and-mask state makes gate changes observable to the policy. A later
version could introduce richer state, procedural layouts and a deep policy to
generalize across unseen maps. The campaign is intentionally limited in scope to
remain suitable for a laptop.

## Verify / export
- In Unity, use **Loops > 2. Validate Maps and Learning** to exercise the actual C#
  map transitions, reachability and seeded learning demonstration. Open Console.
- `Tests/validate_logic.py` is an independent Python model of the map and Q update
  that can be run with Python 3 (standard library only):
  `python3 Tests/validate_logic.py`. It parses the exact level layouts from C#
  and checks all four levels, required gates, frozen-policy isolation, and seeded
  Q-learning versus random. Results are in `Tests/validation_results.txt`.
- For the visual smoke test in Unity, start a new game, walk onto circuits on
  mission 2 onward, observe gate opening, wait for ECHO's goal, move onto the exit,
  then verify the next mission and final ending. Try R, pause, T, B and export.
  Use the title erase option before a fresh experiment.
- To create a standalone macOS app, stop Play, select **Loops > 3. Build macOS App**
  and choose a destination. Unity must have macOS Build Support installed.
  This builds only the generated Loops scene, not the old Prototype.
  An unsigned local app is intended for the owner's development/testing; distribution
  may require separate signing and notarization.

## Verification status
Independent Python tests passed for all four maps and a frozen-policy experiment
(12 seeds per mission, 30 evaluation episodes per seed; 120 training episodes,
160-decision cap, circuits open). Python RNG is not Unity/C# RNG. These are
model-level results, not measured Unity gameplay results or a verified macOS binary.
Unity Editor and a C# compiler were unavailable in the development environment,
so compilation, rendering and the Unity build must be verified in your installed
Unity 6.7 LTS editor. If a red Console error appears, send the first full error
and it can be corrected without rebuilding your prototype.

Keep this exact package and your original V0.1 as separate checkpoints. The included .gitignore is for your actual Unity project root, alongside Assets, Packages and ProjectSettings.
