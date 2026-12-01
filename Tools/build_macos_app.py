#!/usr/bin/env python3
"""Build the standalone macOS desktop app (.app) in an isolated project copy."""
import argparse
from datetime import datetime, timezone
from pathlib import Path
import re
import subprocess
import tempfile

root = Path(__file__).resolve().parents[1]
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--editor', type=Path, help='Unity executable; defaults to the project version in Unity Hub')
parser.add_argument('--project-copy', type=Path, default=Path('/tmp/boreal-test-copy'),
                    help='Isolated project copy to build from without locking the open Editor')
parser.add_argument('--output', type=Path,
                    default=root / 'Builds' / 'Real-Time Procedural Ecosystem Simulator.app',
                    help='Destination .app bundle path')
parser.add_argument('--license-channel', help='Existing local Unity licensing channel, if needed')
args = parser.parse_args()

version = re.search(r'm_EditorVersion: (\S+)', (root / 'ProjectSettings/ProjectVersion.txt').read_text())[1]
editor = args.editor or Path('/Applications/Unity/Hub/Editor') / version / 'Unity.app/Contents/MacOS/Unity'
if not editor.is_file():
    parser.error(f'Unity executable not found: {editor}; use --editor')

project = (args.project_copy or Path(tempfile.mkdtemp(prefix='boreal-build-'))).resolve()
if project == root or root in project.parents or project in root.parents:
    parser.error('The project copy must be separate from the source project')
marker = project / '.boreal-test-copy'
if project.exists() and any(project.iterdir()) and not marker.is_file():
    parser.error('Refusing to overwrite an existing directory without a .boreal-test-copy marker')
project.mkdir(parents=True, exist_ok=True)
marker.touch()

for folder in ('Assets', 'Packages', 'ProjectSettings'):
    subprocess.run(['rsync', '-a', '--delete', str(root / folder) + '/', str(project / folder) + '/'], check=True)

channel = args.license_channel
editor_log = Path.home() / 'Library/Logs/Unity/Editor.log'
if not channel and editor_log.is_file():
    matches = re.findall(r'Successfully connected to: "(LicenseClient-[^"\r\n]+)"',
                         editor_log.read_text(errors='replace'))
    channel = next((m for m in reversed(matches) if not m.endswith('-notifications')), None)

output_app = args.output.resolve()
output_app.parent.mkdir(parents=True, exist_ok=True)
log_dir = root / 'Logs' / 'DesktopBuild' / datetime.now(timezone.utc).strftime('%Y%m%dT%H%M%S%fZ')
log_dir.mkdir(parents=True, exist_ok=True)
log_file = log_dir / 'build.log'

command = [
    str(editor), '-batchmode', '-projectPath', str(project),
    '-executeMethod', 'Boreal.Animals.Editor.DesktopBuild.BuildMacOS',
    '-buildOutput', str(output_app),
    '-logFile', str(log_file),
]
if channel:
    command += ['-licensingIpc', channel]

git_pointer = project / '.git'
wrote_git_pointer = False
print(f'Build copy: {project}\nOutput app: {output_app}\nBuild log:  {log_file}', flush=True)
try:
    if (root / '.git').is_dir() and not git_pointer.exists():
        git_pointer.write_text(f'gitdir: {(root / ".git").resolve()}\n')
        wrote_git_pointer = True
    run = subprocess.run(command)
finally:
    if wrote_git_pointer and git_pointer.is_file():
        git_pointer.unlink()

macos_bin_dir = output_app / 'Contents' / 'MacOS'
binaries = list(macos_bin_dir.iterdir()) if macos_bin_dir.is_dir() else []
if run.returncode == 0 and binaries:
    print(f'Built standalone macOS app successfully: {output_app}')
    print(f'Executable: {binaries[0]}')
    raise SystemExit(0)

print('Desktop build failed; inspect build.log for details.')
raise SystemExit(run.returncode or 1)
