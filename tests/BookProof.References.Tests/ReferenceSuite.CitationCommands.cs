using Xunit;

namespace Vipl.BookProof.References.Tests;

// #581 (TD-28). StudioWindow ran these commands itself, so only its GUI checks could follow a command from its button to the status
// line. The commands belong to the module now. These checks keep the order and the conditions the window had.
public sealed partial class ReferenceSuite
{
    // #386 and #659. Only an import into the project makes further commands available, and no import starts during a file write.
    [ Fact( DisplayName = "A bibliographic import reports its records and refreshes the commands only for the project" ) ]
    public async Task ImportCommand()
    {
        var ( session, store, _, _ ) = await PrepareProjectImport();
        var destination = ReferenceImportScope.Project;
        CommandWorkspace workspace = new( session )
        {
            Writing = true
        };
        CitationCommands<object> commands = new( workspace, new ScriptedDialogs( _ => destination ), new( store ) );
        await commands.ImportAsync();
        Assert.Empty( workspace.Shown() );

        workspace.Writing = false;
        await commands.ImportAsync();
        const string pick = "pick ImportBibliographicLibrary";
        var imported = Reported( ReferenceUiText.ReferenceImportCompleted, 1 );
        Assert.Equal( [ pick, "commands", imported ], workspace.Shown() );
        Assert.Equal( ( 1, 0 ), ( session.HistoryCount, store.Writes ) );

        destination = ReferenceImportScope.Local;
        await commands.ImportAsync();
        Assert.Equal( [ pick, imported ], workspace.Shown() );
        Assert.Equal( ( 1, 1 ), ( session.HistoryCount, store.Writes ) );
    }

    // #388, #389, #390, #395 and #659. Each dialog belongs to the selection its command was started at. A new citation goes into
    // the text of the paragraph, the others use the selection itself. Only a changed library refreshes the commands here, because
    // the selection refreshes them with the changed text.
    [ Fact( DisplayName = "Citation commands act on the selection they were started at and report the result" ) ]
    public async Task SelectionCommands()
    {
        const string printed = "(Kant, 1790)";
        var ( session, buffer, _ ) = await CitationInsertionSession( ( InsertionChapter, $"<p>Printed {printed} here.</p><p id='b'>New</p>" ) );
        object answer = new CitationItem[] { new( RecordKeys( session )[ 0 ] ) };
        CommandWorkspace workspace = new( session );
        CitationCommands<object> commands = new( workspace, new ScriptedDialogs( _ => answer ), new( new LocalStore() ) );
        Select( printed );
        await commands.LinkAsync();
        Assert.Equal( [ "show " + printed, Reported( ReferenceUiText.CitationLinked, printed, 1 ) ], workspace.Shown() );

        Select( printed );
        await commands.EditAsync();
        Assert.Equal( [ "commands", Reported( ReferenceUiText.CitationEdited, printed, 1 ) ], workspace.Shown() );

        workspace.Selected = null;
        answer = CitationUnlinkScope.Book;
        await commands.UnlinkAsync();
        Assert.Equal( [ "commands", Reported( ReferenceUiText.CitationsUnlinked, 1 ) ], workspace.Shown() );

        var text = buffer.Draft.IndexOf( "New", StringComparison.Ordinal ) + "New".Length;
        var paragraph = buffer.Draft.LastIndexOf( "<p", text, StringComparison.Ordinal );
        workspace.Selected = new( workspace, new( buffer, buffer.Draft, paragraph, paragraph ) )
        {
            TextRange = new( buffer, buffer.Draft, text, text )
        };
        answer = new CitationInsertChoice( [ new( RecordKeys( session )[ 1 ] ) ], CitationPlacement.AtCaret );
        await commands.AddAsync();
        var inserted = Assert.Single( session.Project.Citations.Occurrences ).Anchor;
        Assert.Equal( Reported( ReferenceUiText.CitationInserted, inserted.Text, InsertionChapter ), workspace.Shown()[ ^ 1 ] );
        Assert.Contains( "New<span", buffer.Draft, StringComparison.Ordinal );
        return;

        void Select( string selected )
        {
            var start = buffer.Draft.IndexOf( selected, StringComparison.Ordinal );
            workspace.Selected = new( workspace, new( buffer, buffer.Draft, start, start + selected.Length ) );
        }
    }

    // #389, #393 and #659. A selection that changed while the dialog was open keeps its text. The reader learns why nothing happened.
    [ Fact( DisplayName = "A citation or bibliography dialog that outlives its selection changes nothing and says so" ) ]
    public async Task OutdatedSelectionCommands()
    {
        var ( session, _ ) = await StyledCitationSession();
        var buffer = session.Open( BookSide.Revision, "a.xhtml" );
        var ( source, version ) = ( buffer.Draft, session.ChangeVersion );
        CommandWorkspace workspace = new( session );
        CitationCommands<object> commands = new( workspace, new ScriptedDialogs( Outlive ), new( new LocalStore() ) );
        var start = source.IndexOf( "(Žić 2024)", StringComparison.Ordinal );
        Select();
        await commands.LinkAsync();
        Assert.Equal( [ "report " + ReferenceUiText.CitationLinkContextChanged ], workspace.Shown() );
        Select();
        await commands.InsertBibliographyAsync();
        Assert.Equal( [ "report " + ReferenceUiText.BibliographyContextChanged ], workspace.Shown() );
        Assert.Equal( ( source, version ), ( buffer.Draft, session.ChangeVersion ) );
        return;

        void Select() => workspace.Selected = new( workspace, new( buffer, source, start, start + "(Žić 2024)".Length ) );

        object Outlive( object shown )
        {
            workspace.Selected!.IsCurrent = false;
            return shown is GeneratedBibliography ? "Izvori" : new CitationItem[] { new( ZicRecord ) };
        }
    }

    // #393 and #659. The bibliography at the caret is one draft edit at the selection the dialog was opened for.
    [ Fact( DisplayName = "A bibliography at the caret is inserted once at the selection it was previewed for" ) ]
    public async Task CaretBibliographyCommand()
    {
        var ( session, _ ) = await StyledCitationSession();
        var buffer = session.Open( BookSide.Revision, "a.xhtml" );
        var caret = buffer.Draft.IndexOf( "Drugo", StringComparison.Ordinal );
        CommandWorkspace workspace = new( session );
        workspace.Selected = new( workspace, new( buffer, buffer.Draft, caret, caret ) );
        CitationCommands<object> commands = new( workspace, new ScriptedDialogs( _ => "Izvori" ), new( new LocalStore() ) );
        await commands.InsertBibliographyAsync();
        Assert.Equal( [ Reported( ReferenceUiText.BibliographyInserted, 2 ) ], workspace.Shown() );
        Assert.Contains( ">Izvori</h2>", buffer.Draft, StringComparison.Ordinal );
    }

    // #392, #639 and #659. The placed bibliography is already in the book when the views refresh. A workspace that meanwhile closed
    // or shows another project or revision must not report it as its own.
    [ Fact( DisplayName = "A placed bibliography is reported only while its workspace shows the same revision" ) ]
    public async Task PlacedBibliographyCommand()
    {
        var other = await LocatorBook();
        var ( path, reported ) = await PlaceAsync( null );
        Assert.Equal( [ "refresh", "commands", Reported( ReferenceUiText.BibliographyPlaced, 2, path ) ], reported );
        foreach ( var change in new Action<CommandWorkspace>[]
        {
            workspace => workspace.Closed = true,
            workspace => workspace.Session = new( workspace.Session.Project ),
            workspace => workspace.Session.SetBook( BookSide.Revision, other )
        } )
        {
            Assert.Equal( [ "refresh" ], ( await PlaceAsync( change ) ).Shown );
        }
        return;

        static async Task<( string Path, string[] Shown )> PlaceAsync( Action<CommandWorkspace>? change )
        {
            var ( session, library ) = await StyledCitationSession();
            session.ChangeCitations( library, library with
            {
                Bibliography = new( "Izvori", Placement: BibliographyPlacement.EndOfBook )
            } );
            CommandWorkspace workspace = new( session );
            var placed = "";
            workspace.Meanwhile = () =>
            {
                placed = BibliographyGeneration.GeneratedIn( session.Project.After!, CancellationToken.None );
                change?.Invoke( workspace );
            };
            await new CitationCommands<object>( workspace, new ScriptedDialogs( _ => "Izvori" ), new( new LocalStore() ) ).InsertBibliographyAsync();
            return ( Assert.IsType<string>( placed ), workspace.Shown() );
        }
    }

    // #392, #393 and #659. Choosing a style changes no command. The bibliography settings decide whether one needs a caret.
    [ Fact( DisplayName = "Citation settings report the saved choice and refresh the commands only for the bibliography" ) ]
    public async Task SettingsCommands()
    {
        var ( session, _ ) = await StyledCitationSession();
        var choice = BundledStyle( IeeeStyleId );
        object? answer = null;
        CommandWorkspace workspace = new( session );
        CitationCommands<object> commands = new( workspace, new ScriptedDialogs( _ => answer ), new( new LocalStore() ) );
        await commands.ChooseStyleAsync();
        await commands.EditBibliographySettingsAsync();
        Assert.Empty( workspace.Shown() );

        answer = choice;
        await commands.ChooseStyleAsync();
        Assert.Equal( [ Reported( ReferenceUiText.CitationStyleChanged, choice.Option.Title ) ], workspace.Shown() );
        answer = new BibliographySettings( "Izvori", Placement: BibliographyPlacement.EndOfBook );
        await commands.EditBibliographySettingsAsync();
        Assert.Equal( [ "commands", "report " + ReferenceUiText.BibliographySettingsChanged ], workspace.Shown() );
    }

    // #394 and #659. Only an applied plan refreshes the views, and the reason of an unavailable command reaches the reader.
    [ Fact( DisplayName = "Citation refresh updates the workspace only when it changed the book" ) ]
    public async Task RefreshCommand()
    {
        var ( session, buffer ) = await RefreshSession();
        CommandWorkspace workspace = new( session );
        CitationCommands<object> commands = new( workspace, new ScriptedDialogs( _ => true ), new( new LocalStore() ) );
        await commands.RefreshAsync( () => "not now" );
        Assert.Equal( [ "report not now" ], workspace.Shown() );
        await commands.RefreshAsync( () => null );
        Assert.Equal( [ "refresh", "commands", Reported( ReferenceUiText.RefreshCitationsApplied, 1, 1 ) ], workspace.Shown() );
        Assert.Contains( "[1]", buffer.Draft, StringComparison.Ordinal );
        await commands.RefreshAsync( () => null );
        Assert.Equal( [ "report " + ReferenceUiText.RefreshCitationsUpToDate ], workspace.Shown() );
    }

    // #390, #392, #394 and #659. A command that became unavailable after its button was pressed opens no dialog.
    [ Theory( DisplayName = "A refused citation command shows and changes nothing" ) ]
    [ InlineData( BibliographyPlacement.Caret ) ]
    [ InlineData( BibliographyPlacement.EndOfBook ) ]
    public async Task RefusedCommands( BibliographyPlacement placement )
    {
        var ( session, library ) = await StyledCitationSession();
        session.ChangeCitations( library, library with
        {
            Bibliography = new( "Izvori", Placement: placement )
        } );
        var buffer = session.Open( BookSide.Revision, "a.xhtml" );
        var version = session.ChangeVersion;
        CommandWorkspace workspace = new( session );
        workspace.Selected = new( workspace, new( buffer, buffer.Draft, 0, 0 ) );
        workspace.RefusedCommands.UnionWith( [ "add-citation", "link-citation", "edit-citation", "unlink-citations", "insert-bibliography", "refresh-citations" ] );
        CitationCommands<object> commands = new( workspace, ScriptedDialogs.None, new( new LocalStore() ) );
        foreach ( var command in new[]
        {
            commands.AddAsync, commands.LinkAsync, commands.EditAsync, commands.UnlinkAsync, commands.InsertBibliographyAsync, () => commands.RefreshAsync( () => null )
        } )
        {
            await command();
        }

        Assert.Empty( workspace.Shown() );
        Assert.Equal( version, session.ChangeVersion );
    }

    private static string Reported( string template, params object?[] arguments ) => "report " + ReferenceUiText.Format( template, arguments );
}
