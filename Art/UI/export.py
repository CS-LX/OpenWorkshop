"""Bake the workshop's vector legends. Run with Python and the resvg-py package."""
from pathlib import Path

import resvg_py

here = Path(__file__).resolve().parent
target = here.parents[1] / "Assets/Textures/OpenWorkshop/PanelIcons.png"
target.parent.mkdir(parents=True, exist_ok=True)
target.write_bytes(resvg_py.svg_to_bytes(svg_path=str(here / "PanelIcons.svg")))
