---
name: avalonia-coding-style
description: Apply the user's Avalonia conventions when implementing or reviewing C#, AXAML, controls, dialogs, themes, and desktop workflows. Covers Avalonia properties, styling, accessibility, UI threading, and preserving workspace state.
---

# Avalonia coding style

Apply the general and C# coding styles when available. Inspect the existing AXAML, resource dictionaries, control ownership, and startup composition before choosing where a change belongs.

## Controls and state

- Use the Avalonia property system when a control exposes bindable or styleable state. Keep styled property wrappers on `GetValue` and `SetValue`, and where the project generates registrations and wrappers from attributed partial properties, declare new styled properties that way instead of writing them by hand. Use a direct property or an ordinary CLR property only where its semantics fit. `field` is suitable for ordinary C# backing storage.
- Keep AXAML or reusable controls responsible for visual structure and binding. Keep document and business rules with their C# owners. Reuse existing view models, commands, and composition patterns where they fit. Keep attached handlers and subscriptions tied to the appropriate control or window lifetime.
- Inject view models, application services and dialog or storage adapters from the startup composition into windows and owners. Keep controls, visual trees and their handlers out of the container because they belong to one window and the UI thread. Pass the owning window or `TopLevel` to dialog and picker services per call, or create them in the window's scope, so no service keeps a stale owner.
- Keep UI state and control mutation on the UI thread. Use asynchronous I/O and move expensive independent work away from the dispatcher. Snapshot the input first, cancel superseded operations, then apply current results on the UI thread. Confirm the view or window is still valid when work completes.
- Preserve focus, selection, caret, scroll position, and unsaved edits while refreshing or switching views. Keep visual defaults at a priority that allows a binding, explicit setting, or saved user preference to win.

## Theming and usability

- Put shared colors, brushes, typography, spacing, and dialog geometry in AXAML resources. Use resource keys with `DynamicResource` where values should follow theme changes. Use typed startup options for configurable main-window defaults where the application already supports them.
- Use existing light and dark theme roles and recolorable icons. Check normal, hover, selected, disabled, and focused states as applicable. Convey meaningful status with text or another cue as well as color.
- Put user-visible labels, help text, and errors in the localization catalog. Give icon-only actions accessible names and tooltips. Keep related keyboard navigation and focus behavior consistent across main and floating windows.
- Check the changed behavior through the normal application shell. Cover the theme, keyboard, window, and state transitions that the change affects. Follow the project's test and build cadence.
