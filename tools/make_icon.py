"""Generate the multi-resolution application icon used by the WPF project."""

from math import cos, sin, pi
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter


ROOT = Path(__file__).resolve().parents[1]
OUTPUT = ROOT / "src" / "TimedMouse" / "Assets" / "app.ico"


def render(size: int = 1024) -> Image.Image:
    scale = size / 1024
    canvas = Image.new("RGBA", (size, size), (0, 0, 0, 0))

    # Rounded dark tile with a restrained diagonal sheen.
    tile = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    draw = ImageDraw.Draw(tile)
    margin = int(38 * scale)
    radius = int(220 * scale)
    draw.rounded_rectangle(
        (margin, margin, size - margin, size - margin),
        radius=radius,
        fill=(17, 20, 28, 255),
    )

    sheen = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    sheen_draw = ImageDraw.Draw(sheen)
    sheen_draw.ellipse(
        (-260 * scale, -380 * scale, size * 0.92, size * 0.62),
        fill=(255, 179, 107, 32),
    )
    sheen = sheen.filter(ImageFilter.GaussianBlur(130 * scale))
    sheen_mask = Image.new("L", (size, size), 0)
    ImageDraw.Draw(sheen_mask).rounded_rectangle(
        (margin, margin, size - margin, size - margin),
        radius=radius,
        fill=255,
    )
    tile.alpha_composite(Image.composite(sheen, Image.new("RGBA", (size, size), (0, 0, 0, 0)), sheen_mask))
    canvas.alpha_composite(tile)

    draw = ImageDraw.Draw(canvas)
    border = int(10 * scale)
    draw.rounded_rectangle(
        (margin, margin, size - margin, size - margin),
        radius=radius,
        outline=(255, 255, 255, 40),
        width=border,
    )

    cx, cy = size / 2, size / 2
    ring_radius = 252 * scale
    ring_width = 52 * scale
    amber = (255, 179, 107, 255)
    soft = (255, 179, 107, 62)

    # Soft halo, then the crisp target dial.
    halo = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    halo_draw = ImageDraw.Draw(halo)
    width = int(ring_width + 24 * scale)
    halo_draw.ellipse(
        (cx - ring_radius - width / 2, cy - ring_radius - width / 2,
         cx + ring_radius + width / 2, cy + ring_radius + width / 2),
        outline=soft,
        width=width,
    )
    halo = halo.filter(ImageFilter.GaussianBlur(28 * scale))
    canvas.alpha_composite(halo)
    draw = ImageDraw.Draw(canvas)
    draw.ellipse(
        (cx - ring_radius - ring_width / 2, cy - ring_radius - ring_width / 2,
         cx + ring_radius + ring_width / 2, cy + ring_radius + ring_width / 2),
        outline=amber,
        width=int(ring_width),
    )

    # A gap near the top-right makes the ring read as a timer dial.
    gap = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    gap_draw = ImageDraw.Draw(gap)
    gap_angle = -58 * pi / 180
    gap_radius = ring_radius
    gap_x = cx + gap_radius * cos(gap_angle)
    gap_y = cy + gap_radius * sin(gap_angle)
    gap_size = 82 * scale
    gap_draw.ellipse(
        (gap_x - gap_size, gap_y - gap_size, gap_x + gap_size, gap_y + gap_size),
        fill=(17, 20, 28, 255),
    )
    canvas.alpha_composite(gap)
    draw = ImageDraw.Draw(canvas)

    # Cardinal reticle ticks.
    tick_outer = 178 * scale
    tick_inner = 112 * scale
    tick_width = int(28 * scale)
    for index in range(4):
        angle = index * pi / 2
        draw.line(
            (cx + tick_inner * cos(angle), cy + tick_inner * sin(angle),
             cx + tick_outer * cos(angle), cy + tick_outer * sin(angle)),
            fill=(255, 205, 157, 255),
            width=tick_width,
        )
        # Round line ends.
        for reach in (tick_inner, tick_outer):
            px = cx + reach * cos(angle)
            py = cy + reach * sin(angle)
            draw.ellipse(
                (px - tick_width / 2, py - tick_width / 2,
                 px + tick_width / 2, py + tick_width / 2),
                fill=(255, 205, 157, 255),
            )

    # Center dot: the exact click point.
    center_halo = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    ImageDraw.Draw(center_halo).ellipse(
        (cx - 58 * scale, cy - 58 * scale, cx + 58 * scale, cy + 58 * scale),
        fill=(255, 179, 107, 72),
    )
    center_halo = center_halo.filter(ImageFilter.GaussianBlur(22 * scale))
    canvas.alpha_composite(center_halo)
    draw = ImageDraw.Draw(canvas)
    center_radius = 37 * scale
    draw.ellipse(
        (cx - center_radius, cy - center_radius, cx + center_radius, cy + center_radius),
        fill=(255, 196, 143, 255),
    )

    return canvas


def main() -> None:
    big = render(1024)
    OUTPUT.parent.mkdir(parents=True, exist_ok=True)
    sizes = [256, 128, 64, 48, 32, 24, 16]
    big.save(OUTPUT, format="ICO", sizes=[(size, size) for size in sizes])
    preview = ROOT / "docs" / "icon-256.png"
    preview.parent.mkdir(parents=True, exist_ok=True)
    big.resize((256, 256), Image.Resampling.LANCZOS).save(preview)
    print(f"Wrote {OUTPUT} and {preview}")


if __name__ == "__main__":
    main()
