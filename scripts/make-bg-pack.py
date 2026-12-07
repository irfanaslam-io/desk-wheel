#!/usr/bin/env python3
"""
Builds the background remover pack: IS-Net (general use), the model behind "Remove BG" on Windows.

    pip install onnxruntime==1.29.0 onnx==1.23.2
    python3 scripts/make-bg-pack.py --out packs

  1. downloads rembg's ONNX export of IS-Net (Apache-2.0), checked against its SHA-256;
  2. shrinks it to 8-bit weights (178 MB -> 46 MB; the cut-outs differ by about 0.2/255 in transparency);
  3. zips it with its licence, byte-for-byte the same every time, so the app can pin the zip's SHA-256.

Every step is checked against a pinned SHA-256 and stops on any difference. Published by
.github/workflows/bg-packs.yml to the release packs-background-remover-<PACK_VERSION>, once.
"""
import argparse
import hashlib
import json
import os
import sys
import tempfile
import urllib.request
import zipfile

PACK_VERSION = "1"
MODEL_URL = "https://github.com/danielgatis/rembg/releases/download/v0.0.0/isnet-general-use.onnx"
MODEL_SHA256 = "60920e99c45464f2ba57bee2ad08c919a52bbf852739e96947fbb4358c0d964a"
QUANTIZED_SHA256 = "f1b1c6f7656e532627697afc989d953be1e7ef8f55a718f3611e8c9fd50cdef7"
ORT_VERSION, ONNX_VERSION = "1.29.0", "1.23.2"
MODEL_FILE = "isnet-general-use-q8.onnx"
# Platforms the app runs it on (Windows; Macs use Apple's own subject lifting). Same zip for each.
PLATFORMS = ["win-x64", "win-arm64"]

README = f"""Desk Wheel background remover pack {PACK_VERSION}
=====================================

You don't need to do anything with this file: Desk Wheel downloads it the first time you choose
"Remove BG" on Windows, checks its SHA-256, and uses it offline from then on.

{MODEL_FILE}
  IS-Net (DIS, "Highly Accurate Dichotomous Image Segmentation"), general-use weights, by Xuebin Qin et al.
  https://github.com/xuebinqin/DIS  -  licensed under the Apache License 2.0 (LICENSE.txt in this zip).
  ONNX export by the rembg project: {MODEL_URL}
  (SHA-256 {MODEL_SHA256}).
  Modified by Desk Wheel: weights quantized to 8 bits with ONNX Runtime {ORT_VERSION}
  (onnxruntime.quantization.quantize_dynamic, weight_type=QUInt8), to make the download smaller.
"""

APACHE_URL = "https://www.apache.org/licenses/LICENSE-2.0.txt"
APACHE_SHA256 = "cfc7749b96f63bd31c3c42b5c471bf756814053e847c10f3eb003417bc523d30"


def sha256(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def fetch(url, path, expected):
    if not (os.path.exists(path) and sha256(path) == expected):
        print(f"Downloading {url}")
        urllib.request.urlretrieve(url, path)
    got = sha256(path)
    if got != expected:
        sys.exit(f"{url}: SHA-256 {got}, expected {expected}")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default="packs")
    ap.add_argument("--cache", default=os.path.join(tempfile.gettempdir(), "deskwheel-bg-pack"))
    args = ap.parse_args()
    os.makedirs(args.out, exist_ok=True)
    os.makedirs(args.cache, exist_ok=True)

    import onnx
    import onnxruntime
    if (onnxruntime.__version__, onnx.__version__) != (ORT_VERSION, ONNX_VERSION):
        sys.exit(f"Needs onnxruntime=={ORT_VERSION} onnx=={ONNX_VERSION} (the quantized file must come out identical); "
                 f"found {onnxruntime.__version__} / {onnx.__version__}")
    from onnxruntime.quantization import QuantType, quantize_dynamic

    original = os.path.join(args.cache, "isnet-general-use.onnx")
    fetch(MODEL_URL, original, MODEL_SHA256)
    licence = os.path.join(args.cache, "LICENSE-2.0.txt")
    fetch(APACHE_URL, licence, APACHE_SHA256)

    quantized = os.path.join(args.cache, MODEL_FILE)
    if not (os.path.exists(quantized) and sha256(quantized) == QUANTIZED_SHA256):
        print("Quantizing to 8-bit weights...")
        quantize_dynamic(original, quantized, weight_type=QuantType.QUInt8)
    got = sha256(quantized)
    if got != QUANTIZED_SHA256:
        sys.exit(f"Quantized model SHA-256 {got}, expected {QUANTIZED_SHA256}")

    # Stored (not deflated: the weights barely compress), fixed dates and order: the same bytes every time.
    name = f"DeskWheel-background-remover-{PACK_VERSION}.zip"
    zpath = os.path.join(args.out, name)
    with zipfile.ZipFile(zpath, "w", zipfile.ZIP_STORED) as z:
        for arcname, source in [("LICENSE.txt", licence), ("README.txt", None), (MODEL_FILE, quantized)]:
            info = zipfile.ZipInfo(arcname, date_time=(2026, 1, 1, 0, 0, 0))
            info.external_attr = 0o644 << 16
            info.create_system = 3
            data = README.encode() if source is None else open(source, "rb").read()
            z.writestr(info, data, compress_type=zipfile.ZIP_STORED)
    size, digest = os.path.getsize(zpath), sha256(zpath)
    manifest = {
        "version": PACK_VERSION,
        "model": MODEL_FILE,
        "files": {p: {"name": name, "size": size, "sha256": digest} for p in PLATFORMS},
    }
    with open(os.path.join(args.out, "packs.json"), "w") as f:
        json.dump(manifest, f, indent=2)
    print(f"{name}: {size} bytes, SHA-256 {digest}")


if __name__ == "__main__":
    main()
