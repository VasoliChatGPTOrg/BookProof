using Avalonia.Styling;

namespace Vipl.BookProof.UI.Themes;

/// <summary>
/// A module that owns dialogs or controls states their looks and geometry in its own styles. The host adds them after the
/// shared styles and before <see cref="StudioStates"/>, so a module's interface looks the same in every host.
/// </summary>
public interface IStyledModule
{
    /// <summary>A new instance of the module's styles; the host owns it.</summary>
    Styles CreateStyles();
}
