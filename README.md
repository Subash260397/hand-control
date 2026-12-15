# Hand Control

Control your laptop by waving your hand at the webcam: **mouse pointer, clicks, drag, scroll, zoom, image browsing, sound, display and windows**. No mouse, no extra hardware.

Built with C# (.NET 8 WinForms) + WebView2 + Google MediaPipe hand tracking. Runs on .NET 8 or newer (`RollForward=Major`).

## Modes

Hold **🤟 (index + pinky up) for 1 second** to switch: **🖱 MOUSE → 🔊 MEDIA → 🔍 VIEW → 🪟 WINDOW → 🖱 MOUSE**.
The current mode and gesture are shown at the top of the window.

### 🖱 MOUSE (start mode)

| Gesture | Action |
|---|---|
| ✋ or ☝️, move your hand | Move the pointer (covers all monitors) |
| 🤏 Pinch thumb + index | Left click |
| 🤏 Pinch twice quickly | Double-click |
| 🤏 Pinch, hold, move, let go | Drag (move windows, drag files) |
| 🤏 Pinch thumb + middle finger | Right-click |
| ✊ Fist, move up / down | Zoom in / out at the pointer |
| ✌️ Move sideways | Next / previous image (your left = next, like a phone) |
| ✌️ Move up / down | Scroll |

- The pointer follows your index knuckle, so it stays still while you pinch. It also freezes for a moment when a pinch starts, so clicks don't slip.
- While ✌️ moves sideways, the label shows progress, e.g. `✌️ ◀ next 60%`.
- Next / previous image presses → / ←, which goes to the window in front, so click the photo viewer first.

### 🔊 MEDIA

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
| ✋ Open palm, flick down | Minimise | Minimises the window in front |
| ☝️ One finger, flick right / left | Next / previous app | Alt + Tab / Alt + Shift + Tab |
| ✊ Fist, hold 1 s | Show desktop | Win + D |
| ✌️ Two fingers, hold 1 s | Task view | Win + Tab |

The HandControl window sits in the bottom-right corner and never takes focus, so shortcuts go to the app you are working in. It still has a taskbar button, and you can drag it by its title bar.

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
5. `Input.cs` sends the pointer position, clicks, keyboard shortcuts and mouse wheel / middle-button events with `SendInput` for MOUSE, VIEW and WINDOW modes.

## Tips

| Problem | Fix |
|---|---|
| Stuck on "Loading…" | Check the internet connection (model downloads on first run) |
| Gesture flickers | Use better light, keep your hand 40–80 cm from the camera |
| Brightness doesn't change | WMI only works on the laptop's built-in screen, not external monitors |
| Too sensitive | Lower `SENSITIVITY` in `web/hand.html` |
| Zoom / pan / scroll too fast or slow | Change `ZOOM_STEP`, `PAN_GAIN`, `SCROLL_STEP`, `FIST_ZOOM_STEP` in `web/hand.html` |
| Pointer can't reach the screen edges | Shrink `BOX` (the camera area mapped to the desktop) |
| Clicks too easy / too hard | Change `PINCH_ON` / `PINCH_OFF` |
| ✌️ swipe never reaches 100% | Lower `SWIPE_DIST`; if it says "Next image" but nothing changes, `handcontrol.log` shows which app got the key |
| "An Application Control policy has blocked this file" | Windows Smart App Control blocks the unsigned exe: Windows Security → App & browser control → Smart App Control → Off |
| Shortcuts don't reach an app | Apps running as administrator ignore input from normal apps; run HandControl as administrator too |
| Display turned off | Move the mouse or press a key to wake it |
