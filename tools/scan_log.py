import argparse
import collections
import json
import os
import re
import struct
import sys
from pathlib import Path

WORKSHOP = Path(r"C:\Program Files (x86)\Steam\steamapps\workshop\content\294100")
ENTRY = re.compile(r"^(?:\d{4}-\d\d-\d\d )?\d\d:\d\d:\d\d(?:\.\d+)? +([A-Z]+) (?:\[Verse\] )?(.*)")
TIME_PREFIX = re.compile(r"^(?:\d{4}-\d\d-\d\d )?\d\d:\d\d:\d\d(?:\.\d+)?(?=\s)")
FRAME = re.compile(r"^\s+at (?:\(wrapper [^)]*\) )?([^\s(]+?)(?:\(| \(|$)(?:.*? in ([^:\s]+?)(?:\.dll)?:token)?")
PATCHED = re.compile(r"\(([\w.+`<>]+):[\w<>]+_Patch\d+\)")
TAG = re.compile(r"^\[([^\]]{2,60}?)(?: - Start of stack trace)?\]")
COLOR = re.compile(r"</?color[^>]*>")
VANILLA = re.compile(r"^(Verse|RimWorld|LudeonTK|System|Microsoft|Unity|UnityEngine|HarmonyLib|MonoMod|Mono|Brutal|Waylith|RimWorldWaylith|Ionic|KTrie|Gilzoide|DelaunatorSharp)\b|^\.Invoke|^<")
VANILLA_ASM = re.compile(r"^(Assembly-CSharp|0Harmony|System|mscorlib|netstandard|Microsoft|Brutal|Waylith|RimWorld|UnityStubs)", re.I)
LOGGER = ("Verse.Log.", "Brutal.Logging.")


def metadata_namespaces(path):
    data = Path(path).read_bytes()
    try:
        pe = struct.unpack_from("<I", data, 0x3C)[0]
        sections = struct.unpack_from("<H", data, pe + 6)[0]
        opt_size = struct.unpack_from("<H", data, pe + 20)[0]
        opt = pe + 24
        magic = struct.unpack_from("<H", data, opt)[0]
        dirs = opt + (96 if magic == 0x10B else 112)
        cli_rva = struct.unpack_from("<I", data, dirs + 14 * 8)[0]
        table = opt + opt_size

        def offset(rva):
            for i in range(sections):
                s = table + i * 40
                vsize, vaddr, _, raw = struct.unpack_from("<IIII", data, s + 8)
                if vaddr <= rva < vaddr + max(vsize, 1):
                    return rva - vaddr + raw
            raise ValueError("rva outside sections")

        cli = offset(cli_rva)
        meta = offset(struct.unpack_from("<I", data, cli + 8)[0])
        vlen = struct.unpack_from("<I", data, meta + 12)[0]
        pos = meta + 16 + vlen
        nstreams = struct.unpack_from("<H", data, pos + 2)[0]
        pos += 4
        streams = {}
        for _ in range(nstreams):
            off, size = struct.unpack_from("<II", data, pos)
            end = data.index(b"\0", pos + 8)
            name = data[pos + 8:end].decode("ascii")
            pos = pos + 8 + ((end - (pos + 8)) // 4 + 1) * 4
            streams[name] = (meta + off, size)
        tables, _ = streams.get("#~") or streams["#-"]
        strings, _ = streams["#Strings"]
        heap = data[tables + 6]
        valid = struct.unpack_from("<Q", data, tables + 8)[0]
        pos = tables + 24
        rows = {}
        for t in range(64):
            if valid >> t & 1:
                rows[t] = struct.unpack_from("<I", data, pos)[0]
                pos += 4
        si = 4 if heap & 1 else 2
        gi = 4 if heap & 4 else 2
        idx = lambda t: 4 if rows.get(t, 0) > 0xFFFF else 2
        coded = lambda bits, ts: 4 if max(rows.get(t, 0) for t in ts) >= 1 << (16 - bits) else 2
        module = 2 + si + 3 * gi
        typeref = coded(2, (0, 26, 35, 1)) + 2 * si
        typedef = 4 + 2 * si + coded(2, (2, 1, 27)) + idx(4) + idx(6)
        pos += rows.get(0, 0) * module + rows.get(1, 0) * typeref
        found = set()
        for _ in range(rows.get(2, 0)):
            ns = struct.unpack_from("<I" if si == 4 else "<H", data, pos + 4 + si)[0]
            pos += typedef
            if ns:
                end = data.index(b"\0", strings + ns)
                found.add(data[strings + ns:end].decode("utf-8", "replace"))
        return found
    except (struct.error, ValueError, KeyError, IndexError):
        return set()


def mod_name(about):
    try:
        text = about.read_text(encoding="utf-8-sig", errors="replace")
    except OSError:
        return None, None
    name = re.search(r"<name>\s*([^<]+?)\s*</name>", text)
    pid = re.search(r"<packageId>\s*([^<]+?)\s*</packageId>", text, re.I)
    return (name.group(1) if name else about.parent.parent.name), (pid.group(1).lower() if pid else None)


def assembly_maps(roots, cache):
    if cache and cache.exists():
        saved = json.loads(cache.read_text(encoding="utf-8"))
        return saved["dll"], saved["ns"]
    dll, ns = {}, {}
    for root in roots:
        for mod in sorted(Path(root).iterdir()) if Path(root).is_dir() else []:
            name, _ = mod_name(mod / "About" / "About.xml")
            if not name:
                continue
            for dp, _, files in os.walk(mod):
                if os.path.basename(dp).lower() != "assemblies":
                    continue
                for f in files:
                    if not f.lower().endswith(".dll") or VANILLA_ASM.match(f):
                        continue
                    dll.setdefault(f[:-4].lower(), name)
                    for space in metadata_namespaces(os.path.join(dp, f)):
                        ns.setdefault(space, name)
    if cache:
        cache.write_text(json.dumps({"dll": dll, "ns": ns}), encoding="utf-8")
    return dll, ns


def entries(path):
    level, lines = None, []
    with open(path, encoding="utf-8", errors="replace") as log:
        for line in log:
            match = ENTRY.match(line)
            if match:
                if level is not None:
                    yield level, lines
                level, lines = match.group(1), [match.group(2)]
            elif level is not None:
                lines.append(TIME_PREFIX.sub("", line).rstrip("\r\n"))
    if level is not None:
        yield level, lines


class Attributor:
    def __init__(self, dll, ns):
        self.dll = dll
        self.ns = sorted(ns.items(), key=lambda kv: -len(kv[0]))

    def by_type(self, name):
        for space, mod in self.ns:
            if name.startswith(space + "."):
                return mod
        return None

    def frame(self, lines):
        for line in lines:
            if "at " not in line or line.strip().startswith(LOGGER):
                continue
            match = FRAME.match(line)
            if not match:
                continue
            method, asm = match.group(1), match.group(2)
            patched = PATCHED.search(line)
            if asm and not VANILLA_ASM.match(asm):
                return method, self.dll.get(asm.lower(), asm)
            if patched:
                return method, "Harmony patch on " + patched.group(1)
            if not VANILLA.match(method):
                return method, self.by_type(method) or method.split(".")[0]
        return None, None


def scan(path, attributor):
    sites = collections.Counter()
    info = {}
    levels = collections.Counter()
    for level, lines in entries(path):
        exception = any("Exception" in line for line in lines[:3])
        if level not in ("ERROR", "WARN") and not exception:
            continue
        head = COLOR.sub("", lines[0])
        tag = TAG.match(head)
        method, mod = attributor.frame(lines[1:])
        origin = next((FRAME.match(l).group(1) for l in lines[1:] if FRAME.match(l) and not l.strip().startswith(LOGGER)), "")
        mod = (tag.group(1) if tag else None) or mod or "vanilla or unattributed"
        key = (level, re.sub(r"0x[0-9A-Fa-f]+|\d+", "#", head)[:150], mod, method or origin)
        levels[level] += 1
        sites[key] += 1
        info.setdefault(key, head[:300])
    return levels, sites, info


def main():
    parser = argparse.ArgumentParser(description="Group a RimWorld log's errors and warnings by site and attribute each to a mod.")
    parser.add_argument("log", type=Path)
    parser.add_argument("--roots", nargs="*", type=Path, default=[WORKSHOP], help="folders holding mods, for DLL and namespace attribution")
    parser.add_argument("--cache", type=Path, help="JSON cache of the assembly maps")
    parser.add_argument("--json", type=Path, help="write the site table here")
    parser.add_argument("--top", type=int, default=40)
    parser.add_argument("--diff", type=Path, help="a --json output of an earlier run to compare against")
    args = parser.parse_args()
    dll, ns = assembly_maps(args.roots, args.cache)
    levels, sites, info = scan(args.log, Attributor(dll, ns))
    by_mod = collections.Counter()
    for (level, _, mod, _), n in sites.items():
        by_mod[(level, mod)] += n
    print(f"{args.log}: {levels['ERROR']} errors, {levels['WARN']} warnings, {sum(levels.values()) - levels['ERROR'] - levels['WARN']} other exception entries, {len(sites)} sites")
    print("by mod:")
    for (level, mod), n in by_mod.most_common(args.top):
        print(f"  {level:5} {n:6}  {mod}")
    print("by site:")
    for (level, head, mod, method), n in sites.most_common(args.top):
        print(f"  {level:5} {n:6}  {mod} | {method} | {head}")
    rows = [{"level": k[0], "head": k[1], "mod": k[2], "method": k[3], "count": n, "text": info[k]} for k, n in sites.most_common()]
    if args.json:
        args.json.write_text(json.dumps({"levels": levels, "sites": rows}, indent=1), encoding="utf-8")
    if args.diff:
        before = {(r["level"], r["head"], r["mod"], r["method"]): r["count"] for r in json.loads(args.diff.read_text(encoding="utf-8"))["sites"]}
        now = {(r["level"], r["head"], r["mod"], r["method"]): r["count"] for r in rows}
        gone = [k for k in before if k not in now]
        new = [k for k in now if k not in before]
        print(f"diff vs {args.diff}: {len(gone)} sites gone ({sum(before[k] for k in gone)} entries), {len(new)} new ({sum(now[k] for k in new)} entries)")
        for k in new:
            print(f"  NEW {k[0]:5} {now[k]:5}  {k[2]} | {k[3]} | {k[1]}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
