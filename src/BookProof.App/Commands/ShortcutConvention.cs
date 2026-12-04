using Avalonia.Input;

namespace Vipl.BookProof.App.Commands;

/// <summary>
/// The platform's command key and shortcut notation: Cmd (Meta) written with ⌥⇧⌘ symbols on macOS, and Ctrl written as
/// Ctrl+, Alt+ and Shift+ elsewhere. Commands react only to the platform's command key, so Ctrl keeps its macOS text
/// editing meaning and the Windows key never runs a command.
/// </summary>
internal sealed record ShortcutConvention( bool MacOS )
{
    internal static ShortcutConvention Current { get; } = new( OperatingSystem.IsMacOS() );

    internal KeyModifiers CommandKey => MacOS ? KeyModifiers.Meta : KeyModifiers.Control;

    internal bool IsCommand( KeyModifiers modifiers ) => modifiers.HasFlag( CommandKey );

    /// <summary>Whether a key asks for undo or redo: the command key without Alt, with Z, Shift+Z or Y; <paramref name="redo"/> tells which.</summary>
    internal bool IsHistoryKey( KeyModifiers modifiers, Key key, out bool redo )
    {
        redo = key == Key.Y || modifiers.HasFlag( KeyModifiers.Shift );
        return IsCommand( modifiers ) && !modifiers.HasFlag( KeyModifiers.Alt ) && key is ( Key.Z or Key.Y );
    }

    /// <summary>A shortcut in the platform's notation, for example Ctrl+Shift+P or ⇧⌘P.</summary>
    internal string Describe( Key key, ShortcutKeys modifiers )
    {
        var command = modifiers.HasFlag( ShortcutKeys.Command );
        var alt = modifiers.HasFlag( ShortcutKeys.Alt );
        var shift = modifiers.HasFlag( ShortcutKeys.Shift );
        if ( MacOS )
            return ( alt ? UiText.ShortcutMacOption : "" ) + ( shift ? UiText.ShortcutMacShift : "" ) + ( command ? UiText.ShortcutMacCommand : "" ) + key;
        return ( command ? UiText.ShortcutControlPrefix : "" ) + ( alt ? UiText.ShortcutAltPrefix : "" ) + ( shift ? UiText.ShortcutShiftPrefix : "" ) + key;
    }

    internal string CommandSearchShortcuts
    {
        get
        {
            var palette = Describe( Key.P, ShortcutKeys.Command | ShortcutKeys.Shift );
            var alternatives = MacOS ? palette : UiText.Format( UiText.ShortcutAlternatives, Describe( Key.Q, ShortcutKeys.Command ), palette );
            return UiText.Format( UiText.ShortcutAlternatives, Describe( Key.K, ShortcutKeys.Command ), alternatives );
        }
    }
}
