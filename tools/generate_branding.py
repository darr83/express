#!/usr/bin/env python3
"""Draws the app icon and the start-up picture into godot/Assets/Branding. Run from the repository root. Needs Pillow and fonts-inter."""
import os

from PIL import Image, ImageDraw, ImageFont

OUT = os.path.join("godot", "Assets", "Branding")
BOLD = "/usr/share/fonts/opentype/inter/Inter-ExtraBold.otf"


def icon(size=1024):
    """A shop front under a striped awning."""
    im = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    s = size / 100
    d.rounded_rectangle((3 * s, 3 * s, 97 * s, 97 * s), 20 * s, fill="#14532d")
    d.rounded_rectangle((3 * s, 3 * s, 97 * s, 60 * s), 20 * s, fill="#1b6b3a")
    d.rectangle((3 * s, 40 * s, 97 * s, 60 * s), fill="#1b6b3a")
    d.rectangle((18 * s, 44 * s, 82 * s, 82 * s), fill="#f7f3e8")
    d.rectangle((23 * s, 54 * s, 52 * s, 73 * s), fill="#8fd3ea")
    d.polygon([(23 * s, 73 * s), (23 * s, 66 * s), (35 * s, 54 * s), (43 * s, 54 * s)], fill="#b9e6f3")
    d.rectangle((58 * s, 54 * s, 76 * s, 82 * s), fill="#1d3a2a")
    d.rectangle((60 * s, 56 * s, 66.3 * s, 82 * s), fill="#8fd3ea")
    d.rectangle((67.7 * s, 56 * s, 74 * s, 82 * s), fill="#8fd3ea")
    for x, c in ((25, "#e0453a"), (32, "#f2b632"), (39, "#e0453a"), (46, "#5aa845")):
        d.ellipse(((x - 3) * s, 67.5 * s, (x + 3) * s, 73.5 * s), fill=c)
    d.rectangle((14 * s, 82 * s, 86 * s, 86 * s), fill="#c9c2b0")
    stripes, x0, x1 = 6, 12, 88
    w = (x1 - x0) / stripes
    for i in range(stripes):
        a, b = x0 + i * w, x0 + (i + 1) * w
        inset = 5
        top_a, top_b = 50 + (a - 50) * (1 - inset / 38), 50 + (b - 50) * (1 - inset / 38)
        colour = "#e0453a" if i % 2 == 0 else "#ffffff"
        d.polygon([(top_a * s, 24 * s), (top_b * s, 24 * s), (b * s, 45 * s), (a * s, 45 * s)], fill=colour)
        d.pieslice((a * s, (45 - w / 2) * s, b * s, (45 + w / 2) * s), 0, 180, fill=colour)
    return im


def main():
    os.makedirs(OUT, exist_ok=True)
    big = icon()
    big.resize((256, 256), Image.LANCZOS).save(os.path.join(OUT, "icon.png"))
    big.save(os.path.join(OUT, "icon.ico"), sizes=[(n, n) for n in (16, 24, 32, 48, 64, 128, 256)])
    splash = Image.new("RGBA", (900, 420), (0, 0, 0, 0))
    splash.alpha_composite(big.resize((210, 210), Image.LANCZOS), (345, 20))
    ImageDraw.Draw(splash).text((450, 300), "Supermarket Tycoon", font=ImageFont.truetype(BOLD, 68), fill="white", anchor="mm")
    splash.save(os.path.join(OUT, "splash.png"))


if __name__ == "__main__":
    main()
