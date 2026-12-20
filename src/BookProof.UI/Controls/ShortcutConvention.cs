using Avalonia.Input;

namespace Vipl.BookProof.UI.Controls;

/// <summary>
/// The platform's command key, shared by the command router and editors with their own history. Ctrl keeps its
/// macOS text editing meaning and the Windows key never runs a command.
/// </summary>
public sealed record ShortcutConvention( bool MacOS )
{
    public static ShortcutConvention Current { get; } = new( OperatingSystem.IsMacOS() );

    public KeyModifiers CommandKey => MacOS ? KeyModifiers.Meta : KeyModifiers.Control;

    public bool IsCommand( KeyModifiers modifiers ) => modifiers.HasFlag( CommandKey );

    /// <summary>Whether a key asks for undo or redo: the command key without Alt, with Z, Shift+Z or Y; <paramref name="redo"/> tells which.</summary>
    public bool IsHistoryKey( KeyModifiers modifiers, Key key, out bool redo )
    {
        redo = key == Key.Y || modifiers.HasFlag( KeyModifiers.Shift );
        return IsCommand( modifiers ) && !modifiers.HasFlag( KeyModifiers.Alt ) && key is Key.Z or Key.Y;
    }
}
