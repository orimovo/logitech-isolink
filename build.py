"""Build and verify a portable Logi plugin. Never install or update a profile."""
import argparse
from pathlib import Path
import shutil
import subprocess
import tempfile
from xml.etree import ElementTree
import zipfile

from recommended.profile import build_profiles

ROOT = Path(__file__).resolve().parent
DLL = 'MXIsolinkPlugin.dll'
PROJECT = ROOT / 'src' / 'MXIsolinkPlugin.csproj'


def run(*command):
    subprocess.run(command, cwd=ROOT, check=True)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--tool', help='path to logiplugintool')
    parser.add_argument('--no-restore', action='store_true', help='use existing .NET restore')
    args = parser.parse_args()
    tool = (Path(args.tool).resolve() if args.tool else
            next((p for p in [ROOT/'.tools/logiplugintool', ROOT/'.tools/logiplugintool.exe'] if p.is_file()),
                 'logiplugintool'))
    version = ElementTree.parse(PROJECT).findtext('PropertyGroup/Version')
    if not version or f'version: {version}' not in (ROOT/'metadata/LoupedeckPackage.yaml').read_text().splitlines():
        raise ValueError('Project and plugin versions must match')
    run('dotnet', 'build', PROJECT, '-c', 'Release',
        *(['--no-restore'] if args.no_restore else []))
    out = ROOT / 'dist'
    out.mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory(dir=out) as tmp:
        stage = Path(tmp) / 'MXIsolink'
        stage.mkdir()
        shutil.copytree(ROOT/'metadata', stage/'metadata')
        shutil.copy2(ROOT/'src/bin/Release/net10.0'/DLL, stage)
        # Keep embedded copies for live rendering and expose the same art to Logitech.
        icons = sorted((ROOT/'src/keys').glob('*.png'))
        if not icons:
            raise ValueError('Missing keypad artwork')
        (stage/'actionicons').mkdir()
        for icon in icons:
            shutil.copy2(icon, stage/'actionicons')
        licence = ROOT/'EULA.txt'
        shutil.copy2(licence, stage)
        profiles = build_profiles(stage/'Recommended')
        shutil.copy2(ROOT/'recommended/SETUP.md', stage/'Recommended')
        preview = stage/'Recommended/Isolink-Recommended.png'
        shutil.copy2(ROOT/'recommended'/preview.name, preview)
        package = Path(tmp) / f"IsolinkConnect_{version.replace('.', '_')}.lplug4"
        run(tool, 'pack', stage, package)
        run(tool, 'verify', package)
        with zipfile.ZipFile(package) as z:
            if z.testzip() or DLL not in z.namelist():
                raise ValueError('Invalid package')
            if z.read(licence.name) != licence.read_bytes():
                raise ValueError('Incorrect end-user licence')
            for icon in icons:
                if z.read('actionicons/' + icon.name) != icon.read_bytes():
                    raise ValueError('Incorrect action icon: ' + icon.name)
            for path in profiles:
                if z.read('Recommended/' + path.name) != path.read_bytes():
                    raise ValueError('Missing or corrupt profile: ' + path.name)
        bundle = Path(tmp) / f'IsolinkConnect-{version}.zip'
        with zipfile.ZipFile(bundle, 'w', compression=zipfile.ZIP_DEFLATED) as z:
            for path in [package, licence, *profiles, ROOT/'README.md']:
                z.write(path, path.name)
            for path in [preview, stage/'Recommended/SETUP.md']:
                z.write(path, 'recommended/' + path.name)
        for path in [*profiles, preview, package, bundle]:
            path.replace(out/path.name)


if __name__ == '__main__':
    main()
