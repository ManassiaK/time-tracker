# Badge pictures

Every badge family gets a picture of its own, drawn by hand as an SVG in `source\assets\badges\<family id>.svg`. The
medal around it is code (`GamePaint.DrawMedal`): a rim in the tier colour, a pale face, the picture on the face. All 287
families have one (since 2026-12-20); a new family with no picture yet shows its old symbol (`GamePaint.Glyphs`) on the
same medal, so draw its picture with it (the `add-badge` skill). The user asked for custom drawings, with real effort on
each: look good, and say what *this* badge is about.

## Making them
```powershell
.\tools\tools.bat art                 # all drawings -> assets\badge-art.bin, then sheets of the newest 12
.\tools\tools.bat art nightowl,gamer  # the same, with the sheets of these
```
The tool draws each SVG with a headless Edge (no window, and on the hidden desktop of `tests\run.cs` like the other window
tools; `TIMETRACKER_BROWSER` for another Chromium), cuts it round, keeps its best 256 colours (an indexed PNG, about 4 KB
at 128 px: all 287 families about 1.2 MB) and writes the pack, a
resource in every build script. Then it draws review sheets in `tools\out\art` with the app's own medal:
- `sizes-light.png`, `sizes-dark.png`: each picture at 25, 32, 46, 64, 92 and 128 px (the smallest medal at 90% on a
  plain screen up to the news's big medal on a 4K screen), then at every tier and locked (grey, faded). **Look at the
  25 px one**: a picture that is a blur there needs a bolder main shape.
- `sheet-light.png`, `sheet-dark.png`: every family by section; a red cell has no picture yet.

`render.html` in the same folder shows the drawings in a browser, for a quick look while drawing.
Commit the SVGs and `assets\badge-art.bin` together.

## Names
- `<family id>.svg` for a family (`Game.FamilyRows`: id, name, section, glyph, what the top tier asks, its tier).
- `<family id>.decoy.svg`: a prank's picture until it is earned (`Gotcha` shows `Overtime`'s alarm clock).
- `many.svg`: several badges in one piece of news; `question.svg`: a secret badge not found yet.
- `_defs.svg` is put into every drawing: `#sh` (the soft shadow), `#glow`, `#ground` (a shadow on the ground),
  `#star5` and `#spark` (a five-point star and a four-point sparkle, radius 1: scale them).
A test fails for a picture whose name is none of these.

## The style
- `viewBox="0 0 64 64"` is the medal's face; the circle `r=32` round the centre is cut out. Keep the subject inside
  about `r=27` (x and y from 6 to 58), filling most of it: small subjects vanish at 25 px.
- See-through background: the face's tint shows. A scene that needs a sky (Night Shift) draws its own disc,
  `r=27.5`, clipped, with a 1 px darker edge.
- Soft "sticker" look: bold simple shapes, each with a top-to-bottom (or top-left to bottom-right) gradient, a darker
  edge of its own colour (`stroke` 0.6 to 1, never black), one or two white highlights at about 0.5 to 0.8 opacity.
  Light comes from the top left.
- `filter="url(#sh)"` on the main group, and `<ellipse ... fill="url(#ground)"/>` under things that stand on something.
- Warm, saturated colours; the face is pale in both themes, so a subject must not be pale all over (a white mug needs
  a coloured band or a dark edge).
- One clear idea per badge, taken from its name *and* what it asks (Quickdraw: a pencil drawn from a holster;
  Workhorse: a horse in a shirt and tie). Families that shared a symbol get different pictures (the three moons
  became an owl, a bed with a clock at ten, and a city at night), and no two pictures share a subject: look at the whole
  `sheet-light.png` before committing (three balance badges were all scales once; two became a yin-yang and key = mouse).
- Text only when it is the idea (keycaps), in Segoe UI bold.
- Spicy families are off by default: their pictures are fine, but never in the made-up data of the pictures (`look`).
