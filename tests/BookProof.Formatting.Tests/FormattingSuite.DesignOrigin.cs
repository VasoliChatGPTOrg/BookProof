using Xunit;

namespace Vipl.BookProof.Formatting.Tests;

public sealed partial class FormattingSuite
{
    // Issue #258 (5e9aa6df): the styling the book had before its first design is restored even after a project
    // save, keeping later text edits and the author's own stylesheet.
    [ Fact( DisplayName = "Restoring the original design returns the pre-design styling after a project save while keeping later text edits and an author stylesheet" ) ]
    public async Task OriginalDesign()
    {
        var ( book, session ) = await ContentsSession();
        book.Resources[ "author.css" ] = [ .. "p { color: #7a2e1f; font-size: 1.1em; }"u8 ];
        await book.ReplaceDocumentSourceAsync( "a.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title><link rel='stylesheet' type='text/css' href='author.css'/></head><body><h1>A</h1><p id='detail'>Detail</p></body></html>", ct: TestContext.Current.CancellationToken );
        await session.ChangeBookThemeAsync( new( BookThemeOperation.Apply, BookThemes.Presets[ 2 ] ), ct: TestContext.Current.CancellationToken );
        await session.ChangeBookThemeAsync( new( BookThemeOperation.Apply, BookThemes.Presets[ 3 ] ), ct: TestContext.Current.CancellationToken );
        Assert.True( BookDesignOrigin.IsAvailable( session.Project.After! ), "The original styling was not recorded" );
        var reopened = await Book.LoadBytesAsync( "saved.epub", await session.Project.After!.ExportBytesAsync( ct: TestContext.Current.CancellationToken ), ct: TestContext.Current.CancellationToken );
        var later = new EditingSession( new ReviewProject
        {
            After = reopened
        } );
        await reopened.ReplaceDocumentSourceAsync( "b.xhtml", reopened.GetDocumentSource( "b.xhtml" ).Replace( "Section", "Edited section" ), ct: TestContext.Current.CancellationToken );
        await later.RestoreOriginalDesignAsync( ct: TestContext.Current.CancellationToken );
        var restored = later.Project.After!;
        Assert.True( !BookDesignOrigin.IsAvailable( restored )
            && restored.GetDocumentSource( "b.xhtml" ).Contains( "Edited section" )
            && restored.GetDocumentSource( "a.xhtml" ).Split( "<link" ).Length == 2
            && restored.GetDocumentSource( "a.xhtml" ).Contains( "author.css" )
            && restored.Resources[ "author.css" ].SequenceEqual( book.Resources[ "author.css" ] )
            && restored.Resources.Keys.ToHashSet().SetEquals( book.Resources.Keys ),
            "Restoring did not bring back the pre-design styling or lost a later edit: " + restored.GetDocumentSource( "a.xhtml" ) );
        await later.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( BookDesignOrigin.IsAvailable( later.Project.After! ), "Undo did not bring the design back" );
    }
}
