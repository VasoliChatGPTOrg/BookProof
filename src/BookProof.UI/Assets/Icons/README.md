# BookProof Outline

150 original vector icons for the proposed BookProof workspace. Licensed under the
repository's [GNU AGPL version 3 only](../../../../LICENSE). StudioWindow renders these shared
paths through native geometry. The asset package alone does not establish that
all application actions or theme requirements are implemented.

## Source and generated assets

- `icons.json`: canonical icon IDs, labels, action semantics and stroke geometry.
- `themes.json`: light, dark and high-contrast color tokens, including semantic states.
- `svg/`: separate 24 × 24 SVG files, no fonts or external resources.
- `sprite.svg`: symbols with the same stable IDs, for inline/vector consumers.
- `BookProof.Icons.axaml`: native Avalonia `StreamGeometry` resources.
- [Light](../../../../docs/design/icons/contact-sheet-light.svg),
  [dark](../../../../docs/design/icons/contact-sheet-dark.svg),
  [high-contrast light](../../../../docs/design/icons/contact-sheet-high-contrast-light.svg) and
  [high-contrast dark](../../../../docs/design/icons/contact-sheet-high-contrast-dark.svg) contact sheets:
  exact production paths at 16, 20 and 24 px, recolored; not illustrations of approximate icons.

All icon strokes are 1.75 units on a 24-unit grid, with round joins/caps and no fill.
Use 16–20 logical pixels in compact ribbon commands, 14–16 in status/panel chrome,
and 24 only where space warrants it. Keep icon-button hit areas accessible even
when the artwork is small. Labels and tooltips explain actions; do not rely on
color to distinguish Accept, Reject or Reviewed. The blue BookProof app logo is
separate branding and is not supplied as an action icon.

## One geometry set, both themes

Every SVG uses `stroke="currentColor"`; no foreground color is baked in. There is
no separate dark-mode artwork to maintain. Inline SVG or a vector renderer can
inherit the surrounding color; alternatively use the SVG's alpha as a mask and
paint the mask with the theme brush. A standalone SVG loaded into an ordinary
image element does **not** inherit the parent's foreground automatically. Do not
promise automatic recoloring of an external bitmap/image control.

For Avalonia, use the native geometry resources and bind `Path.Stroke` to the
theme's dynamic foreground brush. Do not add an SVG rendering package just to
display these paths. Load the dictionary through the application's merged
resource dictionaries:

```xml
<ResourceInclude Source="avares://BookProof.UI/Assets/Icons/BookProof.Icons.axaml" />
```

Example artwork, inside an accessible labeled button:

```xml
<Viewbox Width="18" Height="18">
  <Path Width="24" Height="24"
        Data="{StaticResource BookProof.Icon.Accept}"
        Fill="{x:Null}"
        Stroke="{DynamicResource BookProof.Icon.Foreground}"
        StrokeThickness="1.75" StrokeLineCap="Round" StrokeJoin="Round" />
</Viewbox>
```

The consuming application must define `BookProof.Icon.Foreground` in both theme
dictionaries. The sample name is an integration contract, not an existing app
resource. `themes.json` supplies initial values for normal, muted, selected,
success, danger, warning and disabled brushes. Use theme brushes for hover,
pressed, focus, high-contrast and disabled states; never invert an entire image.
Geometry resource names are `BookProof.Icon.` + PascalCase ID, for example
`ThreeWay`, `PdfSource`, `SystemTheme` and `ApplyNext`.

The two contact sheets use exactly the same paths and demonstrate normal and
semantic colors on light/dark surfaces. The generated PNG reference sheet in
`docs/design/icons/` is a visual direction only; the SVG/Avalonia paths are the
authoritative implementation assets.

## Regenerate and validate

```sh
dotnet run --file scripts/GenerateIcons.cs
dotnet run --file scripts/GenerateIcons.cs -- --check
```

No dependencies or network access. Edit the manifest, not the generated SVG,
sprite, sheets or XAML. `--check` detects missing/stale outputs, duplicate IDs,
duplicate resource keys, unexpected SVG files and malformed XML. It does not
replace Avalonia compilation or manual checks at 16/20/24 px.

## Verified native runtime integration

StudioWindow reads the embedded canonical manifest once and parses one cached
`StreamGeometry` per ID. Every occurrence of that ID reuses the geometry; theme
changes retain the same object. `Path.Stroke` resolves dynamic Studio theme
resources, including foreground/semantic command brushes and `Studio.OnPrimary`
on primary actions. The runtime does not load standalone SVG files into Image
controls and does not use PNG sheets as a sprite. SVG/XAML outputs remain available
for other consumers of the same canonical paths.

The native regression constructs all 92 IDs at 16/20/24 logical pixels, checks
shared StreamGeometry instances/no fill/1.75-unit stroke, and changes Light to Dark
on the existing controls. Every normal stroke changes to the expected foreground
without changing geometry. This verifies the shared-path rendering contract;
command coverage, all interaction states, contrast and OS high contrast remain
separate backlog items.

## Semantic brush roles

Both runtime theme dictionaries define normal (`Studio.Foreground`), muted,
selected (`Studio.SelectedForeground` with `Studio.Selection` background), success,
danger, warning and disabled brushes. Their initial colors match `themes.json`
(selected uses the accent token). `Glyph(id, role)` can explicitly select a role;
ordinary glyphs keep normal foreground. Validation glyphs select warning/danger,
semantic command classes select their existing action colors, and disabled
commands resolve `Studio.Disabled` before returning to their semantic color when
enabled. Roles change brushes, never the cached path.

Native regression compares every role with the manifest in both themes and checks
that a disabled Accept command changes from disabled to success and back. Disabled
colors are separate from ordinary text contrast requirements. THEME-11 checks
runtime contrast in Light and Dark. THEME-10 adds high-contrast Light and Dark
variants, which the OS contrast request selects for System, Light or Dark and
which keep 7:1 text; it also renders every icon at 16, 20 and 24 px at 100, 150
and 200 % in all four themes and requires each path to stay inside its grid.
Source-editor theme integration is covered by completed THEME-03.


## Rendering contract acceptance (THEME-08)

The production [Glyph factory](../../Controls/StudioControls.cs) constructs native
paths from cached geometry. [Studio styles](../../Themes/StudioStyles.axaml)
explicitly set dynamic `Path.Stroke` brushes; a parent's `Foreground` is not
assumed to tint an external SVG/Image. No separate SVG renderer, bitmap mask,
font-icon fallback or raster contact-sheet sprite is required by this path.

The complete 174-check native checkpoint includes all 92 icons at 16/20/24
pixels, shared geometry identity across theme changes, every semantic brush
role, and disabled-to-enabled command transitions. The 92-icon generator check
also passes. This accepts the renderer mechanism already implemented for
THEME-07. Command coverage, DPI/OS high contrast and the complete UI contrast
review retain their own checklist items.
