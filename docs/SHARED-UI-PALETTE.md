# Shared UI palette

Studio application colors come from `StudioStyles.axaml`. Its Light/Dark
resource dictionaries define shell surfaces, text, muted/disabled/semantic roles,
selection, source syntax, primary-action background and foreground. Controls use
dynamic resources so live appearance changes do not leave the old brush behind.
Menus and native input controls use the application Fluent theme alongside the
Studio roles. Source status, validation errors and editor overlays share the
same semantic brushes.

The remaining literal UI colors have been removed from primary buttons, style
validation errors, style-preview borders and detached docking headers. The real
unsaved-project dialog and component-owned floating windows now participate in
Studio window styling. This themes the existing docking component; integration
of full tool-window docking into Studio retains its own WORK checklist items.

## Document colors

Document/source appearance is separate data. The preview card in the named-style
dialog uses shared `Studio.Document.LightPaper`, `LightEdge` and inherited
`LightInk` resources, retaining a stable paper reference in both application
themes. Explicit author text/highlight colors continue to control the sample;
theme switching cannot rewrite the style candidate or generated CSS. An empty
color field remains inherited and does not gain a CSS declaration.

The faithful scan canvas uses shared `Studio.Document.ScanPaper`. PDF night
conversion remains a display-only image operation with its independent palette.
Author CSS color parsing, CSS color examples/placeholders, and transparent
absence of paint are not application-chrome color literals.

## Verification

Native checks switch Light/Dark with the same live controls and compare primary
brush roles, style-error color, preview paper/edges, author text/highlight colors
and unchanged candidate CSS. They retain pending book drafts/resource bytes.
A real floating component window and unsaved-project modal change surfaces,
foreground and header brushes together, preserve content instances and redock
correctly on close. Existing style-editor/ribbon/theme regressions remain part
of the relevant acceptance suite.

Native style-dialog examples: [Light](design/implementation/shared-style-palette-light.png)
and [Dark](design/implementation/shared-style-palette-dark.png).
