"""In-game check of the "Create report" button in a running test slot.

Usage: python -I tests/report-check.py [--slot mptest2]
Needs a loaded save with a Debug build of Snitch, Sideload and the ScheduleMCP bridge. Clicks the button, waits for
the countdown, reads the report file and the Windows clipboard, and closes the Explorer window the report opened.
Text that was on the clipboard before is put back. Prints PASS/FAIL per check; exit code 1 when any check failed.
"""
import argparse
import getpass
import os
import platform
import re
import subprocess
import sys
import time

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
S1 = os.path.join(ROOT, "Workspace", "tools", "bridge", "s1.py")
APP = "snitch-overlay"
WRITTEN = r"report written: (.+?\.txt)"

results = []


def s1(slot, *args, timeout=60):
    cmd = [sys.executable, "-I", S1] + (["--slot", slot] if slot else []) + list(args)
    p = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=timeout)
    return p.returncode, (p.stdout or "") + (p.stderr or "")


def check(name, ok, detail=""):
    results.append(bool(ok))
    print(("PASS " if ok else "FAIL ") + name + ("  - " + detail.strip().replace("\n", " | ")[:400] if detail else ""), flush=True)


def run(slot, words, until):
    code, out = s1(slot, "run", "--until", until, "--max-wait", "8000", *words.split())
    return code == 0 and re.search(until, out) is not None, out


def evaluate(slot, js):
    lines = [l for l in s1(slot, "eval", APP, js)[1].strip().splitlines() if l.strip()]
    return lines[-1].strip().strip('"') if lines else ""


def text(slot, ident):
    return evaluate(slot, "(function (e) { return e.style.display === 'none' ? '' : e.textContent; })(document.getElementById('" + ident + "'))")


def log(slot, grep):
    return [l for l in s1(slot, "log", "-n", "6000", "--grep", grep)[1].splitlines() if grep in l]


def powershell(script):
    p = subprocess.run(["pwsh", "-NoProfile", "-Command", script], capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=30)
    return (p.stdout or "").strip()


def clipboard_file():
    # Only Windows PowerShell 5.1 reads a file list from the clipboard; PowerShell 7 dropped -Format.
    p = subprocess.run(["powershell.exe", "-NoProfile", "-STA", "-Command", "(Get-Clipboard -Format FileDropList).FullName"],
                       capture_output=True, text=True, timeout=30)
    return (p.stdout or "").strip()


def one_line(slot, ident):
    """The button is one text line high, compared with the Reset button beside it."""
    return evaluate(slot, "(function (a, b) { return Math.abs(a.getBoundingClientRect().height - b.getBoundingClientRect().height) < 2; })("
                          "document.getElementById('" + ident + "'), document.getElementById('reset'))").lower() == "true"


def shot(slot, label):
    code, out = s1(slot, "shot")
    path = out.strip().splitlines()[-1] if out.strip() else ""
    check("screenshot " + label, code == 0 and os.path.exists(path), path or out)


def wait_report(slot, before, seconds):
    end = time.time() + seconds
    while time.time() < end:
        found = log(slot, "report written:")
        if len(found) > before:
            return re.search(WRITTEN, found[-1]).group(1)
        time.sleep(1)
    return None


def close_explorer(folder):
    """Closes only Explorer windows that show the reports folder of this slot."""
    return powershell("$n = 0; foreach ($w in @((New-Object -ComObject Shell.Application).Windows())) { "
                      "if ($w.Document.Folder.Self.Path -eq '" + folder.replace("'", "''") + "') { $n++; $w.Quit() } }; $n")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--slot", default=os.environ.get("S1_SLOT", ""))
    slot = ap.parse_args().slot
    saved = powershell("Get-Clipboard -Raw")

    run(slot, "snitch stop", r"sampling stopped")
    run(slot, "snitch open", r"\[overlay\] .*compact")
    time.sleep(3)
    check("compact card names the key for a report", "again to create a report" in text(slot, "chint"), text(slot, "chint"))
    run(slot, "snitch open all", r"\[overlay\] .*expanded")
    time.sleep(3)
    check("button is there", evaluate(slot, "document.getElementById('report').textContent") == "Create report")
    check("button labels fit on one line", one_line(slot, "report") and one_line(slot, "run"))
    shot(slot, "expanded with the button")

    # Cold start: the click measures first.
    before = len(log(slot, "report written:"))
    t0 = time.time()
    code, out = s1(slot, "click", APP, "#report")
    check("click reached the button", code == 0, out)
    time.sleep(4)
    check("overlay went compact", "compact" in evaluate(slot, "document.getElementById('card').className"))
    line = text(slot, "rep")
    check("countdown is shown", re.search(r"ready in \d+ s", line), line)
    shot(slot, "compact with the countdown")
    path = wait_report(slot, before, 120)
    took = time.time() - t0
    check("report written after about 30 s", path and took > 25, f"{took:.0f} s {path}")
    if not path:
        return
    time.sleep(3)
    line = text(slot, "rep")
    check("overlay says it was copied", line == "Report copied. Paste it in Discord with Ctrl+V.", line)
    shot(slot, "compact with the result")
    check("sampling it started is stopped again", text(slot, "sum").startswith("Stopped"), text(slot, "sum"))

    clip = clipboard_file()
    check("the file is on the clipboard", os.path.normcase(clip) == os.path.normcase(path), clip)
    closed = close_explorer(os.path.dirname(path))
    check("the folder was open in Explorer", closed.isdigit() and int(closed) >= 1, "windows closed: " + closed)

    body = open(path, encoding="utf-8-sig").read()
    print(f"report: {path} {len(body)} characters")
    for head in ("## Summary", "## PC", "## Graphics settings", "## Game", "## Mods (", "## Timed code", "## Engine work by kind", "## Stutters"):
        check("report has " + head, head in body)
    check("no value is unknown", ": unknown" not in body, " ".join(re.findall(r"- .*: unknown", body)))
    check("mods are listed", re.search(r"^\| Snitch \|", body, re.M) and re.search(r"^\| Sideload \|", body, re.M))
    if any("Radiance" in l for l in re.findall(r"^\| .*", body, re.M)):
        part = body.split("## From Radiance", 1)[-1].split("\n## ", 1)[0]
        for name in ("Settings: light ", "Working now: ", "Shaders: ", "Place: ", "Game time: ", "Weather: "):
            check("Radiance reports " + name.strip(), "## From Radiance" in body and name in part, part)
        check("everything of Radiance could be read", "not readable" not in part, part)
    if "from Polyfill" in body:
        check("errors come from Polyfill", "### Errors this session" in body and "### Errors last session" in body)
    else:
        check("the report says where errors come from", "\n## Errors\n" in body.replace("\r", "") and "Latest.log" in body)
    for what, word in (("Windows user", getpass.getuser()), ("PC name", platform.node())):
        check("no " + what, not re.search(r"(?<!\w)" + re.escape(word) + r"(?!\w)", body, re.I))
    check("no user folder, drive path or Steam id", not re.search(r"[A-Z]:[\\/]|\\Users\\|7656119\d{10}", body))

    ok, out = run(slot, "snitch redact see https://www.nexusmods.com/schedule1/mods/2452", r"redacted: ")
    check("a web address stays whole", ok and "redacted: see https://www.nexusmods.com/schedule1/mods/2452" in out, out)

    # The cleaner on text another mod could report.
    ok, out = run(slot, r"snitch redact C:\Users\Some_One\AppData\x.json 76561198000000001 on " + platform.node(), r"redacted: ")
    line = [l for l in out.splitlines() if "redacted: " in l][-1] if ok else out
    check("path, Steam id and PC name are taken out", ok and "x.json" in line and "<steam id>" in line and "<pc>" in line
          and "Some_One" not in line and "7656119" not in line, line)

    # Stopping the measurement cancels a waiting report.
    before = len(log(slot, "report cancelled"))
    run(slot, "snitch report share", r"measuring, the report follows")
    run(slot, "snitch stop", r"sampling stopped")
    time.sleep(2)
    check("stop cancels a waiting report", len(log(slot, "report cancelled")) == before + 1)

    # Warm: enough is measured, so the click answers at once and sampling goes on.
    run(slot, "snitch start", r"sampling started")
    time.sleep(40)
    run(slot, "snitch open all", r"\[overlay\] .*expanded")
    time.sleep(3)
    before = len(log(slot, "report written:"))
    s1(slot, "click", APP, "#report")
    second = wait_report(slot, before, 6)
    check("report comes at once after 30 s of sampling", second)
    check("the player's own sampling keeps running", text(slot, "run") == "Stop", text(slot, "run"))
    if second:
        time.sleep(2)
        shot(slot, "expanded with the result")
        close_explorer(os.path.dirname(second))
    run(slot, "snitch stop", r"sampling stopped")
    run(slot, "snitch close", r"\[overlay\] hidden")
    if saved:
        subprocess.run(["pwsh", "-NoProfile", "-Command", "$input | Set-Clipboard"], input=saved, text=True, encoding="utf-8", timeout=30)


if __name__ == "__main__":
    main()
    print(f"{sum(results)} of {len(results)} passed")
    sys.exit(0 if results and all(results) else 1)
