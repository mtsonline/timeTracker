# Benutzerhandbuch

## Überblick

timeTracker läuft im Infobereich (Tray). Ein Klick auf das Symbol oder **Strg+Alt+Z** öffnet das
Menü. Das Symbol zeigt die heute erfasste Zeit (Windows: Tooltip, Linux: Text neben dem Symbol);
sie steht auch als oberster Eintrag im Menü und wird nach jedem Eintrag, beim Öffnen des Menüs,
beim Darüberfahren und jede Minute aktualisiert (auch Einträge anderer Rechner). Unter Windows
werden Fehler in `%APPDATA%\Zeiterfassung\zeiterfassung.log` protokolliert.

| Menüpunkt | Funktion |
|---|---|
| Task hinzufügen | Arbeitszeit buchen |
| Task entfernen | nicht mehr benötigte gespeicherte Tasks löschen |
| Task-Report | Wochen-Report einer gewählten Woche anzeigen |
| Kategorie/Unterkategorie hinzufügen / entfernen | Struktur pflegen |
| Todo hinzufügen / Todos anzeigen / Todo-Report | Todos verwalten |
| Reports exportieren | Wochen-Report und Todo-Report als Dateien speichern |
| Einstellungen | Name, Export-Pfad, Sprache, Spalten |
| Beenden | Programm schließen (alle Daten sind bereits gespeichert) |

### Tastatur

In allen Listen: **↑/↓** wählen, **Enter** oder **→** bestätigen, **Esc** oder **←** zurück,
Buchstaben tippen springt zum Eintrag. In Report-Fenstern aktualisiert **F5**.
In Eingabefeldern wirkt **←** nur als „zurück“, solange das Feld leer ist.

## Die Varianten im Vergleich

Alle Varianten haben dieselben Funktionen und Menüpunkte; dieses Handbuch gilt für alle. Unterschiede
gibt es nur in der Form:

| | Windows PowerShell | Windows C# | Linux Desktop | Linux Terminal |
|---|---|---|---|---|
| Hauptmenü | Kontextmenü am Symbol im Infobereich | Fenster mit Startseite, Menüleiste und Infobereich | Menü am Symbol im Panel | Liste im Terminal |
| Strg+Alt+Z | öffnet das Menü | öffnet/schließt das Fenster | öffnet das Menü (Desktop-Tastenkürzel) | – |
| Rückmeldungen | Meldungsfenster | Statusleiste + Ansage für Screenreader | Meldungsfenster | Statuszeile |
| Reports | eigenes Fenster | Ansicht im Hauptfenster | eigenes Fenster | Ansicht zum Blättern |

### Windows C#: Fenster und Screenreader

Die Startseite zeigt die Funktionen als Liste. **Eingabe/→** führt aus, **←** öffnet das Hauptmenü,
**Escape** schließt das Fenster (das Programm läuft im Infobereich weiter). Zusätzliche Tasten:
**Strg+N** Task, **Strg+T** Todo, **Strg+L** Todos anzeigen, **Strg+R** Task-Report, **Strg+E** Export,
**F2** heutige Arbeitszeit ansagen, **F1** Tasten der Ansicht. Jede Rückmeldung steht in der
Statusleiste und wird über NVDA, JAWS oder UI Automation angesagt (abschaltbar: Extras → Ansagen).
Im Report bewegen die Pfeiltasten die Schreibmarke zum Lesen; ← geht dort nur am Textanfang zurück.
Vollständige Tastenliste: [windows-csharp/LIESMICH.md](../../windows-csharp/LIESMICH.md).

### Linux Terminal (TUI)

```
 Arbeitszeit                                              Heute 45 min (0:45)
 Dauer eintragen – backup

 Dauer (Minuten):   45
 Woche:            < KW 48 / 2026   (2026-11-23 .. 2026-11-29) >
 Tag:              < Montag, 2026-11-23 >
 Uhrzeit (HH:MM):   07:45
 Ticket:            T-1

 Tab/↑↓ Feld wechseln · ←/→ Auswahl ändern · Leertaste Liste · Enter speichern · Esc abbrechen
```

Die oberste Zeile zeigt die heutige Arbeitszeit, die unterste immer die gerade gültigen Tasten,
darüber steht die letzte Rückmeldung.

| Wo | Tasten |
|---|---|
| Listen und Menüs | ↑/↓, Bild↑/↓, Pos1/Ende wählen · Enter/→ weiter · Esc/← zurück · Buchstaben springen zum Eintrag |
| Eingabezeile | Enter übernimmt · Esc bricht ab · Strg+U leert die Zeile |
| Formular (Dauer, Einstellungen) | Tab oder ↑/↓ wechselt das Feld · ←/→ ändert eine Auswahl · Leertaste zeigt sie als Liste · Enter speichert |
| Mehrzeiliger Text (Todo-Beschreibung) | Enter = neue Zeile · F2 oder Strg+S speichert · Esc bricht ab |
| Report | ↑/↓, Bild↑/↓ blättern · →/← seitlich · F5 aktualisiert · Esc zurück |
| Spalten Worklog | Leertaste an/ab · `-`/`+` verschieben · F2 Überschrift · Einfg eigenes Feld · Entf Feld löschen · F8 Standard · Enter speichert |
| Spalten Todo-Report | Einfg hinzufügen · Entf entfernen · `-`/`+` verschieben · F2 Format · F8 Standard · Enter speichert |

Die Schreibmarke steht immer auf dem gewählten Eintrag bzw. im aktiven Feld, damit Braillezeilen
und Screenreader im Terminal folgen können. Unter „Einstellungen“ gibt es drei Punkte: Name,
Export-Pfad und Sprache · Spalten Worklog · Spalten Todo-Report.

## Grundbegriffe

- **Kategorie** – z. B. ein Projekt oder IT-Service (CSV-Spalte „Projekt oder IT-Service“)
- **Unterkategorie** – Art der Tätigkeit (CSV-Spalte „Tätigkeitskategorie“)
- **Task** – kurze Beschreibung (CSV-Spalte „kurze Tätigkeitsbeschreibung“). Tasks werden je
  Kategorie/Unterkategorie gemerkt und beim nächsten Mal zur Auswahl angeboten.

## Erste Schritte

1. **Einstellungen** öffnen, Namen, Export-Pfad und Sprache eintragen.
2. **Kategorie/Unterkategorie hinzufügen** → *[Neue Kategorie anlegen]* → Name → Unterkategorie.
3. **Task hinzufügen** (oder **Strg+Alt+A**): Kategorie → Unterkategorie → Task (oder
   *[Neuen Task eingeben]* ganz unten) → Dauer-Dialog.

Kategorien, Unterkategorien und Tasks sind in allen Listen alphabetisch sortiert (ohne Groß/Klein,
Umlaute beim Grundbuchstaben). Einträge wie *[Neuen Task eingeben]* stehen immer am Ende.

## Dauer eintragen

![Dauer eintragen](../images/entry-dialog-linux.png)

Der Cursor steht im Feld **Dauer (Minuten)** – für einen normalen Eintrag einfach Minuten tippen
und **Enter**. Mit **Tab** erreicht man:

| Feld | Standard | Bedienung |
|---|---|---|
| Woche | aktuelle Woche (unterster Eintrag) | ↑ geht zurück – bis zu 52 Wochen; wie bei den Tagen wird es nach unten später |
| Tag | heute | ↑/↓ – Montag bis Sonntag der gewählten Woche |
| Uhrzeit | jetzt | nur sichtbar, wenn die Spalte *Uhrzeit* oder *Endzeit* aktiv ist; Format `HH:MM` |
| eigene Felder | leer | eines je aktivem eigenen Feld (z. B. „Ticket“) |

**Enter** speichert, **Esc** bricht ab. Der Eintrag wird in die Wochendatei der gewählten Woche
geschrieben – so lassen sich vergessene Zeiten nachtragen. Derselbe Dialog erscheint beim
Erledigen eines Todos.

Jeder Eintrag landet sofort in `worklogs/<Montag der Woche>_worklog.csv`.

## Task entfernen

**Task entfernen** → Kategorie → Unterkategorie → Task wählen → bestätigen. Der Task verschwindet
aus der Auswahlliste (`tasks.json`); bereits gebuchte Einträge im Worklog bleiben unverändert.
Danach wird die Liste der verbleibenden Tasks erneut angezeigt, **Esc** beendet.

## Task-Report

**Task-Report** → Woche wählen (die aktuelle Woche ist vorausgewählt; Anzeige `KW 45 / 2026 (2026-11-02 .. 2026-11-08)`).
Einträge mit gleichem Datum, gleicher Kategorie, Unterkategorie und Beschreibung werden summiert.
Der Fenstertitel zeigt die Wochensumme.

![Report](../images/report-linux.png)

## Todos

- **Todo hinzufügen:** Zielgruppe (Woche, Monat, Jahr, Sonstiges) → Kategorie → Unterkategorie →
  Task → Beschreibung (mehrzeilig).
- **Todos anzeigen:** Zielgruppe wählen; Enter öffnet ein Todo. Im Detail-Fenster kann die
  Beschreibung bearbeitet, das Todo in eine andere Zielgruppe **verschoben** oder als **erledigt**
  verbucht werden. Beim Erledigen wird nach den Minuten gefragt und ein Worklog-Eintrag erzeugt.
- **Todo-Report:** offene Todos von Woche, Monat und Jahr als Markdown.

## Reports exportieren

Exportiert für eine gewählte Woche in den Export-Pfad:

- `<Name>_KW<nn>_<Jahr>_Arbeitszeit.csv` – der Wochen-Report
- `<Name>_KW<nn>_<Jahr>_Todos.md` – der Todo-Report (nur Woche, Monat, Jahr)

Bei englischer Oberfläche heißen die Dateien `<Name>_CW<nn>_<Jahr>_Worktime.csv` bzw. `…_Todos.md`.
Vorhandene Dateien derselben Woche werden überschrieben.

## Einstellungen

| Einstellung | Bedeutung | Gespeichert |
|---|---|---|
| Name des Benutzers | für die Export-Dateinamen und die Spalte „Benutzer“ | lokal pro Rechner |
| Export-Pfad | Zielordner für „Reports exportieren“ | lokal pro Rechner |
| Sprache | Deutsch oder Englisch (Oberfläche, Report-Überschriften, Wochentage) | lokal pro Rechner |
| Spalten Worklog / Todo-Report | siehe unten | `columns.json` im Datenordner (für alle Rechner) |

## Spalten konfigurieren

![Spalten-Dialog](../images/columns-dialog-linux.png)

**Einstellungen → Spalten Worklog…** zeigt alle verfügbaren Spalten als Liste mit Haken.
Angehakte Spalten werden in die Worklog-CSV, den Report und den CSV-Export geschrieben – in der
angezeigten Reihenfolge.

- **Leertaste** oder Klick auf den Haken: Spalte an- oder abwählen
- **Nach oben / Nach unten**: Reihenfolge ändern
- **Überschrift…** (oder Doppelklick): Spaltenüberschrift in der CSV ändern
- **Eigenes Feld…**: neues Feld anlegen (z. B. „Ticket“); es wird im Dauer-Dialog abgefragt
- **Feld löschen**: eigenes Feld entfernen (Standardspalten werden nur abgewählt)
- **Standard**: ursprüngliches Format wiederherstellen

Abgewählte Spalten behalten ihre Überschrift, eigene Felder bleiben erhalten und können später
wieder angehakt werden.

| Feld | Inhalt |
|---|---|
| Datum | `yyyy-MM-dd` (Pflicht) |
| Wochentag | z. B. „Dienstag“ (in der eingestellten Sprache) |
| Uhrzeit | `HH:MM` – im Dauer-Dialog (Standard: jetzt) |
| Endzeit | `HH:MM` – Uhrzeit + Dauer |
| Kategorie (Projekt) | Spalte „Projekt oder IT-Service“ |
| Unterkategorie (Tätigkeitskategorie) | Spalte „Tätigkeitskategorie“ |
| Task (Beschreibung) | Spalte „kurze Tätigkeitsbeschreibung“ |
| Dauer in Minuten | Spalte „Aufwand bzw. Dauer“ |
| Dauer h:mm | z. B. `1:30` |
| Benutzer | Name aus den Einstellungen |
| Eigenes Feld | beliebiger Name, z. B. „Ticket“; der Wert wird im Dauer-Dialog abgefragt |

Datum und eine Dauer-Spalte (Minuten oder h:mm) sind Pflicht. **Standard** stellt das
ursprüngliche Format wieder her:
`Datum;Projekt oder IT-Service;Tätigkeitskategorie;kurze Tätigkeitsbeschreibung;Aufwand bzw. Dauer`.

Hinweise:

- Ohne gespeicherte Spalten-Konfiguration richten sich die Standard-Überschriften nach der
  Sprache (Englisch: „Date;Project or IT service;…“). Teilen sich Rechner mit unterschiedlicher
  Sprache einen Datenordner, die Spalten einmal speichern – dann gilt `columns.json` für alle.
- Dateien werden beim Lesen über ihre Kopfzeile erkannt. Ältere Wochen bleiben daher lesbar,
  auch wenn sich die Spalten später ändern.
- Das Ändern der Spalten verändert **keine** bestehende Datei. Erst wenn ein Eintrag in eine
  Wochendatei geschrieben wird (auch rückwirkend in eine alte Woche), wird genau diese Datei ins
  aktuelle Layout gebracht: fehlende Spalten werden ergänzt (bei alten Zeilen leer), abgewählte
  entfernt. Der vorige Stand liegt in `worklogs/backups`. Neue Wochendateien entstehen gleich im
  aktuellen Layout.
- Der Report zeigt jede Woche im aktuellen Layout, auch wenn die Datei noch das alte hat.
- Ist die Uhrzeit eine Spalte, werden Einträge mit unterschiedlicher Uhrzeit im Report nicht
  zusammengefasst.

**Einstellungen → Spalten Todo-Report…** legt den Aufbau jeder Todo-Zeile fest:
`* Spalte1 | Spalte2 | …`. Jede Spalte hat ein **Format**, `{value}` steht für den Wert –
z. B. `({value})` für das Datum in Klammern oder `Prio: {value}` für ein eigenes Feld. Verfügbar:
Kategorie->Unterkategorie, Kategorie, Unterkategorie, Task, Beschreibung (1. Zeile), Zielgruppe,
Angelegt (Datum), Id und eigene Felder (werden beim Anlegen eines Todos abgefragt).
Standard: `* Kategorie->Unterkategorie | Task | (Datum)`.

## Mehrere Rechner

- Alle Änderungen werden **vor** jeder Aktion frisch aus den Dateien gelesen und **sofort**
  gespeichert. Beim Beenden wird nichts geschrieben.
- Kann eine Datei nicht gelesen werden (z. B. weil sie gerade synchronisiert wird), erscheint
  eine Meldung und es wird **nichts** gespeichert – es gehen keine Daten verloren.
- Vor jedem Schreiben wird ein Backup angelegt (`backups/<datei>.0` … `.9`).
- Ändern zwei Rechner dieselbe Datei innerhalb weniger Sekunden, bevor synchronisiert wurde, legt
  der Sync-Client u. U. eine Konfliktkopie an (z. B. „… (conflicted copy) …“). Diese bitte
  gelegentlich prüfen.

## Daten wiederherstellen

Programm beenden, gewünschtes Backup aus `backups/` (bzw. `worklogs/backups/`) kopieren, die
Endung `.0`/`.1`/… entfernen und die Originaldatei damit ersetzen.
