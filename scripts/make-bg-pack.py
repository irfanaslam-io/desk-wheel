#!/usr/bin/env python3
"""
Builds the background remover pack: IS-Net (general use), the model behind "Remove BG" on Windows.

    pip install onnx==1.23.2 numpy
    python3 scripts/make-bg-pack.py --out packs

  1. downloads rembg's ONNX export of IS-Net (Apache-2.0), checked against its SHA-256;
  2. stores its weights at half precision, each followed by a Cast back to full precision (178 MB -> 91 MB). ONNX
     Runtime folds those casts away when it loads the model, so it still computes in full precision: the same
     speed, and cut-outs within 0.003/255 of the original. (8-bit quantization made it 46 MB but left speckles
     on plain backgrounds, so it isn't used.)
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

PACK_VERSION = "2"
MODEL_URL = "https://github.com/danielgatis/rembg/releases/download/v0.0.0/isnet-general-use.onnx"
MODEL_SHA256 = "60920e99c45464f2ba57bee2ad08c919a52bbf852739e96947fbb4358c0d964a"
HALF_SHA256 = "035c5e75aad431be3747fdac953b764135fbcec8089adaff8d65be1c417fa56d"
ONNX_VERSION = "1.23.2"
MODEL_FILE = "isnet-general-use.onnx"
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
  Modified by Desk Wheel: its weights are stored at half precision (float16), each followed by a Cast back to
  float32, to make the download smaller (scripts/make-bg-pack.py in Desk Wheel's source).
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


def half_weights(source, target):
    """Every float weight (16 values or more) stored as float16, with a Cast to float32 under its old name."""
    import numpy as np
    import onnx
    from onnx import TensorProto, helper, numpy_helper
    model = onnx.load(source)
    graph = model.graph
    initializers, casts = [], []
    for init in graph.initializer:
        if init.data_type == TensorProto.FLOAT and int(np.prod(init.dims)) >= 16:
            half = numpy_helper.from_array(numpy_helper.to_array(init).astype(np.float16), init.name + "_fp16")
            initializers.append(half)
            casts.append(helper.make_node("Cast", [half.name], [init.name], to=TensorProto.FLOAT, name=init.name + "_to_fp32"))
        else:
            initializers.append(init)
    del graph.initializer[:]
    graph.initializer.extend(initializers)
    nodes = list(graph.node)
    del graph.node[:]
    graph.node.extend(casts + nodes)
    onnx.checker.check_model(model)
    onnx.save(model, target)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default="packs")
    ap.add_argument("--cache", default=os.path.join(tempfile.gettempdir(), "deskwheel-bg-pack"))
    args = ap.parse_args()
    os.makedirs(args.out, exist_ok=True)
    os.makedirs(args.cache, exist_ok=True)

    import onnx
    if onnx.__version__ != ONNX_VERSION:
        sys.exit(f"Needs onnx=={ONNX_VERSION} (the model file must come out identical); found {onnx.__version__}")

    original = os.path.join(args.cache, "isnet-general-use.original.onnx")
    fetch(MODEL_URL, original, MODEL_SHA256)
    licence = os.path.join(args.cache, "LICENSE-2.0.txt")
    fetch(APACHE_URL, licence, APACHE_SHA256)

    half = os.path.join(args.cache, MODEL_FILE)
    if not (os.path.exists(half) and sha256(half) == HALF_SHA256):
        print("Storing the weights at half precision...")
        half_weights(original, half)
    got = sha256(half)
    if got != HALF_SHA256:
        sys.exit(f"Model SHA-256 {got}, expected {HALF_SHA256}")

    # Stored (not deflated: the weights barely compress), fixed dates and order: the same bytes every time.
    name = f"DeskWheel-background-remover-{PACK_VERSION}.zip"
    zpath = os.path.join(args.out, name)
    with zipfile.ZipFile(zpath, "w", zipfile.ZIP_STORED) as z:
        for arcname, source in [("LICENSE.txt", licence), ("README.txt", None), (MODEL_FILE, half)]:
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
