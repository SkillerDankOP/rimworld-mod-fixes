import os, re, subprocess, sys, collections

workshop, modsconfig, game, harmony = sys.argv[1:5]
text = open(modsconfig, encoding='utf-8').read()
active = {x.strip().lower() for x in re.findall(r'<li>([^<]+)</li>', re.search(r'<activeMods>(.*?)</activeMods>', text, re.S).group(1))}

def newest_assemblies(mod_dir):
    versions = sorted((d for d in os.listdir(mod_dir) if re.fullmatch(r'v?1\.\d', d)), key=lambda d: d.lstrip('v'))
    picks = [d for d in versions if d.lstrip('v') <= '1.7'][-1:] + ['']
    for v in picks:
        for dp, _, files in os.walk(os.path.join(mod_dir, v)):
            if os.path.basename(dp).lower() == 'assemblies':
                yield from (os.path.join(dp, f) for f in files if f.lower().endswith('.dll'))
        if v:
            break

candidates = []
for mod in os.listdir(workshop):
    about = os.path.join(workshop, mod, 'About', 'About.xml')
    try:
        xml = open(about, encoding='utf-8', errors='replace').read()
    except OSError:
        continue
    pid = re.search(r'<packageId>\s*([^<]+?)\s*</packageId>', xml, re.I)
    if not pid or pid.group(1).lower() not in active:
        continue
    name = re.search(r'<name>([^<]*)', xml).group(1)
    for dll in set(newest_assemblies(os.path.join(workshop, mod))):
        if re.match(r'(0Harmony|MonoMod|Mono\.Cecil|System\.|Microsoft\.)', os.path.basename(dll), re.I):
            continue
        data = open(dll, 'rb').read()
        if (b'StackFrame' in data or b'GetFrame' in data) and (b'get_ReflectedType' in data or b'get_DeclaringType' in data):
            candidates.append((name, dll))

print('candidate assemblies:', len(candidates))
hits = collections.defaultdict(list)
for name, dll in candidates:
    il = subprocess.run(['ilspycmd', '-il', '-r', game, '-r', harmony, dll], capture_output=True, text=True, encoding='utf-8', errors='replace').stdout
    for method in re.split(r'\n\s*\.method ', il):
        if re.search(r'System\.Diagnostics\.StackFrame::\.ctor|StackTrace::GetFrame', method) and re.search(r'get_(ReflectedType|DeclaringType)\(\)', method):
            signature = method.split('{', 1)[0]
            names = re.findall(r"('[^']+'|[\w.<>`]+)\s*\(", signature)
            owner = re.findall(r'// Method begins|\.class [^\n]*', method[:0])
            header = names[0] if names else signature.strip()[:80]
            body = method
            guarded = bool(re.search(r'op_Equality|op_Inequality', body))
            hits[(name, os.path.basename(dll))].append((header[:150], guarded))

for (name, dll), methods in sorted(hits.items()):
    print(f'== {name} ({dll})')
    for header, guarded in methods:
        print(f'   {"maybe-guarded" if guarded else "UNGUARDED   "} {header}')
