<div align="center">

<img src="Assets/logo.png" alt="Arcon" width="120">

# Arcon

**Cut off and restore the network connection of any Windows application in one click.**

English | [Русский](README.ru.md)

</div>

Arcon is a small Windows utility that blocks network access for a single program of your choice. It does not modify the program and does not touch the rest of your connection. Everything is done with standard Windows Firewall rules, so it works with any `.exe`.

## Features

- Block and restore network access for any executable
- Timed disconnect: cut the connection for 3 seconds and bring it back automatically
- Compact mode: collapse the window into one round always-on-top button
- Status indicator and clear result messages
- Remembers the last selected program
- Safe restore: rules are always removed after a timed disconnect, even if something fails
- Log file for troubleshooting

## Download

Grab the latest `Arcon.exe` from the [Releases](../../releases) page. It is a self-contained build, .NET does not need to be installed.

Requirements: Windows 10 or 11 (x64), administrator rights, Windows Firewall enabled.

## Usage

1. Right-click `Arcon.exe` and choose **Run as administrator**.
2. Click **Выбрать** (Select) and pick the `.exe` you want to control. The choice is remembered.
3. Use the buttons:

| Button | What it does |
|---|---|
| Ограничить (Block) | Creates inbound and outbound block rules for the program |
| Восстановить (Restore) | Removes the rules |
| Разрыв на 3 с (3 s disconnect) | Blocks the program for 3 seconds, then restores access automatically |

The interface is in Russian.

The colored gem shows the current state: green means allowed, red means blocked, amber means partially blocked, gray means nothing is selected.

### Compact mode

The circle button in the title bar collapses the window into a single round button that stays on top of other windows.

- Click: timed disconnect, a ring around the button counts down the 3 seconds
- Drag: move the button
- Right-click: menu (expand, close)

If an error happens (no file selected, no administrator rights), the window expands by itself and shows the reason.

## How it works

For every selected executable Arcon creates two Windows Firewall rules with the action Block, named `Arcon_<hash>_OUT` and `Arcon_<hash>_IN`. The state is detected by checking whether these rules exist, using `netsh` exit codes, so it does not depend on the system language. The rules are visible in `wf.msc`. The target program is never modified.

Files created by Arcon:

- Logs: `%LocalAppData%\Arcon\logs`
- Settings: `%LocalAppData%\Arcon\settings.json`

## Build from source

Requires Windows and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```
dotnet run -c Release
```

Single-file release build:

```
build.cmd
```

The result is `publish\Arcon.exe`. Run it as administrator.

## Project layout

| Path | Purpose |
|---|---|
| `MainWindow.xaml`, `ViewModels/` | UI (MVVM) |
| `State/AppStateManager.cs` | State and operations |
| `Services/` | netsh runner, firewall service, elevation, settings, file picker |
| `Logging/` | File logger |

The timed disconnect length is the `PulseSeconds` constant in `ViewModels/MainViewModel.cs`. If you change it, update the animation `Duration` of the countdown ring in `MainWindow.xaml` too.

## Troubleshooting

- **The buttons say administrator rights are required.** Restart Arcon as administrator.
- **The program stayed connected during a short disconnect.** Many programs survive a brief network drop and just reconnect. Use Block, wait as long as you need, then Restore.
- **Access stayed blocked.** Open Arcon and press Restore, or delete the `Arcon_*` rules in `wf.msc`.
- **Windows SmartScreen warning.** The executable is not code-signed. Choose More info, then Run anyway, or build it yourself from source.
- **Blocking has no effect.** Make sure Windows Firewall is on and is not managed by group policy or third-party software.

## Disclaimer

Arcon is provided as is, without warranty. You are responsible for how you use it. Interrupting the connection of some online services may violate their terms of use.

## License

[MIT](LICENSE) © 2026 akervrag
