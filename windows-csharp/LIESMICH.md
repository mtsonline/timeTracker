# Zeiterfassung – C#-Variante (Windows)

Dritte Variante von timeTracker neben `windows/zeiterfassung.ps1` und `linux/zeiterfassung.py`:
dieselben Funktionen, **dieselben Dateien und Formate**. Aufbau, Bedienung und Barrierefreiheit folgen
Tappy / Feedy (Windows Forms, .NET Framework 4.8, C# 5, keine Fremdbibliotheken).

English: see the [installation guide](../docs/en/install-guide.md) and the [user guide](../docs/en/user-guide.md).

## Bauen und starten

1. `build.cmd` ausführen (Doppelklick). Es nutzt den in Windows enthaltenen C#-Compiler; es muss
   nichts installiert werden. Es entsteht `Zeiterfassung.exe` in diesem Ordner.
2. `Zeiterfassung.exe` **in den Datenordner kopieren** – dorthin, wo `categories.json`, `todo.json`
   und `worklogs\` liegen (bzw. liegen sollen). Die Daten stehen immer neben der Programmdatei,
   genau wie bei `zeiterfassung.ps1`.
3. `Zeiterfassung.exe` starten. Für den Autostart: `Win+R` → `shell:startup` → Verknüpfung anlegen
   (mit dem Zusatz ` --hidden` im Ziel startet es ohne Fenster nur im Infobereich).

Die PowerShell-Variante und die C#-Variante nicht gleichzeitig starten: Beide belegen dieselben
globalen Tastenkürzel. Die Daten können sie aber abwechselnd benutzen.

Optional für direkte NVDA-Ansagen: `nvdaControllerClient64.dll` neben `Zeiterfassung.exe` legen.
Ohne die Datei laufen Ansagen über JAWS bzw. UI Automation; jede Meldung steht außerdem in der Statusleiste.

## Aufbau

- **Startseite**: die Funktionen als Liste – Task hinzufügen, Task entfernen, Task-Report,
  Kategorien, Todos, Todo-Report, Reports exportieren, Einstellungen.
- **Report-Ansicht** (Task-Report, Todo-Report): Text zum Lesen und Kopieren.
- **Todo-Liste**: offene Todos einer Zielgruppe; Eingabe öffnet ein Todo.
- **Menüleiste** (Alt oder F10): Datei, Tasks, Kategorien, Todos, Extras, Hilfe.
- **Hauptmenü** (Pfeil links auf der Startseite, Kontexttaste, Symbol im Infobereich): dieselbe
  Reihenfolge wie in den anderen Varianten, oben die heutige Arbeitszeit.
- **Statusleiste**: letzte Rückmeldung; sie wird zusätzlich angesagt (abschaltbar unter Extras).

Überall gilt: Eingabe oder Pfeil rechts geht vor, Pfeil links oder Escape geht zurück.
Auf der Startseite schließt Escape das Fenster; das Programm läuft im Infobereich weiter.

## Tasten

| Taste | Funktion |
|---|---|
| Eingabe, Pfeil rechts | Eintrag ausführen bzw. auswählen |
| Pfeil links, Escape | zurück (auf der Startseite: Pfeil links öffnet das Hauptmenü, Escape schließt das Fenster) |
| Strg+N, Einfg | Task hinzufügen (in der Todo-Liste legt Einfg ein Todo an) |
| Strg+T | Todo hinzufügen |
| Strg+L | Todos anzeigen |
| Strg+R | Task-Report |
| Strg+E | Reports exportieren |
| F2 | heutige Arbeitszeit ansagen |
| F5 | neu aus den Dateien einlesen |
| F1 | Tasten der aktuellen Ansicht |
| Alt, F10 | Menüleiste |
| Kontexttaste, Umschalt+F10 | Hauptmenü am Eintrag |
| Strg+Alt+Z | Fenster von überall öffnen und schließen |
| Strg+Alt+A | von überall einen Task eintragen |

Dauer eintragen: Der Fokus steht auf den Minuten – Zahl tippen und Eingabe. Mit Tabulator folgen
Woche, Tag, ggf. Uhrzeit und eigene Felder (Vorgabe: jetzt), damit auch rückwirkend eingetragen werden kann.
Woche und Tag sind Listen: Pfeil auf/ab wählt und der Screenreader liest den Eintrag vor. Beide sind
aufsteigend sortiert – nach unten wird es später; die aktuelle Woche ist der unterste Eintrag, Pfeil
auf geht in die Vorwoche. Die Uhrzeit ist ein Eingabefeld (`HH:MM`).

Ansagen: Rückmeldungen wie „Todo gespeichert“ werden etwa eine halbe Sekunde verzögert angesagt.
So kommen sie nach der Fokus-Ansage, die der Screenreader beim Schließen eines Dialogs von sich aus
macht, und werden nicht von ihr abgebrochen. Menüpunkte zum An- und Abschalten (Extras → Ansagen für
Screenreader) melden ihren Zustand als „aktiviert“ bzw. „nicht aktiviert“.

Spalten-Dialoge: Leertaste wählt eine Spalte an oder ab, Alt+Pfeil auf/ab verschiebt sie, F2 ändert
Überschrift bzw. Format, Einfg fügt hinzu, Entf entfernt.

Im Report-Fenster bewegen die Pfeiltasten wie gewohnt die Schreibmarke (zeichen- und zeilenweise
lesen). Pfeil links geht deshalb nur am Textanfang zurück; Escape geht immer zurück.

## Daten

```
<Ordner der exe>\categories.json, tasks.json, todo.json, columns.json
<Ordner der exe>\worklogs\<Montag>_worklog.csv
<Ordner der exe>\backups, worklogs\backups          rotierende Backups (.0 = jüngstes)
%APPDATA%\Zeiterfassung\settings.json               Name, Export-Pfad, Sprache (gemeinsam mit der PowerShell-Variante)
%APPDATA%\Zeiterfassung\ui-csharp.json              Ansagen an/aus
%APPDATA%\Zeiterfassung\zeiterfassung.log           Fehlerprotokoll
```

Wie in den anderen Varianten wird vor jeder Anzeige und vor jeder Änderung frisch aus der Datei
gelesen und sofort gespeichert (atomar, mit Backup). Kann eine Datei nicht gelesen werden, wird
nichts gespeichert. Beim Beenden wird nichts geschrieben.

## Quelltext

| Datei | Inhalt |
|---|---|
| `src/Program.cs` | Programmstart, eine Instanz je Anmeldung |
| `src/Core.cs` | Datenlogik: Spalten, Worklog, Todos, Reports, Export (ohne Oberfläche) |
| `src/Util.cs` | Protokoll, JSON, Dateizugriff (Backups, atomares Schreiben) |
| `src/Forms.cs` | Hauptfenster, Ansichten, Menüs, Dialoge |
| `src/Ui.cs`, `src/Announcer.cs` | Oberflächen-Helfer und Screenreader-Ansagen (aus Tappy) |
| `src/Strings.cs` | Texte Deutsch/Englisch – **erzeugt** von `tools/sync_strings.py`, nicht von Hand ändern |
| `tests/CoreTest.cs` | Prüfprogramm für den Abgleich mit den anderen Varianten (wird nicht mitgebaut) |

Texte werden nur in `linux/zeiterfassung.py` (Tabelle `STRINGS`) gepflegt; `python3 tools/sync_strings.py`
überträgt sie in `Strings.cs` und in `windows/zeiterfassung.ps1`.
