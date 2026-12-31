# Better_PoELiDAR_F1_Middleware

## F1 Studio for Windows

Run `bin\SxL.Lidar.exe`. Close other clients using the same physical sensor first. To rebuild, close F1 Studio and run `.\build.ps1` from PowerShell. Use `.\build.ps1 -Test` for loopback tests and a UI preview in `bin\preview.png`. Tests temporarily listen on local TCP 2105. The build uses Windows' 64-bit .NET Framework 4.x compiler, WinForms and System.Drawing. No NuGet packages or vendor binaries are required.

1. On launch the app connects all sensors in the saved profile and retries offline sensors. New slots start in demo mode on first launch. Saved profiles start UDP automatically. First-run demo mode leaves UDP off. Use the wheel over the map to zoom and right-drag to pan. Press **F** to center and fit the drawn box. Double right-click to reset the view.
2. Close any other F1 viewer. For an unknown address, use **Ping subnet** under **Connect all**. It checks 192.168.10.1 through .254 on a matching local network, excluding the PC. Open **Replies** to select an existing sensor or add an address. A response can come from any device, and some devices ignore ping. Added rows are saved but stay disconnected until connected manually or at the next startup. For initial setup, enter the sensor IPv4 address and click **Connect all**. Disconnect a sensor to change its address. The default comes from the vendor example. The PC needs to reach TCP 2105 and receive the sensor's configured UDP stream. Check the sensor's target IP and firewall if no scans arrive. Connecting queries the target port. Only the device panel can write settings. Changing source stops output.
3. Click **Draw box**, then drag in either direction to set the rectangular surface. Drawing switches off after one box. Esc cancels. Grid ranges automatically follow the box width and height in meters. Choose a zero-based or centered range independently for X and Y. Coordinates increase rightward and downward by default. **Flip X** and **Flip Y** reverse the corresponding grid and UDP axes without moving the box or sensors. A 4 m axis spans 0 to 4 m or −2 to 2 m. UDP uses these same meter coordinates even when the grid is hidden. Each sensor has range arcs at one-meter intervals. **Show meters** adds labels and a cursor readout. Each sensor's boundary lines show its angle limits relative to its heading. The arcs start at the minimum range and end at the maximum.
4. With the area empty, click **Capture all backgrounds** to learn a separate background for every sensor currently receiving scans. Only returns closer than the background by more than the foreground margin pass. Learning averages valid returns over the selected frame count (default 10) and suspends contact output while learning. Learned background points appear gray. Clear **Show background** at the top of the right sidebar to hide them without changing detection or UDP output. Recapture after moving a sensor. Adjust max range, minimum intensity, maximum gap between adjacent samples and minimum samples per contact.
5. Enter a listener IPv4 address and port, then **Start UDP**. If UDP is already running, click **Stop UDP** to edit the targets first. Demo mode sends simulated contacts. The app automatically saves calibration, sensor placements, window bounds, filters, UDP targets and captured live backgrounds in the active file.

Use **Save settings as...** to choose a new autosave file or **Open settings...** to load an existing one. Each instance remembers its chosen path and displays it in the title bar. Opening a file stops active connections and UDP after confirmation. The app automatically connects the sensors and starts UDP using the opened file.

## Multiple windows and sensors

Each window represents one plane. Double-clicking the EXE chooses the first available numbered profile. Instance 1 keeps the original settings.txt under %LOCALAPPDATA%\SxL.Lidar. Other slots use settings-2.txt and so on. Launch order determines which available slot opens. For a stable installation use a shortcut or one of these PowerShell commands from the repository.

```powershell
.\bin\SxL.Lidar.exe --profile "Left Wall"
.\bin\SxL.Lidar.exe --profile Floor
.\bin\SxL.Lidar.exe --slot 2
```

Opening an already active named profile or explicit slot is blocked. Each sensor needs a distinct IP. Sensors in the same window can share a raw UDP port. Use distinct raw UDP ports across windows and separate JSON destinations to keep the planes independent.

For redundancy, click **+ Add F1**. Each row has an editable IPv4 address while disconnected, a numbered color picker, a status indicator, **Connect** or **Disconnect**, and **Settings**. Connection errors appear in the bottom bar during automatic retries. Disconnect the affected row to cancel retries. Drag its numbered marker to place it, then drag the orange handle to rotate clockwise from forward. Right-drag pans. Match common stationary objects in both scans, lock positions and draw the shared box once for the whole plane. One click captures all live sensors. Offline sensors keep their saved backgrounds. **Clear all live backgrounds** clears only sensors receiving scans. Recapture after moving hardware or changing scan resolution.

**Auto-align** holds Sensor 1 fixed and estimates the placement of each other online sensor from one snapshot of overlapping raw scans. Use a still scene with several distinct features visible to every scanner, at the same height. Unlock positions first. Weak or ambiguous matches can be skipped, and repeating walls can still give a false match. Placements autosave. Use **Save settings as...** before aligning if you want to preserve a previous setup. Verify the overlay before locking positions. Alignment leaves the box and hardware settings unchanged.

Foreground returns and map markers match the color of their sensor row. Click the numbered swatch to choose a color. Filtered returns are smaller. Gold circles show the radius of each contact across sensors. Labels show the ID and box coordinates in meters. Map labels show each sensor’s box-relative position, heading and maximum range. Positions follow the grid origin and flips even outside the box. Sidebar X and Y stay absolute. Sensor placement and distance fields use meters with 0.001 m steps. **Multi-sensor merge** sets the maximum distance for combining detections from different sensors into one touch. Start at 0.090 m and reduce it if nearby touches merge. Fusion uses the latest available observations, without clock synchronization. Stale observations expire after 350 ms. Other sensors keep working when one goes offline. The header shows the active sensor count and selected device statistics.

## Unattended operation

Every normal launch runs in unattended mode. Windows sign-in startup remains optional. Existing unattended shortcuts still work. To start at sign-in, put a shortcut with the appropriate arguments in the current user’s Startup folder (open shell:startup in Explorer). Run one of these commands for a previously saved profile.

```powershell
.\bin\SxL.Lidar.exe --unattended --profile "Left Wall"
.\bin\SxL.Lidar.exe --unattended --slot 1
```

Opening the EXE starts a supervisor and one visible worker from the same EXE. The worker connects all sensors and starts JSON output from the saved profile. It requests that Windows keep the display and PC awake while running. It cannot prevent power failures, manual sleep, forced restarts or projector power saving. A Windows session must be signed in. No global power settings change. Close the window normally to stop both processes. The supervisor restarts an unexpectedly failed worker with backoff and restarts its own unresponsive worker after about a minute. Unsaved edits are lost on restart. Events go to a size-limited .log file in the default profile directory.

Confirm actual operation before deployment with a multi-day soak test. Check receiver timeouts, per-sensor disconnect and reconnect, projector idle behavior, PC restart and sign-in recovery. Monitor memory, frame rate and touch quality with the actual room and hardware. This is a desktop app, not a pre-login service.

## Device settings and diagnostics

Open **Settings** on a sensor row to read that device or adjust its scan speed. Only that sensor pauses during configuration. Other live sensors and UDP output continue. Closing resumes a previously connected sensor at its original address. The header shows the last speed read for that address, measured complete scans and rays per second, incomplete scans detected since connection, angular spacing and processing time. Missing entire rotations cannot be counted. Processing time excludes drawing and transport.

The settings panel uses the vendor SDK's JSON-RPC command names. Writes are experimental and tested against a simulator only. The SDK lists the write commands, but its setIP implementation is a stub. An address change may disconnect the current session before verification or persistence. **Apply changes** sends changed values after confirmation, then reads back. **Save to device** requests persistence of current device settings. Autosave only updates the local file. Network edits can break connectivity immediately. Record the old values and change one field at a time. After changing device IP, reconnect manually using its new address. The sensor target is the PC receiving raw scans, separate from the app's JSON destination.

Scroll down the sidebar for advanced filters and tracking. These controls implement our own algorithms. Point fusion is the maximum gap between consecutive samples in meters. Width uses the distance between the first and last sample. Angle and range are set separately on each sensor row. New sensors default to −135° through +135° and 0–6 m. Older profiles apply the previous shared limits to each sensor. Min intensity (0–255) rejects returns below the selected signal strength. Matching compares successive raw centroids. Drag filter suppresses movement inside a deadband. Position smoothing and Size smoothing independently weight the previous position and radius. Radius is measured from the raw center so position lag does not enlarge the circle. Size smoothing affects the display only. Hold retains a missing contact for the given frame count, and delay requires that many extra frames before activation. Flips affect the grid and UDP coordinates. A UDP cap of zero sends every processed frame. A positive cap sets a maximum in Hz without synthesizing frames.

## Receiver contract

Use **+ Add target** to add a destination IPv4 address and port on one line. Each destination receives the same frame and sequence number with a shared rate cap. Stop UDP to edit targets. Use × to remove a row. At least one row remains. The saved target list also applies to unattended launches. Each target retries independently after send errors.

Each UTF-8 JSON datagram replaces the full active set. Example

```json
{"frame":1,"touches":[{"id":1,"x":0.27000,"y":0.20978}]}
```

The x and y fields are box coordinates in meters. **Num decimal places** below UDP cap controls how many digits follow the decimal point in these fields (0–9, default 5). Three digits give millimeter steps. This setting leaves detection and tracking precision unchanged. Use 64-bit integers for frame numbers and touch IDs in receivers. Receivers expecting normalized 0–1 values must account for the selected origin and box dimensions. By default the origin is top left and Y increases down. **Increment blobs** is on by default and keeps each tracked ID across frames. Turn it off to number the visible touches from 1 in every frame, on the map and in UDP. These numbers may shift when the list changes. Frame numbers restart with output. An empty array clears all contacts. Clear stale state after 500 ms without packets in case the final datagram is lost. **Frame match** sets the maximum distance for matching a touch to its previous position (default 0.150 m). IDs may change when touches cross or disappear.

## Implementation

The C# files under Core are independent of WinForms. A future Unity adapter can start F1, poll Latest for a new array reference, process it with Detector and read Touches on the main thread. Stop and wait on shutdown. Desktop contains drawing, demo, settings and UI. The original SDK remains in poelidar_sdk for reference.

The decoder assumes eight consecutive blocks with equal sample counts, little-endian ranges in 0.002 m units and a 270-degree sweep. Packet length and ordering are checked. The header checksum algorithm is unverified. Tests use synthetic packets and loopback sockets. The suite covers profile isolation across processes, drag and rotation, sensor fusion and loss, reconnection, forced UDP errors, worker restarts and a 20,000-frame processing test. Validate actual firmware, scan orientation, coverage and accuracy on hardware before deployment.

