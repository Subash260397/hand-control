# Hand Control

Control your laptop's **sound, display, zoom / pan and windows** by waving your hand at the webcam. No mouse, no extra hardware.

Built with C# (.NET 8 WinForms) + WebView2 + Google MediaPipe hand tracking.

## Modes

Hold **🤟 (index + pinky up) for 1 second** to switch: **🔊 MEDIA → 🔍 VIEW → 🪟 WINDOW → 🔊 MEDIA**.
The current mode and gesture are shown at the top of the window.

### 🔊 MEDIA (start mode)

| Gesture | Action |
|---|---|
| ✋ Open palm, move up / down | Volume up / down |
| ✌️ Two fingers, move up / down | Screen brightness up / down |
| ✊ Fist, hold ½ s | Mute / unmute |
| 👍 Thumbs up, hold 1 s | Play / pause |
| ☝️ One finger, flick left / right | Previous / next track |
| 👎 Thumbs down, hold 1.5 s | Display off |

### 🔍 VIEW (zoom & pan, works in AutoCAD, browsers, PDF, Photos, Office)

| Gesture | Action | Sent to Windows |
|---|---|---|
| ✊ Fist, then move the hand | Pan (grab & drag) | Middle-button drag |
| ☝️ Index up, open / close thumb | Zoom in / out | Wheel in AutoCAD, Ctrl + wheel elsewhere |
| ✌️ Two fingers, move up / down | Scroll | Mouse wheel |
| 👍 Thumbs up, hold 1 s | Zoom extents / reset zoom | Double middle-click in AutoCAD, Ctrl + 0 elsewhere |

Zoom and pan happen where the mouse pointer is, so leave the pointer over the drawing or page.

### 🪟 WINDOW

| Gesture | Action | Sent to Windows |
|---|---|---|
| ✋ Open palm, flick left / right | Snap window left / right | Win + ← / → |
| ✋ Open palm, flick up | Maximise | Win + ↑ |
| ✋ Open palm, flick down | Minimise / restore | Win + ↓ |
| ☝️ One finger, flick right / left | Next / previous app | Alt + Tab / Alt + Shift + Tab |
| ✊ Fist, hold 1 s | Show desktop | Win + D |
| ✌️ Two fingers, hold 1 s | Task view | Win + Tab |

The HandControl window sits in the bottom-right corner and never takes focus, so shortcuts go to the app you are working in.

## Run it

Needs the **.NET 8 SDK** (or Visual Studio 2022) and the WebView2 runtime (built into Windows 11).
The hand-tracking model downloads from the internet on first run.

```powershell
dotnet run
```

Or open `HandControl.csproj` in Visual Studio and press F5.

## How it works

1. `web/hand.html` runs MediaPipe on the webcam and finds 21 points on your hand.
2. It checks which fingers are straight to name the gesture, and only switches gesture after it is steady for 4 frames.
3. It sends a small command such as `{cmd:"vol", delta:0.02}` to the C# app.
4. `MainForm.cs` applies it: NAudio for volume and mute, WMI for brightness, media keys for play / next / previous.
5. `Input.cs` sends keyboard shortcuts and mouse wheel / middle-button / move events with `SendInput` for VIEW and WINDOW modes.

## Tips

| Problem | Fix |
|---|---|
| Stuck on "Loading…" | Check the internet connection (model downloads on first run) |
| Gesture flickers | Use better light, keep your hand 40–80 cm from the camera |
| Brightness doesn't change | WMI only works on the laptop's built-in screen, not external monitors |
| Too sensitive | Lower `SENSITIVITY` in `web/hand.html` |
| Zoom / pan / scroll too fast or slow | Change `ZOOM_STEP`, `PAN_GAIN`, `SCROLL_STEP` in `web/hand.html` |
| Shortcuts don't reach an app | Apps running as administrator ignore input from normal apps; run HandControl as administrator too |
| Display turned off | Move the mouse or press a key to wake it |
