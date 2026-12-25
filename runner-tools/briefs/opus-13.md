# Opus-13: everything without a mouse, readable for everybody (stabilization)

Read `stabilization.md` first. Your area: the desktop window as a whole, #191. Modules: `Shell`, `Ribbon`, `UI`, dialogs, themes, `StudioWindow` shell parts. (Phones and tablets belong to Opus-2.)

- **Keyboard only.** Walk every workspace, ribbon tab, panel, menu and dialog with Tab, arrows, Enter, Space, Escape, F6, the access keys and the shortcuts. The focus is always visible, never trapped, goes back to where it came from, and its order follows the picture. Every command that the mouse can reach has a way with the keyboard.
- **Screen reader.** For every control that takes part: name, role, state and value in the automation tree as a listener needs them, changes of the state that are announced, no icon without a name, no name that repeats the type. Make a check that walks all workspaces and dialogs instead of samples, if there is none yet.
- **Sight.** The four themes and the two high-contrast variants, scaling of 100, 150 and 200 %, a window of 1024 x 700 and one of 2560 x 1440, larger interface text: nothing cut, nothing overlapped, contrast of text at least 4.5 to 1 measured on the pictures, state never shown by colour alone.
- **Windows.** Several windows, panels in windows of their own, two screens with different scaling (`scripts/native-desktop.cjs` shows how a real window system runs here), closing in any order, restoring after a restart, a screen that is gone.
