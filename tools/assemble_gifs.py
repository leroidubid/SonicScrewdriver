#!/usr/bin/env python3
"""Turns the frames written by the DocGifCapture test into GIFs (needs Pillow).

Usage: python tools/assemble_gifs.py <frames-dir> <output-dir> [max-kb]
One shared palette per GIF, no dithering (sharp UI text). The palette is reduced until the file fits in max-kb (default 400).
"""
import io
import json
import os
import sys

from PIL import Image


def build(frames, durations, colors):
    sheet = Image.new("RGB", (frames[0].width, frames[0].height * len(frames)))
    for i, f in enumerate(frames):
        sheet.paste(f, (0, i * f.height))
    palette = sheet.quantize(colors=colors, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE)
    out = [f.quantize(palette=palette, dither=Image.Dither.NONE) for f in frames]
    buf = io.BytesIO()
    out[0].save(buf, format="GIF", save_all=True, append_images=out[1:], duration=durations, loop=0,
                optimize=True, disposal=1)
    return buf.getvalue()


def main():
    src, dst = sys.argv[1], sys.argv[2]
    limit = int(sys.argv[3]) * 1024 if len(sys.argv) > 3 else 400 * 1024
    os.makedirs(dst, exist_ok=True)
    with open(os.path.join(src, "manifest.json"), encoding="utf-8") as fh:
        manifest = json.load(fh)
    for item in manifest:
        frames = [Image.open(os.path.join(src, name)).convert("RGB") for name, _ in item["frames"]]
        durations = [ms for _, ms in item["frames"]]
        data = b""
        for colors in (128, 96, 64, 48, 32):
            data = build(frames, durations, colors)
            if len(data) <= limit:
                break
        path = os.path.join(dst, item["name"] + ".gif")
        with open(path, "wb") as fh:
            fh.write(data)
        print(f"{item['name']}.gif  {frames[0].width}x{frames[0].height}  {len(frames)} frames  {len(data) // 1024} KB  ({colors} colors)")


if __name__ == "__main__":
    main()
