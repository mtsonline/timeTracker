#!/usr/bin/env python3
"""Uebersetzungen aus linux/zeiterfassung.py (STRINGS) in die Windows-Varianten uebertragen.

Die Texte werden nur an einer Stelle gepflegt (linux/zeiterfassung.py). Dieses Script erzeugt daraus
  - windows-csharp/src/Strings.cs
  - den Block "$global:Strings = @{ ... }" in windows/zeiterfassung.ps1

Aufruf im Repository-Ordner:  python3 tools/sync_strings.py
"""
import importlib.util
import os
import re

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


def load_strings():
    spec = importlib.util.spec_from_file_location("zeiterfassung", os.path.join(ROOT, "linux", "zeiterfassung.py"))
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod.STRINGS


def ps_quote(v):
    if "\n" in v:
        e = re.sub(r'(["“”„$])', r'`\1', v.replace('`', '``'))   # auch typografische Anfuehrungszeichen
        return '"' + e.replace("\n", "`r`n") + '"'
    return "'" + re.sub(r"(['‘’‚‛])", r"\1\1", v) + "'"


def cs_quote(v):
    out = []
    for ch in v:
        if ch == "\\":
            out.append("\\\\")
        elif ch == '"':
            out.append('\\"')
        elif ch == "\n":
            out.append("\\r\\n")
        elif ch == "\t":
            out.append("\\t")
        else:
            out.append(ch)
    return '"' + "".join(out) + '"'


def write_ps(strings):
    path = os.path.join(ROOT, "windows", "zeiterfassung.ps1")
    with open(path, "r", encoding="utf-8-sig", newline="") as f:
        src = f.read()
    out = ["$global:Strings = @{"]
    for lang, tab in strings.items():
        out.append("    '%s' = @{" % lang)
        out += ["        '%s' = %s" % (k, ps_quote(v)) for k, v in tab.items()]
        out.append("    }")
    out.append("}")
    block = "\r\n".join(out)
    new, n = re.subn(r"(?ms)^\$global:Strings = @\{\r?\n.*?^\}(?=\r?\n)", lambda m: block, src, count=1)
    if n != 1:
        raise SystemExit("Block $global:Strings nicht gefunden in " + path)
    with open(path, "w", encoding="utf-8-sig", newline="") as f:
        f.write(new)


def write_cs(strings):
    path = os.path.join(ROOT, "windows-csharp", "src", "Strings.cs")
    out = ["// Zeiterfassung - Texte (Deutsch/Englisch)",
           "// ERZEUGT von tools/sync_strings.py aus linux/zeiterfassung.py - bitte nicht von Hand ändern.",
           "using System;", "using System.Collections.Generic;", "", "namespace Zeiterfassung", "{",
           "    public static class Strings", "    {",
           "        public static readonly Dictionary<string, Dictionary<string, string>> Table = Build();", "",
           "        private static Dictionary<string, Dictionary<string, string>> Build()", "        {",
           "            Dictionary<string, Dictionary<string, string>> all = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);",
           "            Dictionary<string, string> t;"]
    for lang, tab in strings.items():
        out.append("")
        out.append("            t = new Dictionary<string, string>(StringComparer.Ordinal);")
        out.append('            all["%s"] = t;' % lang)
        out += ['            t["%s"] = %s;' % (k, cs_quote(v)) for k, v in tab.items()]
    out += ["            return all;", "        }", "    }", "}", ""]
    with open(path, "w", encoding="utf-8-sig", newline="") as f:
        f.write("\r\n".join(out))


if __name__ == "__main__":
    s = load_strings()
    missing = set(s["de"]) ^ set(s["en"])
    if missing:
        raise SystemExit("Schluessel fehlen in einer Sprache: %s" % sorted(missing))
    write_ps(s)
    write_cs(s)
    print("OK: %d Texte je Sprache" % len(s["de"]))
