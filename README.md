# timeTracker

Lightweight **time and todo tracker** – for **Windows** (PowerShell script or C# program) and
**Linux** (graphical tray app or text interface for the terminal). Everything is stored in plain
files (CSV and JSON), so the data folder can be synchronised between several computers with
Nextcloud, Syncthing, a network share and the like. All four variants use exactly the same file
formats and can be used side by side on the same data.

| Variant | Folder | Technology |
|---|---|---|
| Windows, script | `windows/` | PowerShell 5.1+, Windows Forms, tray icon – nothing to build |
| Windows, program | `windows-csharp/` | C# 5 / .NET Framework 4.8, one window + tray, built for screen readers (NVDA, JAWS, Narrator); built with the compiler included in Windows |
| Linux, desktop | `linux/zeiterfassung.py` | Python 3 + GTK 3, tray icon |
| Linux, terminal | `linux/zeiterfassung_tui.py` | Python 3 + curses (standard library) – works over SSH, no desktop needed |

🇩🇪 [Deutsche Version](README.de.md)

![Menu](docs/images/menu-linux-en.png)

## Features

- **Log work time** in a few keystrokes: category → subcategory → task → minutes
  (global hotkeys `Ctrl+Alt+Z` menu, `Ctrl+Alt+A` add task). The duration dialog also lets you
  pick week, day and time (default: now) – so entries can be made **retroactively** – and fill in
  your own fields
- Lists are always sorted **alphabetically**; saved tasks can be removed again
- **Weekly worklog** as CSV (`worklogs/<monday>_worklog.csv`) and a summarised **weekly report**
- **Todos** per week / month / year / other, with a Markdown **todo report**;
  completing a todo books the time into the worklog
- **Export** of the weekly report (CSV) and the todo report (Markdown) as
  `<name>_KW<nn>_<year>_…` into a folder of your choice
- **Configurable columns**: check/uncheck the worklog columns (incl. *time*, *end time*, *weekday*,
  *duration h:mm*, *user*), reorder them, rename headers and add your own fields. Existing files are
  only adapted when something is written to them; the todo report columns are configurable too
- **German and English** user interface
- **Sync-safe**: every change is read fresh from disk and written immediately (atomic replace,
  rotating backups), so several computers don't overwrite each other
- Keyboard-friendly: Enter/→ select, Esc/← back, F5 refresh

## Quick start

| | Windows (PowerShell) | Windows (C#) | Linux desktop | Linux terminal |
|---|---|---|---|---|
| Requirements | Windows 10/11 | Windows 10/11 (.NET Framework 4.8, built-in) | `python3-gi`, `gir1.2-gtk-3.0`, `gir1.2-ayatanaappindicator3-0.1` (installed by `install.sh`) | `python3` only |
| Files | `windows/zeiterfassung.ps1`, `start-zeiterfassung.cmd` | `windows-csharp/` → `build.cmd` creates `Zeiterfassung.exe` | `linux/zeiterfassung.py`, `install.sh` | `linux/zeiterfassung_tui.py` + `zeiterfassung.py` |
| Start | double-click `start-zeiterfassung.cmd` | double-click `Zeiterfassung.exe` | `sh install.sh`, then `python3 zeiterfassung.py &` | `python3 zeiterfassung_tui.py` |

Put the program files **into your data folder** (e.g. a Nextcloud folder) – the data is stored
next to the script. Details: [Installation guide](docs/en/install-guide.md) ·
[User guide](docs/en/user-guide.md)

## Data files

```
<data folder>/
├── zeiterfassung.ps1 / Zeiterfassung.exe / zeiterfassung.py / zeiterfassung_tui.py
├── categories.json      categories and subcategories
├── tasks.json           task catalogue per category::subcategory
├── todo.json            todos
├── columns.json         column configuration (shared by all computers)
├── backups/             rotating backups (.0 = newest … .9)
└── worklogs/
    ├── 2026-11-02_worklog.csv
    └── backups/
```

Personal settings (user name, export path, language) are stored **per computer**:
`%APPDATA%\Zeiterfassung\settings.json` (Windows) or `~/.config/zeiterfassung/settings.json` (Linux).

Default worklog format (UTF‑8 with BOM, `;`, CRLF):

```
Datum;Projekt oder IT-Service;Tätigkeitskategorie;kurze Tätigkeitsbeschreibung;Aufwand bzw. Dauer
2026-11-03;IT;Server;Patching;45
```

## License

[MIT](LICENSE) © 2026 mtsonline
