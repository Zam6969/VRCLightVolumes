"""Pack a clean RED_SIM v.3.0.1 checkout plus the source overlay."""
from pathlib import Path
import sys
import zipfile
import json

root = Path(__file__).resolve().parent
base = Path(sys.argv[1]) / "Packages" / "red.sim.lightvolumes"
if json.loads((base / "package.json").read_text())["version"] != "3.0.1":
    raise SystemExit("Expected red.sim.lightvolumes 3.0.1")
files = {}
for folder in [base, root / "Source"]:
    for path in folder.rglob("*"):
        rel = path.relative_to(folder).as_posix()
        if path.is_file() and not rel.startswith("Examples~") and not path.name.startswith("."):
            files[rel] = path
with zipfile.ZipFile(root / "ScreenMeshLight.zip", "w") as archive:
    for name, path in sorted(files.items()):
        data = path.read_bytes()
        if data.startswith(b"version https://git-lfs"):
            raise SystemExit(f"Missing LFS content for {name}. Fetch LFS assets first.")
        entry = zipfile.ZipInfo("red.sim.lightvolumes/" + name)
        entry.external_attr = 0o100644 << 16
        archive.writestr(entry, data, compress_type=zipfile.ZIP_DEFLATED, compresslevel=9)
print("Packaged", len(files), "files")
