using Avalonia.Input;

namespace Vipl.BookProof.App.Commands;

/// <summary>Localized captions for the studio command catalog and its search box.</summary>
internal static class CommandShortcutText
{
    extension( ShortcutConvention platform )
    {
        /// <summary>A shortcut in the platform's notation, for example Ctrl+Shift+P or ⇧⌘P.</summary>
        internal string Describe( Key key, ShortcutKeys modifiers )
        {
            var command = modifiers.HasFlag( ShortcutKeys.Command );
            var alt = modifiers.HasFlag( ShortcutKeys.Alt );
            var shift = modifiers.HasFlag( ShortcutKeys.Shift );
            if ( platform.MacOS )
                return ( alt ? UiText.ShortcutMacOption : "" ) + ( shift ? UiText.ShortcutMacShift : "" ) + ( command ? UiText.ShortcutMacCommand : "" ) + key;
            return ( command ? UiText.ShortcutControlPrefix : "" ) + ( alt ? UiText.ShortcutAltPrefix : "" ) + ( shift ? UiText.ShortcutShiftPrefix : "" ) + key;
        }

        internal string CommandSearchShortcuts
        {
            get
            {
                var palette = platform.Describe( Key.P, ShortcutKeys.Command | ShortcutKeys.Shift );
                var alternatives = platform.MacOS ? palette : UiText.Format( UiText.ShortcutAlternatives, platform.Describe( Key.Q, ShortcutKeys.Command ), palette );
                return UiText.Format( UiText.ShortcutAlternatives, platform.Describe( Key.K, ShortcutKeys.Command ), alternatives );
            }
        }
    }
}
