namespace Vipl.BookProof.App.Tests;

public sealed partial class ReadingChecks
{
    // #750. The ribbon can reveal Find during clean reading. Its temporary search must not replace the one in the dock.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaTheory( DisplayName = "Escape restores the reading panels and Find settings even after a temporary search" ) ]
    [ InlineData( "Kant", false ) ]
    [ InlineData( "", true ) ]
    public void RestoresReadingSearch( string previous, bool restorePanelsEarly )
    {
        var studio = OpenRevisionSource( AnnotatedSource );
        ResizeStudio( studio, 1440 );
        Execute( studio, "view-design", "workspace-reading", "focus-find" );
        var query = Find<TextBox>( studio, "StudioFind" );
        var scope = Find<ComboBox>( studio, "StudioFindScope" );
        var results = Find<ListBox>( studio, "StudioFindResults" );
        var matchCase = Find<MenuItem>( studio, "StudioFindMatchCase" );
        matchCase.IsChecked = true;
        RunFind( studio, previous, 0 );
        Settle( studio );
        Assert.True( query.IsEffectivelyVisible );
        var panels = ( studio.LeftHost.IsVisible, studio.InspectorHost.IsVisible, studio.BottomHost.IsVisible );
        var matches = results.ItemCount;

        Execute( studio, "reading-clean" );
        Assert.False( query.IsEffectivelyVisible );
        if ( restorePanelsEarly )
        {
            Execute( studio, "maximize-editor" );
            Assert.False( studio.EditorMaximized );
        }
        matchCase.IsChecked = false;
        RunFind( studio, "sublime", 1 );
        Assert.Equal( "sublime", query.Text );
        studio.KeyPress( Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null );
        Settle( studio );

        Assert.False( studio.CleanReading );
        Assert.False( studio.EditorMaximized );
        Assert.Equal( panels, ( studio.LeftHost.IsVisible, studio.InspectorHost.IsVisible, studio.BottomHost.IsVisible ) );
        Assert.True( query.IsEffectivelyVisible );
        Assert.Equal( previous, query.Text );
        Assert.Equal( 0, scope.SelectedIndex );
        Assert.True( matchCase.IsChecked );
        Assert.Equal( matches, results.ItemCount );
        if ( !restorePanelsEarly )
        {
            SaveCapture( studio, "win19-750-restored-find.png" );
        }
        CloseFollowingBook( studio );
    }

    // #750. Even two revisions with the same chapter paths own different searches.
    [ AvaloniaFact( DisplayName = "Leaving clean reading cannot restore another book's query" ) ]
    public void ReplacingBookRetiresReadingSearch()
    {
        var studio = OpenRevisionSource( AnnotatedSource );
        Execute( studio, "view-design", "workspace-reading" );
        RunFind( studio, "Kant", 0 );
        Execute( studio, "reading-clean" );
        Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
        RunFind( studio, "judgement", 0 );
        Execute( studio, "reading-clean" );
        Assert.False( studio.CleanReading );
        Assert.Equal( "judgement", Find<TextBox>( studio, "StudioFind" ).Text );
        CloseFollowingBook( studio );
    }
}
