"""Compose the four rendered UI states into a single overview image."""

from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter, ImageFont


ROOT = Path(__file__).resolve().parents[1]
PREVIEWS = ROOT / "docs" / "previews"
OUTPUT = PREVIEWS / "00-overview.png"

FONT_REGULAR = "C:/Windows/Fonts/msyh.ttc"
FONT_BOLD = "C:/Windows/Fonts/msyhbd.ttc"

STATES = [
    ("01-idle.png", "01", "单点 · 待命", "右上角切换按钮选中“单点”，到时只单击一次"),
    ("04-fired.png", "02", "单点 · 已点按", "目标窗口收到 1 次点击，不会自动重复"),
    ("09-double-idle.png", "03", "双击 · 待命", "切换按钮选中“双击”，倒计时中锁定"),
    ("08-double-fired.png", "04", "双击 · 已点按", "目标窗口收到 2 次点击，并被识别为双击"),
]


def font(path: str, size: int) -> ImageFont.FreeTypeFont:
    return ImageFont.truetype(path, size)


def rounded_image(image: Image.Image, radius: int) -> Image.Image:
    mask = Image.new("L", image.size, 0)
    ImageDraw.Draw(mask).rounded_rectangle(
        (0, 0, image.width - 1, image.height - 1),
        radius=radius,
        fill=255,
    )
    result = image.convert("RGBA")
    result.putalpha(mask)
    return result


def main() -> None:
    width = 1764
    top = 132
    tile_width, tile_height = 840, 640
    column_gap = 28
    row_gap = 20
    label_height = 38
    bottom = 40
    height = top + 2 * (label_height + tile_height) + row_gap + bottom

    canvas = Image.new("RGBA", (width, height), (11, 14, 21, 255))

    # Restrained warm/cool glows keep the dark sheet from looking flat.
    overlay = Image.new("RGBA", canvas.size, (0, 0, 0, 0))
    draw = ImageDraw.Draw(overlay)
    draw.ellipse((-240, -420, 860, 600), fill=(255, 155, 84, 36))
    draw.ellipse((width - 760, height - 720, width + 260, height + 200), fill=(83, 150, 190, 30))
    overlay = overlay.filter(ImageFilter.GaussianBlur(160))
    canvas.alpha_composite(overlay)

    draw = ImageDraw.Draw(canvas)
    draw.text((46, 32), "虚拟定时鼠标", font=font(FONT_BOLD, 46), fill=(246, 242, 234, 255))
    draw.text(
        (49, 94),
        "拖到目标位置  ·  单点或双击  ·  到点只触发一次",
        font=font(FONT_REGULAR, 20),
        fill=(160, 169, 184, 255),
    )

    for index, (filename, number, title, description) in enumerate(STATES):
        column = index % 2
        row = index // 2
        x = 42 + column * (tile_width + column_gap)
        y = top + row * (label_height + tile_height + row_gap)

        label_font = font(FONT_BOLD, 21)
        draw.text((x + 4, y + 2), number, font=font(FONT_BOLD, 18), fill=(255, 179, 107, 255))
        draw.text((x + 46, y), title, font=label_font, fill=(246, 242, 234, 255))

        title_width = draw.textlength(title, font=label_font)
        draw.text(
            (x + 46 + title_width + 18, y + 5),
            description,
            font=font(FONT_REGULAR, 16),
            fill=(151, 161, 177, 255),
        )

        scene = Image.open(PREVIEWS / filename).convert("RGB")
        scene = scene.resize((tile_width, tile_height), Image.Resampling.LANCZOS)
        tile = rounded_image(scene, 18)
        canvas.alpha_composite(tile, (x, y + label_height))
        draw.rounded_rectangle(
            (x, y + label_height, x + tile_width - 1, y + label_height + tile_height - 1),
            radius=18,
            outline=(255, 255, 255, 32),
            width=1,
        )

    draw.text(
        (46, height - 29),
        "真实 WPF 渲染  ·  Windows 11  ·  150% DPI  ·  左侧浅色窗口仅为点击测试目标",
        font=font(FONT_REGULAR, 14),
        fill=(112, 122, 138, 255),
    )

    OUTPUT.parent.mkdir(parents=True, exist_ok=True)
    canvas.convert("RGB").save(OUTPUT, format="PNG", optimize=True)
    print(f"Wrote {OUTPUT}")


if __name__ == "__main__":
    main()
