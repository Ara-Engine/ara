"""The large fonts that the engine offers: Chinese, Japanese and Korean, 46 MB of Noto Sans under the SIL Open Font License.
They are fetched once into out/fonts, pinned by hash. A game ships with one only when it has texts in that language, see core/Ara/Font.cs."""
from pathlib import Path
import shutil
import subprocess as sp

here = Path(__file__).resolve().parent
sources = here.parent/"out/fonts"
FROM = "https://raw.githubusercontent.com/notofonts/noto-cjk/f8d157532fbfaeda587e826d4cd5b21a49186f7c/Sans/SubsetOTF"
FONTS = {
    "NotoSansJP-Bold.otf": "1b0edfb500b73a4fa8a4fcaae1bbbd403994e08e73e3e0da37e70d3853f42c5f",
    "NotoSansJP-Regular.otf": "dff723ba59d57d136764a04b9b2d03205544f7cd785a711442d6d2d085ac5073",
    "NotoSansKR-Bold.otf": "5a6ceb287ed2fc6cfc6213144ebea68cbd94b20fc9eb873d8486493bf02d9bda",
    "NotoSansKR-Regular.otf": "69975a0ac8472717870aefeab0a4d52739308d90856b9955313b2ad5e0148d68",
    "NotoSansSC-Bold.otf": "c6cb5a93abaa9edc8ee7463b7ebb7f42d618d40e6ed2f7a5371c97b0b64767c0",
    "NotoSansSC-Regular.otf": "faa6c9df652116dde789d351359f3d7e5d2285a2b2a1f04a2d7244df706d5ea9",
    "NotoSansTC-Bold.otf": "55420b259eb119bf5f2a0aadba10cf9d736c12d64ab93e78546d69ef5f43558b",
    "NotoSansTC-Regular.otf": "5bab0cb3c1cf89dde07c4a95a4054b195afbcfe784d69d75c340780712237537",
}


def run(engine):
    from scans import digest, fetch
    target = engine/"scripts"
    target.mkdir(parents=True, exist_ok=True)
    for p in (here/"fonts/scripts").glob("*"):
        if not (target/p.name).exists() or (target/p.name).stat().st_size != p.stat().st_size:
            shutil.copy2(p, target/p.name)
    lacking = []
    for name, pin in FONTS.items():
        if (target/name).exists():
            continue
        source = sources/name
        try:
            if not source.exists():
                fetch(f"{FROM}/{name[8:10]}/{name}", source)
        except sp.CalledProcessError:
            lacking.append(name)
            continue
        if digest(source) != pin:
            source.unlink()
            lacking.append(name)
            continue
        shutil.copy2(source, target/name)
    if lacking:
        print("  no letters for " + ", ".join(sorted({n[8:10] for n in lacking})) + " yet, they come from the network at the next build")
