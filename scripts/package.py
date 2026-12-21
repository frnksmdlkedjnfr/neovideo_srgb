"""Package already-tested net48/x64 output; never include local monitor settings."""
import hashlib
import json
from pathlib import Path
import subprocess
import zipfile

root = Path(__file__).resolve().parents[1]
dist = root / 'dist'
dist.mkdir(exist_ok=True)
output = root / 'msovideo_srgb/bin/Release/net48'
# The executable keeps its yesvideo_srgb name so existing installs and settings carry over.
exe = output / 'yesvideo_srgb.exe'
if not exe.is_file():
    raise SystemExit('Build Release first.')
commit = subprocess.check_output(['git', 'rev-parse', 'HEAD'], cwd=root, text=True).strip()
archive = dist / 'neovideo_srgb-1.0.7-win64.zip'
with zipfile.ZipFile(archive, 'w', zipfile.ZIP_DEFLATED) as z:
    for p in sorted(output.glob('*')):
        if p.suffix in ('.exe', '.dll') or p.name == 'yesvideo_srgb.exe.config':
            z.write(p, p.name)
    for name in ['LICENSE', 'README.md', 'docs/RELEASE_NOTES.md', 'docs/KNOWN_ISSUES.md', 'docs/VALIDATION.md']:
        z.write(root / name, name)
    report = root / 'tests/TestResults/unit-tests.trx'
    if report.is_file():
        z.write(report, 'validation/unit-tests.trx')
    z.writestr('build-info.json', json.dumps({'name': 'neovideo_srgb', 'version': '1.0.7',
        'commit': commit, 'upstream': 'guzenco/msovideo_srgb',
        'upstreamCommit': '9e0c9650bba1f7a5f5265c54afaa0b5115058652',
        'platform': 'Windows x64', 'runtime': '.NET Framework 4.8'}, indent=2))
source = dist / 'neovideo_srgb-1.0.7-source.zip'
subprocess.run(['git', 'archive', '--format=zip', '--output=' + str(source), 'HEAD'], cwd=root, check=True)
bundle = dist / 'neovideo_srgb-1.0.7.bundle'
subprocess.run(['git', 'bundle', 'create', str(bundle), '--all'], cwd=root, check=True)
checksums = ''.join(hashlib.sha256(p.read_bytes()).hexdigest() + '  ' + p.name + '\n'
                    for p in [archive, source, bundle])
(dist / 'SHA256SUMS.txt').write_text(checksums, encoding='utf-8')
print(archive)
print(checksums)
