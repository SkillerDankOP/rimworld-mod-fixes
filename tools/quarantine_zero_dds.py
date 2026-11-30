import csv, os, shutil, sys

workshop, quarantine = sys.argv[1], sys.argv[2]
dry = '--dry-run' in sys.argv
sources = ('.png', '.jpg', '.jpeg', '.psd')

def all_zero(path):
    with open(path, 'rb') as f:
        while chunk := f.read(1 << 20):
            if chunk.count(0) != len(chunk):
                return False
    return True

rows = []
for dp, _, files in os.walk(workshop):
    for name in files:
        if not name.lower().endswith('.dds'):
            continue
        path = os.path.join(dp, name)
        if os.path.getsize(path) == 0 or not all_zero(path):
            continue
        stem = os.path.splitext(path)[0]
        source = next((stem + e for e in sources if os.path.exists(stem + e)), '')
        rel = os.path.relpath(path, workshop)
        rows.append((rel, os.path.getsize(path), os.path.basename(source)))

with_src = sum(1 for r in rows if r[2])
print(f'zero-filled dds: {len(rows)}, with source image: {with_src}, without: {len(rows) - with_src}')
for rel, _, src in rows:
    if not src:
        print('  no source:', rel)
if dry:
    sys.exit(0)

os.makedirs(quarantine, exist_ok=True)
manifest = os.path.join(quarantine, 'manifest.csv')
new = not os.path.exists(manifest)
with open(manifest, 'a', newline='', encoding='utf-8') as m:
    w = csv.writer(m)
    if new:
        w.writerow(['workshop_relative_path', 'bytes', 'source_image'])
    for rel, size, src in rows:
        dest = os.path.join(quarantine, rel)
        os.makedirs(os.path.dirname(dest), exist_ok=True)
        shutil.move(os.path.join(workshop, rel), dest)
        w.writerow([rel, size, src])
print('moved', len(rows), 'files to', quarantine)
