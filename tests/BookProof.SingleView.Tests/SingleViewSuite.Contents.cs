using System.Text;
using Vipl.BookProof.App;
using Vipl.BookProof.BookModel;
using Vipl.BookProof.Core;
using Vipl.BookProof.Navigation;
using Vipl.BookProof.UI.Controls;
using static Vipl.BookProof.View.TestFixtures.FingerGestures;

namespace Vipl.BookProof.SingleView.Tests;

// #414 ("Adaptive drawer on tablets/phones, no permanent panel in clean mode") and #436 ("three+ levels, scroll/keyboard/touch").
internal sealed partial class SingleViewSuite
{
    private const int Sections = 20;

    internal void ContentsByTouch( int width, int height )
    {
        TouchTest( width,
            height,
            true,
            ( view, _, studio ) =>
    {
        LoadSections( studio );
        Await( studio.ExecuteAsync( "workspace-reading" ) );
        Await( studio.ExecuteAsync( "reading-clean" ) );
        Settle( view );
        PressOnBar( view, studio, BookNavigationCommands.Book );
        var contents = studio.CleanContents.Shown!;
        var list = studio.CleanContents.View!.Entries.List;
        Assert.True( list.IsKeyboardFocusWithin, "The contents ask for the keyboard" );
        // They reach from the top of the view to the bar, and beside them the page can still be touched.
        var ( drawer, bar ) = ( OnScreen( contents ), OnScreen( CleanReadingBarOf( studio ) ) );
        Assert.True( drawer.TopLeft == default && drawer.Right < width - StudioLayout.Number( "Target.Minimum", studio ) && drawer.Bottom <= bar.Top && drawer.Bottom > bar.Top - bar.Height,
            $"The contents stand at {drawer} above the bar at {bar}" );
        CheckReport( view );
        CheckTargets( contents );
        report?.Add( view, $"single-view-contents-{width}-{height}", "single-view", "light" );

        // The mark in front of the chapter folds its sections and opens them, and the page stays where it is.
        var design = studio.Views[ BookSide.Revision ].DesignScroll!;
        Fold();
        Assert.Equal( 1, list.ItemCount );
        Fold();
        Assert.True( list.ItemCount == Sections + 1 && studio.CleanContents.Shown is not null && design.Offset.Y == 0 );

        // A finger that moves scrolls the list, and one that taps goes to the section. On the phone on its side it taps near the place where it began to move, and the platform reports no tap then.
        // The list does not glide on under the finger here.
        ScrollViewer.SetIsScrollInertiaEnabled( list, false );
        Slide( view, OnScreen( list ).Center + new Point( 0, OnScreen( list ).Height / 4 ), new( 0, - 120 ) );
        Settle( view );
        Assert.True( studio.CleanContents.Shown is not null && list.GetVisualDescendants().OfType<ScrollViewer>().First().Offset.Y > 0, "The list did not scroll" );
        Go( list, "Section 9" );
        Assert.True( studio.CleanReading && studio.CleanContents.Shown is null, "The contents stay in front of the page" );
        CheckShown( "Section 9" );

        // Outside the clean screen the same list stands in the book panel, which is the only one that a phone shows.
        Await( studio.ExecuteAsync( "reading-clean" ) );
        Await( studio.ExecuteAsync( BookNavigationCommands.Book ) );
        Settle( view );
        var panel = studio.GetVisualDescendants().OfType<ListBox>().Single( shown => shown.Name == "StudioContentsList" );
        CheckTargets( panel );
        Go( panel, "Section 7" );
        Assert.True( panel.IsEffectivelyVisible, "The panel closed with the choice" );
        CheckShown( "Section 7" );
        return;

        void Fold()
        {
            Tap( view, OnScreen( list.GetVisualDescendants().OfType<ListBoxItem>().First().GetVisualDescendants().OfType<Button>().Single() ).Center );
            Settle( view );
        }

        void Go( ListBox entries, string section )
        {
            var row = entries.Items.OfType<ListBoxItem>().Single( item => item.Tag is ContentsTarget target && target.Label == section );
            entries.ScrollIntoView( row );
            Settle( view );
            Tap( view, OnScreen( row ).Center );
            Await( studio.WhenIdleAsync() );
            Settle( view );
        }

        void CheckShown( string section )
        {
            var ( page, heading ) = ( OnScreen( studio.Views[ BookSide.Revision ].DesignScroll! ), OnScreen( Paragraph( studio.Views[ BookSide.Revision ].DesignScroll!, section ) ) );
            Assert.True( Math.Abs( heading.Top - page.Top ) < 2, $"{section} stands at {heading.Top} of a page from {page.Top} to {page.Bottom}" );
        }
    } );
    }

    /// <summary>The demo with sections in its only chapter, which the contents name below it.</summary>
    private static void LoadSections( StudioWindow studio )
    {
        var book = studio.Session.Project.After!;
        var sections = Enumerable.Range( 1, Sections ).Select( number => ( Id: "section" + number, Title: "Section " + number ) ).ToArray();
        Rewrite( "book.xhtml",
            "</body>",
            string.Concat( sections.Select( section => $"<h2 id='{section.Id}'>{section.Title}</h2>" + string.Concat( Enumerable.Repeat( "<p>The section goes on for some lines, so that the next one begins on another screen.</p>", 12 ) ) ) ) );
        Rewrite( "nav.xhtml", "</li>", "<ol>" + string.Concat( sections.Select( section => $"<li><a href='book.xhtml#{section.Id}'>{section.Title}</a></li>" ) ) + "</ol>" );
        var changed = Task.Run( async () => await Book.LoadBytesAsync( book.Name, await book.ExportBytesAsync() ) );
        Await( changed );
        Await( studio.LoadBookAsync( BookSide.Revision, changed.Result ) );
        return;

        void Rewrite( string path, string before, string added )
        {
            var source = book.GetResourceSource( path );
            book.Resources[ path ] = [ .. Encoding.UTF8.GetBytes( source.Insert( source.IndexOf( before, StringComparison.Ordinal ), added ) ) ];
        }
    }
}
