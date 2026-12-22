"""Builds the Microsoft Store tile and listing images from the app icon.

Run from the project root:  python store/make-store-assets.py
Needs Pillow. Assets are written to store/Assets and store/listing.
"""
from PIL import Image, ImageDraw, ImageFont
import os

HERE = os.path.dirname(os.path.abspath(__file__))
APP = os.path.join(HERE, "..", "src", "AXOLA.App", "Assets")
OUT = os.path.join(HERE, "Assets")
LISTING = os.path.join(HERE, "listing")
os.makedirs(OUT, exist_ok=True)
os.makedirs(LISTING, exist_ok=True)

BG = (11, 11, 11, 255)
RED = (215, 25, 32, 255)
WHITE = (244, 244, 241, 255)
GREY = (150, 150, 146, 255)
FONTS = os.path.join(APP, "Fonts")

icon = Image.open(os.path.join(APP, "AppIcon.png")).convert("RGBA")


def font(name, size):
    return ImageFont.truetype(os.path.join(FONTS, name), size)


def fit(size):
    return icon.resize((size, size), Image.LANCZOS)


def tracked_text(draw, xy, text, fnt, fill, tracking):
    x, y = xy
    for ch in text:
        draw.text((x, y), ch, font=fnt, fill=fill)
        x += draw.textlength(ch, font=fnt) + tracking


# Square44x44Logo: small tile, logo on the dark background.
im = Image.new("RGBA", (44, 44), BG)
ic = fit(34)
im.alpha_composite(ic, ((44 - 34) // 2, (44 - 34) // 2))
im.save(os.path.join(OUT, "Square44x44Logo.png"))

# StoreLogo 50x50 (used in Store install dialogs and listings).
im = Image.new("RGBA", (50, 50), BG)
ic = fit(40)
im.alpha_composite(ic, ((50 - 40) // 2, (50 - 40) // 2))
im.save(os.path.join(OUT, "StoreLogo.png"))

# Square150x150Logo.
im = Image.new("RGBA", (150, 150), BG)
ic = fit(112)
im.alpha_composite(ic, ((150 - 112) // 2, (150 - 112) // 2))
im.save(os.path.join(OUT, "Square150x150Logo.png"))

# Square310x310Logo: icon, wordmark, red tick.
im = Image.new("RGBA", (310, 310), BG)
ic = fit(164)
im.alpha_composite(ic, ((310 - 164) // 2, 34))
d = ImageDraw.Draw(im)
f = font("Geist-Bold.ttf", 46)
tw = sum(d.textlength(c, font=f) for c in "AXOLA") + 6 * 4
tracked_text(d, ((310 - tw) / 2, 212), "AXOLA", f, WHITE, 6)
d.rectangle([147, 272, 163, 276], fill=RED)
f2 = font("GeistMono-Regular.ttf", 11)
sub = "MEDIA PLAYER"
sw = d.textlength(sub, font=f2)
d.text(((310 - sw) / 2, 284), sub, font=f2, fill=GREY)
im.save(os.path.join(OUT, "Square310x310Logo.png"))

# Wide310x150Logo: icon at left, wordmark at right.
im = Image.new("RGBA", (310, 150), BG)
ic = fit(104)
im.alpha_composite(ic, (26, (150 - 104) // 2))
d = ImageDraw.Draw(im)
d.rectangle([158, 38, 184, 42], fill=RED)
f = font("Geist-Bold.ttf", 36)
tracked_text(d, (156, 48), "AXOLA", f, WHITE, 5)
f2 = font("GeistMono-Regular.ttf", 11)
d.text((158, 96), "MEDIA PLAYER", font=f2, fill=GREY)
im.save(os.path.join(OUT, "Wide310x150Logo.png"))

# Store listing icon: 300x300, shown in the Store product page.
im = Image.new("RGBA", (300, 300), BG)
ic = fit(236)
im.alpha_composite(ic, ((300 - 236) // 2, (300 - 236) // 2))
im.save(os.path.join(LISTING, "StoreIcon-300x300.png"))

print("Store assets written to", OUT, "and", LISTING)
