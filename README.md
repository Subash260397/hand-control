# Hand Control

Control your laptop's **sound and display** by waving your hand at the webcam. No mouse, no extra hardware.

Built with C# (.NET 8 WinForms) + WebView2 + Google MediaPipe hand tracking.

## Gestures

| Gesture | Action |
|---|---|
| ✋ Open palm, move up / down | Volume up / down |
| ✌️ Two fingers, move up / down | Screen brightness up / down |
| ✊ Fist, hold ½ s | Mute / unmute |
| 👍 Thumbs up, hold 1 s | Play / pause |
| ☝️ One finger, flick left / right | Previous / next track |
| 👎 Thumbs down, hold 1.5 s | Display off |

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

## Tips

| Problem | Fix |
|---|---|
| Stuck on "Loading…" | Check the internet connection (model downloads on first run) |
| Gesture flickers | Use better light, keep your hand 40–80 cm from the camera |
| Brightness doesn't change | WMI only works on the laptop's built-in screen, not external monitors |
| Too sensitive | Lower `SENSITIVITY` in `web/hand.html` |
| Display turned off | Move the mouse or press a key to wake it |
