# Application brand mark

The canonical mark is [bookproof.svg](../src/BookProof.App/Assets/Brand/bookproof.svg).
It is separate from the generated action-icon catalog. The title bar displays its
vector path rather than a font glyph, so the mark does not depend on the installed
fonts. The adjacent BookProof label provides the accessible application name;
the decorative mark is excluded from the normal accessibility tree.

`BrandMark` loads the asset's named path into native Avalonia geometry, using the
canonical 24-unit view box and even-odd fill rule. This deliberately supports the
brand asset's single path, rather than acting as a general SVG renderer. The
standalone SVG includes the light badge and remains usable outside the app.

Runtime colors use dedicated dynamic resources, independent of command-icon
foregrounds. Existing controls update when the application theme changes.

| Theme | Badge | Mark | Mark/badge contrast | Badge/workspace contrast |
|---|---|---|---:|---:|
| Light | `#0057CC` | `#FFFFFF` | 6.49:1 | 5.79:1 |
| Dark | `#80B4FF` | `#171B22` | 8.13:1 | 8.13:1 |

The native headless check exercises Light/Dark/Light transitions, actual rendered
brushes, geometry identity, accessibility treatment, and 16/20/24/26-pixel sizing.
The action-icon generator's check separately verifies that its 92-icon catalog
has not changed. General high-contrast and DPI coverage remains in THEME-10.
