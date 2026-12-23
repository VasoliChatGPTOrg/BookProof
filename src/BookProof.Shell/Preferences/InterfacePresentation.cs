using Vipl.BookProof.Preferences;

namespace Vipl.BookProof.Shell.Preferences;

/// <summary>
/// Gives the application the direction and the font of the interface language (#521). The themes read both as resources, so
/// windows, dialogs and menus follow them, while the book, its source and its scans keep a direction of their own.
/// </summary>
public static class InterfacePresentation
{
    /// <summary>The direction that the themes give every window and pop-up.</summary>
    private const string DirectionResource = "Studio.Interface.Direction";

    /// <summary>The interface font of the control themes.</summary>
    private const string FontResource = "ContentControlThemeFontFamily";

    public static void Apply( Application application, InterfaceLocale locale )
    {
        application.Resources[ DirectionResource ] = locale.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        // The bundled font is the theme's own choice, so only another script replaces it.
        if ( InterfaceFonts.Installed( locale.Script ) is null )
        {
            application.Resources.Remove( FontResource );
        }
        else
        {
            application.Resources[ FontResource ] = InterfaceFonts.Family( locale.Script );
        }
    }
}
