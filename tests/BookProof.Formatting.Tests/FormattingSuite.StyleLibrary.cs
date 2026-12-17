using Vipl.BookProof.StyleEngine.Localization;
using Vipl.BookProof.Modules;
using Xunit;

namespace Vipl.BookProof.Formatting.Tests;

public sealed partial class FormattingSuite
{
    private const string LibraryChapter = "styles.xhtml";
    private const string LibraryPath = "exports/house.styles";
    /// <summary>A workspace without a window: it records what a workflow reports and refreshes, and queues one workflow at a time.</summary>
    private abstract class RecordingHost( EditingSession session ) : IStyleTargetHost
    {
        internal List<string> Reports { get; } = [];
        internal int Refreshes { get; private set; }

        public EditingSession Session => session;

        public bool Closed => false;

        public string RevisionRequired => "Open a revision first";

        public string SelectedStyleId { get; set; } = BookStyles.BodyId;
        public ParagraphSelection? StyleSelection { get; set; }

        // The checks run one workflow at a time, so each gets its own queue.
        public async Task RunAsync( Func<LatestOperation.Ticket, Task> workflow )
        {
            using LatestOperation edits = new();
            await edits.RunAsync( workflow );
        }

        public void Report( string status ) => Reports.Add( status );

        public Task RefreshAsync( bool structureChanged )
        {
            Refreshes ++;
            return Task.CompletedTask;
        }
    }

    /// <summary>The recording workspace of the style library and the book designs, which also records what they write.</summary>
    private sealed class LibraryHost( EditingSession session ) : RecordingHost( session ), IStyleLibraryHost, IBookDesignHost
    {
        internal List<DocumentLocation> Locations { get; } = [];

        public Task NavigateAsync( DocumentLocation location )
        {
            Locations.Add( location );
            return Task.CompletedTask;
        }

        internal Func<string?> SavePath { get; set; } = () => null;
        internal string? PickedPath { get; set; }
        internal string LibraryText { get; set; } = "";
        internal ( IReadOnlyList<NamedStyle> Styles, string Path )? Written { get; private set; }
        internal ( BookTheme Design, string Path )? WrittenDesign { get; private set; }
        public string? ActiveRevisionPath { get; set; }

        public Task<string?> PickLibraryAsync( string title ) => Task.FromResult( PickedPath );

        public Task<string?> SaveLibraryPathAsync() => Task.FromResult( SavePath() );

        public Task<string> ReadLibraryAsync( string path, CancellationToken cancellation ) => Task.FromResult( LibraryText );

        public Task WriteLibraryAsync( IReadOnlyList<NamedStyle> styles, string path, string written )
        {
            Written = ( styles, path );
            Report( written );
            return Task.CompletedTask;
        }

        public string? CandidateDesign { get; set; }

        public Task<string?> PickDesignAsync() => Task.FromResult( PickedPath );

        public Task<string?> SaveDesignPathAsync( string designName ) => Task.FromResult( SavePath() );

        public Task<string> ReadDesignAsync( string path, CancellationToken cancellation ) => Task.FromResult( LibraryText );

        public Task WriteDesignAsync( BookTheme design, string path, string written )
        {
            WrittenDesign = ( design, path );
            Report( written );
            return Task.CompletedTask;
        }
    }

    /// <summary>Answers the style library's questions as a test scripts them; an unscripted question fails the test.</summary>
    private sealed class LibraryDialogs : IStyleLibraryDialogs
    {
        internal Func<IReadOnlyList<StyleUsageEntry>, StyleUse?>? Usage { get; set; }
        internal Func<StyleInventoryRequest, StyleInventoryChoice?>? Inventory { get; set; }

        public Task<StyleUse?> UsageAsync( string? title, IReadOnlyList<StyleUsageEntry> usage, string selectedStyleId ) =>
            Task.FromResult( Scripted( Usage )( usage ) );

        public Task<StyleInventoryChoice?> InventoryAsync( StyleInventoryRequest request ) => Task.FromResult( Scripted( Inventory )( request ) );

        internal Func<NamedStyle, bool, StyleEditorContext, NamedStyle?>? Edit { get; set; }
        internal Func<NamedStyle, string?>? Rename { get; set; }
        internal Func<StyleCatalogRequest, string?, StyleReplacementChoice?>? Replace { get; set; }
        internal Func<IReadOnlyList<NamedStyle>, ImmutableArray<string>?>? Export { get; set; }
        internal Func<ImmutableArray<StyleImportEntry>, ImmutableArray<StyleImportAction>?>? Import { get; set; }
        internal Func<UnusedStyles, UnusedStyleRemoval?>? RemoveUnused { get; set; }
        internal Func<BookThemeRequest, BookThemeChange?>? Themes { get; set; }

        public Task<NamedStyle?> EditAsync( NamedStyle style, bool create, StyleEditorContext context ) => Task.FromResult( Scripted( Edit )( style, create, context ) );

        public Task<string?> RenameAsync( NamedStyle style ) => Task.FromResult( Scripted( Rename )( style ) );

        public Task<StyleReplacementChoice?> ReplaceAsync( StyleCatalogRequest catalog, string? activePath, Func<string, string, string?, StyleReplacementPreview> preview ) => Task.FromResult( Scripted( Replace )( catalog, activePath ) );

        public Task<StyleMergeChoice?> MergeAsync( StyleCatalogRequest catalog, ImmutableArray<ImmutableArray<NamedStyle>> candidates, Func<string, IReadOnlyCollection<string>, StyleMergePreview> preview ) => throw new InvalidOperationException( UnscriptedQuestion );

        public Task<ImmutableArray<string>?> ExportAsync( IReadOnlyList<NamedStyle> styles ) => Task.FromResult( Scripted( Export )( styles ) );

        public Task<ImmutableArray<StyleImportAction>?> ImportAsync( ImmutableArray<StyleImportEntry> entries ) => Task.FromResult( Scripted( Import )( entries ) );

        public Task<UnusedStyleRemoval?> RemoveUnusedAsync( UnusedStyles unused ) => Task.FromResult( Scripted( RemoveUnused )( unused ) );

        public Task<BookThemeChange?> ThemesAsync( BookThemeRequest request ) => Task.FromResult( Scripted( Themes )( request ) );
    }

    private const string UnscriptedQuestion = "The module asked a question that the test did not script";

    private static T Scripted<T>( T? answer )
        where T : class => answer ?? throw new InvalidOperationException( UnscriptedQuestion );
    /// <summary>A revision with two paragraphs and one saved user style, and the library that works on it.</summary>
    private sealed record LibraryCase( EditingSession Session, LibraryHost Host, LibraryDialogs Dialogs, StyleLibraryWorkflows Workflows, NamedStyle Lead )
    {
        internal IReadOnlyList<NamedStyle> Catalog => BookStyles.Catalog( Session.Project.After! );

        internal NamedStyle? Find( string id ) => Catalog.FirstOrDefault( style => style.Id == id );

        internal string LastReport => Host.Reports[ ^ 1 ];

        internal Task ApplyAsync( string styleId, int paragraph ) => Session.ApplyStyleAsync( new( Revision, LibraryChapter, paragraph, Session.Open( Revision, LibraryChapter ).Revision ), styleId, ct: TestContext.Current.CancellationToken );
    }

    private static async Task<LibraryCase> LibraryAsync()
    {
        var book = await ChapterBook( ( LibraryChapter, "<p>Alpha</p><p>Beta</p>" ) );
        var session = new EditingSession();
        session.SetBook( Revision, book );
        var lead = BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], "Lead" );
        await session.ModifyStyleAsync( lead, ct: TestContext.Current.CancellationToken );
        var host = new LibraryHost( session );
        var dialogs = new LibraryDialogs();
        return new( session, host, dialogs, new( host, dialogs ), lead );
    }

    private static async Task RefusedAsync( Func<Task> work, string message )
    {
        try
        {
            await work();
        }
        catch ( BookOperationRefusedException refusal )
        {
            Assert.True( refusal.Message == message, "The refusal said: " + refusal.Message );
            return;
        }

        Assert.Fail( "The operation was not refused" );
    }

    // #677 (step 3 of the extraction map in docs/design/MODULE-INVENTORY-644.md). The style library's workflows moved from
    // StudioWindow.StyleManagement to the module, so their rules are checked here without a window. The GUI suite keeps the
    // end-to-end checks of the same requirements through the real dialogs.
    // #246 (f2f1ccfe): a rename needs a confirmed name, keeps the style's identity and selector and is one undoable step.
    [ Fact( DisplayName = "The style library renames a style only on a confirmed name, in one step, and reports the name with its selector" ) ]
    public async Task RenameStyle()
    {
        var library = await LibraryAsync();
        var steps = library.Session.HistoryCount;
        library.Dialogs.Rename = _ => null;
        await library.Workflows.RenameAsync( library.Lead.Id );
        Assert.True( library.Session.HistoryCount == steps
            && library.Host.Reports.Count == 0
            && library.Host.Refreshes == 0, "A cancelled rename changed the book" );
        NamedStyle? asked = null;
        library.Dialogs.Rename = style =>
        {
            asked = style;
            return " Opening ";
        };
        await library.Workflows.RenameAsync( library.Lead.Id );
        var renamed = library.Find( library.Lead.Id )!;
        Assert.True( asked?.Id == library.Lead.Id
            && renamed.Name == "Opening"
            && renamed.Selector == library.Lead.Selector
            && library.Session.HistoryCount == steps + 1, "The rename changed the style's identity or more than one history step" );
        Assert.True( library.Host.Reports.SequenceEqual( [ ControlsText.Format( FormattingText.StyleRenamed, "Opening", library.Lead.Selector ) ] )
            && library.Host.Refreshes == 1,
            "The rename was not reported once: " + string.Join( "; ", library.Host.Reports ) );
        await RefusedAsync( () => library.Workflows.RenameAsync( "user:missing" ), StyleEngineErrors.TheNamedStyleNoLongerExists );
    }

    // #217 (df476783): an approval given for a book that changed meanwhile changes nothing and says why; without a
    // revision the library refuses with the host's reason.
    [ Fact( DisplayName = "The style library drops an answer for a book that changed meanwhile and refuses without a revision" ) ]
    public async Task StaleAnswer()
    {
        var library = await LibraryAsync();
        var steps = library.Session.HistoryCount;
        var buffer = library.Session.Open( Revision, LibraryChapter );
        library.Dialogs.Rename = _ =>
        {
            library.Session.UpdateDraft( buffer, buffer.Draft + "<!-- newer -->" );
            return "Late";
        };
        await library.Workflows.RenameAsync( library.Lead.Id );
        Assert.True( library.Find( library.Lead.Id )!.Name == "Lead"
            && library.Session.HistoryCount == steps
            && library.Host.Refreshes == 0
            && library.Host.Reports.SequenceEqual( [ FormattingText.BookStyleTargetChanged ] ),
            "A stale answer changed the book or was not explained" );
        LibraryHost empty = new( new() );
        await RefusedAsync( () => new StyleLibraryWorkflows( empty, library.Dialogs ).RenameAsync( library.Lead.Id ), empty.RevisionRequired );
    }

    // #217 (df476783): New and Duplicate offer a copy with a new identity, Modify offers the style itself and says
    // how many elements it changes; the saved style becomes the selected one.
    [ Fact( DisplayName = "The style library offers a named copy for New and Duplicate and the style with its use count for Modify" ) ]
    public async Task NamedCopy()
    {
        var library = await LibraryAsync();
        await library.ApplyAsync( library.Lead.Id, 0 );
        ( string Command, string Name, bool Create, int? Uses )[] cases = [ ( StyleCommands.New, FormattingText.NewStyle, true, null ),
            ( StyleCommands.Duplicate, ControlsText.Format( FormattingText.NamedStyleCopy, "Lead" ), true, null ),
            ( StyleCommands.Modify, "Lead", false, 1 ) ];
        foreach ( var ( command, name, create, uses ) in cases )
        {
            NamedStyle? saved = null;
            library.Dialogs.Edit = ( style, offeredAsNew, context ) =>
            {
                var keepsTheLeadId = style.Id == library.Lead.Id;
                Assert.True( style.Name == name
                    && offeredAsNew == create
                    && context.Uses == uses
                    && keepsTheLeadId != create, $"{command} offered {style.Name} with {context.Uses} uses" );
                return saved = style;
            };
            await library.Workflows.EditAsync( command, library.Lead.Id );
            Assert.True( saved is not null
                && library.Find( saved.Id ) is not null
                && library.Host.SelectedStyleId == saved.Id
                && library.LastReport == ControlsText.Format( FormattingText.SavedStyleReusableCSS, name, saved.Selector ),
                command + " did not save and select its style" );
        }
    }

    // #217 (df476783): deleting the selected style returns the selection to the body style.
    [ Fact( DisplayName = "The style library deletes a style and returns the selection to the body style" ) ]
    public async Task DeleteStyle()
    {
        var library = await LibraryAsync();
        library.Host.SelectedStyleId = library.Lead.Id;
        await library.Workflows.DeleteAsync( library.Lead.Id );
        Assert.True( library.Find( library.Lead.Id ) is null
            && library.Host.SelectedStyleId == BookStyles.BodyId
            && library.LastReport == FormattingText.NamedStyleDeleted );
    }

    // #251 (5dacd0ec): only approved unreferenced styles are removed, in one undoable step; without unused styles
    // the library says so and asks nothing.
    [ Fact( DisplayName = "The style library removes only the approved unused styles in one step and says when there are none" ) ]
    public async Task ApprovedStyles()
    {
        var library = await LibraryAsync();
        var steps = library.Session.HistoryCount;
        UnusedStyles? offered = null;
        library.Dialogs.RemoveUnused = unused =>
        {
            offered = unused;
            return null;
        };
        await library.Workflows.RemoveUnusedAsync();
        Assert.True( offered is not null
            && offered.Styles.Any( style => style.Id == library.Lead.Id )
            && library.Find( library.Lead.Id ) is not null
            && library.Session.HistoryCount == steps,
            "A cancelled removal changed the book" );
        library.Host.SelectedStyleId = library.Lead.Id;
        library.Dialogs.RemoveUnused = _ => new( [ library.Lead.Id ], false );
        await library.Workflows.RemoveUnusedAsync();
        Assert.True( library.Find( library.Lead.Id ) is null
            && library.Session.HistoryCount == steps + 1
            && library.Host.SelectedStyleId == BookStyles.BodyId
            && library.LastReport == ControlsText.Format( FormattingText.UnusedStylesRemoved, 1 ),
            "The approved style was not removed in one step" );
        library.Dialogs.RemoveUnused = null;
        await library.Workflows.RemoveUnusedAsync();
        Assert.True( library.LastReport == FormattingText.NoUnusedStyles, "The library did not say that no style is unused" );
    }

    // #250 (5cf3e1ff): a confirmed replacement moves the references of the source style to the target and reports
    // how many; the dialog is offered the active revision document only when the book has it.
    [ Fact( DisplayName = "The style library replaces a style's references on confirmation and offers the active document as a scope" ) ]
    public async Task ReplaceStyle()
    {
        var library = await LibraryAsync();
        var quote = BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], "Quote" );
        await library.Session.ModifyStyleAsync( quote, ct: TestContext.Current.CancellationToken );
        await library.ApplyAsync( library.Lead.Id, 0 );
        List<string?> scopes = [];
        library.Dialogs.Replace = ( catalog, activePath ) =>
        {
            scopes.Add( activePath );
            return catalog.SelectedStyleId == BookStyles.BodyId && scopes.Count == 3 ? new( library.Lead.Id, quote.Id, null ) : null;
        };
        foreach ( var active in new[] { null, "elsewhere.xhtml", LibraryChapter }

        )
        {
            library.Host.ActiveRevisionPath = active;
            await library.Workflows.ReplaceAsync();
        }

        var source = library.Session.Project.After!.GetDocumentSource( LibraryChapter );
        Assert.True( scopes.SequenceEqual( [ null, null, LibraryChapter ] ), "The offered scopes were " + string.Join( ", ", scopes ) );
        Assert.True( source.Contains( quote.ClassName, StringComparison.Ordinal )
            && !source.Contains( library.Lead.ClassName, StringComparison.Ordinal )
            && library.LastReport == ControlsText.Format( FormattingText.StyleReplaced, 1, "Lead", "Quote" ),
            "The reference was not replaced: " + library.LastReport );
    }

    // #254 (6b04d412): the checked definitions go to the picked path; cancelling either step, or a book that
    // changed while the picker was open, writes nothing.
    [ Fact( DisplayName = "The style library exports the checked definitions to the picked path and writes nothing on cancel or a changed book" ) ]
    public async Task ExportStyles()
    {
        var library = await LibraryAsync();
        library.Dialogs.Export = _ => null;
        library.Host.SavePath = () => LibraryPath;
        await library.Workflows.ExportAsync();
        library.Dialogs.Export = _ => [ library.Lead.Id, BookStyles.BodyId ];
        library.Host.SavePath = () => null;
        await library.Workflows.ExportAsync();
        var buffer = library.Session.Open( Revision, LibraryChapter );
        library.Host.SavePath = () =>
        {
            library.Session.UpdateDraft( buffer, buffer.Draft + "<!-- newer -->" );
            return LibraryPath;
        };
        await library.Workflows.ExportAsync();
        Assert.True( library.Host.Written is null
            && library.Host.Reports.SequenceEqual( [ FormattingText.BookStyleTargetChanged ] ), "A cancelled or stale export wrote a library" );
        library.Host.SavePath = () => LibraryPath;
        await library.Workflows.ExportAsync();
        string[] expected = [ .. library.Catalog.Select( style => style.Id ).Where( id => id == library.Lead.Id || id == BookStyles.BodyId ) ];
        Assert.True( library.Host.Written is { Path: LibraryPath } written
            && written.Styles.Select( style => style.Id ).SequenceEqual( expected )
            && library.LastReport == ControlsText.Format( FormattingText.StyleLibraryExported, 2, "house.styles" ),
            "The export did not write the checked definitions" );
    }

    // #253 (e334bfd6): the library previews the picked definitions and imports the chosen mapping in one undoable
    // step; a cancelled picker or choice leaves every definition as it was.
    [ Fact( DisplayName = "The style library imports the chosen mapping of a picked library in one step and nothing on cancel" ) ]
    public async Task ImportStyles()
    {
        var library = await LibraryAsync();
        var steps = library.Session.HistoryCount;
        var imported = BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], "Imported" );
        library.Host.LibraryText = StyleLibrary.Serialize( [ imported ] );
        await library.Workflows.ImportAsync();
        ImmutableArray<StyleImportEntry> offered = [];
        library.Dialogs.Import = entries =>
        {
            offered = entries;
            return null;
        };
        library.Host.PickedPath = LibraryPath;
        await library.Workflows.ImportAsync();
        Assert.True( offered is [ { Style.Id: var id } ]
            && id == imported.Id
            && library.Find( imported.Id ) is null
            && library.Session.HistoryCount == steps, "A cancelled import changed the book" );
        library.Dialogs.Import = _ => [ StyleImportAction.Add ];
        await library.Workflows.ImportAsync();
        Assert.True( library.Find( imported.Id ) is { Name: "Imported" }
            && library.Session.HistoryCount == steps + 1
            && library.LastReport == ControlsText.Format( FormattingText.StylesImported, 1, "house.styles" ),
            "The chosen definition was not imported in one step" );
    }

    // #217 (df476783): the theme dialog starts from the book's current look under the default name, and a confirmed
    // change is one transaction that reports what it did.
    [ Fact( DisplayName = "The style library offers the book's current look as a new theme and applies the confirmed theme" ) ]
    public async Task CurrentLook()
    {
        var library = await LibraryAsync();
        var steps = library.Session.HistoryCount;
        library.Dialogs.Themes = request =>
        {
            Assert.True( request.Current.Name == FormattingText.NewBookTheme
                && !request.Themes.IsEmpty, "The current look was not offered as a new theme" );
            return new( BookThemeOperation.Apply, request.Themes[ 0 ] );
        };
        await library.Workflows.ThemesAsync();
        Assert.True( library.Session.HistoryCount == steps + 1
            && library.LastReport == FormattingText.BookThemeApplied, "The theme was not applied in one step" );
    }
}
