# Alt+F4 Meter

A small always-on-top meter that guesses how close you are to rage-quitting.
Runs fully on your PC: no AI service, no internet. The only thing it saves is your
theme choice (plus a startup entry if you turn that on).

## Run
Double-click `AltF4Meter.exe`. Drag the meter to move it. Right-click it (or the
tray icon) to hide, pause, reset, start with Windows, or quit.

## What raises the score
- Text in the active window: "you died", "defeat", "connection lost", stack
  traces, "build failed", "not responding" and so on
- Sudden red flashes on screen
- Backspace / undo / Esc spam, rage clicking, keyboard smashing, mouse shaking
- Frantic window switching, frozen apps
- Actually pressing Alt+F4 (+40)

The score halves every 45 seconds of peace.

From 99 to 100 it shows decimals, points count for only 2% as much, and it
cools slowly.

## Themes
Right-click, then Theme: Dark, Light, Neon, Terminal or Bubblegum (boxes), plus Redline (a precision gauge with a peak marker) and Vitals (a heart trace), both free-floating and animated.

## Auto Alt+F4
Off every time the app starts; turn it on from the right-click menu. At 100% a
5-second countdown begins, then the active window gets a normal close request.
Press Esc or switch windows to cancel. It fires again only after the score has
dropped below 80. **Unsaved work can be lost.**

## Sound
Two right-click options, both off every time the app starts:
- **Listen to my mic:** shouting and bangs, loudness only. Nothing is recorded,
  saved or turned into words. Pause releases the mic. Sensitivity is adjustable.
- **Listen to PC sound:** sudden loud blasts from your speakers or headphones.

## Limits
- Text reading uses Windows OCR, so very stylised game fonts may be missed.
- Some exclusive-fullscreen games block screen capture; use borderless windowed.
- It reads any matching words, including in an article about errors.

## Tweak and rebuild
Edit the `Rules` list in `src/AltF4Meter.cs`, quit the app, then run:

    powershell -ExecutionPolicy Bypass -File .\build.ps1
