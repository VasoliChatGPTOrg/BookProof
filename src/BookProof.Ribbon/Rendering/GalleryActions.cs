using Avalonia.Controls;
using Vipl.BookProof.UI.Diagnostics;
using Vipl.BookProof.UI.Themes;
using static Vipl.BookProof.UI.Controls.StudioControls;

namespace Vipl.BookProof.Ribbon.Rendering;

public sealed class GalleryActions( EventWork events, Func<string, string?> unavailable, Action clearPreview, Func<string, Task> execute )
{
    /// <summary>An action row of an expanded gallery: its glyph and label, enabled by the command's real availability.</summary>
    public Button Create( string id, string title, string icon, Flyout flyout ) =>
        Create( id, title, flyout, Row( Glyph( icon ), Text( title ) ) );

    public Button Create( string id, string title, Flyout flyout, Control content )
    {
        var button = new Button
        {
            Tag = id,
            Content = content,
            IsEnabled = unavailable( id ) is null,
            Classes = { StudioClasses.Command, StudioClasses.GalleryListAction }
        };
        Describe( button, title );
        button.Click += ( _, _ ) => events.Start( async () =>
        {
            clearPreview();
            flyout.Hide();
            await execute( id );
        } );
        return button;
    }
}
