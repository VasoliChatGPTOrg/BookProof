namespace Vipl.BookProof.App.Tests;

public sealed partial class ReadingChecks
{
    // #750. A search result is a jump, just like a heading or a note. Searching does not edit either chapter.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "Reading Back returns from a rendered search across chapters and keeps the query" ) ]
    public void ReturnFromSearch()
    {
        const string query = "Target inline anchor";
        var ( studio, book ) = OpenEditNavigationRevision();
        var original = Snapshot( book );
        Execute( studio, "workspace-reading", "view-design", "read-first", "focus-find" );
        Settle( studio );
        Assert.Equal( "book.xhtml", studio.State.ActivePath );
        Find<ComboBox>( studio, "StudioFindRepresentation" ).SelectedIndex = 1;
        RunFind( studio, query, 1 );
        Execute( studio, "find-next" );
        Settle( studio );
        Assert.Equal( "second.xhtml", studio.State.ActivePath );
        Execute( studio, "contents-back" );
        Settle( studio );
        Assert.Equal( "book.xhtml", studio.State.ActivePath );
        Assert.Equal( query, Find<TextBox>( studio, "StudioFind" ).Text );
        Execute( studio, "contents-forward" );
        Settle( studio );
        Assert.Equal( "second.xhtml", studio.State.ActivePath );
        Assert.True( Preserved( studio.Session.Project.After!, original ) );
        SaveCapture( studio, "win19-750-reading-search-result.png" );
        studio.CloseTestSession();
    }
}
