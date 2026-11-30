import argparse
import json
import shutil
import subprocess
import sys
import time
from datetime import datetime
from pathlib import Path
from xml.etree import ElementTree

HOTFIXES = Path(__file__).resolve().parents[1]
REPO = HOTFIXES.parent
sys.path.insert(0, str(REPO / "WaylithMinds" / "trainer"))

from minds_gym.client import (CONTRACT, DEFAULT_EXE, FILE_LOG_OFF, OFFICIAL, SIBLING_WAIT, free_port, launch_lock,
                              wait_for_game_slot, write_mods_config)

FIXTURE = HOTFIXES / "Tests" / "LoadAbort"
FIXTURE_PROJECT = FIXTURE / "BrokenDefOf" / "BrokenDefOf.csproj"
FIXTURE_DLL = "WaylithLoadAbortFixture.dll"
MISSING_DLL = "WaylithLoadAbortMissingDependency.dll"
FIXTURE_FOLDER = "WaylithLoadAbortFixture"
FIXTURE_ID = "local.waylithloadabortfixture"
HOTFIXES_ID = "skillerdankop.modfixes"
MINDS_ID = "skillerdankop.minds"
HARMONY_ID = "brrainz.harmony"
SESSIONS = HOTFIXES / "sessions"
RESET_LINE = "Resetting mods config and trying again"
GUARD_LINE = "DefOf binding isolation"
GUARD_FIELD = "WaylithLoadAbort.BrokenDefOf.Missing"
GYM_DONE = "no save named"


def parse_args():
    parser = argparse.ArgumentParser(description="Boot a session whose mod list holds one mod with a missing dependency and check that "
                                     "ModsConfig.xml keeps the whole list. The control case runs without Mod Fixes and must "
                                     "show the game's reset to Core plus DLCs; the guarded case runs with it and must keep every mod.")
    parser.add_argument("--exe", type=Path, default=DEFAULT_EXE)
    parser.add_argument("--case", choices=("both", "guarded", "control"), default="both")
    parser.add_argument("--timeout", type=float, default=600.0, help="seconds one boot may take before it is killed")
    parser.add_argument("--session-dir", type=Path)
    return parser.parse_args()


def build_fixture():
    result = subprocess.run(["dotnet", "build", str(FIXTURE_PROJECT), "-c", "Release", "-nologo"], capture_output=True, text=True, check=False)
    if result.returncode != 0:
        raise RuntimeError(f"fixture build failed:\n{result.stdout[-2000:]}")
    built = FIXTURE / "BrokenDefOf" / "bin" / "Release" / "net10.0"
    if (built / MISSING_DLL).exists():
        raise RuntimeError(f"{MISSING_DLL} was copied next to the fixture, so its dependency would not be missing")
    return built / FIXTURE_DLL


def install_fixture(exe, dll):
    target = exe.parent / "Mods" / FIXTURE_FOLDER
    if target.exists():
        shutil.rmtree(target)
    (target / "1.7" / "Assemblies").mkdir(parents=True)
    shutil.copytree(FIXTURE / "About", target / "About")
    shutil.copy2(dll, target / "1.7" / "Assemblies" / FIXTURE_DLL)
    return target


def active_mods(path):
    return [li.text.strip() for li in ElementTree.parse(path).getroot().iterfind("activeMods/li") if li.text and li.text.strip()]


def mod_list(guarded):
    early = [HARMONY_ID, HOTFIXES_ID] if guarded else [HARMONY_ID]
    return early + list(OFFICIAL) + [FIXTURE_ID, MINDS_ID]


def boot(exe, session, mods, timeout):
    config = session / "Config"
    config.mkdir(parents=True, exist_ok=True)
    write_mods_config(config / "ModsConfig.xml", (exe.parent / "Version.txt").read_text(encoding="utf-8").strip(), mods)
    request = session / "request.json"
    request.write_text(json.dumps({"mode": "load", "save": "load-abort-none", "port": free_port(), "out": str(session / "result.json")}), encoding="utf-8")
    launch = json.loads(CONTRACT.read_text(encoding="utf-8"))["gym"]["launch"]
    args = [arg.replace("<dir>", str(session)).replace("<request.json>", str(request)) for arg in launch]
    log_path = session / "game.log"
    deadline = time.monotonic() + SIBLING_WAIT
    with open(log_path, "wb") as log:
        with launch_lock(exe, deadline):
            wait_for_game_slot(exe, deadline)
            proc = subprocess.Popen([str(exe), *args, FILE_LOG_OFF], stdout=log, stderr=subprocess.STDOUT, cwd=exe.parent)
        try:
            proc.wait(timeout=timeout)
            killed = False
        except subprocess.TimeoutExpired:
            proc.kill()
            proc.wait(timeout=30)
            killed = True
    text = log_path.read_text(encoding="utf-8", errors="replace")
    return {"exit": proc.returncode, "killed": killed, "log": str(log_path), "reset_logged": RESET_LINE in text,
            "guard_logged": any(GUARD_LINE in line and GUARD_FIELD in line for line in text.splitlines()), "load_finished": GYM_DONE in text,
            "backups": sorted(path.name for path in config.glob("ModsConfig.before-reset-*.xml"))}


def run_case(exe, root, guarded, timeout):
    name = "guarded" if guarded else "control"
    session = root / name
    if session.exists():
        shutil.rmtree(session)
    mods = mod_list(guarded)
    result = boot(exe, session, mods, timeout)
    after = active_mods(session / "Config" / "ModsConfig.xml")
    result.update(case=name, before=mods, after=after, kept=[mod.lower() for mod in after] == [mod.lower() for mod in mods],
                  lost=[mod for mod in mods if mod.lower() not in {m.lower() for m in after}])
    if guarded:
        problems = [] if result["kept"] else [f"ModsConfig.xml lost {result['lost']}: the guard let the reset wipe the list"]
        if result["reset_logged"]:
            problems.append("the game still reset the mod list")
        if not result["guard_logged"]:
            problems.append(f"no '{GUARD_LINE}' line names the fixture, so the broken DefOf never reached the guard")
    else:
        problems = []
        if result["kept"] or not result["reset_logged"]:
            problems.append("without Mod Fixes the fixture did not reproduce the reset, so the guarded case proves nothing")
        if any(mod.lower() not in {m.lower() for m in OFFICIAL} for mod in after):
            problems.append(f"the control reset left non-official mods {after}")
    if not result["load_finished"]:
        problems.append(f"the boot never reached the main menu ('{GYM_DONE}' missing){', killed at the timeout' if result['killed'] else ''}")
    result["problems"] = problems
    print(f"{name}: {len(mods)} mods before, {len(after)} after, lost {result['lost'] or 'none'}, reset logged {result['reset_logged']}, "
          f"guard logged {result['guard_logged']}, backups {result['backups'] or 'none'}, exit {result['exit']}{' (killed)' if result['killed'] else ''}", flush=True)
    for problem in problems:
        print(f"  FAILED {problem}", flush=True)
    return result


def main():
    args = parse_args()
    exe = args.exe.resolve()
    root = (args.session_dir or SESSIONS / (datetime.now().strftime("%Y%m%d-%H%M%S") + "-load-abort")).resolve()
    root.mkdir(parents=True, exist_ok=True)
    installed = install_fixture(exe, build_fixture())
    results = []
    try:
        cases = {"both": (False, True), "control": (False,), "guarded": (True,)}[args.case]
        for guarded in cases:
            results.append(run_case(exe, root, guarded, args.timeout))
    finally:
        shutil.rmtree(installed, ignore_errors=True)
    failed = [problem for result in results for problem in result["problems"]]
    (root / "load_abort_check.json").write_text(json.dumps({"exe": str(exe), "cases": results, "failed": failed}, indent=2), encoding="utf-8")
    print(f"load abort check {'FAILED' if failed else 'passed'}; {root / 'load_abort_check.json'}", flush=True)
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
