#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
timeTracker - zeiterfassung_tui.py: Textoberfläche (TUI) für das Terminal

Dieselben Funktionen und Dateien wie die grafische Linux-Variante, aber ohne Desktop: Menüs,
Auswahllisten, Formulare und Reports direkt in der Konsole (auch über SSH). Benötigt nur
Python 3 mit dem Standardmodul curses - es muss nichts installiert werden.

Die Datei gehört in denselben Ordner wie zeiterfassung.py (von dort stammt die gesamte
Datenlogik; die grafischen Bibliotheken werden dabei nicht geladen).

Aufruf:
  python3 zeiterfassung_tui.py [--data-dir ORDNER]
  python3 zeiterfassung.py --tui

Bedienung: ↑/↓ wählen, Enter/→ weiter, Esc/← zurück, Buchstaben springen zum Eintrag.
Die unterste Zeile nennt immer die gerade gültigen Tasten.

Lizenz: MIT (siehe LICENSE)
"""

import argparse
import datetime as dt
import locale
import os
import sys
import time
import unicodedata
import uuid

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import zeiterfassung as z   # noqa: E402

try:
    import curses
except ImportError:   # pragma: no cover
    curses = None

t = z.t

# Tastennamen (unabhängig vom Terminal)
K_UP, K_DOWN, K_LEFT, K_RIGHT = "UP", "DOWN", "LEFT", "RIGHT"
K_ENTER, K_ESC, K_TAB, K_BTAB = "ENTER", "ESC", "TAB", "BTAB"
K_HOME, K_END, K_PGUP, K_PGDN = "HOME", "END", "PGUP", "PGDN"
K_BS, K_DEL, K_INS, K_RESIZE, K_TIMEOUT = "BACKSPACE", "DEL", "INS", "RESIZE", "TIMEOUT"


def _plain(s):
    """Für die Suche per Buchstaben: ohne Groß/Klein, Umlaute beim Grundbuchstaben."""
    base = "".join(ch for ch in unicodedata.normalize("NFKD", s) if not unicodedata.combining(ch))
    return base.casefold()


class LineEdit:
    """Einzeilige Eingabe mit Schreibmarke."""

    def __init__(self, text=""):
        self.text = text
        self.pos = len(text)

    def handle(self, key):
        """True, wenn die Taste verarbeitet wurde."""
        if isinstance(key, tuple):
            self.text = self.text[:self.pos] + key[1] + self.text[self.pos:]
            self.pos += 1
        elif key == K_LEFT and self.pos > 0:
            self.pos -= 1
        elif key == K_RIGHT and self.pos < len(self.text):
            self.pos += 1
        elif key == K_HOME:
            self.pos = 0
        elif key == K_END:
            self.pos = len(self.text)
        elif key == K_BS and self.pos > 0:
            self.text = self.text[:self.pos - 1] + self.text[self.pos:]
            self.pos -= 1
        elif key == K_DEL and self.pos < len(self.text):
            self.text = self.text[:self.pos] + self.text[self.pos + 1:]
        elif key == "^U":
            self.text, self.pos = "", 0
        else:
            return False
        return True

    def view(self, width):
        """(sichtbarer Text, Spalte der Schreibmarke) für die Breite width."""
        start = max(0, self.pos - width + 1)
        return self.text[start:start + width], self.pos - start


class Tui:
    def __init__(self, scr):
        self.scr = scr
        self.status = ""
        self._today = (0.0, 0)   # (Zeitpunkt, Minuten): die Tagessumme wird höchstens alle 5 s neu gelesen
        scr.keypad(True)
        try:
            curses.raw()          # Strg+S / Strg+C kommen als Tasten an
            curses.use_default_colors()
        except curses.error:
            pass

    # ------------------------------------------------------------------ Tastatur und Zeichnen

    def key(self, timeout_ms=None):
        """Liest eine Taste: Name (z. B. 'UP', 'F5', '^S') oder ('CHAR', Zeichen)."""
        self.scr.timeout(-1 if timeout_ms is None else timeout_ms)
        try:
            ch = self.scr.get_wch()
        except curses.error:
            return K_TIMEOUT
        except KeyboardInterrupt:
            return K_ESC
        finally:
            self.scr.timeout(-1)
        if isinstance(ch, int):
            names = {curses.KEY_UP: K_UP, curses.KEY_DOWN: K_DOWN, curses.KEY_LEFT: K_LEFT, curses.KEY_RIGHT: K_RIGHT,
                     curses.KEY_ENTER: K_ENTER, curses.KEY_HOME: K_HOME, curses.KEY_END: K_END,
                     curses.KEY_PPAGE: K_PGUP, curses.KEY_NPAGE: K_PGDN, curses.KEY_BACKSPACE: K_BS,
                     curses.KEY_DC: K_DEL, curses.KEY_IC: K_INS, curses.KEY_BTAB: K_BTAB, curses.KEY_RESIZE: K_RESIZE}
            if ch in names:
                return names[ch]
            if curses.KEY_F1 <= ch <= curses.KEY_F1 + 11:
                return "F%d" % (ch - curses.KEY_F1 + 1)
            return "KEY_%d" % ch
        if ch == "\x1b":
            # allein = Escape; gefolgt von weiteren Zeichen = Alt-Kombination oder unbekannte Sequenz -> verwerfen
            self.scr.nodelay(True)
            try:
                swallowed = False
                while True:
                    try:
                        self.scr.get_wch()
                        swallowed = True
                    except curses.error:
                        break
            finally:
                self.scr.nodelay(False)
            return "ALT" if swallowed else K_ESC
        if ch in ("\n", "\r"):
            return K_ENTER
        if ch == "\t":
            return K_TAB
        if ch in ("\x7f", "\x08"):
            return K_BS
        if ch == "\x03":          # Strg+C wirkt wie Escape
            return K_ESC
        if ord(ch) < 32:
            return "^" + chr(ord(ch) + 64)
        return ("CHAR", ch)

    def size(self):
        return self.scr.getmaxyx()

    def put(self, y, x, text, attr=0, width=None):
        h, w = self.size()
        if y < 0 or y >= h or x >= w:
            return
        n = w - x - (1 if y == h - 1 else 0)   # letzte Zelle unten rechts nicht beschreiben
        if width is not None:
            n = min(n, width)
        if n <= 0:
            return
        try:
            self.scr.addnstr(y, x, text, n, attr)
        except curses.error:
            pass

    def frame(self, title, hint):
        """Kopf (Programm + heutige Zeit), Titel, Statuszeile, Tastenzeile. Liefert (erste, letzte) Inhaltszeile."""
        h, w = self.size()
        self.scr.erase()
        mins = self.today_minutes()
        head = " %s" % t("app.title")
        right = "%s " % t("tray.today", mins, z.to_hhmm(mins))
        self.put(0, 0, " " * w, curses.A_REVERSE)
        self.put(0, 0, head, curses.A_REVERSE | curses.A_BOLD)
        self.put(0, max(len(head) + 1, w - len(right)), right, curses.A_REVERSE)
        self.put(1, 1, title, curses.A_BOLD)
        hints = self.wrap(hint, max(10, w - 2))[:3]   # lange Tastenzeilen umbrechen statt abschneiden
        for i, line in enumerate(hints):
            self.put(h - len(hints) + i, 0, " " + line, curses.A_DIM)
        if self.status:
            self.put(h - len(hints) - 1, 1, self.status)
        return 3, h - len(hints) - 3

    def today_minutes(self, fresh=False):
        if fresh or time.time() - self._today[0] > 5:
            self._today = (time.time(), z.today_totals())
        return self._today[1]

    def too_small(self):
        h, w = self.size()
        if h >= 10 and w >= 40:
            return False
        self.scr.erase()
        self.put(0, 0, t("tui.small"))
        self.scr.refresh()
        return True

    @staticmethod
    def wrap(text, width):
        out = []
        for para in text.split("\n"):
            if not para:
                out.append("")
                continue
            line = ""
            for word in para.split(" "):
                while len(word) > width:
                    if line:
                        out.append(line)
                        line = ""
                    out.append(word[:width])
                    word = word[width:]
                if line and len(line) + 1 + len(word) > width:
                    out.append(line)
                    line = word
                else:
                    line = (line + " " + word) if line else word
            out.append(line)
        return out

    # ------------------------------------------------------------------ Bausteine

    def menu(self, title, items, pre=0, hint=None, extra=(), header=None, marks=None, refresh=None, idle_ms=None):
        """Auswahlliste. Rückgabe: Index, None (zurück) oder (Taste, Index) für Tasten aus 'extra'.
        header: Textzeilen über der Liste. refresh: Funktion, die bei F5 neue Einträge liefert."""
        items = list(items)
        sel = max(0, min(pre, len(items) - 1)) if items else 0
        top = 0
        typed, typed_at = "", 0.0
        hint = hint or t("tui.hint.menu")
        curses.curs_set(1)
        while True:
            if self.too_small():
                if self.key() == K_ESC:
                    return None
                continue
            first, last = self.frame(title, hint)
            h, w = self.size()
            if header:
                for line in header:
                    for part in self.wrap(line, w - 2):
                        if first < last - 2:
                            self.put(first, 1, part)
                            first += 1
                first += 1
            rows = max(1, last - first + 1)
            if sel < top:
                top = sel
            if sel >= top + rows:
                top = sel - rows + 1
            for i in range(top, min(len(items), top + rows)):
                text = items[i]
                if marks is not None:
                    text = ("[x] " if marks[i] else "[ ] ") + text
                attr = curses.A_REVERSE if i == sel else 0
                self.put(first + i - top, 1, " " + text.ljust(w - 3), attr, w - 2)
            if len(items) > rows:
                self.put(1, max(1, w - 12), "%d/%d" % (sel + 1, len(items)))
            # Schreibmarke auf den gewählten Eintrag: Braillezeilen und Screenreader folgen ihr
            try:
                self.scr.move(first + sel - top, 2)
            except curses.error:
                pass
            self.scr.refresh()
            k = self.key(idle_ms)
            if k in (K_RESIZE, K_TIMEOUT, "ALT"):
                continue
            if k == K_UP:
                sel = max(0, sel - 1)
            elif k == K_DOWN:
                sel = min(len(items) - 1, sel + 1)
            elif k == K_PGUP:
                sel = max(0, sel - rows)
            elif k == K_PGDN:
                sel = min(len(items) - 1, sel + rows)
            elif k == K_HOME:
                sel = 0
            elif k == K_END:
                sel = max(0, len(items) - 1)
            elif k in (K_ENTER, K_RIGHT) and K_ENTER not in extra:
                if items:
                    return sel
            elif k in (K_ESC, K_LEFT):
                return None
            elif k == "F5" and refresh is not None:
                items = list(refresh())
                sel = max(0, min(sel, len(items) - 1))
            elif k in extra or (isinstance(k, tuple) and k[1] in extra):
                return (k if not isinstance(k, tuple) else k[1], sel)
            elif isinstance(k, tuple) and items:
                now = time.time()
                typed = (typed + k[1]) if now - typed_at < 1.0 else k[1]
                typed_at = now
                needle = _plain(typed)
                start = sel + 1 if len(typed) == 1 else sel
                for off in range(len(items)):
                    i = (start + off) % len(items)
                    if _plain(items[i]).startswith(needle):
                        sel = i
                        break

    def message(self, text, title=None):
        curses.curs_set(0)
        while True:
            first, last = self.frame(title or t("msg.info"), t("tui.hint.message"))
            h, w = self.size()
            for i, line in enumerate(self.wrap(text, max(10, w - 4))[:max(1, last - first + 1)]):
                self.put(first + i, 2, line)
            self.scr.refresh()
            if self.key() in (K_ENTER, K_ESC, ("CHAR", " "), K_LEFT):
                return

    def confirm(self, text, title=None):
        """Ja/Nein-Frage, Vorgabe Ja."""
        yes = True
        curses.curs_set(0)
        while True:
            first, last = self.frame(title or t("msg.question"), t("tui.hint.confirm"))
            h, w = self.size()
            lines = self.wrap(text, max(10, w - 4))[:max(1, last - first - 1)]
            for i, line in enumerate(lines):
                self.put(first + i, 2, line)
            y = first + len(lines) + 1
            a, b = " %s " % t("tui.yes"), " %s " % t("tui.no")
            self.put(y, 2, a, curses.A_REVERSE if yes else 0)
            self.put(y, 4 + len(a), b, 0 if yes else curses.A_REVERSE)
            self.scr.refresh()
            k = self.key()
            if k in (K_LEFT, K_RIGHT, K_TAB, K_BTAB):
                yes = not yes
            elif k == K_ENTER:
                return yes
            elif k == K_ESC:
                return False
            elif isinstance(k, tuple):
                if k[1].lower() in t("tui.yesKeys"):
                    return True
                if k[1].lower() == "n":
                    return False

    def input_line(self, title, label, initial=""):
        """Einzeilige Eingabe. Rückgabe: Text oder None (abgebrochen)."""
        ed = LineEdit(initial)
        curses.curs_set(1)
        while True:
            first, _last = self.frame(title, t("tui.hint.input"))
            h, w = self.size()
            self.put(first, 1, label)
            width = max(5, w - 4)
            text, cx = ed.view(width)
            self.put(first + 1, 1, " " + text.ljust(width) + " ", curses.A_UNDERLINE, width + 2)
            try:
                self.scr.move(first + 1, 2 + cx)
            except curses.error:
                pass
            self.scr.refresh()
            k = self.key()
            if k == K_ENTER:
                return ed.text
            if k == K_ESC or (k == K_LEFT and not ed.text):   # Pfeil links = zurück nur ohne Eingabe
                return None
            ed.handle(k)

    def textarea(self, title, label, initial=""):
        """Mehrzeilige Eingabe. F2 oder Strg+S speichert, Esc bricht ab."""
        lines = initial.split("\n") if initial else [""]
        cy, cx, top = len(lines) - 1, len(lines[-1]), 0
        curses.curs_set(1)
        while True:
            first, last = self.frame(title, t("tui.hint.textarea"))
            h, w = self.size()
            self.put(first, 1, label)
            first += 1
            rows = max(1, last - first + 1)
            width = max(5, w - 3)
            if cy < top:
                top = cy
            if cy >= top + rows:
                top = cy - rows + 1
            xoff = max(0, cx - width + 1)
            for i in range(top, min(len(lines), top + rows)):
                self.put(first + i - top, 1, lines[i][xoff:xoff + width])
            try:
                self.scr.move(first + cy - top, 1 + cx - xoff)
            except curses.error:
                pass
            self.scr.refresh()
            k = self.key()
            line = lines[cy]
            if k in ("F2", "^S"):
                return "\n".join(lines)
            if k == K_ESC:
                return None
            if isinstance(k, tuple):
                lines[cy] = line[:cx] + k[1] + line[cx:]
                cx += 1
            elif k == K_ENTER:
                lines[cy:cy + 1] = [line[:cx], line[cx:]]
                cy, cx = cy + 1, 0
            elif k == K_BS:
                if cx > 0:
                    lines[cy] = line[:cx - 1] + line[cx:]
                    cx -= 1
                elif cy > 0:
                    cx = len(lines[cy - 1])
                    lines[cy - 1:cy + 1] = [lines[cy - 1] + line]
                    cy -= 1
            elif k == K_DEL:
                if cx < len(line):
                    lines[cy] = line[:cx] + line[cx + 1:]
                elif cy < len(lines) - 1:
                    lines[cy:cy + 2] = [line + lines[cy + 1]]
            elif k == K_LEFT:
                if cx > 0:
                    cx -= 1
                elif cy > 0:
                    cy, cx = cy - 1, len(lines[cy - 1])
            elif k == K_RIGHT:
                if cx < len(line):
                    cx += 1
                elif cy < len(lines) - 1:
                    cy, cx = cy + 1, 0
            elif k == K_UP and cy > 0:
                cy -= 1
            elif k == K_DOWN and cy < len(lines) - 1:
                cy += 1
            elif k == K_PGUP:
                cy = max(0, cy - rows)
            elif k == K_PGDN:
                cy = min(len(lines) - 1, cy + rows)
            elif k == K_HOME:
                cx = 0
            elif k == K_END:
                cx = len(line)
            cx = min(cx, len(lines[cy]))

    def form(self, title, fields, validate=None):
        """Formular. fields: Liste von dicts mit label, type ('text'|'choice'), value, bei choice options
        (Liste oder Funktion(values) -> Liste). Tab/↑↓ wechselt das Feld, ←/→ ändert eine Auswahl,
        Leertaste öffnet sie als Liste. Enter speichert, Esc bricht ab.
        validate(values) -> None oder (Meldung, Feldindex). Rückgabe: Liste der Werte oder None."""
        edits = [LineEdit(f.get("value", "")) if f["type"] == "text" else None for f in fields]
        values = [f.get("value", "" if f["type"] == "text" else 0) for f in fields]
        cur = 0

        def options(i):
            o = fields[i]["options"]
            return o(values) if callable(o) else o

        curses.curs_set(1)
        while True:
            if self.too_small():
                if self.key() == K_ESC:
                    return None
                continue
            first, last = self.frame(title, t("tui.hint.form"))
            h, w = self.size()
            lw = min(max(len(f["label"]) for f in fields) + 1, max(10, w // 2))
            fw = max(5, w - lw - 5)
            cursor = (first, lw + 3)
            top = max(0, cur - (last - first))   # bei vielen Feldern mitscrollen
            for i, f in enumerate(fields):
                y = first + i - top
                if y < first or y > last:
                    continue
                self.put(y, 1, f["label"], curses.A_BOLD if i == cur else 0, lw)
                if f["type"] == "text":
                    text, cx = edits[i].view(fw)
                    self.put(y, lw + 2, " " + text.ljust(fw), curses.A_UNDERLINE, fw + 1)
                    if i == cur:
                        cursor = (y, lw + 3 + cx)
                else:
                    opts = options(i)
                    values[i] = max(0, min(values[i], len(opts) - 1))
                    self.put(y, lw + 2, ("< %s >" % opts[values[i]]), curses.A_REVERSE if i == cur else 0, fw + 1)
                    if i == cur:
                        cursor = (y, lw + 4)
            try:
                self.scr.move(*cursor)
            except curses.error:
                pass
            self.scr.refresh()
            k = self.key()
            f = fields[cur]
            if k == K_ESC:
                return None
            if k in (K_TAB, K_DOWN):
                cur = (cur + 1) % len(fields)
            elif k in (K_BTAB, K_UP):
                cur = (cur - 1) % len(fields)
            elif k == K_ENTER:
                for i, e in enumerate(edits):
                    if e is not None:
                        values[i] = e.text
                err = validate(values) if validate else None
                if err is None:
                    return values
                self.message(err[0], t("msg.hint"))
                cur = err[1]
                curses.curs_set(1)
            elif f["type"] == "text":
                edits[cur].handle(k)
                values[cur] = edits[cur].text
            else:
                opts = options(cur)
                if k == K_LEFT:
                    values[cur] = max(0, values[cur] - 1)
                elif k == K_RIGHT:
                    values[cur] = min(len(opts) - 1, values[cur] + 1)
                elif k == K_HOME:
                    values[cur] = 0
                elif k == K_END:
                    values[cur] = len(opts) - 1
                elif k == ("CHAR", " "):
                    r = self.menu(f["label"], opts, values[cur])
                    if isinstance(r, int):
                        values[cur] = r
                    curses.curs_set(1)

    def text_view(self, title_fn, text_fn):
        """Nur-Lese-Ansicht (Reports) mit Blättern. F5 aktualisiert, Esc/← (am linken Rand) geht zurück."""
        lines = text_fn().split("\n")
        top, xoff = 0, 0
        curses.curs_set(0)
        while True:
            first, last = self.frame(title_fn(), t("tui.hint.text"))
            h, w = self.size()
            rows = max(1, last - first + 1)
            top = max(0, min(top, max(0, len(lines) - rows)))
            for i in range(top, min(len(lines), top + rows)):
                self.put(first + i - top, 1, lines[i][xoff:])
            self.scr.refresh()
            k = self.key()
            if k == K_ESC or (k == K_LEFT and xoff == 0):
                return
            if k == K_UP:
                top -= 1
            elif k == K_DOWN:
                top += 1
            elif k == K_PGUP:
                top -= rows
            elif k in (K_PGDN, ("CHAR", " ")):
                top += rows
            elif k == K_HOME:
                top, xoff = 0, 0
            elif k == K_END:
                top = len(lines)
            elif k == K_RIGHT:
                xoff += 8
            elif k == K_LEFT:
                xoff = max(0, xoff - 8)
            elif k == "F5":
                lines = text_fn().split("\n")

    # ------------------------------------------------------------------ Aktionen (wie in der grafischen Variante)

    def guarded(self, fn):
        try:
            fn()
        except z.LoadError as e:
            self.message(t("msg.loadError", e.path), t("msg.error"))
        except z.SaveError as e:
            self.message(t("msg.saveError", e.path), t("msg.error"))

    def pick(self, title, items):
        r = self.menu(title, items)
        return items[r] if isinstance(r, int) else None

    def select_task_triple(self):
        cats, _focus = z.load_categories()
        catalog = z.load_task_catalog()
        if not cats:
            self.message(t("msg.needCats"), t("msg.hint"))
            return None
        cat = self.pick(t("sel.category"), sorted(cats, key=z.sort_key))
        if not cat:
            return None
        subs = cats.get(cat, [])
        if not subs:
            self.message(t("msg.noSubs"), t("msg.hint"))
            return None
        sub = self.pick(t("sel.subcategory"), sorted(subs, key=z.sort_key))
        if not sub:
            return None
        key = "%s::%s" % (cat, sub)
        options = sorted(set(catalog.get(key, [])), key=z.sort_key) + [t("sel.newTask")]   # "neu" immer zuletzt
        r = self.menu(t("sel.task"), options)
        if not isinstance(r, int):
            return None
        if r == len(options) - 1:
            desc = self.input_line(t("dlg.newTask.title"), t("dlg.newTask.label"))
            if not desc or not desc.strip():
                return None
            desc = desc.strip()
            z.add_task_to_catalog(key, desc)
        else:
            desc = options[r]
        return {"category": cat, "subcategory": sub, "desc": desc}

    def entry_form(self, task_label):
        """Dauer eintragen: Minuten, dazu Woche, Tag, ggf. Uhrzeit und eigene Felder (Vorgabe: jetzt)."""
        cols = [c["Field"] for c in z.load_columns()["Worklog"]]
        need_time = "StartTime" in cols or "EndTime" in cols
        customs = [f for f in cols if z.is_custom(f)]
        now = dt.datetime.now()
        cur_mon = z.week_monday(now)
        # wie die Tage aufsteigend: → bzw. nach unten wird es später; die aktuelle Woche ist die letzte
        weeks = [cur_mon - dt.timedelta(weeks=i) for i in range(z.ENTRY_WEEKS_BACK, -1, -1)]
        names = t("weekdays").split(",")

        def days(values):
            mon = weeks[values[1]]
            return ["%s, %s" % (names[i], (mon + dt.timedelta(days=i)).strftime("%Y-%m-%d")) for i in range(7)]

        fields = [{"label": t("entry.minutes"), "type": "text", "value": ""},
                  {"label": t("entry.week"), "type": "choice", "value": len(weeks) - 1, "options": [z.week_label(m) for m in weeks]},
                  {"label": t("entry.day"), "type": "choice", "value": now.weekday(), "options": days}]
        if need_time:
            fields.append({"label": t("entry.time"), "type": "text", "value": now.strftime("%H:%M")})
        for f in customs:
            fields.append({"label": z.custom_name(f) + ":", "type": "text", "value": ""})

        def validate(v):
            try:
                ok = int(v[0].strip()) > 0
            except ValueError:
                ok = False
            if not ok:
                return (t("msg.invalidMinutes"), 0)
            if need_time and not z.parse_clock(v[3]):
                return (t("msg.invalidTime"), 3)
            return None

        v = self.form(t("entry.title", task_label), fields, validate)
        if v is None:
            return None
        extras = {}
        clock = None
        idx = 3
        if need_time:
            clock = z.parse_clock(v[3])
            extras["StartTime"] = clock
            idx = 4
        for i, f in enumerate(customs):
            extras[f] = v[idx + i].strip()
        day = weeks[v[1]] + dt.timedelta(days=v[2])
        hh, mm = map(int, (clock or now.strftime("%H:%M")).split(":"))
        return {"minutes": int(v[0].strip()), "date": dt.datetime.combine(day, dt.time(hh, mm)), "extras": extras}

    def today_text(self):
        mins = self.today_minutes(True)
        return t("tray.today", mins, z.to_hhmm(mins))

    def action_add_task(self):
        sel = self.select_task_triple()
        if not sel:
            return
        r = self.entry_form(sel["desc"])
        if r is None:
            return
        z.write_task_entry(r["date"], sel["category"], sel["subcategory"], sel["desc"], r["minutes"], r["extras"])
        self.status = t("status.booked", sel["desc"], r["minutes"], r["date"].strftime("%Y-%m-%d"), self.today_text())

    def action_remove_task(self):
        cats, _ = z.load_categories()
        if not cats:
            self.message(t("msg.needCats"), t("msg.hint"))
            return
        cat = self.pick(t("sel.category"), sorted(cats, key=z.sort_key))
        if not cat:
            return
        subs = cats.get(cat, [])
        if not subs:
            self.message(t("msg.noSubs"), t("msg.hint"))
            return
        sub = self.pick(t("sel.subcategory"), sorted(subs, key=z.sort_key))
        if not sub:
            return
        key = "%s::%s" % (cat, sub)
        while True:   # nach dem Löschen wieder die verbleibenden Tasks zeigen
            tasks = sorted(set(z.load_task_catalog().get(key, [])), key=z.sort_key)
            if not tasks:
                self.message(t("task.none"), t("msg.hint"))
                return
            sel = self.pick(t("task.remSelect"), tasks)
            if not sel:
                return
            if not self.confirm(t("task.remConfirm", sel, cat, sub), t("menu.remTask")):
                continue
            catalog = z.load_task_catalog()   # unmittelbar vor der Änderung frisch laden
            remaining = [x for x in catalog.get(key, []) if x != sel]
            if remaining:
                catalog[key] = remaining
            else:
                catalog.pop(key, None)
            z.save_task_catalog(catalog)
            self.status = t("status.taskRemoved", sel)

    def action_add_category(self):
        cats, _ = z.load_categories()
        options = sorted(cats, key=z.sort_key) + [t("cat.new")]
        r = self.menu(t("sel.category"), options)
        if not isinstance(r, int):
            return
        if r == len(options) - 1:
            cat = self.input_line(t("cat.newTitle"), t("cat.newLabel"))
            if not cat or not cat.strip():
                return
            cat = cat.strip()
        else:
            cat = options[r]
        sub = self.input_line(t("cat.subTitle"), t("cat.subLabel", cat))
        if not sub or not sub.strip():
            return
        sub = sub.strip()
        cats, focus = z.load_categories()   # unmittelbar vor der Änderung frisch laden
        lst = cats.get(cat, [])
        if sub not in lst:
            lst.append(sub)
            cats[cat] = lst
            z.save_categories(cats, focus)
        self.status = t("status.catAdded", cat, sub)

    def action_remove_category(self):
        cats, _ = z.load_categories()
        if not cats:
            self.message(t("msg.needCats"), t("msg.hint"))
            return
        cat = self.pick(t("cat.remSelect"), sorted(cats, key=z.sort_key))
        if not cat:
            return
        options = sorted(cats.get(cat, []), key=z.sort_key) + [t("cat.remAll")]
        r = self.menu(t("cat.remSub"), options)
        if not isinstance(r, int):
            return
        full = r == len(options) - 1
        cats, focus = z.load_categories()
        catalog = z.load_task_catalog()
        if full:
            cats.pop(cat, None)
            for k in [k for k in catalog if k.startswith(cat + "::")]:
                catalog.pop(k, None)
            self.status = t("status.catRemoved", cat)
        else:
            sel = options[r]
            if cat in cats:
                cats[cat] = [s for s in cats[cat] if s != sel]
            catalog.pop("%s::%s" % (cat, sel), None)
            self.status = t("status.subRemoved", sel, cat)
        z.save_categories(cats, focus)
        z.save_task_catalog(catalog)

    def select_week(self, title=None):
        weeks = z.list_weeks()
        if not weeks:
            return None
        cur = z.week_monday()
        pre = next((i for i, (m, _) in enumerate(weeks) if m == cur), len(weeks) - 1)
        r = self.menu(title or t("week.select"), [label for _, label in weeks], pre)
        return weeks[r][0] if isinstance(r, int) else None

    def action_report(self):
        if not z.list_weeks():
            self.message(t("report.noData"), t("menu.report"))
            return
        mon = self.select_week()
        if mon is None:
            return
        state = {"minutes": 0}

        def text():
            rep = z.week_report(mon)
            state["minutes"] = rep["minutes"]
            lines = list(rep["lines"])
            if not rep["has_entries"]:
                lines.append(t("report.noEntries") if rep["file_exists"] else t("report.noData"))
            return "\n".join(lines)

        def title():
            return t("cs.report.title", z.iso_week(mon), z.to_hhmm(state["minutes"]), mon.strftime("%Y-%m-%d"),
                     (mon + dt.timedelta(days=6)).strftime("%Y-%m-%d"))

        text()   # Summe für den Titel
        self.text_view(title, text)

    def action_todo_report(self):
        def text():
            try:
                return "\n".join(z.todo_report_lines(z.load_todos()))
            except z.LoadError:
                return t("todoReport.loadError")
        self.text_view(lambda: t("menu.todoReport"), text)

    def select_scope(self, title):
        r = self.menu(title, [t("scope." + s) for s in z.SCOPES])
        return z.SCOPES[r] if isinstance(r, int) else None

    def ask_custom(self, fields):
        vals = {}
        for f in fields:
            if not z.is_custom(f):
                continue
            v = self.input_line(z.custom_name(f), z.custom_name(f) + ":")
            if v is None:
                return None
            vals[f] = v.strip()
        return vals

    def action_add_todo(self):
        scope = self.select_scope(t("todo.scopeTitle"))
        if not scope:
            return
        sel = self.select_task_triple()
        if not sel:
            return
        desc = self.textarea(t("todo.descTitle"), t("todo.descLabel"))
        if desc is None:
            return
        custom = self.ask_custom([c["Field"] for c in z.load_columns()["Todo"]])
        if custom is None:
            return
        todos = z.load_todos()   # frisch laden, anhängen, sofort speichern
        todos.append({"Id": str(uuid.uuid4()), "Scope": scope, "Category": sel["category"],
                      "Subcategory": sel["subcategory"], "Task": sel["desc"], "Description": desc,
                      "Created": dt.datetime.now(), "Done": False, "DoneMinutes": None, "DoneDate": None,
                      "Extra": {z.custom_name(k): v for k, v in custom.items()}})
        z.save_todos(todos)
        self.status = t("todo.saved")

    def action_show_todos(self):
        scope = self.select_scope(t("todo.showScope"))
        if not scope:
            return
        sel = 0
        while True:
            try:
                items = z.open_todos(z.load_todos(), scope)
            except z.LoadError:
                self.message(t("todos.loadError"), t("msg.error"))
                return
            if items:
                rows = ["%s -> %s | %s | %s (%s)" % (x["Category"], x["Subcategory"], x["Task"],
                                                    (x["Description"].splitlines() or [""])[0], z.fmt_date(x["Created"]))
                        for x in items]
            else:
                rows = [t("todos.none", t("scope." + scope))]
            r = self.menu(t("todos.title", t("scope." + scope)), rows, sel, hint=t("tui.hint.todos"), extra=("F5",))
            if r is None:
                return
            if isinstance(r, tuple):      # F5: neu einlesen
                sel = r[1]
                continue
            sel = r
            if items:
                self.todo_detail(items[r]["Id"])

    def todo_detail(self, todo_id):
        sel = 0
        while True:
            todo = next((x for x in z.load_todos() if x["Id"] == todo_id), None)
            if not todo:
                self.message(t("detail.gone"), t("msg.hint"))
                return
            header = t("detail.info", t("scope." + todo["Scope"]) if todo["Scope"] in z.SCOPES else todo["Scope"],
                       todo["Category"], todo["Subcategory"], todo["Task"],
                       todo["Created"].strftime("%Y-%m-%d %H:%M") if todo["Created"] else "").split("\n")
            header += ["", t("tui.detail.desc")] + (todo["Description"].split("\n") if todo["Description"] else ["-"])
            actions = [t("tui.detail.edit"), t("detail.move"), t("detail.done"), t("detail.close")]
            r = self.menu(t("detail.title", todo["Task"]), actions, sel, header=header)
            if not isinstance(r, int) or r == 3:
                return
            sel = r
            if r == 0:
                new = self.textarea(t("detail.title", todo["Task"]), t("tui.detail.desc"), todo["Description"])
                if new is not None and new != todo["Description"]:
                    if not z.update_todo(todo_id, lambda x: x.update(Description=new)):
                        self.message(t("detail.gone"), t("msg.hint"))
                        return
            elif r == 1:
                pre = z.SCOPES.index(todo["Scope"]) if todo["Scope"] in z.SCOPES else 0
                s = self.menu(t("detail.move"), [t("scope." + x) for x in z.SCOPES], pre)
                if isinstance(s, int) and z.SCOPES[s] != todo["Scope"]:
                    new_scope = z.SCOPES[s]
                    if z.update_todo(todo_id, lambda x: x.update(Scope=new_scope)):
                        self.status = t("detail.moved", t("scope." + new_scope))
                    else:
                        self.message(t("detail.gone"), t("msg.hint"))
                        return
            elif r == 2:
                if todo["Done"]:      # evtl. schon auf einem anderen Rechner erledigt
                    self.message(t("detail.alreadyDone"))
                    return
                er = self.entry_form(todo["Task"])
                if er is None:
                    continue
                z.write_task_entry(er["date"], todo["Category"], todo["Subcategory"], todo["Task"], er["minutes"], er["extras"])
                z.update_todo(todo_id, lambda x: x.update(Done=True, DoneMinutes=er["minutes"], DoneDate=dt.datetime.now()))
                self.status = "%s %s" % (t("detail.booked"), self.today_text())
                return

    # ------------------------------------------------------------------ Einstellungen, Spalten, Export

    def settings_form(self):
        """Name, Export-Pfad, Sprache. True, wenn gespeichert."""
        s = z.load_settings()
        codes = [c for c, _ in z.LANGUAGES]
        fields = [{"label": t("settings.user"), "type": "text", "value": s["UserName"]},
                  {"label": t("settings.export"), "type": "text", "value": s["ExportPath"]},
                  {"label": t("settings.language"), "type": "choice", "value": codes.index(s["Language"]) if s["Language"] in codes else 0,
                   "options": [n for _, n in z.LANGUAGES]}]
        v = self.form(t("settings.title"), fields)
        if v is None:
            return False
        path = os.path.expanduser(v[1].strip())
        if path and not os.path.isdir(path):
            if self.confirm(t("settings.createDir", path), t("settings.title")):
                try:
                    os.makedirs(path, exist_ok=True)
                except OSError as e:
                    self.message(t("settings.createDirFailed", e), t("msg.error"))
                    return False
        z.save_settings({"UserName": v[0].strip(), "ExportPath": path, "Language": codes[v[2]]})
        z.LANG = codes[v[2]]
        self.status = t("status.settingsSaved")
        return True

    def action_settings(self):
        sel = 0
        while True:
            items = [t("tui.settings.general"), t("settings.columnsWorklog"), t("settings.columnsTodo")]
            r = self.menu(t("settings.title"), items, sel, header=[t("settings.storedAt", z.SETTINGS_FILE)])
            if not isinstance(r, int):
                return
            sel = r
            if r == 0:
                self.settings_form()
            elif r == 1:
                self.columns_worklog()
            else:
                self.columns_todo()

    def columns_worklog(self):
        """Spalten der Worklog-CSV als Liste mit Haken."""
        cols = [dict(c) for c in z.load_columns_all()["Worklog"]]
        sel = 0
        extra = (K_ENTER, " ", "-", "+", "F2", K_INS, K_DEL, "F8")
        while True:
            rows = ["%s  ->  %s" % (z.field_display(c["Field"]), c["Header"]) for c in cols]
            r = self.menu(t("columns.titleWorklog"), rows, sel, hint=t("tui.hint.colsWl"), extra=extra,
                          marks=[c["Active"] for c in cols], header=[t("columns.noteWorklog").split("\n")[1]])
            if r is None:
                return
            k, sel = r
            if k == " ":
                cols[sel]["Active"] = not cols[sel]["Active"]
            elif k in ("-", "+"):
                j = sel + (-1 if k == "-" else 1)
                if 0 <= j < len(cols):
                    cols[sel], cols[j] = cols[j], cols[sel]
                    sel = j
            elif k == "F2":
                v = self.input_line(z.field_display(cols[sel]["Field"]), t("columns.headerLabel"), cols[sel]["Header"])
                if v is not None and z.clean_field(v):
                    cols[sel]["Header"] = z.clean_field(v)
            elif k == K_INS:
                name = z.clean_field(self.input_line(t("columns.addCustom"), t("columns.customName")) or "").replace(":", "")
                if name and not any(c["Field"] == "Custom:" + name for c in cols):
                    sel += 1
                    cols.insert(sel, {"Field": "Custom:" + name, "Header": name, "Active": True})
            elif k == K_DEL:
                if z.is_custom(cols[sel]["Field"]):
                    cols.pop(sel)
                    sel = min(sel, len(cols) - 1)
                else:
                    self.message(t("columns.onlyCustom"), t("msg.hint"))
            elif k == "F8":
                cols = [dict(c) for c in z.default_columns()["Worklog"]]
                sel = 0
            elif k == K_ENTER:
                active = [c["Field"] for c in cols if c["Active"]]
                if "Date" not in active or not ("Minutes" in active or "Hours" in active):
                    self.message(t("columns.needWorklog"), t("msg.hint"))
                    continue
                z.save_columns_part("Worklog", cols)
                self.status = t("status.columnsSaved")
                return

    def columns_todo(self):
        """Spalten des Todo-Reports: je Zeile '* Spalte1 | Spalte2 | ...', jede mit Format."""
        cols = [dict(c) for c in z.load_columns()["Todo"]]
        sel = 0
        extra = (K_ENTER, "-", "+", "F2", K_INS, K_DEL, "F8")
        while True:
            rows = ["%s  ->  %s" % (z.field_display(c["Field"]), c["Format"]) for c in cols] or ["-"]
            r = self.menu(t("columns.titleTodo"), rows, sel, hint=t("tui.hint.colsTodo"), extra=extra,
                          header=[t("columns.noteTodo")])
            if r is None:
                return
            k, sel = r
            if k in ("-", "+") and cols:
                j = sel + (-1 if k == "-" else 1)
                if 0 <= j < len(cols):
                    cols[sel], cols[j] = cols[j], cols[sel]
                    sel = j
            elif k == "F2" and cols:
                v = self.input_line(z.field_display(cols[sel]["Field"]), t("columns.formatLabel"), cols[sel]["Format"])
                if v is not None and v.strip():
                    cols[sel]["Format"] = v.strip()
            elif k == K_INS:
                present = {c["Field"] for c in cols}
                avail = [f for f in z.TODO_FIELDS if f not in present]
                labels = [z.field_display(f) for f in avail] + [t("columns.custom")]
                a = self.menu(t("columns.selectField"), labels)
                if not isinstance(a, int):
                    continue
                if a == len(labels) - 1:
                    name = z.clean_field(self.input_line(t("columns.selectField"), t("columns.customName")) or "").replace(":", "")
                    if not name or ("Custom:" + name) in present:
                        continue
                    field = "Custom:" + name
                else:
                    field = avail[a]
                sel = min(sel + 1, len(cols))
                cols.insert(sel, {"Field": field, "Format": "{value}"})
            elif k == K_DEL and cols:
                cols.pop(sel)
                sel = max(0, min(sel, len(cols) - 1))
            elif k == "F8":
                cols = [dict(c) for c in z.default_columns()["Todo"]]
                sel = 0
            elif k == K_ENTER:
                if not cols:
                    self.message(t("columns.needOne"), t("msg.hint"))
                    continue
                z.save_columns_part("Todo", cols)
                self.status = t("status.columnsSaved")
                return

    @staticmethod
    def settings_complete(s):
        return bool(s["UserName"].strip() and s["ExportPath"].strip() and os.path.isdir(s["ExportPath"]))

    def action_export(self):
        s = z.load_settings()
        if not self.settings_complete(s):
            self.message(t("export.needSettings"), t("export.title"))
            if not self.settings_form():
                return
            s = z.load_settings()
            if not self.settings_complete(s):
                return
        if z.list_weeks():
            mon = self.select_week(t("export.selectWeek"))
            if mon is None:
                return
        else:
            mon = z.week_monday()   # noch gar keine Worklogs
        try:
            files = z.export_reports(mon, s["UserName"], s["ExportPath"])
        except OSError as e:
            self.message(t("export.failed", e), t("export.title"))
            return
        self.status = t("status.exported", len(files), s["ExportPath"])
        self.message(t("export.done", s["ExportPath"], "\n".join(files)), t("export.title"))

    # ------------------------------------------------------------------ Hauptmenü

    def main_loop(self):
        entries = [("menu.addTask", self.action_add_task), ("menu.remTask", self.action_remove_task),
                   ("menu.report", self.action_report),
                   ("menu.addCat", self.action_add_category), ("menu.remCat", self.action_remove_category),
                   ("menu.addTodo", self.action_add_todo), ("menu.todos", self.action_show_todos),
                   ("menu.todoReport", self.action_todo_report),
                   ("menu.export", self.action_export), ("menu.settings", self.action_settings),
                   ("menu.exit", None)]
        sel = 0
        while True:
            z.apply_language()   # Sprache ggf. von einem anderen Aufruf geändert
            labels = [t(k) for k, _ in entries]
            # idle_ms: die heutige Summe in der Kopfzeile jede Minute auffrischen (Buchungen anderer Rechner)
            r = self.menu(t("cs.menu.main"), labels, sel, hint=t("tui.hint.main"), idle_ms=60000)
            if not isinstance(r, int) or entries[r][1] is None:
                return
            sel = r
            self.status = ""
            self.guarded(entries[r][1])
            self.today_minutes(True)


def run():
    """Startet die Textoberfläche. Datenordner und Sprache sind bereits gesetzt (z.set_data_dir, z.apply_language)."""
    if curses is None or not sys.stdin.isatty() or not sys.stdout.isatty():
        sys.stderr.write(t("tui.noCurses") + "\n")
        return 1
    try:
        locale.setlocale(locale.LC_ALL, "")
    except locale.Error:
        pass
    os.environ.setdefault("ESCDELAY", "25")   # Escape ohne spürbare Verzögerung
    try:
        curses.wrapper(lambda scr: Tui(scr).main_loop())
    except curses.error as e:
        sys.stderr.write("%s (%s)\n" % (t("tui.noCurses"), e))
        return 1
    return 0


def main(argv=None):
    p = argparse.ArgumentParser(description="timeTracker - Textoberfläche / text user interface")
    p.add_argument("--data-dir", default=os.environ.get("ZEITERFASSUNG_DIR") or z.DATA_DIR,
                   help="Datenordner / data folder (default: folder of this script)")
    p.add_argument("--version", action="version", version=z.VERSION)
    a = p.parse_args(argv)
    z.set_data_dir(a.data_dir)
    z.apply_language()
    try:
        z.repair_all_worklogs()
    except (z.LoadError, z.SaveError):
        pass
    return run()


if __name__ == "__main__":
    sys.exit(main())
