using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Vipl.BookProof.Core;
using Vipl.BookProof.RichContent.Localization;
using Vipl.BookProof.UI.Diagnostics;
using Vipl.BookProof.UI.Localization;
using Vipl.BookProof.View.TestFixtures;
using Xunit;

namespace Vipl.BookProof.RichContent.Tests;

// Issue #467 ("notes/index/bibliography", "linked document locations", "original editor controls"). The Index pane lists the terms of the
// book beside the text. Its checks run without the application; the GUI suite shows the pane in the workspace.
public sealed partial class RichContentSuite
{
    private const string MarkedTerms = "<p xmlns:epub='http://www.idpf.org/2007/ops'>A <span id='i1' epub:type='index-term'>zebra</span> and a second <span id='i2' epub:type='index-term'>zebra</span>. An Apple.</p>";

    private sealed class IndexCase : IIndexHost, IDisposable
    {
        private readonly CommandWorkspace _workspace;

        internal IndexCase( CommandWorkspace workspace )
        {
            Application.Current!.Styles.Add( new RichContentModule().CreateStyles() );
            _workspace = workspace;
            Events = new( error => workspace.Log.Add( "failed " + error.Message ) );
            NameScope names = new();
            Pane = new( this, names );
            Window = new( Pane.Content, names, "StudioIndex", Events.WhenIdle );
        }

        internal IndexPanel Pane { get; }

        internal PaneWindow Window { get; }

        internal string[] Terms => Window.Rows( "Terms" );

        /// <summary>The chosen term with the words of its chosen place.</summary>
        internal ( string? Term, string? Place ) Chosen => ( Window.Chosen( "Terms" ), Window.Chosen( "Places" ) );

        public EditingSession Session => _workspace.Session;

        public EventWork Events { get; }

        public Task WaitForPauseAsync( CancellationToken cancellation ) => Task.CompletedTask;

        public bool Available( string command ) => _workspace.Router.Unavailable( command ) is null;

        public void StartCommand( string id ) => Events.Start( () => _workspace.Router.ExecuteAsync( id ) );

        /// <summary>Logs the text at the place that the pane opens, so a check sees that the caret lands at the marked term.</summary>
        public Task OpenAsync( DocumentLocation location )
        {
            _workspace.Log.Add( "open " + location.ElementId + " " + _workspace.Buffer.Draft[ location.SourceOffset!.Value .. ].Split( ' ' )[ 0 ] );
            return Task.CompletedTask;
        }

        public void Report( string message ) => _workspace.Log.Add( message );

        /// <summary>Runs an index command with this answer to its dialog and lets the pane follow it.</summary>
        internal async Task RunAsync( string command, object answer )
        {
            _workspace.Answer = _ => answer;
            await _workspace.Router.ExecuteAsync( command );
            await RefreshAsync();
        }

        internal Task RefreshAsync()
        {
            Pane.Refresh();
            return Events.WhenIdle();
        }

        public void Dispose()
        {
            Window.Dispose();
            Pane.Dispose();
        }
    }

    private static string TermRow( string term, int places ) => ControlsText.Format( RichContentText.IndexPreviewLine, term, places );

    // The pane shows the index as Insert index would write it. A mark, an updated index and Undo show at once, and the term and the place
    // that the reader has chosen stay chosen.
    [ AvaloniaFact( DisplayName = "The Index pane lists the marked terms with their places and follows a new mark, an updated index and Undo" ) ]
    public async Task IndexPaneFollowsTheBook()
    {
        using var workspace = await WorkspaceAsync( MarkedTerms );
        var source = workspace.Book.GetDocumentSource( Chapter );
        using IndexCase shown = new( workspace );
        await shown.RefreshAsync();
        const string words = "A zebra and a second zebra. An Apple.";
        var place = ControlsText.Format( ControlsText.TwoPartDetail, words, Chapter );
        Assert.Equal( [ TermRow( "zebra", 2 ) ], shown.Terms );
        Assert.Equal( [ place, place ], shown.Window.Rows( "Places" ) );
        Assert.Equal( ControlsText.Format( RichContentText.IndexPreview, 1, Chapter, 2, 0 ), shown.Window.Text( "Summary" ) );
        await shown.Window.PressAsync( "GoTo" );
        shown.Window.Find<ListBox>( "Places" ).SelectedIndex = 1;
        await shown.Window.PressAsync( "GoTo" );
        Assert.Equal( [ "open i1 zebra</span>", "open i2 zebra</span>." ], workspace.Shown() );

        workspace.Select( "A <span" );
        await shown.RunAsync( ApparatusCommands.Index, true );
        Assert.Equal( ControlsText.Format( RichContentText.IndexSummary, 1, Chapter ), shown.Window.Text( "Summary" ) );
        var apple = workspace.Buffer.Draft.IndexOf( "Apple.</p>", StringComparison.Ordinal );
        workspace.Select( apple, apple + "Apple".Length );
        await shown.RunAsync( ApparatusCommands.IndexEntry, "Apple" );
        Assert.Equal( [ TermRow( "Apple", 1 ), TermRow( "zebra", 2 ) ], shown.Terms );
        Assert.Equal( ( TermRow( "zebra", 2 ), 1 ), ( shown.Chosen.Term, shown.Window.Find<ListBox>( "Places" ).SelectedIndex ) );

        await workspace.Session.UndoAsync( ct: TestContext.Current.CancellationToken );
        await workspace.Session.UndoAsync( ct: TestContext.Current.CancellationToken );
        await shown.RefreshAsync();
        Assert.Equal( [ TermRow( "zebra", 2 ) ], shown.Terms );
        Assert.Equal( source, workspace.Book.GetDocumentSource( Chapter ) );
        Assert.False( shown.Window.Visible( "Drafts" ) );
        workspace.Session.UpdateDraft( workspace.Buffer, source.Replace( "An Apple", "One Apple", StringComparison.Ordinal ) );
        await shown.RefreshAsync();
        Assert.True( shown.Window.Visible( "Drafts" ) && shown.Chosen == ( TermRow( "zebra", 2 ), place ), "An unapplied edit is not mentioned or moved the choice" );
    }

    // The pane lists the applied text while the reader types, so a place is looked for in the draft when it is opened.
    [ AvaloniaTheory( DisplayName = "The Index pane opens a place where the draft has its mark and says when the draft has none" ) ]
    [ InlineData( "A <span id='i1'", "Many words before a <span id='i1'", "open i1 zebra</span>" ) ]
    [ InlineData( "<span id='i1' epub:type='index-term'>zebra</span>", "zebra", null ) ]
    [ InlineData( "An Apple.</p>", "An Apple.", null ) ]
    public async Task IndexPlaceInAChangedDraft( string text, string changed, string? opened )
    {
        using var workspace = await WorkspaceAsync( MarkedTerms );
        using IndexCase shown = new( workspace );
        await shown.RefreshAsync();
        workspace.Session.UpdateDraft( workspace.Buffer, workspace.Buffer.Draft.Replace( text, changed, StringComparison.Ordinal ) );
        await shown.Window.PressAsync( "GoTo" );
        Assert.Equal( [ opened ?? ControlsText.Format( RichContentText.IndexPlaceMissing, Chapter ) ], workspace.Shown() );
    }

    [ AvaloniaFact( DisplayName = "The Index pane says when a term has no place and when the book has no term or is replaced" ) ]
    public async Task IndexPaneWithoutPlaces()
    {
        using var workspace = await WorkspaceAsync( "<section xmlns:epub='http://www.idpf.org/2007/ops' epub:type='index'><ul epub:type='index-entry-list'><li epub:type='index-entry'>See also: mammals</li></ul></section>" );
        using IndexCase shown = new( workspace );
        await shown.RefreshAsync();
        Assert.Equal( [ TermRow( "See also: mammals", 0 ) ], shown.Terms );
        Assert.True( shown.Window.Visible( "NoPlaces" ) && !shown.Window.Visible( "Places" ) && !shown.Window.Enabled( "GoTo" ), "An entry without a place offers one" );

        workspace.Session = new();
        shown.Pane.Reset();
        Assert.Empty( shown.Terms );
        await shown.RefreshAsync();
        Assert.True( shown.Window.Visible( "Note" ) && shown.Window.Text( "Note" ) == ControlsText.OpenARevisionEPUBFirst, shown.Window.Text( "Note" ) );
        workspace.Session = ( await OpenChapterAsync( "<p>Plain text</p>" ) ).Session;
        await shown.RefreshAsync();
        Assert.True( !shown.Window.Visible( "Terms" ) && shown.Window.Text( "Note" ) == RichContentText.NoIndexTerms, shown.Window.Text( "Note" ) );
    }
}
