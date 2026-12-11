"""Contact sheet of autotest screenshots (review aid and the Docs/ui/*.png check sheets).

usage: python Tools/ui/contact_sheet.py OUT.png COLS CELL_WIDTH IMG[=label] [IMG[=label] ...]
A label defaults to the file name without the NN_ prefix. Needs Pillow.
"""
import os
import sys

from PIL import Image, ImageDraw, ImageFont


def main():
    out, cols, cell_w = sys.argv[1], int(sys.argv[2]), int(sys.argv[3])
    items = []
    for a in sys.argv[4:]:
        path, _, label = a.partition("=")
        if not label:
            base = os.path.splitext(os.path.basename(path))[0]
            label = base[3:] if len(base) > 3 and base[2] == "_" else base
            label = label.replace("_", " ")
        items.append((path, label))
    ims = []
    for path, label in items:
        im = Image.open(path).convert("RGB")
        h = round(im.height * cell_w / im.width)
        ims.append((im.resize((cell_w, h), Image.LANCZOS), label))
    cell_h = max(i.height for i, _ in ims) + 26
    rows = (len(ims) + cols - 1) // cols
    sheet = Image.new("RGB", (cols * (cell_w + 6), rows * (cell_h + 6)), (243, 238, 223))
    try:
        font = ImageFont.truetype("segoeui.ttf", 17)
    except OSError:
        font = ImageFont.load_default()
    d = ImageDraw.Draw(sheet)
    for k, (im, label) in enumerate(ims):
        x, y = (k % cols) * (cell_w + 6), (k // cols) * (cell_h + 6)
        d.rectangle([x, y, x + cell_w, y + 24], fill=(16, 36, 28))
        d.text((x + 6, y + 2), label, fill=(241, 236, 216), font=font)
        sheet.paste(im, (x, y + 26))
    sheet.save(out)
    print(out, sheet.size)


if __name__ == "__main__":
    main()
