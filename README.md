# cover

A minimal always-on-top black overlay for Windows. Drag it over any screen area you want to hide — useful for blocking distracting content, covering sensitive information during screen sharing, or masking parts of your display.

## Features

- **Always on top** — stays above all other windows
- **No focus steal** — never interrupts your active window
- **Draggable** — left-click and drag to reposition
- **Resizable** — drag the small grip in the bottom-right corner
- **Adjustable opacity** — mouse wheel to fade between 20% and 100%
- **Look-through mode** — left-click (no drag) toggles a fully transparent view with a 1px white frame at 20% opacity, so you can check what's beneath without moving the window
- **Hover look-through** — optional mode (context menu) that automatically switches to look-through when the mouse enters the window
- **Locate via tray** — left-click the system tray icon to flash the window so you can find it on screen
- **Persistent state** — position, size, opacity, and mode are saved across restarts

## Controls

| Action | Effect |
|---|---|
| Left-click + drag | Move window |
| Left-click (no drag) | Toggle look-through mode |
| Mouse wheel | Adjust opacity (20%–100%) |
| Grip drag (bottom-right) | Resize window |
| Right-click | Context menu (hover mode toggle, close) |
| Tray icon left-click | Flash window to locate it |
| Tray icon right-click | Context menu |
| Escape | Close |

## Context menu

- **Look through on hover** — when checked, the window automatically becomes transparent while the mouse is over it and returns to cover mode when the mouse leaves
- **Close** — exit the application

## Requirements

- Windows 10 or 11
- [.NET 8 Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)

## Build

```
dotnet build -c Release
```

Output: `bin\Release\net8.0-windows\cover.exe`

## State

Settings are saved to `%LOCALAPPDATA%\cover\state.json`.
