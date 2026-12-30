"""Generate the multi-resolution DriveTree icon (treemap mark on a navy-blue tile)."""

from pathlib import Path

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[1]
ICON_PATH = ROOT / "src" / "DriveTree" / "Assets" / "DriveTree.ico"
PREVIEW_PATH = ROOT / "artifacts" / "DriveTree-icon-preview.png"
SIZE = 1024


def mix(a: int, b: int, t: float) -> int:
    return round(a + (b - a) * t)


def gradient(start: tuple[int, int, int], end: tuple[int, int, int]) -> Image.Image:
    image = Image.new("RGBA", (SIZE, SIZE))
    pixels = image.load()
    for y in range(SIZE):
        for x in range(SIZE):
            t = min(1.0, max(0.0, (x * 0.38 + y * 0.62) / (SIZE - 1)))
            pixels[x, y] = (
                mix(start[0], end[0], t),
                mix(start[1], end[1], t),
                mix(start[2], end[2], t),
                255,
            )
    return image


def build_master() -> Image.Image:
    background = gradient((11, 27, 52), (29, 78, 216))
    mask = Image.new("L", (SIZE, SIZE), 0)
    ImageDraw.Draw(mask).rounded_rectangle((44, 44, 980, 980), radius=236, fill=255)

    image = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    image.paste(background, (0, 0), mask)

    tiles = [
        ((198, 198, 568, 826), (255, 255, 255, 255)),
        ((590, 198, 826, 478), (186, 224, 255, 255)),
        ((590, 500, 700, 826), (103, 232, 249, 255)),
        ((722, 500, 826, 650), (253, 230, 138, 255)),
        ((722, 672, 826, 826), (255, 255, 255, 190)),
    ]

    layer = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    draw = ImageDraw.Draw(layer)
    for box, color in tiles:
        draw.rounded_rectangle(box, radius=34, fill=color)

    # Keep tiles inside the rounded tile shape.
    tile_mask = mask.copy()
    image.paste(layer, (0, 0), Image.composite(layer.getchannel("A"), Image.new("L", (SIZE, SIZE), 0), tile_mask))

    # Subtle top highlight.
    highlight = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    ImageDraw.Draw(highlight).rounded_rectangle((60, 60, 964, 964), radius=220, outline=(255, 255, 255, 46), width=10)
    image = Image.alpha_composite(image, highlight)
    return image


def main() -> None:
    ICON_PATH.parent.mkdir(parents=True, exist_ok=True)
    PREVIEW_PATH.parent.mkdir(parents=True, exist_ok=True)

    master = build_master()
    master.resize((512, 512), Image.Resampling.LANCZOS).save(PREVIEW_PATH)
    sizes = [(256, 256), (128, 128), (64, 64), (48, 48), (40, 40), (32, 32), (24, 24), (20, 20), (16, 16)]
    master.save(ICON_PATH, format="ICO", sizes=sizes)
    print(f"Wrote {ICON_PATH} ({ICON_PATH.stat().st_size:,} bytes)")
    print(f"Wrote {PREVIEW_PATH}")


if __name__ == "__main__":
    main()
