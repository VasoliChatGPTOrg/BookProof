# Design asset validation

Date: 2026-11-14. This records the original asset commit, `fc2c69c`; it does not
mark illustrated application features as implemented. Current runtime evidence
is tracked in [COMPLETED.md](COMPLETED.md) and the root [verification log](../../VALIDATION.md).

Checks performed for the asset commit:

- `python3 scripts/generate_icons.py --check`: 92 icons, reproducible SVG/XAML/
  sprite output and both contact sheets, with no duplicate IDs/resource keys.
- Parsed all 96 generated files as XML and individually parsed SVG paths to check
  24 × 24 canvas bounds including stroke clearance.
- Rendered and visually inspected light/dark contact sheets. Both use identical
  geometry and differ only in colors from themes.json.
- Normal/muted/accent/success/danger/warning tokens have at least 4.5:1 contrast
  against their contact-sheet backgrounds. Actual controls/backgrounds require
  separate integration checks. Disabled color is not a status text color.
- Decoded all nine PNG files and copied generated images without modification.
- Checked local links in the root README, design catalog, feature list, and icon
  README.
- The initial backlog contained 188 unchecked tasks with unique stable IDs.
- `git diff --check` reported no whitespace errors.

The .NET SDK was unavailable at that original checkpoint, so XAML was validated
as XML rather than compiled then. A task-local SDK was subsequently installed;
the new application has since been built and tested. Application behavior and
icon/theme integration must be assessed from current implementation evidence,
not from this historical asset-only check.

Basic asset regeneration uses only the Python standard library. One-off geometry
and rendering checks used svgpathtools and CairoSVG in the working directory;
they are not project build/runtime dependencies.
