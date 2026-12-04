# Copyright

Copyright © 2026 Charlie's Tenacity Ltd. All rights reserved.

This is proprietary software. No permission is granted to copy, modify, distribute, sublicense or use this software except under a written licence issued by Charlie's Tenacity Ltd. Third-party components remain subject to their respective licences.

# Moon Lander

## Moon Lander gameplay

<a href="https://youtu.be/TFbLfbQx19o">
  <img src="https://i.ytimg.com/vi/TFbLfbQx19o/hqdefault.jpg"
       alt="Watch the Moon Lander gameplay video"
       width="480">
</a>

Moon Lander is a Unity flight game inspired by the Apollo 11 landing. Neil Armstrong steered *Eagle* past a crater and boulders to reach safer ground. Your challenge is to find a suitable landing site, slow the capsule, align it with the slope and bring all four feet down together. Thrust follows the capsule's orientation, so tilting changes both where you fly and how much thrust slows your descent. [NASA Apollo 11 Lunar Surface Journal](https://www.nasa.gov/wp-content/uploads/static/history/alsj/a11/a11ov.html)

## Install Unity and clone the project

1. Install [Unity Hub](https://docs.unity.com/en-us/hub/install-hub-win-mac). In the Hub, install the Editor version listed in [ProjectVersion.txt](ProjectSettings/ProjectVersion.txt). The checked project uses **Unity 6.6, 6000.6.7f1**. Add the destination platform's build support if you plan to package the game. [Unity macOS build settings](https://docs.unity.com/en-us/engine/6000.6/manual/platform-specific/apple-mac/macos-delivery/macosbuildsettings)
2. Install [Git](https://git-scm.com/downloads) and [Git LFS](https://docs.github.com/en/repositories/working-with-files/managing-large-files/installing-git-large-file-storage). In Git Bash on Windows or Terminal on macOS, run:

   ```sh
   git lfs install
   git clone https://github.com/CharlieSwires/MoonLander.git
   cd MoonLander
   git lfs pull
   ```

3. In Unity Hub, choose **Projects → Add** and select the cloned `MoonLander` folder. Open `Assets/Scenes/SampleScene.unity` after Unity finishes importing.
4. Inspect **Capsule**. If its Inspector shows **Missing (Mono Script)**, remove that missing component and add **Capsule Behaviour** from `Assets/CapsuleBehaviour.cs`. A fresh clone may regenerate the script's missing `.meta` file with a new GUID. Set up the terrain and crash-video fields below after reattaching it.

## Generate and install the 16 terrain tiles

Use the **tiled-export build** of [LandScapeGen-Maven](https://github.com/CharlieSwires/LandScapeGen-Maven). The generator requires Java 17 or newer. From the tiled-export source folder, build and run it:

```sh
mvn clean package
java -jar target/landscape-gen-1.0.0.jar
```

1. Choose a seed, set **Edges** to **4096**, and export one continuous landscape as a **4 × 4** grid. Each tile contains **1024 × 1024 cells**. Expect **16 OBJ files**, from `terrain0-0.obj` through `terrain3-3.obj`, and any companion files emitted by the exporter. Keep the companion files with their OBJ files. If you only get a single `terrain.obj`, check that you launched the tiled-export build.
2. Copy the exported files into `Assets/`. The current game clone does not include the OBJ files. In the scene, remove the old **missing terrain prefab instances** if Unity shows them, then drag the 16 imported models into the Hierarchy.
3. Give the tiles consistent import scale and axis settings. Keep their exported relative alignment. For OBJ files that share the same exported coordinate system, use the same scene position, rotation and scale for all 16 roots. Check in the Scene view that the tiles meet edge to edge.
4. Expand each tile instance in the **Hierarchy**. Select its **`default` child**, the object with the **Mesh Filter**. Add a **Mesh Collider** and check that its **Mesh** is the same mesh as the Mesh Filter. Leave **Convex** and **Is Trigger** unchecked. The tiles are static ground and need no Rigidbody. [Unity Mesh Collider reference](https://docs.unity.cn/6000.3/Documentation/Manual/class-MeshCollider.html)
5. Put each collider-bearing child on a **Terrain** layer. Set **Capsule → Capsule Behaviour → Terrain Layers** to include **Terrain**. Check that the capsule has an enabled **Capsule Collider**, a dynamic Rigidbody and **Continuous** collision detection. Position it above the terrain and save the scene.

Drop the capsule from just above a tile to check that it lands. Repeat across a seam. The 1024-cell collider size was tested successfully in this project. Larger single collision meshes passed through during testing.

## Set up the crash explosion

1. Use the explosion MP4 under `Assets/` after Git LFS has downloaded it, or import your own clip.
2. Select the **Camera** under the capsule. Use its **Video Player**, or add one if missing. Set **Source** to **Video Clip**, assign the MP4, and turn off **Play On Awake** and **Loop**.
3. Set **Render Mode** to **Camera Near Plane** and assign the capsule Camera as **Target Camera**. On **Capsule Behaviour**, assign the Video Player to **Crash Video Player**. If the existing video field shows **Missing**, reassign the imported clip. [Unity VideoPlayer camera target](https://docs.unity3d.com/ScriptReference/Video.VideoPlayer-targetCamera.html)

## Run on Windows or Mac

**In the Unity Editor**, open `SampleScene`, click **Play**, focus the **Game** view, and press **Enter**.

| Platform | Build | Run |
|---|---|---|
| Windows | Go to **File → Build Profiles**, activate **Windows**, include `SampleScene` in the scene list, and click **Build**. | Run `MoonLander.exe` from the output folder. Keep `MoonLander_Data/` and the other generated files beside the executable. |
| macOS | Activate **macOS**, include `SampleScene`, select **Apple Silicon** for an M-series Mac, **Intel 64-bit** for an Intel Mac, or the combined option if available, then click **Build**. | Copy the complete `MoonLander.app` bundle to the Mac and open it in Finder. For a personal test build blocked as unverified, see Apple's instructions. [Apple Support](https://support.apple.com/en-gb/102445) |

For a macOS build made on Windows, install **Mac Build Support (Mono)** through Unity Hub and select the **Mono** scripting backend. Build into a folder outside the cloned project to keep packaged game files out of Git. [Unity macOS build settings](https://docs.unity.com/en-us/engine/6000.6/manual/platform-specific/apple-mac/macos-delivery/macosbuildsettings)

## How to play

| Key | Action |
|---|---|
| Enter | Start a flight or submit a qualifying high-score name |
| W / S | Tilt forward or back |
| A / D | Tilt left or right |
| Left / Right arrows | Spin about the capsule's local vertical axis |
| Hold Space | Fire the engine |
| H | Toggle the high-score table |
| R | Restart after the results |
| Q | Quit or stop Play Mode in the Editor |

The engine has **five minutes of total burn time**. Release Space to conserve fuel. The round ends at touchdown. The default landing thresholds below are adjustable in the Inspector, and the worst result across the four checks determines the outcome.

| Check | Successful up to | Crash at or above |
|---|---:|---:|
| Impact speed | 3 m/s | 8 m/s |
| Terrain slope | 20° | 45° |
| Capsule tilt relative to terrain | 12° | 45° |
| Estimated first-to-last foot gap | 0.30 m | 0.75 m |

A value between the two limits causes damage. A clean landing awards **1,000 points per percentage point of fuel remaining**. Damage deducts **50,000 points**. A crash earns no score, plays the explosion and shows results after 10 seconds. Clean and damaged landing results appear immediately.

If you qualify for the **top ten**, type your name and press **Enter**. Scores are saved locally as `capsule-scores.bin` in Unity's persistent data folder using the Saturn-style XOR format.
