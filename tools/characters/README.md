# Characters

`build.py` makes the models in `src/people/`: MakeHuman's base mesh, shaped, dressed, thinned to about 2000 triangles, with small 15-bit textures.

Needs Python 3 with numpy and Pillow, MakeHuman's `data` folder and three of its packs in one folder: `makehuman_system_assets_cc0`, `bodyparts05_cc0`, `hats01_cc0`. All are CC0.
Parts in those packs marked with another license are not used (`wdg_scruffy_beard`, `jujube_bag_on_head`).

    python3 build.py <folder with the packs> <output folder> [names]
    python3 banner.py <output folder> <picture.png>

`cast.py` says who wears what.

Hynkel is made from the finished files, without the packs: `python3 hynkel.py ../../src/people`
