"""Rasterize the Windows mark. Requires Pillow and PyMuPDF, only to regenerate artwork."""

from pathlib import Path
from PIL import Image
import pymupdf

DESKTOP = Path(__file__).resolve().parents[1] / "PaperDesk.Desktop"
ASSETS = DESKTOP / "Assets"

with pymupdf.open(ASSETS / "mark.svg") as artwork:
    pixels = artwork[0].get_pixmap(matrix=pymupdf.Matrix(20, 20), alpha=True)
    master = Image.frombytes("RGBa", (pixels.width, pixels.height), pixels.samples).convert("RGBA")

mark = master.resize((256, 256), Image.Resampling.LANCZOS)
mark.save(ASSETS / "mark.png", optimize=True)
sizes = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256]
mark.save(DESKTOP / "paperdesk.ico", sizes=[(n, n) for n in sizes])
