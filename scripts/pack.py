"""パッケージをVPM用のzipにする。使い方: python scripts/pack.py 出力先フォルダー"""
import json
import sys
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SOURCE = json.loads((ROOT / "source.json").read_text(encoding="utf-8"))
FOLDER = ROOT / "Packages" / SOURCE["package"]


def main():
    out = Path(sys.argv[1])
    out.mkdir(parents=True, exist_ok=True)
    manifest = json.loads((FOLDER / "package.json").read_text(encoding="utf-8"))
    files = sorted(p for p in FOLDER.rglob("*") if p.is_file())
    # Unityは、metaのないファイルをPackagesの中で無視する
    missing = [str(p.relative_to(FOLDER)) for p in files if p.suffix != ".meta" and not Path(f"{p}.meta").exists()]
    if missing:
        sys.exit("metaのないファイルがあります: " + ", ".join(missing))
    target = out / f'{manifest["name"]}-{manifest["version"]}.zip'
    with zipfile.ZipFile(target, "w", zipfile.ZIP_DEFLATED) as z:
        for p in files:
            z.write(p, p.relative_to(FOLDER).as_posix())
    print(target)


if __name__ == "__main__":
    main()
