"""Check D3D11 player readbacks, not PNGs or approximations reconstructed from a camera matrix."""

import argparse
import json
from pathlib import Path

import numpy as np


def pixels(path, dtype, height, width, channels):
    return np.fromfile(path, dtype=dtype).reshape(height, width, channels)


def compare(a, b):
    if a.shape != b.shape or a.dtype != b.dtype or not (np.isfinite(a).all() and np.isfinite(b).all()):
        raise ValueError("Incompatible or non-finite readbacks")
    changed = np.any(a.view(f"u{a.dtype.itemsize}") != b.view(f"u{b.dtype.itemsize}"), axis=2)
    delta = np.max(np.abs(a.astype("f4") - b), axis=2)
    row, col = np.unravel_index(np.argmax(delta), delta.shape)
    return dict(pixels=int(changed.sum()), max=float(delta[row, col]), peakXY=[int(col), int(row)],
                edgesLTRB=[int(x.sum()) for x in (changed[:, 0], changed[-1], changed[:, -1], changed[0])])


def audit(args):
    w, h = args.width, args.height
    read = lambda p: pixels(p, "<f4", h, w, 4)
    off = read(args.off / "0-0.raw")
    report = dict(before=compare(off, read(args.before / "0-1.raw")),
                  after=compare(off, read(args.after / "0-1.raw")))
    for name, dtype, ch, work, logical in [
        ("color", "<f2", 4, "work-rgba.bin", "mirror1.bin"),
        ("depth", "<f4", 1, "work-depth.bin", "mirrorDepth1.bin"),
    ]:
        old = pixels(args.before / logical, dtype, h, w, ch)
        new = pixels(args.after / logical, dtype, h, w, ch)
        inner = pixels(args.after / work, dtype, h, w + 2, ch)[:, 1:-1]
        if np.max(new) == np.min(new):
            raise ValueError(f"Constant {name} readback")
        report[name] = dict(crop=compare(inner, new), previousMirror=compare(old, new))
    print(json.dumps(report, indent=2))
    return (report["before"]["pixels"] > 0 and report["after"]["pixels"] == 0
            and all(report[key]["crop"]["pixels"] == 0 for key in ("color", "depth")))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    for arg in ("off", "before", "after"):
        parser.add_argument(arg, type=Path)
    parser.add_argument("--width", type=int, default=1200)
    parser.add_argument("--height", type=int, default=675)
    raise SystemExit(0 if audit(parser.parse_args()) else 1)
