# Social preview

The picture shown when somebody shares a link to this repository - on GitHub, in chat apps and on
social sites. It is 1280 by 640 pixels, the size GitHub asks for, and well under the 1 MB it allows.
Nothing important sits closer than 64 pixels to an edge, because some sites cut the sides off to show
it at 1.91 to 1.

## Uploading it

GitHub keeps its own copy in the repository settings, so a changed `social-preview.png` here changes
nothing on its own. Open the repository, then **Settings**, **General**, find **Social preview**,
choose **Edit**, then **Upload an image...**, and pick `social-preview.png`. GitHub accepts an upload
only for a public repository, or for a private one that already has an image, and shows the image
only for a public repository.

## Where each part comes from

| On the picture | Comes from |
|---|---|
| 6 faults | the fault names the core can inject, `src/Vpl.Core/Devices/FaultNames.cs` |
| after 1 MB, 4 MB and 8 MB, `latency`, `write-error`, `write-protect` | the steps of `scenarios/dying-pendrive.yaml` |
| 242 operations delayed, 87 writes refused, turned read only, 7.6 MB, 77 and 7 | the real run the main README quotes, under Two minutes with it |
| 19, 112 and 1117 | the error codes in the main README, under The faults |
| The colours | the window's own theme, `src/Vpl.Gui/Theme/Appearance.xaml` |
| The typefaces | Segoe UI, the typeface of the window, and Cascadia Mono for the command |
| The pea pod | `src/Icon/vpl.svg` |

The headline, the line under it and the four points are written for the picture, from what the main
README promises. Everything else is read from the files above each time the picture is drawn, and the
drawing stops, rather than drawing a guess, when one of them cannot be found. It also stops when a text
does not fit its place or touches another one.

## When it is out of date

The picture carries the facts it was drawn from, as a PNG text entry named `vpl-card-facts`.
`SocialPreviewTests` in `tests/Vpl.Structure.Tests` works the same facts out from the repository again
and fails when the two differ: a fault added to the core, a step of the scenario moved, or a new run
quoted in the README. Then the picture is drawn again, looked at, committed, and uploaded again as
described above.

The script that draws it is part of the maintainer's own tools and is not in this repository.
