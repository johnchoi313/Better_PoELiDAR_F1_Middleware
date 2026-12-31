<p align="center">
  <img src="images/icon.png" width="88" alt="F1 Studio icon">
</p>

<h1 align="center">SxL &nbsp; / &nbsp; F1 Studio</h1>

<p align="center"><strong>Turn a projected wall or floor into a multi-touch surface.</strong><br>
Windows middleware for the CPJ Robot PoE LiDAR F1</p>

<p align="center">
  <a href="#quick-start">Quick start</a> ·
  <a href="#hardware">Hardware</a> ·
  <a href="#calibration">Calibration</a> ·
  <a href="#tracking">Tracking</a> ·
  <a href="#udp-output">UDP output</a> ·
  <a href="#installations">Installations</a> ·
  <a href="#license">License</a>
</p>

[![Two live F1 sensors tracking one contact on a centered grid with three UDP destinations](images/SxL.Lidar_uX9vbr0zVf.png)](images/SxL.Lidar_uX9vbr0zVf.png)

<p align="center"><sub>Two live sensors, one touch. Cyan and pink returns combine into contact <b>#14</b> at approximately <b>(0.23, 0.00) m</b>. Gray points trace the empty room.</sub></p>

F1 Studio reads 2D scans directly from one or more F1 sensors. Draw a box around the projection, capture the empty scene, and send touch positions to Unity, TouchDesigner, or any app that can read JSON over UDP.

| One Windows EXE | One map per surface | Multiple receivers |
| --- | --- | --- |
| Runs without the vendor viewer or SDK binaries. | Combine overlapping sensors for coverage, or run separate windows for independent floors and walls. | Send the same tracked blobs to a local app and a second machine at once. |

## Quick start

**[Download the Windows EXE](https://github.com/johnchoi313/Better_PoELiDAR_F1_Middleware/releases/latest/download/Better_PoELiDAR_F1_Middleware.exe)** and run it to try the demo without hardware. Each [GitHub release](https://github.com/johnchoi313/Better_PoELiDAR_F1_Middleware/releases) includes a SHA-256 checksum.

**Build from source.** On a 64-bit Windows PC with the .NET Framework 4.x compiler, open PowerShell in the repository root and run the following commands.

```powershell
.\build.ps1
.\bin\Better_PoELiDAR_F1_Middleware.exe
```

The build produces a single `bin\Better_PoELiDAR_F1_Middleware.exe`. The repository excludes build output. No NuGet restore or vendor installation is required.

GitHub Actions runs `.\build.ps1 -Test` on Windows when changes to the app, icon, build script or release workflow reach `main`. Successful runs publish the EXE as `build-<run number>`. Documentation-only commits skip publication. To publish manually, select **Actions → Windows release → Run workflow** on `main`.

1. A new profile opens in **Demo** with two simulated contacts. Use **Run demo** to return to it later. Switching to demo disconnects live sensors and stops UDP.
2. Click **Draw box**, then drag around the area you want to track. Press **F** to fit the box in view.
3. Under **UDP / JSON**, leave the destination at `127.0.0.1` and port `7000`. Run the [sample receiver](#sample-receiver), then click **Start UDP**.
4. Watch the coordinates change as the simulated contacts move. Try **Flip Y** or a centered axis and compare the values on the map with the packets.

> [!NOTE]
> Saved profiles automatically connect their configured sensors and start UDP on launch. Stop UDP before editing destinations. **Save settings as…** chooses the file for subsequent autosaves.

<details>
<summary><strong>See the four-sensor demo</strong></summary>

[![Demo with four sensors, two contacts and the grid hidden](images/f1-studio.png)](images/f1-studio.png)

Each sensor has its own angle and range. Here the grid is hidden, but the corner values and zero marks stay visible. The second sensor row is collapsed and still contributes scans.

</details>

## Hardware

<p align="center">
  <a href="https://www.poelidar.com/product/poe-lidar-f1/"><img src="https://www.poelidar.com/wp-content/uploads/2023/07/2023-05-30-100738-768x1024.jpg" width="32%" alt="CPJ Robot PoE Interactive LiDAR F1 product photo"></a>
  &nbsp;&nbsp;
  <a href="https://www.poelidar.com/product/poe-lidar-f1/"><img src="https://www.poelidar.com/wp-content/uploads/2023/07/2023-05-30-101437-768x1024.jpg" width="32%" alt="Second view of the F1 sensor from the manufacturer"></a>
</p>
<p align="center">
  <strong><a href="https://www.poelidar.com/product/poe-lidar-f1/">Buy the PoE Interactive LiDAR F1 from CPJ Robot ↗</a></strong><br>
  <sub>Product photographs hosted by CPJ Robot · <a href="https://www.poelidar.com/download-center/">Manufacturer downloads</a></sub>
</p>

### Connect a real sensor

Power the F1 through a suitable PoE switch or injector, connect the Windows PC to the same Ethernet network, and close any other viewer using that sensor. Mount the sensor so its scanning plane crosses the objects you want to detect.

| Connection | Example | Purpose |
| --- | --- | --- |
| PC Ethernet adapter | `192.168.10.10` with mask `255.255.255.0` | Example unused address on a dedicated sensor network |
| F1 sensor | `192.168.10.160` | Each sensor needs its own address |
| PC → F1 | TCP `2105` | Control and settings |
| F1 → PC | UDP port configured on the sensor | Raw scans, queried automatically |
| F1 Studio → receiver | UDP `127.0.0.1:7000` | Processed touch data, configurable in F1 Studio |

If the sensor address is unknown, click **Ping subnet**. The app checks `192.168.10.1` through `.254` on a matching local network and skips the PC’s own addresses. **Replies** lists responding hosts. Selecting one adds a disconnected row or selects an existing row. A reply alone cannot identify an F1, and some devices ignore ping.

Enter the address in a sensor row and click **Connect**. Look for **Live**, a nonzero ray count, and a moving scan rate. If the sensor responds but no points appear, check its raw UDP target, the PC’s Ethernet address, and the inbound firewall rule for that port.

## Calibration

### 1. Place the sensors

Each color identifies one sensor and its points. Click the number to change color, drag the numbered marker to move the sensor, and drag the orange handle to rotate it. Expand or collapse a row using its status arrow. Set **Angle** and **Range** independently on each row. The **Min** and **Max** labels on the boundary lines show angles relative to that sensor’s forward direction. Range arcs are one meter apart.

For multiple sensors, click **+ Add F1** and use a distinct IP for each. **Auto-align** keeps Sensor 1 fixed and estimates the others from overlapping scans. Use a still scene with several distinct features at the same height. Repeating walls can produce ambiguous matches. Verify the overlay before enabling **Lock positions**. Use **Save settings as…** first if you want to preserve an earlier calibration.

### 2. Define the projection

**Draw box** arms a single drag. The box stays fixed afterward. X increases to the right and Y increases downward by default. Choose the origin for each axis separately.

| Example 4 × 3 m box | Top left | Center | Bottom right |
| --- | --- | --- | --- |
| Both axes start at zero | `(0, 0)` | `(2, 1.5)` | `(4, 3)` |
| Both axes centered | `(-2, -1.5)` | `(0, 0)` | `(2, 1.5)` |

**Flip X** and **Flip Y** reverse the corresponding grid and UDP coordinates. The sidebar keeps absolute sensor positions, where positive Y moves up. Sensor labels on the map use box coordinates, even outside the box. Turning off **Show box grid** keeps the zero and end labels visible.

| Control | Action |
| --- | --- |
| Mouse wheel / right-drag | Zoom at the pointer / pan |
| **F** / **Esc** | Fit the box / cancel drawing |
| Double right-click | Reset zoom and pan while preserving calibration |
| **Reset box & view** | Replace the box with the default 4.8 × 3.3 m area and reset the view |
| Vertical edge tabs | Hide either sidebar for more map space |

### 3. Learn the empty scene

Clear the area and click **Capture all backgrounds**. Each live sensor averages its own scans. At 10 Hz, the default 10 frames take about a second. Learning pauses detection on that sensor. Offline sensors keep their saved backgrounds.

**Foreground** is the minimum change in distance required to pass the background filter. With a 2 m wall and a 0.060 m margin, a return must be closer than 1.940 m. **Show background** toggles the gray returns without affecting UDP. Recapture after moving a sensor or changing scan resolution.

## Tracking

<table>
<tr>
<td width="50%"><img src="images/live-contacts.png" alt="Two tracked contacts with overlapping yellow circles and points from two LiDARs"></td>
<td>

**Why two circles can overlap**

One sensor groups neighboring points into a blob. F1 Studio then combines nearby detections from different sensors and matches them across frames.

The gold ring shows the measured spread of the points. Its radius can be smoothed separately. Two rings can overlap and still represent distinct contacts.

</td>
</tr>
</table>

### Tune by symptom

| What you see | What to change |
| --- | --- |
| A finger disappears at the far end | Lower **Min points** or the lower **Width** limit. A distant object spans fewer rays. |
| Two objects become one in a single scan | Lower **Point fusion**. This limits the gap between consecutive valid points. Missing points split the group. |
| One object appears twice across sensors | Check alignment, then increase **Multi-sensor merge**. Reduce it if neighbors merge. |
| A moving touch gets a new ID | Increase **Frame match**. At 10 updates per second, a touch moving 2 m/s travels about 0.2 m per update. |
| A stationary touch jitters | Raise **Drag filter** slightly. Movement is measured from the last reported position. |
| A drag feels sluggish | Reduce **Position smoothing**. At 50%, each update moves halfway toward the detection after the drag threshold is crossed. |
| The circle pulses | Increase **Size smoothing**. This smooths both the preview circle and the diameter sent over UDP. |
| Touches flicker or appear briefly | Increase **Hold** to bridge missed updates or **Delay** to require extra detections before reporting a new touch. |

**Width** measures the distance between the first and last points of a blob before merging. **Min intensity** rejects weak returns on a 0–255 scale. Start at zero if dark materials are hard to detect. Hover over a label or field for help.

## UDP output

Each destination receives the same UTF-8 JSON datagram. Each packet contains a **complete snapshot** of the active blobs, configured LiDARs and calibrated box. Receivers should replace their previous snapshot whenever a new packet arrives. If you used an earlier build, change the array key from `touches` to `blobs`.

Click **Start UDP → View JSON** to see the latest outgoing packet. The window refreshes up to 10 times per second and adds whitespace for readability. **Pause preview** freezes the display for copying while UDP continues sending.

This example shows one blob and two sensors facing each other across a centered 4 × 3 m box.

```json
{
  "frame": 125,
  "bounds": {
    "minX": -2.00000, "maxX": 2.00000,
    "minY": -1.50000, "maxY": 1.50000,
    "width": 4.00000, "length": 3.00000
  },
  "lidars": [
    { "lidarnum": 1, "x": 0.00000, "y": -1.50000, "rotation": 0.00000 },
    { "lidarnum": 2, "x": 0.00000, "y": 1.50000, "rotation": 180.00000 }
  ],
  "blobs": [
    { "id": 14, "x": 0.23000, "y": 0.00000, "size": 0.12000, "points": 24 }
  ]
}
```

| Field | Meaning |
| --- | --- |
| `frame` | 64-bit sequence number. Restarts when UDP output starts again. |
| `bounds.minX`, `bounds.maxX`, `bounds.minY`, `bounds.maxY` | Numeric limits of each box axis in meters. Flipping an axis swaps its physical ends and keeps the limits in ascending order. |
| `bounds.width`, `bounds.length` | Box dimensions in meters. Width is the X span and length is the Y span. |
| `lidars[].lidarnum` | Sensor number in the sidebar, starting at 1. The list includes configured sensors even when disconnected. |
| `lidars[].x`, `lidars[].y` | Sensor position in the same box coordinates as the blobs, in meters. Sensors can be outside the bounds. |
| `lidars[].rotation` | Forward heading in degrees from 0 inclusive to 360 exclusive. Positive Y is 0°, positive X is 90°, negative Y is 180° and negative X is 270°. Axis flips affect heading. |
| `blobs[].id` | Integer contact identifier. Use a 64-bit type in the receiver. |
| `blobs[].x`, `blobs[].y` | Position in **meters** relative to the box, with the selected origins and flips applied. |
| `blobs[].size` | Blob **diameter in meters** after size smoothing. In this example, 0.12 m is a 12 cm diameter. |
| `blobs[].points` | Integer count of filtered scan points that form the blob, summed across all contributing sensors. |

The app measures the radius from the blob center to its farthest contributing point. **Size smoothing** affects the reported diameter. The point count stays unsmoothed. During **Hold**, both values come from the last observation.

An empty `"blobs": []` releases every contact. The packet still includes `lidars` and `bounds`, including when you stop UDP. Clear stale contacts if packets stop arriving. A 500 ms timeout is a starting point at 10 Hz. Increase it for slower output.

For Unity, map box X and Y to local X and Z. Use `Quaternion.Euler(0, lidar.rotation, 0)` for a sensor model facing local +Z. The Unity template exposes `receiver.Blobs`, `receiver.Lidars` and `receiver.Bounds`.

- **+ Add target** sends to another IPv4 address and port. Stop output before editing. Each target retries independently.
- **UDP cap** limits updates per second. Zero sends every processed update without changing the sensor scan rate.
- **Num decimal places** sets 0–9 decimal places for all box dimensions and limits, sensor positions and rotations, blob positions and diameters. The default is 5. Three places give millimeter steps. Frame numbers, sensor numbers, blob IDs and point counts remain integers.
- **Increment blobs** keeps a tracked ID across updates. Turn it off to number visible contacts from 1 in each packet. Those numbers can shift when a contact disappears.

### Sample receiver

This Python 3 example uses only the standard library. Start it on the same PC and send to `127.0.0.1:7000`. Move a contact, then clear the surface to see the empty list.

```python
import json
import socket

with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as receiver:
    receiver.bind(("127.0.0.1", 7000))
    while True:
        data, _ = receiver.recvfrom(65535)
        packet = json.loads(data)
        print(packet["frame"], packet["bounds"], packet["lidars"], packet["blobs"])
```

For a receiver expecting normalized positions, divide each zero-based coordinate by its box dimension. For a centered axis, divide by the dimension and add `0.5`. F1 Studio already applies flips before transmission.

## Installations

**One window represents one plane.** Put redundant sensors for one wall in the same window. Use separate profiles for a wall and a floor. A normal launch takes the first available numbered slot. To make the assignment predictable, run each command in its own PowerShell window or use shortcuts.

```powershell
.\bin\Better_PoELiDAR_F1_Middleware.exe --profile "Left Wall"
.\bin\Better_PoELiDAR_F1_Middleware.exe --profile Floor
.\bin\Better_PoELiDAR_F1_Middleware.exe --slot 2
```

Each slot or named profile can be opened once. Sensors in one window can share a raw UDP port. Use distinct raw ports across windows and separate JSON destinations to keep installations independent.

<details>
<summary><strong>Autosave, sign-in and crash recovery</strong></summary>

- The bottom bar shows the active file. **Save settings as…** changes where edits are saved. **Open settings…** switches profiles, reconnects the configured sensors, and starts UDP. Each slot remembers its last path.
- The default directory is `%LOCALAPPDATA%\SxL.Lidar`. Slot 1 uses `settings.txt`, slot 2 uses `settings-2.txt`, and named profiles use `profile-Name.txt`. Calibration, sensor placements, live backgrounds, filters and destinations are saved locally.
- A supervisor starts the visible app, restarts it after unexpected exits, and restarts a window that stays unresponsive for about a minute. Close the window normally to stop both processes. Recovery events go to a size-limited log in the default profile directory.
- To launch at sign-in, place a shortcut to the EXE with the desired profile arguments in `shell:startup`. The app asks Windows to keep the PC and display awake while running. A signed-in Windows session is required.
- Before deploying, test sensor disconnection and recovery, reboots, receiver timeouts, display power settings and multi-day operation with the actual hardware.

</details>

<details>
<summary><strong>Device settings and diagnostics</strong></summary>

Open **Settings** on a sensor row to read its scan speed and network settings. Only that sensor pauses. The top bar reports live sensors, rays, contacts and output status on the left. On the right, compare the configured speed with measured scans per second, points per second, incomplete scans, angular spacing and processing time.

<img src="images/device-settings.png" width="480" alt="F1 device settings showing network fields, scan speed and unavailable identity queries">

Some firmware may reject serial number or device information requests while still returning scan and network values. In this example, port `3235` carries raw scans. The JSON receiver has a separate destination.

**Hardware writes are experimental.** The SDK lists the commands but its [setIP implementation](poelidar_sdk/poelidar_sdk/src/poelidar_impl.cpp#L385) is unfinished. **Apply changes** sends changed values after confirmation and attempts to read them back. **Save to device** requests persistence. Changing an IP can break the connection before either operation completes. Record the original network settings first. Local profile autosave does not write to the sensor.

</details>

## Development

| Path | Contents |
| --- | --- |
| [Core](Core/) | C# F1 transport, packet decoder, sensor alignment, detection, tracking and UDP output. Independent of WinForms. |
| [Desktop](Desktop/) | Windows Forms viewer, demo, profiles, hardware settings and supervisor. |
| [Tests](Tests/) | Synthetic scans, loopback devices, UI checks and a 20,000-frame tracking test. |
| [poelidar_sdk](poelidar_sdk/) | Original vendor reference source. The [build script](build.ps1) compiles only the C# implementation. |

Close F1 Studio before rebuilding. Run `.\build.ps1 -Test` to run the checks, generate a preview under `bin\`, and rebuild the EXE. Tests temporarily listen on local TCP port `2105`. The decoder expects eight blocks per rotation, equal sample counts, 0.002 m range units and a 270° sweep. The packet checksum algorithm remains unverified.

## License

The original F1 Studio middleware and documentation are available under the [MIT License](LICENSE) · © 2026 John Choi.

The [original PoELiDAR SDK](poelidar_sdk/) remains under the [Apache License 2.0](poelidar_sdk/LICENSE) · © 2023–2024 Shanghai CPJRobot Co., Ltd. The manufacturer’s product photographs are linked from its website and are excluded from the MIT license.

