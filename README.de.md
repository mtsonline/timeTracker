# timeTracker

Schlanke **Arbeitszeit- und Todo-Verwaltung** – für **Windows** (PowerShell-Script oder C#-Programm)
und **Linux** (grafisch mit Symbol im Infobereich oder als Textoberfläche im Terminal). Alle Daten
liegen in einfachen Dateien (CSV und JSON). Der Datenordner kann daher über Nextcloud, Syncthing, ein
Netzlaufwerk o. ä. zwischen mehreren Rechnern synchronisiert werden. Alle vier Varianten verwenden
exakt dieselben Dateiformate und können nebeneinander auf denselben Daten arbeiten.

| Variante | Ordner | Technik |
|---|---|---|
| Windows, Script | `windows/` | PowerShell 5.1+, Windows Forms, Symbol im Infobereich – nichts zu bauen |
| Windows, Programm | `windows-csharp/` | C# 5 / .NET Framework 4.8, ein Fenster + Infobereich, für Screenreader gebaut (NVDA, JAWS, Sprachausgabe); gebaut mit dem in Windows enthaltenen Compiler |
| Linux, Desktop | `linux/zeiterfassung.py` | Python 3 + GTK 3, Symbol im Infobereich |
| Linux, Terminal | `linux/zeiterfassung_tui.py` | Python 3 + curses (Standardbibliothek) – auch über SSH, ohne Desktop |

🇬🇧 [English version](README.md)

![Dauer eintragen](docs/images/entry-dialog-linux.png)

## Funktionen

- **Arbeitszeit erfassen** mit wenigen Tasten: Kategorie → Unterkategorie → Task → Minuten
  (globale Tastenkürzel `Strg+Alt+Z` Menü, `Strg+Alt+A` Task hinzufügen). Im Dauer-Dialog sind
  zusätzlich Woche, Tag und Uhrzeit wählbar (Standard: jetzt) – also auch **rückwirkende** Einträge –
  sowie eigene Felder
- Listen sind immer **alphabetisch** sortiert; gespeicherte Tasks lassen sich wieder entfernen
- **Wochen-Worklog** als CSV (`worklogs/<Montag>_worklog.csv`) und zusammengefasster **Wochen-Report**
- **Todos** für Woche / Monat / Jahr / Sonstiges mit **Todo-Report** in Markdown;
  beim Erledigen wird die Zeit ins Worklog gebucht
- **Export** von Wochen-Report (CSV) und Todo-Report (Markdown) als `<Name>_KW<nn>_<Jahr>_…`
  in einen frei wählbaren Ordner
- **Konfigurierbare Spalten**: Worklog-Spalten an- und abwählen (inkl. *Uhrzeit*, *Endzeit*,
  *Wochentag*, *Dauer h:mm*, *Benutzer*), Reihenfolge und Überschriften ändern, eigene Felder
  hinzufügen. Bestehende Dateien werden erst angepasst, wenn in sie geschrieben wird; auch die
  Spalten des Todo-Reports sind einstellbar
- Oberfläche auf **Deutsch und Englisch**
- **Sync-sicher**: jede Änderung wird frisch aus der Datei gelesen und sofort geschrieben
  (atomarer Austausch, rotierende Backups); mehrere Rechner überschreiben sich nicht gegenseitig
- Tastaturbedienung: Enter/→ auswählen, Esc/← zurück, F5 aktualisieren

## Schnellstart

| | Windows (PowerShell) | Windows (C#) | Linux Desktop | Linux Terminal |
|---|---|---|---|---|
| Voraussetzungen | Windows 10/11 | Windows 10/11 (.NET Framework 4.8, vorinstalliert) | `python3-gi`, `gir1.2-gtk-3.0`, `gir1.2-ayatanaappindicator3-0.1` (installiert `install.sh`) | nur `python3` |
| Dateien | `windows/zeiterfassung.ps1`, `start-zeiterfassung.cmd` | `windows-csharp/` → `build.cmd` erzeugt `Zeiterfassung.exe` | `linux/zeiterfassung.py`, `install.sh` | `linux/zeiterfassung_tui.py` + `zeiterfassung.py` |
| Start | Doppelklick auf `start-zeiterfassung.cmd` | Doppelklick auf `Zeiterfassung.exe` | `sh install.sh`, danach `python3 zeiterfassung.py &` | `python3 zeiterfassung_tui.py` |

Die Programmdateien **in den Datenordner** legen (z. B. einen Nextcloud-Ordner) – die Daten
werden neben dem Script gespeichert. Details: [Installationsanleitung](docs/de/installationsanleitung.md) ·
[Benutzerhandbuch](docs/de/benutzerhandbuch.md)

## Dateien im Datenordner

```
<Datenordner>/
├── zeiterfassung.ps1 / Zeiterfassung.exe / zeiterfassung.py / zeiterfassung_tui.py
├── categories.json      Kategorien und Unterkategorien
├── tasks.json           Task-Katalog je Kategorie::Unterkategorie
├── todo.json            Todos
├── columns.json         Spalten-Konfiguration (gilt für alle Rechner)
├── backups/             rotierende Backups (.0 = neuestes … .9)
└── worklogs/
    ├── 2026-11-02_worklog.csv
    └── backups/
```

Persönliche Einstellungen (Name, Export-Pfad, Sprache) werden **pro Rechner** gespeichert:
`%APPDATA%\Zeiterfassung\settings.json` (Windows) bzw. `~/.config/zeiterfassung/settings.json` (Linux).

## Lizenz

[MIT](LICENSE) © 2026 mtsonline
