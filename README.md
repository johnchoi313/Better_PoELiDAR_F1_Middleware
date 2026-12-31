# Better_PoELiDAR_F1_Middleware

## F1 Studio for Windows

Run `bin\SxL.Lidar.exe` or the side-by-side build `bin\SxL.Lidar.Settings.exe` (built with `.\build.ps1 -SideBySide`). Close other sensor clients first. To rebuild from PowerShell, run `.\build.ps1`. Use `.\build.ps1 -Test` for loopback tests and a UI preview in `bin\preview.png`. Tests temporarily listen on local TCP 2105. The build uses Windows' 64-bit .NET Framework 4.x compiler, WinForms and System.Drawing. No NuGet packages or vendor binaries are required.

1. The app starts with two simulated contacts and UDP disabled. Use the wheel over the map to zoom and right-drag to pan. Double right-click to reset the view.
2. Close any other F1 viewer. Enter the sensor IPv4 address and click **Connect to F1**. The default comes from the vendor example. The PC needs to reach TCP 2105 and receive the sensor's configured UDP stream. Check the sensor's target IP and firewall if no scans arrive. Connecting queries the target port. Only the device panel can write settings. Changing source stops output.
3. Select **Pick four corners**. Place an object in the scan plane at each projected corner and click its return on the map in projector order (top left, top right, bottom right, bottom left). Gray returns remain visible outside the current boundary. The quadrilateral must be convex. Mint marks accepted samples and gold circles mark cluster centers.
4. With the area empty, optionally **Capture background**. Only returns closer than the background by more than the foreground margin pass. Learning averages valid returns over the selected frame count (default 10) and suspends contact output while learning. Recapture after moving the sensor or restarting. Adjust max range, minimum intensity, maximum gap between adjacent samples and minimum samples per contact.
5. Enter a listener IPv4 address and port, then **Start UDP**. Demo mode sends simulated contacts. **Save settings** stores fields and calibration in `%LOCALAPPDATA%\SxL.Lidar\settings.txt`. Network connections and the background are session-only.

## Device settings and diagnostics

Open **Device settings / Scan speed** to read the sensor. This pauses an active connection and turns off app UDP output. Closing resumes acquisition at the original address. Restart output manually. The header shows the last speed read for that address, measured complete scans and rays per second, incomplete scans detected since connection, angular spacing and processing time. Missing entire rotations cannot be counted. Processing time excludes drawing and transport.

The settings panel uses the vendor SDK's JSON-RPC command names. Writes are experimental and tested against a simulator only. **Apply changes** sends changed values after confirmation, then reads back. **Save to device** requests persistence of current device settings. **Save settings** on the main screen only saves the local profile. Network edits can break connectivity immediately. Record the old values and change one field at a time. After changing device IP, reconnect manually using its new address. The sensor target is the PC receiving raw scans, separate from the app's JSON destination.

Scroll down the sidebar for advanced filters and tracking. These controls implement our own algorithms. Point fusion is the maximum gap between consecutive samples in mm. Width uses the distance between the first and last sample. Angles are measured from sensor forward. Matching compares successive raw centroids. Drag filter suppresses movement inside a deadband. Smoothing weights the previous position. Hold retains a missing contact for the given frame count, and delay requires that many extra frames before activation. Inversion affects output only. A UDP cap of zero sends every processed frame. A positive cap sets a maximum in Hz without synthesizing frames.

## Receiver contract

Each UTF-8 JSON datagram replaces the full active set. Example

```json
{"frame":1,"touches":[{"id":1,"x":0.27000,"y":0.20978}]}
```

Coordinates run from 0 to 1 with the origin at projector top left and Y increasing down. Frame numbers restart with output. An empty array clears all contacts. Clear stale state after 500 ms without packets in case the final datagram is lost. IDs use nearest neighbors within the match radius (default 150 mm) between successive processed scans and may change on crossings or occlusion.

## Implementation

The C# files under Core are independent of WinForms. A future Unity adapter can start F1, poll Latest for a new array reference, process it with Detector and read Touches on the main thread. Stop and wait on shutdown. Desktop contains drawing, demo, settings and UI. The original SDK remains in poelidar_sdk for reference.

The decoder assumes eight consecutive blocks with equal sample counts, little-endian ranges in 2 mm units and a 270-degree sweep. Packet length and ordering are checked. The header checksum algorithm is unverified. Tests use synthetic packets. Validate actual firmware, scan orientation, coverage and accuracy on hardware before deployment.

