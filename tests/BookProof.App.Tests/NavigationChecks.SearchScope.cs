using Avalonia.Automation;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Tests;

public sealed partial class NavigationChecks
{
    // #747. Both books contain the word. Opening Search Everywhere must leave the revision-only Find session intact.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "Global search explains a disabled command on keyboard focus without replacing the book search or editing either book" ) ]
    public void CommandSearchKeepsBookSearch()
    {
        const string word = "orchard";
        const string chapter = "<p>Inside the orchard.</p>";
        const string command = "open-link-target";
        var studio = OpenBooks( TwoChapterBook( chapter, "<p>Original</p>" ), TwoChapterBook( chapter, "<p>Revision</p>" ), "edit" );
        var ( original, revision ) = SnapshotBooks( studio );
        var other = AppendToDraft( studio, "second.xhtml", "<!-- unrelated -->" );
        var draft = other.Draft;
        var history = studio.Session.HistoryCount;
        PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", word, 1 );
        RunFind( studio, word, 1 );
        var results = Find<ListBox>( studio, "StudioFindResults" );
        AssertBookSearch();

        Assert.Single( studio.SearchCommandsFor( RibbonText.RibbonSearchPanel ), match => match.Id == "focus-find" );
        var ( search, palette ) = FindPlacesInPalette( studio, SearchCategory.Actions, command );
        Dispatcher.UIThread.RunJobs();
        Assert.True( palette.Query.IsKeyboardFocusWithin );
        var owner = TopLevel.GetTopLevel( palette )!;
        KeyStroke( owner, Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null );
        Assert.True( palette.Results.IsKeyboardFocusWithin );
        Assert.Equal( 0, palette.Results.SelectedIndex );
        var selected = Assert.IsType<CommandMatch>( palette.Results.SelectedItem );
        Assert.Equal( command, selected.Id );
        var reason = Assert.IsType<string>( selected.DisabledReason );
        Assert.Equal( studio.CommandUnavailable( command ), reason );
        Assert.Equal( reason, AutomationProperties.GetHelpText( palette.Results ) );
        Assert.Equal( reason, Find<TextBlock>( palette, "CommandHint" ).Text );
        KeyStroke( owner, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null );
        Assert.Same( palette, studio.ActiveCommandPalette );
        SaveCapture( Assert.IsType<Window>( owner, exactMatch: false ), "win19-747-disabled-command.png" );
        // The press closes the window of the palette, so there is no owner left for the release.
        owner.KeyPress( Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null );
        Pump( search );

        AssertBookSearch();
        Execute( studio, "find-next" );
        Assert.Equal( word, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].SelectedText );
        Assert.Equal( history, studio.Session.HistoryCount );
        Assert.True( other.Modified && other.Draft == draft );
        Assert.True( Preserved( studio.Session.Project.Before!, original ) && Preserved( studio.Session.Project.After!, revision ) );
        studio.CloseTestSession();
        return;

        void AssertBookSearch()
        {
            Assert.Equal( word, Find<TextBox>( studio, "StudioFind" ).Text );
            Assert.Equal( 1, Find<ComboBox>( studio, "StudioFindScope" ).SelectedIndex );
            var hit = Assert.Single( results.Items.OfType<FindPanelResult>() );
            Assert.True( hit.Target is SourceSearchMatch { Document: { Side: BookSide.Revision, Path: "book.xhtml" } } );
        }
    }
}
