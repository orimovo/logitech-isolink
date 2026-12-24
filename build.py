"""Build and verify a portable Logi plugin. Never install or update a profile."""
import argparse
from pathlib import Path
import shutil
import subprocess
import tempfile
import zipfile

ROOT = Path(__file__).resolve().parent
DLL = 'MXIsolinkPlugin.dll'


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
    run('dotnet', 'build', 'src/MXIsolinkPlugin.csproj', '-c', 'Release',
        *(['--no-restore'] if args.no_restore else []))
    out = ROOT / 'dist'
    out.mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory(dir=out) as tmp:
        stage = Path(tmp) / 'MXIsolink'
        stage.mkdir()
        shutil.copytree(ROOT/'metadata', stage/'metadata')
        shutil.copy2(ROOT/'src/bin/Release/net10.0'/DLL, stage)
        package = Path(tmp) / 'MXIsolink.lplug4'
        run(tool, 'pack', stage, package)
        run(tool, 'verify', package)
        with zipfile.ZipFile(package) as z:
            if z.testzip() or DLL not in z.namelist():
                raise ValueError('Invalid package')
        package.replace(out/package.name)


if __name__ == '__main__':
    main()
