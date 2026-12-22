<p align="center">
  <img src="src/BdoTimers.App/Assets/app.png" width="96" height="96" alt="BDO Timers icon">
</p>

<h1 align="center">BDO Timers</h1>

<p align="center">World bosses, life skill timers and checklists for Black Desert Online.</p>
<p align="center">Windows 10 / 11 &nbsp; · &nbsp; x64 &nbsp; · &nbsp; Europe &amp; North America</p>
<p align="center">Most of the app is customizable, from timers and alerts to shortcuts and the overlay.</p>

<p align="center">
  <a href="https://github.com/feluminais/BdoTimers/releases"><strong>Releases</strong></a>
  &nbsp; · &nbsp;
  <a href="https://github.com/feluminais/BdoTimers/issues">Report an issue</a>
  &nbsp; · &nbsp;
  <a href="CONTRIBUTING.md">Build &amp; contribute</a>
</p>

![Today with the next boss spawn, the next 24 hours, running timers, daily and weekly tasks and Garmoth's weekly kills](docs/images/today.png)

## Today

The next boss spawn counts down at the top, with the one after it and the alert times. Below it, the next 24 hours of
spawns, timers and resets; on the right, the timers that are running and your daily and weekly tasks.
Daily tasks, Weekly tasks and Garmoth can be hidden in **Settings → Today**.

![Schedule's Calendar with a month of boss spawns, timers, events and resets, and the day picked on the right](docs/images/schedule-month.png)

## Schedule

World boss schedules for EU and NA, shown in your local time. **Calendar** opens first: a month of boss spawns, your
timers, events and resets, with a day list beside it and **New event** to add a one-time event. **Bosses** shows this
week's grid. Choose which bosses to follow in **Following**; event bosses can be added alongside the built-in timetable.
Garmoth can be done three times a week: turn on the Garmoth tracker in Settings, mark each kill on Today, and after the
third he drops out of alerts and the schedule until the weekly reset. [Timetable sources](docs/boss-region-sources.md).

![Schedule's Bosses tab with this week's boss spawns](docs/images/schedule.png)

## Time Tracking

![Time Tracking screen with Farm, Fishing, Horse registration, Guild bosses, War of the Roses, a custom countdown and a custom stopwatch](docs/images/timers.png)

- **Farm:** estimated crop growth, including overgrowth up to 200%.
- **Fishing:** elapsed fishing time, with pause and resume.
- **Horse registration:** ten-minute countdowns, with up to ten running at once.
- **Guild bosses:** reminders for your guild's boss runs.
- **War of the Roses:** application deadline and battle reminders on a two-week schedule, with EU/NA times.

**New tracker** adds your own: countdowns, stopwatches, repeating schedules and one-time events.

War of the Roses reminders don't automatically track game cancellations or date changes.
[Schedule sources](docs/boss-region-sources.md).

## To-do

![To-do screen with weekly quest groups, daily tasks and completed rows](docs/images/todo.png)

Daily and weekly checklists for quests and life skills, with grouped tasks and automatic resets that catch up
after the app has been closed.

## Alerts and overlay

| Card layout | List layout |
| --- | --- |
| ![Card overlay with boss artwork, spawn countdowns, clocks and a horse registration timer](docs/images/overlay-card.png) | ![List overlay with boss spawn countdowns, clocks and a horse registration timer](docs/images/overlay-list.png) |

Sound, Windows notifications, offline speech and overlay pop-ups for boss spawns and timed events.
Windows notifications need priority access to appear during Do Not Disturb.

The overlay shows boss spawns, running timers and local, server or in-game time in List, Card or Bar layouts.
It can stay pinned, appear briefly for an alert or hotkey, and fade or hide when the pointer gets close.
In **Settings → Overlay**, each timed row (the next boss, Farm, horse registrations, custom timers, Guild bosses and your
own events) can show always, or only from a set time before it happens.

| Default shortcut | Action |
| --- | --- |
| Ctrl+Shift+F8 | Pin or unpin the overlay |
| Ctrl+Shift+F9 | Show the overlay for ten seconds |
| Ctrl+Shift+F10 | Start a horse registration timer |
| Hold Ctrl+Shift | Drag the overlay to move it |

**The overlay needs borderless window mode.** It is a separate, click-through
Windows window; the app does not read game memory, inject code or send keyboard or mouse input to BDO.

## MCP server

The next release adds an [MCP](https://modelcontextprotocol.io) server, so an AI assistant such as Claude can answer
"what spawns next?", start a countdown, tick a to-do or pause alerts while you play. It is off by default: switch on
**Settings → General → Agent access**, then **Copy MCP command** and run it in a terminal (Claude Code), or point any
MCP client at `BdoTimers.Mcp.exe` in the app's folder. The app has to be running.

The server talks to the running app over a local pipe that only your Windows user can open, and changes go through the
same code as the screens, so they show at once. It lists timers and to-dos, shows what is coming up, and can start,
pause or reset countdowns and stopwatches, add countdowns, events and event bosses, turn timers on or off, delete
timers and bosses you made, check and add to-do rows, and pause alerts.

## Install

Download the latest **BdoTimers-Setup-<version>.exe** from
[Releases](https://github.com/feluminais/BdoTimers/releases/latest) and run it.

The first release is unsigned, so Windows may show an unknown-publisher or SmartScreen warning.

The installer requires no admin rights and includes the .NET runtime.

Optional tray mode keeps timers and alerts running after closing the window. The app can also start with Windows.

<details>
<summary>Data, backups and uninstalling</summary>

App data lives in `Data` beside the executable. Backups can be exported and restored in **Settings → Data**.

Uninstall keeps timers, lists and settings unless you choose to delete them.

</details>

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md) for requirements, build commands and the project layout. Bug reports and
feature requests go to [Issues](https://github.com/feluminais/BdoTimers/issues). For a timetable error, include the
region, boss, time and source.

## License

[GPL-3.0](LICENSE). Bundled dependencies are listed in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).

BDO Timers is not affiliated with Pearl Abyss. The game artwork belongs to
© Pearl Abyss and is not covered by the GPL.
