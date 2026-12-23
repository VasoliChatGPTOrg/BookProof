namespace Vipl.BookProof.Navigation;

/// <summary>
/// The contents in front of the text (#414), at the picker of the Reading ribbon or at the bar of the clean screen. The list is made anew for each opening, so a closed
/// one follows nothing.
/// </summary>
public sealed class ContentsFlyout : Flyout
{
    public ContentsFlyout( IBookNavigationHost host, ReadingContents contents )
    {
        ContentsList? list = null;
        Opening += ( _, _ ) =>
        {
            list = new( host, contents, Hide );
            contents.Changed += list.Show;
            list.Show();
            Content = new Grid
            {
                RowDefinitions = new( "Auto,*" ),
                Classes = { StudioClasses.ContentsFlyout },
                Children = { list.Heading, At( list.Body, 1 ) }
            };
        };
        Opened += ( _, _ ) => list?.FocusEntry();
        Closed += ( _, _ ) =>
        {
            if ( list is null )
                return;
            contents.Changed -= list.Show;
            ( Content, list ) = ( null, null );
        };
    }
}
