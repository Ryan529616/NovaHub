"""Make the folder NovaHub is installed from, and its installer.

    npm ci && npm run build        the pages (dist, guest-dist)
    python installer/pack.py       everything else, into out\\

Needs Windows with a Python from python.org (that Python is what gets shipped), the .NET Framework tools and
WebView2 SDK named in the build.ps1 files, LineReader\\LineReader.exe (LineReader\\build.ps1) and Inno Setup 6.
--packages DIR takes the Python packages from a folder instead of pip. --folder stops before the installer.
"""
import argparse
import compileall
import hashlib
import importlib.metadata
import json
import os
import py_compile
import shutil
import subprocess
import sys
import tempfile
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SERVICE = ROOT/"service"
OUT = ROOT/"out"
APP = OUT/"NovaHub"
HASHED = py_compile.PycInvalidationMode.UNCHECKED_HASH  # the installed files keep their own dates
SDK = Path.home()/".nuget/packages/microsoft.web.webview2/1.0.3719.77"
UNUSED = {"test", "tests", "idlelib", "tkinter", "turtledemo", "ensurepip", "venv", "pydoc_data", "site-packages", "__pycache__"}
WEBVIEW = ("Microsoft.Web.WebView2.Core.dll", "WebView2Loader.dll")
HELPERS = {"HubDesktop": ("AgentHub.exe", *WEBVIEW),
           "DotBackground": ("DotBackground.exe", "DuetBackground.exe", "MuseBackground.exe", *WEBVIEW),
           "NativeHistory": ("HistoryReader.exe", "offline.js", *WEBVIEW),
           "LineReader": ("LineReader.exe",),
           "DotBridge": ("turn.js", "dot.js", "companion.js", "LICENSE-TinCan.txt")}


def copy(source, target):
    target.parent.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(source, target)


def ps(script, *args):
    # A Python child of pwsh can inherit PowerShell 7's incompatible module path.
    env = {k: v for k, v in os.environ.items() if k.upper() != "PSMODULEPATH"}
    subprocess.run(["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", str(ROOT/script), *args], check=True, env=env)


def build(thumbprint=None):
    ps("HubDesktop/build.ps1", *(["-SignThumbprint", thumbprint] if thumbprint else []))
    ps("NativeHistory/build.ps1")
    for agent in ("Dot", "Duet", "Muse"):
        ps("DotBackground/build.ps1", "-Agent", agent)


def runtime(folder):
    """The interpreter this script runs on, without tests, Tk and pip. Its own path file keeps every other Python out."""
    base = Path(sys.base_prefix)
    name = "python%d%d" % sys.version_info[:2]
    if not (base/(name+".dll")).is_file():
        raise SystemExit("Run this with a Python installed from python.org")
    for f in ("python.exe", name+".dll", "python3.dll", "vcruntime140.dll", "vcruntime140_1.dll"):
        copy(base/f, folder/f)
    for f in (base/"DLLs").iterdir():
        skip = f.name.startswith(("_test", "_ctypes_test", "_tkinter", "tcl", "libtommath", "_remote_debugging"))
        if f.suffix in (".pyd", ".dll") and not skip:
            copy(f, folder/"DLLs"/f.name)
    with zipfile.ZipFile(folder/(name+".zip"), "w", zipfile.ZIP_DEFLATED) as z, tempfile.TemporaryDirectory() as temp:
        done = Path(temp)/"module.pyc"
        for f in sorted((base/"Lib").rglob("*.py")):
            inside = f.relative_to(base/"Lib")
            if UNUSED.isdisjoint(inside.parts) and inside.name != "turtle.py":
                py_compile.compile(str(f), str(done), dfile=inside.as_posix(), doraise=True, invalidation_mode=HASHED)
                z.write(done, inside.with_suffix(".pyc").as_posix())
    (folder/(name+"._pth")).write_text(name+".zip\nDLLs\npackages\n..\n", encoding="utf-8")


def packages(folder, ready):
    if ready:
        shutil.copytree(ready, folder, ignore=shutil.ignore_patterns("__pycache__", "bin"))
    else:
        subprocess.run([sys.executable, "-m", "pip", "install", "--only-binary", ":all:", "--no-compile",
                        "--target", str(folder), "-r", str(ROOT/"requirements.txt")], check=True)
        shutil.rmtree(folder/"bin", ignore_errors=True)
    want = dict(line.split("==") for line in (ROOT/"requirements.txt").read_text().split())
    have = dict(d.name.removesuffix(".dist-info").split("-") for d in folder.glob("*.dist-info"))
    if have != want:
        raise SystemExit(f"The packages do not match requirements.txt: {have}")
    # A library that happens to be on this computer hides one that is missing here.
    from pip._vendor.packaging.requirements import Requirement
    from pip._vendor.packaging.utils import canonicalize_name
    there = {canonicalize_name(n): v for n, v in have.items()}
    for part in importlib.metadata.distributions(path=[str(folder)]):
        for line in part.requires or ():
            need = Requirement(line)
            if need.marker and not need.marker.evaluate({"extra": ""}):
                continue
            version = there.get(canonicalize_name(need.name))
            if version is None or not need.specifier.contains(version):
                raise SystemExit(f"{part.name} needs {need}, which is not in requirements.txt")


def service():
    # Installed, these files are beside HubDesktop. The updater in every released version checks for server.py there.
    for f in [*SERVICE.glob("*.py"), *(SERVICE/"community").glob("*.py")]:
        copy(f, APP/f.relative_to(SERVICE))
    for pages in ("dist", "guest-dist"):
        if not (ROOT/pages/("index.html" if pages == "dist" else "guest.html")).is_file():
            raise SystemExit("Build the pages first: npm ci && npm run build")
        shutil.copytree(ROOT/pages, APP/pages)
    for site in ("discord", "telegram"):
        rel = Path("extensions") / site / "manifest.json"
        copy(ROOT / rel, APP / rel)
    for name in ("postcard", "pocket", "notebook", "node-echo", "lagoon", "parcel"):
        for file in ("manifest.json", "main.mjs" if name == "node-echo" else "main.py"):
            rel = Path("extensions")/name/file
            copy(ROOT/rel, APP/rel)
    for folder, names in HELPERS.items():
        for name in names:
            copy(ROOT/folder/name, APP/folder/name)


def licences():
    copy(ROOT/"LICENSE", APP/"LICENSE.txt")
    copy(ROOT/"THIRD_PARTY_NOTICES.md", APP/"licenses/THIRD_PARTY_NOTICES.md")
    copy(Path(sys.base_prefix)/"LICENSE.txt", APP/"licenses/Python.txt")
    copy(SDK/"LICENSE.txt", APP/"licenses/WebView2.txt")
    copy(ROOT/"LineReader/beeper-line.LICENSE", APP/"licenses/beeper-line.txt")
    copy(ROOT/"LineReader/dependencies.LICENSE", APP/"licenses/LineReader dependencies.txt")
    # The Python packages carry theirs in their own .dist-info folders.


def write_checksums(installer):
    # The desktop checks both GitHub asset digests and this exact filename.
    with installer.open("rb") as stream:
        digest = hashlib.file_digest(stream, "sha256").hexdigest()
    sums = installer.with_name("SHA256SUMS.txt")
    sums.write_text(f"{digest}  {installer.name}\n", encoding="ascii", newline="\n")
    return sums


def main():
    ask = argparse.ArgumentParser()
    ask.add_argument("--packages", type=Path)
    ask.add_argument("--folder", action="store_true")
    ask.add_argument("--built", action="store_true", help="the helper programs are already built")
    ask.add_argument("--sign-thumbprint", help="Windows CurrentUser\\My code-signing identity (40 hex digits)")
    opt = ask.parse_args()
    signer = opt.sign_thumbprint
    if signer is not None:
        if opt.built or len(signer) != 40 or any(c not in "0123456789ABCDEFabcdef" for c in signer):
            ask.error("Signing requires a fresh build and a 40-digit certificate thumbprint")
        ps("installer/sign.ps1", "-Thumbprint", signer)
    version = json.loads((ROOT/"package.json").read_text(encoding="utf-8"))["version"]
    if not opt.built:
        build(signer)
    if APP.exists():
        shutil.rmtree(APP)
    service()
    if signer:
        # The Go reader has its own exact byte pin. Leave its bytes and vendor files intact.
        for folder in ("HubDesktop", "NativeHistory", "DotBackground"):
            for name in HELPERS[folder]:
                if name.endswith(".exe"):
                    ps("installer/sign.ps1", "-Thumbprint", signer, "-File", str(APP/folder/name))
    runtime(APP/"runtime")
    packages(APP/"runtime"/"packages", opt.packages)
    licences()
    for folder in (APP, APP/"community", APP/"runtime"/"packages"):
        deep = 0 if folder != APP/"runtime"/"packages" else 9
        if not compileall.compile_dir(folder, maxlevels=deep, quiet=1, stripdir=str(folder), invalidation_mode=HASHED):
            raise SystemExit("Some files do not compile")
    print("folder", sum(f.stat().st_size for f in APP.rglob("*") if f.is_file())//2**20, "MB", APP)
    if opt.folder:
        return
    places = [os.getenv("ISCC"), *(Path(os.getenv(v, "C:/none"))/sub/"Inno Setup 6/ISCC.exe" for v, sub in
              (("ProgramFiles(x86)", ""), ("ProgramFiles", ""), ("LOCALAPPDATA", "Programs")))]
    iscc = next((p for p in places if p and Path(p).is_file()), None)
    if not iscc:
        raise SystemExit("Inno Setup 6 is missing: https://jrsoftware.org/isinfo.php")
    subprocess.run([str(iscc), "/Qp", f"/DVersion={version}", f"/DSource={APP}", f"/DOut={OUT}",
                    str(ROOT/"installer/setup.iss")], check=True)
    made = OUT/f"NovaHub-{version}-setup.exe"
    if signer:
        ps("installer/sign.ps1", "-Thumbprint", signer, "-File", str(made))
    print("checksums", write_checksums(made))
    print("installer", made.stat().st_size//2**20, "MB", made)


if __name__ == "__main__":
    main()
