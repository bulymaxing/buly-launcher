"""Stops a release when a picture carries anything but the picture: text, dates, EXIF, colour profiles or data after the end."""
import glob, struct, sys, zlib
bad = []
for f in sorted(glob.glob('**/*.png', recursive=True)):
    b = open(f, 'rb').read(); i = 8
    while i < len(b):
        n, kind = struct.unpack('>I4s', b[i:i + 8]); i += 12 + n
        if kind not in (b'IHDR', b'PLTE', b'IDAT', b'IEND', b'tRNS'): bad.append(f'{f}: {kind.decode("latin1")}')
        if kind == b'IEND': break
    if i != len(b): bad.append(f'{f}: data after the end')
for f in sorted(glob.glob('**/*.bmp', recursive=True)):
    b = open(f, 'rb').read(); w, h, _, bits = struct.unpack('<iiHH', b[18:30]); start = struct.unpack('<I', b[10:14])[0]
    if len(b) != start + (w * bits + 31) // 32 * 4 * abs(h) or start != 54: bad.append(f'{f}: extra data')
for f in glob.glob('**/*', recursive=True):
    if f.lower().endswith(('.jpg', '.jpeg', '.gif', '.webp', '.heic', '.tif', '.tiff', '.mp4', '.mov')): bad.append(f'{f}: only clean PNG and BMP files are allowed')
print('\n'.join(bad) or 'ok   pictures carry no metadata'); sys.exit(bool(bad))
