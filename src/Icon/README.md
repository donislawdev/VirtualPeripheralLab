# The application icon

A pea pod that ends in a USB plug: the program makes storage devices that exist
only for as long as a run needs them. It is original artwork drawn for this
project and it is licensed like the rest of the repository.

## What is here, and who reads it

| File | What it is | Read by |
|---|---|---|
| `vpl.svg` | The master drawing. | The 36, 40, 48, 64, 96 and 256 px entries of `vpl.ico`. |
| `vpl-small.svg` | The same pod and plug for 32 px and below: an outline about twice as heavy, flat fills, three peas instead of five. | The 16, 20, 24 and 32 px entries of `vpl.ico`. |
| `vpl.ico` | Ten sizes, 16 to 256 px. Up to 48 px each entry is a 32-bit bitmap, from 64 px up a PNG. **A build output**, committed because the build needs it and nobody should have to run a tool to compile. | `Vpl.Cli.csproj` and `Vpl.Gui.csproj` (`ApplicationIcon`), which embed it in `vpl.exe` and `vpl-gui.exe`. Every window of the interface shows it too, because a WPF window without an icon of its own takes the executable's. |

36 px is not in the usual list of icon sizes. It is there because at 150 per cent
display scaling the taskbar asks for exactly that size.

## Changing the drawing

Edit the SVG files, then rasterise every size directly at that size (not by
shrinking a large picture) and pack the ten images into `vpl.ico`: 16 to 32 px
from `vpl-small.svg`, 36 px and up from `vpl.svg`. Any SVG renderer will do,
for example

```
inkscape vpl-small.svg --export-type=png --export-filename=16.png -w 16 -h 16
```

Check each entry of the finished file against the image it was made from, pixel
for pixel: an icon file with a bitmap upside down or without its transparency
still loads, it just looks wrong. Commit the `.ico` together with the SVG files.

## Why two drawings

A 16 px icon is a 16 by 16 grid. The master's outline is about 5 px in 256,
which is a third of a pixel at 16 px, so it smears instead of drawing an edge,
and five peas merge into one green bar. The small drawing keeps the shapes and
gives them line weights a small grid can hold.

## Colours

Greens for the pod and the peas, from `#4FB34A` to `#22712E` for the shell and
from `#D4F78A` to `#3F9A2F` for the peas, one dark outline `#1B4D22`, and a grey
metal plug outlined in `#39424C`. The outline holds the shape on a light
desktop, and the light inside of the pod and the peas hold it on a dark one.
