"""In-game check that Snitch profiles and draws its overlay in the main menu, keeps going in the world and comes
back in the menu.

Usage: python -I tests/menu-check.py [--slot mptest] [--save 5] [--shots DIR]
Needs a game in the main menu with Snitch, Sideload, Side Hustle, Personify and the ScheduleMCP bridge
(session.ps1 -Build <Snitch worktree> -Mods Personify -Save 0 -NoApp). Uses no real mouse or keyboard: clicks go
through the bridge's event-system raycast and Sideload's click path, Escape through the game's exit action.
Prints PASS/FAIL per check; exit code 1 when any check failed.
"""
import argparse
import os
import re
import shutil
import sys
import time

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
sys.path.insert(0, os.path.join(ROOT, "Workspace", "tools", "bridge"))
import s1 as bridge  # noqa: E402
import subprocess  # noqa: E402

S1 = os.path.join(ROOT, "Workspace", "tools", "bridge", "s1.py")
APP = "snitch-overlay"
results = []


def check(name, ok, detail=""):
    results.append(bool(ok))
    print(("PASS " if ok else "FAIL ") + name + ("  - " + str(detail).strip().replace("\n", " | ")[:400] if detail else ""))
    sys.stdout.flush()


def s1(slot, *args, timeout=90):
    p = subprocess.run([sys.executable, "-I", S1, "--slot", slot] + list(args), capture_output=True, text=True,
                       timeout=timeout, encoding="utf-8", errors="replace")
    return p.returncode, (p.stdout or "") + (p.stderr or "")


def run(slot, words, until):
    code, out = s1(slot, "run", "--until", until, "--max-wait", "8000", *words.split())
    return out


def last(out):
    lines = [l for l in out.strip().splitlines() if l.strip()]
    return lines[-1].strip().strip('"') if lines else ""


def evaluate(slot, app, js):
    return last(s1(slot, "eval", app, js)[1])


def log(slot, n=4000):
    return s1(slot, "log", "-n", str(n))[1]


def status(slot):
    out = run(slot, "snitch status", r"active=")
    m = re.search(r"active=(\w+) fps=(\d+)", out)
    return (m.group(1) == "True", int(m.group(2))) if m else (False, -1), out


def shot(slot):
    code, out = s1(slot, "shot")
    path = last(out)
    return path if code == 0 and os.path.exists(path) else None


def header_colour(slot, path):
    """Mean RGB of the compact window's title bar in a screenshot, from the page's own layout."""
    from PIL import Image
    v = evaluate(slot, APP, "(function(){var e=document.querySelector('.win');if(!e)return 'none';var r=e.getBoundingClientRect();"
                            "return [r.left,r.top,r.width].map(Math.round).join(',')})()")
    if not re.fullmatch(r"-?\d+,-?\d+,\d+", v):
        return None, v
    left, top, width = (int(x) for x in v.split(","))
    img = Image.open(path).convert("RGB")
    sx = img.width / 1920.0
    box = (int((left + width * 0.6) * sx), int((top + 6) * sx), int((left + width * 0.9) * sx), int((top + 30) * sx))
    px = list(img.crop(box).getdata())
    return tuple(sum(c[i] for c in px) // len(px) for i in range(3)), box


def errors_since(text, mark):
    """Error lines and exception traces that name Snitch, after the first line containing mark."""
    i = text.find(mark) if mark else 0
    body = text[i if i >= 0 else 0:]
    return [l for l in body.splitlines()
            if ("[ERROR]" in l or "Exception" in l) and ("Snitch" in l or "snitch" in l)]


def menu_up(game, timeout=120):
    """True once the bridge reports the menu scene, out of the world and not loading. Sideload logs its menu line
    only on the first menu of a run, so the log cannot tell a second visit."""
    deadline = time.time() + timeout
    while time.time() < deadline:
        time.sleep(3)
        try:
            h = game.health()
        except bridge.BridgeDown:
            continue
        if h.get("scene") == "Menu" and not h.get("inGame") and not h.get("loading"):
            return True
    return False


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--slot", default=None)
    ap.add_argument("--save", type=int, default=5)
    ap.add_argument("--shots", default=os.path.join(ROOT, "_shots"))
    a = ap.parse_args()
    game = bridge.Game(a.slot)
    slot = game.slot
    os.makedirs(a.shots, exist_ok=True)

    # ----- main menu -----
    text = log(slot, 6000)
    m = text.rfind("scene 'Menu' is loaded")
    check("menu: the overlay page is built in the background after the menu loads",
          m >= 0 and "[overlay] page built in the background" in text[m:],
          "no menu scene line" if m < 0 else "")

    out = run(slot, "snitch open compact", r"overlay compact|already compact")
    check("menu: 'snitch open compact' shows the compact overlay", re.search(r"\[overlay\] (compact|already compact)", out), out[-200:])
    out = run(slot, "snitch open all", r"\[overlay\] (expanded|already expanded)")
    check("menu: 'snitch open all' expands the overlay", "expanded" in out, out[-200:])
    out = run(slot, "snitch inputstate", r"inputstate")
    check("menu: expanded leaves the cursor free and pushes no game state (no player)",
          "cursorLock=None" in out and "cursorVisible=True" in out, re.search(r"inputstate.*", out).group(0) if "inputstate" in out else out[-200:])

    if evaluate(slot, APP, "document.getElementById('run').textContent") == "Stop":
        s1(slot, "click", APP, "#run")  # a run from before: stop it so the Start click is a real start
        time.sleep(1)
    code, out = s1(slot, "click", APP, "#run")
    time.sleep(2.5)
    label = evaluate(slot, APP, "document.getElementById('run').textContent")
    check("menu: the Start button starts sampling (button reads Stop)", label == "Stop", out.strip()[-200:])
    (active, fps), out = status(slot)
    check("menu: sampling is active and frame times run", active and fps > 0, f"active={active} fps={fps}")

    path = shot(slot)
    if path:
        shutil.copy(path, os.path.join(a.shots, "snitch-menu-expanded.png"))
    check("menu: screenshot of the expanded overlay", path is not None, path)

    out = run(slot, "snitch open compact", r"\[overlay\] (compact|already compact)")
    time.sleep(1.5)
    answer = game.call("ui_click", {"query": "Settings Button Button"}).get("result") or {}
    check("menu: a click through the compact overlay reaches the vanilla Settings button",
          answer.get("onTarget") is True and "Settings" in str(answer.get("hit")), answer)
    time.sleep(1.5)
    run(slot, "snitch escape", r"escape:")
    time.sleep(1.5)
    path = shot(slot)
    if path:
        shutil.copy(path, os.path.join(a.shots, "snitch-menu.png"))
    hub_colour, box = header_colour(slot, path) if path else (None, "no shot")
    check("menu: compact overlay drawn over the menu (title bar colour read)", hub_colour is not None, f"{hub_colour} {box}")

    # ----- Personify editor in the menu -----
    code, out = s1(slot, "click", "sidehustle-hub", ".btn.sm.go")  # first small green button: Personify 'Spielen'
    time.sleep(6)
    opened = evaluate(slot, "personify-editor", "document.querySelectorAll('.stab').length")
    check("personify: the editor opens from the Side Hustle hub", opened.isdigit() and int(opened) > 0, opened + " " + out.strip()[-150:])
    path = shot(slot)
    ed_colour, box = header_colour(slot, path) if path else (None, "no shot")
    if path:
        shutil.copy(path, os.path.join(a.shots, "snitch-menu-personify.png"))
    close = hub_colour is not None and ed_colour is not None and sum(abs(x - y) for x, y in zip(hub_colour, ed_colour)) < 30
    check("personify: the compact overlay stays on top of the Personify editor", close, f"hub {hub_colour} editor {ed_colour} {box}")

    before = log(slot, 100000).count("[snitch] stutter")
    for _ in range(3):
        s1(slot, "click", "personify-editor", ".stab:nth-child(2)")
        time.sleep(3)
        s1(slot, "click", "personify-editor", ".stab:nth-child(1)")
        time.sleep(2)
    stutters = [l for l in log(slot, 100000).splitlines() if "[snitch] stutter" in l][before:]
    big = [l for l in stutters if re.search(r"stutter (\d+)", l) and int(re.search(r"stutter (\d+)", l).group(1)) >= 100]
    check("personify: Snitch reports the stutters of switching the Karten tab",
          len(big) > 0, (big[-1] if big else (stutters[-1] if stutters else "no stutter line"))[:300])
    s1(slot, "eval", "personify-editor", "(function(){var b=Array.prototype.filter.call(document.querySelectorAll('*'),"
                                         "function(e){return e.children.length<3&&/Zur.ck zu Side Hustle|Back to Side Hustle/.test(e.textContent)})"
                                         ";return b.length})()")

    # ----- world -----
    answer = game.call("load_save", {"slot": a.save}, timeout_ms=180000)
    ready, line = game.wait_ready(timeout=300, say=lambda *x: None)
    check("world: save loaded", ready, line)
    time.sleep(5)
    text = log(slot, 3000)
    w = text.rfind("[snitch]")
    (active, fps), out = status(slot)
    check("world: sampling keeps running after the scene change (or AutoStart restarted it)", active and fps > 0, f"active={active} fps={fps}")
    out = run(slot, "snitch open all", r"\[overlay\] (expanded|already expanded)")
    out = run(slot, "snitch inputstate", r"inputstate")
    check("world: expanded overlay frees the cursor and locks look",
          "freed=True" in out and "canLook=False" in out and "cursorLock=None" in out,
          re.search(r"inputstate.*", out).group(0) if "inputstate" in out else out[-200:])
    run(slot, "snitch escape", r"escape:")
    time.sleep(1.5)
    text = log(slot, 400)
    check("world: Escape closes the expanded overlay", "[overlay] hidden (escape)" in text, "")
    out = run(slot, "snitch inputstate", r"inputstate")
    check("world: the cursor is locked again after Escape", "freed=False" in out and "cursorLock=Locked" in out,
          re.search(r"inputstate.*", out).group(0) if "inputstate" in out else out[-200:])

    # ----- back to the menu -----
    game.call("return_to_menu")
    back = menu_up(game)
    time.sleep(6)
    check("menu again: the menu scene loaded", back, "")
    out = run(slot, "snitch open compact", r"\[overlay\] (compact|already compact)")
    check("menu again: the compact overlay opens", re.search(r"\[overlay\] (compact|already compact)", out), out[-200:])
    (active, fps), out = status(slot)
    if not active:
        s1(slot, "click", APP, "#run")
        time.sleep(2.5)
        (active, fps), out = status(slot)
    check("menu again: sampling runs in the menu", active and fps > 0, f"active={active} fps={fps}")

    errs = errors_since(log(slot, 20000), None)
    check("log: no Snitch error or exception", not errs, " || ".join(errs[-3:]))

    print(f"{sum(results)}/{len(results)} passed")
    return 0 if all(results) else 1


if __name__ == "__main__":
    sys.exit(main())
