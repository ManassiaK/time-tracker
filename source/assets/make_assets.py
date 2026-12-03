"""Builds assets/TimeTracker.ico and assets/app.res (icon + manifest) for compilers without
/win32icon + /win32manifest support (Mono's mcs). Needs Pillow:  python3 make_assets.py"""
import os, struct, io
from PIL import Image, ImageDraw

here = os.path.dirname(os.path.abspath(__file__))
SIZES = [16, 24, 32, 48, 64, 128, 256]

def draw(size):
    k = 8
    s = size * k
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    u = s / 64
    d.ellipse((4*u, 4*u, 60*u, 60*u), fill=(37, 125, 224, 255))
    d.ellipse((10*u, 10*u, 54*u, 54*u), fill=(255, 255, 255, 255))
    w = max(2, int(5*u))
    for a, b in (((32, 32), (32, 16)), ((32, 32), (44, 38))):
        d.line((a[0]*u, a[1]*u, b[0]*u, b[1]*u), fill=(25, 25, 25, 255), width=w)
        r = w / 2
        d.ellipse((b[0]*u - r, b[1]*u - r, b[0]*u + r, b[1]*u + r), fill=(25, 25, 25, 255))
    d.ellipse((32*u - w/2, 32*u - w/2, 32*u + w/2, 32*u + w/2), fill=(25, 25, 25, 255))
    return img.resize((size, size), Image.LANCZOS)

images = [draw(s) for s in SIZES]
ico_path = os.path.join(here, "TimeTracker.ico")
images[-1].save(ico_path, format="ICO", sizes=[(s, s) for s in SIZES], append_images=[])
# Pillow's ICO writer resamples from one image; write our own so every size is the hand-drawn one.
pngs = []
for im in images:
    b = io.BytesIO(); im.save(b, "PNG"); pngs.append(b.getvalue())
hdr = struct.pack("<HHH", 0, 1, len(pngs))
off = 6 + 16 * len(pngs)
entries, blobs = b"", b""
for s, data in zip(SIZES, pngs):
    entries += struct.pack("<BBBBHHII", 0 if s >= 256 else s, 0 if s >= 256 else s, 0, 0, 1, 32, len(data), off + len(blobs))
    blobs += data
open(ico_path, "wb").write(hdr + entries + blobs)

# ---- .res: RT_ICON x N, RT_GROUP_ICON, RT_MANIFEST ------------------------------------------
def res(rtype, rid, data, lang=0x0409):
    header = struct.pack("<IIHHHHIHHII", len(data), 32, 0xFFFF, rtype, 0xFFFF, rid, 0, 0x1030, lang, 0, 0)
    pad = (-len(data)) % 4
    return header + data + b"\0" * pad

out = struct.pack("<IIHHHHIHHII", 0, 32, 0xFFFF, 0, 0xFFFF, 0, 0, 0, 0, 0, 0)   # empty first record
group = struct.pack("<HHH", 0, 1, len(pngs))
for i, (s, data) in enumerate(zip(SIZES, pngs), start=1):
    out += res(3, i, data)
    group += struct.pack("<BBBBHHIH", 0 if s >= 256 else s, 0 if s >= 256 else s, 0, 0, 1, 32, len(data), i)
out += res(14, 1, group)
out += res(24, 1, open(os.path.join(here, "app.manifest"), "rb").read())
open(os.path.join(here, "app.res"), "wb").write(out)
print("wrote", ico_path, "and app.res")
