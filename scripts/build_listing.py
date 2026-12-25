"""配布ページ（index.html）とVPMの一覧（index.json）を作る。

使い方: python scripts/build_listing.py zipのフォルダー 出力先フォルダー
zipのフォルダーには、公開済みのすべての版のzipを入れておく。
"""
import hashlib
import html
import json
import re
import shutil
import sys
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SOURCE = json.loads((ROOT / "source.json").read_text(encoding="utf-8"))


def order(version):
    """新しい順に並べるためのキー。ベータ版などは、同じ番号の正式版より古いとみなす。"""
    main, _, pre = version.partition("-")
    parts = [(0, int(p), "") if p.isdigit() else (1, 0, p) for p in re.split(r"[.]", pre)] if pre else []
    return [int(n) for n in main.split("+")[0].split(".")], not pre, parts


def main():
    zips, out = Path(sys.argv[1]), Path(sys.argv[2])
    versions = {}
    for path in zips.glob("*.zip"):
        with zipfile.ZipFile(path) as z:
            manifest = json.loads(z.read("package.json").decode("utf-8-sig"))
        if manifest["name"] != SOURCE["package"]:
            continue
        version = manifest["version"]
        manifest["url"] = f'https://github.com/{SOURCE["repository"]}/releases/download/{version}/{path.name}'
        manifest["zipSHA256"] = hashlib.sha256(path.read_bytes()).hexdigest()
        versions[version] = manifest
    if not versions:
        sys.exit("公開済みの版が見つかりません")
    ordered = sorted(versions, key=order, reverse=True)

    shutil.copytree(ROOT / "Website", out, dirs_exist_ok=True)
    listing = {k: SOURCE[k] for k in ("name", "id", "url", "author")}
    listing["packages"] = {SOURCE["package"]: {"versions": {v: versions[v] for v in ordered}}}
    (out / "index.json").write_text(json.dumps(listing, ensure_ascii=False, indent=2), encoding="utf-8")

    latest = versions[next((v for v in ordered if "-" not in v), ordered[0])]
    values = {
        "LISTING_URL": SOURCE["url"],
        "REPOSITORY_URL": f'https://github.com/{SOURCE["repository"]}',
        "VERSION": latest["version"],
        "ZIP_URL": latest["url"],
        "DOCS_URL": latest["documentationUrl"],
        "CHANGELOG_URL": latest["changelogUrl"],
        "SDK": latest["vpmDependencies"]["com.vrchat.worlds"].lstrip("^>="),
    }
    page = (out / "index.html").read_text(encoding="utf-8")
    page = re.sub(r"\{\{(\w+)\}\}", lambda m: html.escape(values[m.group(1)]), page)
    (out / "index.html").write_text(page, encoding="utf-8")
    print("versions:", ", ".join(ordered))


if __name__ == "__main__":
    main()
