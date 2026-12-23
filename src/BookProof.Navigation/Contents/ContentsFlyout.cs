namespace Vipl.BookProof.Navigation;

/// <summary>
/// The contents that open at the picker of the Reading ribbon, in front of the text (#414). The list is made anew for each opening, so a closed one follows nothing.
/// </summary>
public sealed class ContentsFlyout : Flyout
{
    public ContentsFlyout( IBookNavigationHost host, ReadingContents contents )
    {
        ContentsList? list = null;
        // A standard flyout focuses its first field, and on a tablet the filter would bring up the keyboard.
        ShowMode = FlyoutShowMode.Transient;
        Opening += ( _, _ ) =>
        {
            list = new( host, contents, Hide );
            contents.Changed += list.Show;
            list.Show();
            // A phone on its side is lower than the list, and there the flyout takes the whole height.
            var room = TopLevel.GetTopLevel( Target )?.Bounds.Height ?? double.PositiveInfinity;
            Content = new Grid
            {
                RowDefinitions = new( "Auto,*" ),
                MaxHeight = Math.Min( StudioLayout.Number( "Contents.FlyoutHeight" ), room - StudioLayout.Number( "Contents.FlyoutFrame" ) ),
                Classes = { StudioClasses.ContentsFlyout },
                Children = { list.Heading, At( list.Body, 1 ) }
            };
        };
        Opened += ( _, _ ) => list?.FocusEntry( FocusMethod( Target ) );
        Closed += ( _, _ ) =>
        {
            if ( list is null )
                return;
            contents.Changed -= list.Show;
            ( Content, list ) = ( null, null );
        };
    }
}
