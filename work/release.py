"""Build and verify exactly the files distributed in a Windows release."""
import argparse
import hashlib
import json
import re
import subprocess
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
OUTPUT = ROOT / "dist"
EXE = ROOT / "outputs/xiaoba/desktop/XiaobaDesktop.exe"
NATIVE = ROOT / "work/xiaoba/native"


def sha(data):
    return hashlib.sha256(data).hexdigest()


def package(tag):
    source = (ROOT / "desktop/Program.cs").read_text(encoding="utf-8-sig")
    version = re.search(r'AssemblyVersion\("(\d+\.\d+\.\d+)\.0"\)', source)[1]
    if tag and tag != "v" + version:
        raise SystemExit(f"Tag {tag} != assembly v{version}")
    if f'AssemblyFileVersion("{version}.0")' not in source:
        raise SystemExit("FileVersion mismatch")
    notes = (ROOT / "CHANGELOG.md").read_text(encoding="utf-8")
    if not notes.startswith("## v" + version + "\n"):
        raise SystemExit("Add release notes for the assembly version first")
    subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass",
                    "-File", str(ROOT / "desktop/build.ps1")], check=True, cwd=ROOT)
    reported = subprocess.check_output([str(EXE), "--version"], timeout=8, encoding="utf-8").strip()
    if reported != version:
        raise SystemExit("Built binary does not report the expected version")
    sprite = (NATIVE / "spritesheet.webp").read_bytes()
    installer = ROOT / "work/安装小巴.ps1"
    if sha(sprite).upper() not in installer.read_text(encoding="utf-8-sig"):
        raise SystemExit("Installer checksum does not match native artwork")
    # Never scan the project or the sender's profile for content to include.
    payload = {
        "Windows/XiaobaDesktop.exe": EXE.read_bytes(),
        "Windows/README.md": (ROOT / "desktop/README.md").read_bytes(),
        "Codex/xiaoba/native/spritesheet.webp": sprite,
        "Codex/xiaoba/native/pet.json": (NATIVE / "pet.json").read_bytes(),
        "Codex/安装小巴.ps1": installer.read_bytes(),
        "Codex/Update-XiaobaConfig.ps1": (ROOT / "work/Update-XiaobaConfig.ps1").read_bytes(),
        "README.txt": (ROOT / "work/quickstart.txt").read_text(encoding="utf-8").encode("utf-8-sig"),
        "CHANGELOG.md": notes.encode("utf-8")
    }
    manifest = {"version": version, "sha256": {name: sha(data) for name, data in payload.items()}}
    payload["manifest.json"] = json.dumps(manifest, indent=2).encode()
    OUTPUT.mkdir(exist_ok=True)
    name = f"Xiaoba-v{version}-Windows-Codex.zip"
    destination = OUTPUT / name
    tmp = destination.with_suffix(".zip.tmp")
    with zipfile.ZipFile(tmp, "w", zipfile.ZIP_DEFLATED) as archive:
        for key, data in payload.items():
            archive.writestr(key, data)
    with zipfile.ZipFile(tmp) as archive:
        if archive.testzip() or archive.namelist() != list(payload):
            raise SystemExit("Unexpected archive contents or CRC")
        if any(archive.read(key) != data for key, data in payload.items()):
            raise SystemExit("Packaged data differs from build")
    tmp.replace(destination)
    (OUTPUT / (name + ".sha256")).write_text(sha(destination.read_bytes())+"  "+name+"\n",
                                             encoding="ascii", newline="\n")
    (OUTPUT / "release-notes.md").write_text(notes.split("\n## ", 1)[0], encoding="utf-8")
    print(destination)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--tag", help="Require the exact tag vX.Y.Z")
    package(parser.parse_args().tag)
