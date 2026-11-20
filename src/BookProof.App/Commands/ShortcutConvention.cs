using Avalonia.Input;

namespace BookProof.App.Commands;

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

    /// <summary>The command search shortcuts: Ctrl+Q or Ctrl+Shift+P, and only ⇧⌘P on macOS, where Cmd+Q quits.</summary>
    internal string CommandSearchShortcuts => MacOS ? Describe( Key.P, ShortcutKeys.Command | ShortcutKeys.Shift )
        : UiText.Format( UiText.ShortcutAlternatives, Describe( Key.Q, ShortcutKeys.Command ), Describe( Key.P, ShortcutKeys.Command | ShortcutKeys.Shift ) );
}
