using Avalonia.Input;

namespace Vipl.BookProof.Shell.Routing;

/// <summary>Localized captions for the studio command catalog and its search box.</summary>
public static class CommandShortcutText
{
    extension( ShortcutConvention platform )
    {
        /// <summary>A shortcut in the platform's notation, for example Ctrl+Shift+P or ⇧⌘P.</summary>
        public string Describe( Key key, ShortcutKeys modifiers )
        {
            var command = modifiers.HasFlag( ShortcutKeys.Command );
            var alt = modifiers.HasFlag( ShortcutKeys.Alt );
            var shift = modifiers.HasFlag( ShortcutKeys.Shift );
            if ( platform.MacOS )
                return ( alt ? ShellText.ShortcutMacOption : "" ) + ( shift ? ShellText.ShortcutMacShift : "" ) + ( command ? ShellText.ShortcutMacCommand : "" ) + key;
            return ( command ? ShellText.ShortcutControlPrefix : "" ) + ( alt ? ShellText.ShortcutAltPrefix : "" ) + ( shift ? ShellText.ShortcutShiftPrefix : "" ) + key;
        }

        public string CommandSearchShortcuts
        {
            get
            {
                var palette = ControlsText.Format( ShellText.ShortcutAlternatives, platform.Describe( Key.P, ShortcutKeys.Command | ShortcutKeys.Shift ), Key.F1 );
                var alternatives = platform.MacOS ? palette : ControlsText.Format( ShellText.ShortcutAlternatives, platform.Describe( Key.Q, ShortcutKeys.Command ), palette );
                return ControlsText.Format( ShellText.ShortcutAlternatives, platform.Describe( Key.K, ShortcutKeys.Command ), alternatives );
            }
        }
    }
}
