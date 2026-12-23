using Vipl.BookProof.Modules;
using Xunit;

namespace Vipl.BookProof.Formatting.Tests;

public sealed partial class FormattingSuite
{
    private const string DesignPath = "exports/house.bpdesign";
    /// <summary>Answers the book designs' questions as a test scripts them; an unscripted question fails the test.</summary>
    private sealed class DesignDialogs : IBookDesignDialogs
    {
        internal Func<BookTheme, bool, BookTheme?>? Define { get; set; }
        internal Func<BookTheme, string?>? Rename { get; set; }
        internal Func<BookDesignImport, bool>? Import { get; set; }
        internal Func<IReadOnlyList<string>, IReadOnlyCollection<string>, BookDesignPalette?>? CustomPalette { get; set; }
        internal Func<IReadOnlyList<BookPaletteOption>, string?>? ChoosePalette { get; set; }
        internal List<BookTheme> Previewed { get; } = [];

        // The arguments of the last definition request, checked after the workflow returns.
        internal ( BookTheme Initial, bool Create )? Offered { get; private set; }

        public Task<BookTheme?> DefineDesignAsync( BookTheme initial, bool create )
        {
            Offered = ( initial, create );
            return Task.FromResult( Scripted( Define )( initial, create ) );
        }

        public Task<string?> RenameDesignAsync( BookTheme design ) => Task.FromResult( Scripted( Rename )( design ) );

        public Task<bool> ImportDesignAsync( BookDesignImport import ) => Task.FromResult( Scripted( Import )( import ) );

        public Task PreviewDesignAsync( BookTheme design )
        {
            Previewed.Add( design );
            return Task.CompletedTask;
        }

        public Task<BookDesignPalette?> CustomPaletteAsync( IReadOnlyList<string> initial, IReadOnlyCollection<string> takenNames ) => Task.FromResult( Scripted( CustomPalette )( initial, takenNames ) );

        public Task<string?> ChoosePaletteAsync( IReadOnlyList<BookPaletteOption> palettes ) => Task.FromResult( Scripted( ChoosePalette )( palettes ) );
    }

    /// <summary>A revision without a design of its own, and the design workflows that work on it.</summary>
    private sealed record DesignCase( EditingSession Session, LibraryHost Host, DesignDialogs Dialogs, BookDesignWorkflows Workflows )
    {
        internal Book Book => Session.Project.After!;

        internal string LastReport => Host.Reports[ ^ 1 ];

        internal BookTheme? Find( string id ) => BookThemes.Catalog( Book ).FirstOrDefault( theme => theme.Id == id );
    }

    private static async Task<DesignCase> DesignsAsync()
    {
        var library = await LibraryAsync();
        var dialogs = new DesignDialogs();
        return new( library.Session, library.Host, dialogs, new( library.Host, dialogs ) );
    }

    // #646 and #581, with the commands of #239 (8891740c6), #255 to #261. The module registers its designs and colors, and their
    // availability follows the book and the design selected in the gallery.
    [ Fact( DisplayName = "The design commands need a revision, protect built-in designs and act on the design they name" ) ]
    public async Task DesignCommands()
    {
        string[] ids = [ "edit-book-palette", "custom-book-colors", "book-colors", "use-design-colors", "apply-book-design", "delete-book-design",
            "new-book-design", "edit-book-design", "duplicate-book-design", "export-book-design", "restore-book-design", "import-book-design",
            "rename-book-design", "preview-book-design" ];
        var designs = await DesignsAsync();
        var ( commands, router ) = Registered( designs.Workflows, designs.Host );
        Assert.Equal( ids, commands.Ids );
        Refuses( FormattingText.BuiltinBookThemesAreReadOnly, "delete-book-design", "rename-book-design" );
        Refuses( FormattingText.TheBookHasNoOwnPalette, "use-design-colors" );
        Refuses( FormattingText.TheBookHasNoOriginalDesign, "restore-book-design" );
        Refuses( null, [ .. ids.Except( [ "delete-book-design", "rename-book-design", "use-design-colors", "restore-book-design" ] ) ] );

        var design = BookThemes.Presets[ 2 ];
        var palette = BookColorPresets.All[ 1 ];
        await Run( "apply-design:" + design.Id );
        Assert.True( designs.Host.CandidateDesign == design.Id && designs.LastReport == FormattingText.BookThemeApplied );
        await Run( "book-colors:" + palette.Key );
        Assert.Equal( palette.Colors, BookPalette.Read( designs.Book )!.Colors );
        await Run( "use-design-colors" );
        Assert.Null( BookPalette.Read( designs.Book ) );
        await Run( "restore-book-design" );
        Assert.Equal( FormattingText.OriginalBookDesignRestored, designs.LastReport );

        designs.Dialogs.Define = ( initial, _ ) => initial with
        {
            Name = "House style"
        };
        await Run( "new-book-design" );
        var saved = BookThemes.Catalog( designs.Book ).Single( theme => theme.Name == "House style" );
        Refuses( null, "delete-book-design", "rename-book-design" );
        designs.Dialogs.Define = ( _, _ ) => null;
        await Run( "edit-book-design" );
        Assert.True( designs.Dialogs.Offered is ( { } edited, false ) && edited.Id == saved.Id );
        await Run( "duplicate-book-design" );
        Assert.True( designs.Dialogs.Offered is ( { } copied, true ) && copied.Id != saved.Id );
        await Run( "preview-book-design" );
        Assert.Equal( saved.Id, Assert.Single( designs.Dialogs.Previewed ).Id );
        await Run( "delete-book-design" );
        Assert.True( designs.Find( saved.Id ) is null && designs.LastReport == FormattingText.BookThemeDeleted );

        LibraryHost empty = new( new() );
        ( _, router ) = Registered( new( empty, designs.Dialogs ), empty );
        Refuses( ControlsText.OpenARevisionEPUBFirst, [ .. ids, "apply-design:" + design.Id, "book-colors:" + palette.Key ] );
        return;

        static ( BookDesignCommands Commands, CommandRegistry<ICommandDeclaration> Router ) Registered( BookDesignWorkflows workflows, LibraryHost host )
        {
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            BookDesignCommands commands = new( workflows, host );
            commands.Register( router );
            return ( commands, router );
        }

        void Refuses( string? reason, params string[] refused ) => Assert.All( refused, id => Assert.Equal( reason, router.Unavailable( id ) ) );

        async Task Run( string id ) => Assert.Null( await router.ExecuteAsync( id ) );
    }

    /// <summary>The text of the portable file a design is exported to.</summary>
    private static async Task<string> DesignFileAsync( BookTheme design )
    {
        var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + BookDesignFile.FileExtension );
        try
        {
            await BookDesignFile.WriteAsync( design, null, path, [], ct: TestContext.Current.CancellationToken );
            return await File.ReadAllTextAsync( path, cancellationToken: TestContext.Current.CancellationToken );
        }
        finally
        {
            File.Delete( path );
        }
    }

    // #677 (step 3 of the extraction map in docs/design/MODULE-INVENTORY-644.md). The workflows of the book's designs and
    // colors moved from StudioWindow.DesignGallery and StudioWindow.BookColors to the module, so their rules are checked
    // here without a window. The GUI suite keeps the end-to-end checks of the same requirements through the real dialogs.
    // #239 (8891740c): the design editor saves only a confirmed definition and the saved design becomes the gallery's
    // selection; a built-in design is edited as a named copy. #259 (f103001d): only a saved design is renamed, to a
    // name no built-in design shows, keeping its identity.
    [ Fact( DisplayName = "The book designs save a confirmed definition, edit a built-in design as a copy and rename only a saved design to a free name" ) ]
    public async Task SavedDesigns()
    {
        var designs = await DesignsAsync();
        var steps = designs.Session.HistoryCount;
        designs.Dialogs.Define = ( _, _ ) => null;
        await designs.Workflows.EditAsync( BookDesignEdit.New );
        var buffer = designs.Session.Open( Revision, LibraryChapter );
        var source = buffer.Draft;
        designs.Dialogs.Define = ( initial, _ ) =>
        {
            designs.Session.UpdateDraft( buffer, buffer.Draft + "<!-- newer -->" );
            return initial;
        };
        await designs.Workflows.EditAsync( BookDesignEdit.New );
        Assert.True( designs.Session.HistoryCount == steps
            && designs.Host.Reports.Count == 0
            && designs.Host.CandidateDesign is null, "A cancelled or outdated definition changed the book" );
        designs.Session.UpdateDraft( buffer, source );
        steps = designs.Session.HistoryCount;
        designs.Dialogs.Define = ( initial, _ ) => initial with
        {
            Name = "House style"
        };
        await designs.Workflows.EditAsync( BookDesignEdit.New );
        Assert.True( designs.Dialogs.Offered is ( { } offeredNew, true ) && offeredNew.Name == FormattingText.NewBookTheme,
            "New did not offer a capture of the book under the default name" );
        var saved = BookThemes.Catalog( designs.Book ).Single( theme => theme.Name == "House style" );
        Assert.True( designs.Host.CandidateDesign == saved.Id
            && designs.Workflows.Current().Id == saved.Id
            && designs.Session.HistoryCount == steps + 1
            && designs.LastReport == FormattingText.BookThemeSaved,
            "The confirmed definition was not saved and selected in one step" );
        designs.Dialogs.Define = ( _, _ ) => null;
        await designs.Workflows.EditAsync( BookDesignEdit.Modify );
        Assert.True( designs.Dialogs.Offered is ( { } offeredSaved, false ) && offeredSaved.Id == saved.Id, "Modify did not offer the saved design itself" );
        var preset = BookThemes.Presets[ 0 ];
        designs.Host.CandidateDesign = preset.Id;
        await designs.Workflows.EditAsync( BookDesignEdit.Modify );
        Assert.True( designs.Dialogs.Offered is ( { } offeredCopy, true )
            && offeredCopy.Id != preset.Id
            && offeredCopy.Name == ControlsText.Format( FormattingText.NamedStyleCopy, BookThemes.DisplayName( preset ) ),
            "A built-in design was not offered as a named copy" );
        designs.Dialogs.Rename = _ => "Press style";
        await RefusedAsync( designs.Workflows.RenameAsync, FormattingText.BuiltinBookThemesAreReadOnly );
        designs.Host.CandidateDesign = saved.Id;
        designs.Dialogs.Rename = _ => " Press style ";
        await designs.Workflows.RenameAsync();
        Assert.True( designs.Find( saved.Id ) is { Name: "Press style" }
            && designs.Host.CandidateDesign == saved.Id
            && designs.LastReport == ControlsText.Format( FormattingText.BookDesignRenamed, "Press style" ),
            "The saved design was not renamed: " + designs.LastReport );
        designs.Dialogs.Rename = _ => BookThemes.DisplayName( preset );
        await RefusedAsync( designs.Workflows.RenameAsync, FormattingText.BookThemeNameIsBuiltIn );
        Assert.True( designs.Find( saved.Id ) is { Name: "Press style" }, "A built-in name was accepted" );
        await designs.Workflows.PreviewCurrentAsync();
        await designs.Workflows.DeleteCurrentAsync();
        Assert.True( designs.Dialogs.Previewed is [ { Id: var previewed } ]
            && previewed == saved.Id
            && designs.Find( saved.Id ) is null
            && designs.Host.CandidateDesign is null
            && designs.LastReport == FormattingText.BookThemeDeleted,
            "The selected design was not previewed and deleted" );
    }

    // #261: exporting the selected design writes a portable file and leaves the book as it is. #260: importing previews
    // the name the design will be saved under and saves it only after confirmation.
    [ Fact( DisplayName = "The book designs export the selected design without changing the book and import a colliding name only after confirmation" ) ]
    public async Task DesignExport()
    {
        var designs = await DesignsAsync();
        var steps = designs.Session.HistoryCount;
        var preset = BookThemes.Presets[ 0 ];
        await designs.Workflows.ExportAsync();
        Assert.True( designs.Host.WrittenDesign is null && designs.Host.Reports.Count == 0, "A cancelled export wrote a design" );
        designs.Host.SavePath = () => DesignPath;
        await designs.Workflows.ExportAsync();
        Assert.True( designs.Host.WrittenDesign is { Path: DesignPath } written
            && written.Design.Id == preset.Id
            && designs.Session.HistoryCount == steps
            && designs.LastReport == ControlsText.Format( FormattingText.BookDesignExported, BookThemes.DisplayName( preset ), "house.bpdesign" ),
            "The selected design was not exported or the book changed" );
        designs.Host.LibraryText = await DesignFileAsync( preset );
        await designs.Workflows.ImportAsync();
        designs.Host.PickedPath = DesignPath;
        BookDesignImport? offered = null;
        designs.Dialogs.Import = import =>
        {
            offered = import;
            return false;
        };
        await designs.Workflows.ImportAsync();
        Assert.True( offered is { CollidedName: not null }
            && designs.Session.HistoryCount == steps
            && designs.Host.CandidateDesign is null, "A cancelled import changed the book or showed no collision" );
        // Every reading of the file gives the design a fresh identity, so the confirmed preview names the saved one.
        designs.Dialogs.Import = import =>
        {
            offered = import;
            return true;
        };
        await designs.Workflows.ImportAsync();
        Assert.True( offered is not null
            && designs.Find( offered.Design.Id ) is { } imported
            && imported.Name == offered.Design.Name
            && !BookThemes.IsPreset( imported )
            && designs.Host.CandidateDesign == imported.Id
            && designs.Session.HistoryCount == steps + 1
            && designs.LastReport == ControlsText.Format( FormattingText.BookDesignImported, imported.Name ),
            "The confirmed import was not saved and selected in one step" );
    }

    // #255 (329e239b): a chosen palette becomes the book's own colors in one undoable step and cancelling changes
    // nothing. #257 (04eb1726): Use design colors removes the book's palette, and Undo restores it.
    [ Fact( DisplayName = "The book colors apply a chosen palette in one step, change nothing on cancel and return to the design's colors" ) ]
    public async Task ApplyColors()
    {
        var designs = await DesignsAsync();
        var steps = designs.Session.HistoryCount;
        IReadOnlyList<BookPaletteOption> offered = [];
        designs.Dialogs.ChoosePalette = options =>
        {
            offered = options;
            return null;
        };
        await designs.Workflows.ChooseColorsAsync();
        await designs.Workflows.ApplyColorsAsync( "unknown" );
        Assert.True( offered.Select( option => option.Key ).SequenceEqual( BookColorPresets.All.Select( preset => preset.Key ) )
            && BookPalette.Read( designs.Book ) is null
            && designs.Session.HistoryCount == steps,
            "Cancelling applied a palette or the built-in palettes were not offered" );
        designs.Dialogs.ChoosePalette = options => options[ 1 ].Key;
        await designs.Workflows.ChooseColorsAsync();
        Assert.True( BookPalette.Read( designs.Book ) is { } palette
            && palette.Name == offered[ 1 ].Name
            && palette.Colors.SequenceEqual( BookColorPresets.All[ 1 ].Colors )
            && designs.Session.HistoryCount == steps + 1
            && designs.LastReport == ControlsText.Format( FormattingText.BookColorsApplied, offered[ 1 ].Name ),
            "The chosen palette was not applied in one step" );
        await designs.Workflows.UseDesignColorsAsync();
        Assert.True( BookPalette.Read( designs.Book ) is null
            && designs.LastReport == FormattingText.BookUsesDesignColors, "The design's colors did not replace the palette" );
        await designs.Session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( BookPalette.Read( designs.Book ) is not null, "Undo did not restore the palette" );
    }

    [ Fact( DisplayName = "Built-in palette keys stay usable when saved custom palettes cannot be read" ) ]
    public async Task BuiltInPaletteIgnoresDamagedCatalog()
    {
        var designs = await DesignsAsync();
        await SaveTestPaletteAsync( designs, "House" );
        var path = designs.Book.Resources.Keys.Single( entry => entry.EndsWith( "bookproof-palettes.json", StringComparison.Ordinal ) );
        designs.Book.Resources[ path ] = [ .. "{\"Format\":\"BookProof palettes v1\",\"Palettes\":["u8 ];

        var preset = BookColorPresets.All[ 1 ];
        await designs.Workflows.ApplyColorsAsync( preset.Key );
        Assert.Equal( preset.Name, BookPalette.Read( designs.Book )?.Name );
        var history = designs.Session.HistoryCount;
        await designs.Workflows.ApplyColorsAsync( "unknown" );
        await Assert.ThrowsAsync<InvalidDataException>( () => designs.Workflows.ApplyColorsAsync( "custom:House" ) );
        Assert.Equal( history, designs.Session.HistoryCount );
    }

    [ Fact( DisplayName = "The EPUB keeps separately registered design, origin and palette JSON resources" ) ]
    public async Task RegistersDesignResources()
    {
        var designs = await DesignsAsync();
        var theme = BookThemes.Capture( designs.Book, "House design" );
        await designs.Session.ChangeBookThemeAsync( new( BookThemeOperation.Save, theme ), TestContext.Current.CancellationToken );
        await designs.Workflows.ApplyAsync( theme.Id );
        await SaveTestPaletteAsync( designs, "House palette" );

        ( string Id, string Format )[] resources = [
            ( "bookproof-themes", "BookProof book themes v1" ),
            ( "bookproof-design-origin", "BookProof design origin v1" ),
            ( "bookproof-palettes", "BookProof palettes v1" )
        ];
        foreach ( var ( id, format ) in resources )
        {
            var path = designs.Book.Resources.Keys.Single( entry => entry.EndsWith( $"Styles/{id}.json", StringComparison.Ordinal ) );
            Assert.True( BookAssets.IsRegistered( designs.Book, path ) );
            Assert.StartsWith( $"{{\"Format\":\"{format}\",", Book.Decode( designs.Book.Resources[ path ] ), StringComparison.Ordinal );
        }
    }

    private static Task SaveTestPaletteAsync( DesignCase designs, string name )
    {
        designs.Dialogs.CustomPalette = ( _, _ ) => new( name, BookColorPresets.All[ 0 ].Colors );
        return designs.Workflows.SaveCustomColorsAsync();
    }

    // #256 (d3df3b68): a custom palette starts from the book's colors, may not take a name already offered, is saved
    // and applied in one step and is offered again for reuse.
    [ Fact( DisplayName = "The book colors save a named custom palette in one step, offer it for reuse and change nothing on cancel" ) ]
    public async Task SavedColors()
    {
        var designs = await DesignsAsync();
        var steps = designs.Session.HistoryCount;
        IReadOnlyList<string> start = [];
        IReadOnlyCollection<string> taken = [];
        await OfferedThenCancelledAsync();
        Assert.True( start.SequenceEqual( BookColorPresets.All[ 0 ].Colors )
            && taken.SequenceEqual( BookColorPresets.Names )
            && designs.Session.HistoryCount == steps, "Cancelling changed the book, or the first palette and the taken names were not offered" );
        BookDesignPalette house = new( "House", [ "#ffffff", "#111111", "#222222", "#333333", "#444444" ] );
        designs.Dialogs.CustomPalette = ( _, _ ) => house;
        await designs.Workflows.SaveCustomColorsAsync();
        Assert.True( BookPalette.Read( designs.Book ) is { Name: "House" }
            && designs.Session.HistoryCount == steps + 1
            && designs.LastReport == ControlsText.Format( FormattingText.BookColorsApplied, "House" ),
            "The custom palette was not saved and applied in one step" );
        await designs.Workflows.UseDesignColorsAsync();
        designs.Dialogs.ChoosePalette = options => options.Single( option => option.Name == "House" ).Key;
        await designs.Workflows.ChooseColorsAsync();
        await OfferedThenCancelledAsync();
        Assert.True( BookPalette.Read( designs.Book ) is { Name: "House" }
            && start.SequenceEqual( house.Colors )
            && taken.Contains( "House" ), "The saved palette was not offered for reuse or its name stayed free" );
        return;
        // Records what the palette dialog was offered and cancels it.
        Task OfferedThenCancelledAsync()
        {
            designs.Dialogs.CustomPalette = ( initial, names ) =>
            {
                ( start, taken ) = ( initial, names );
                return null;
            };
            return designs.Workflows.SaveCustomColorsAsync();
        }
    }

    // #258 (5e9aa6df): Restore original design brings back the styling the book had before its first design and
    // clears the gallery's selection; Undo brings the design back.
    [ Fact( DisplayName = "The book designs apply a design, restore the styling the book had before it and undo the restoration" ) ]
    public async Task ApplyDesigns()
    {
        var designs = await DesignsAsync();
        var steps = designs.Session.HistoryCount;
        var design = BookThemes.Presets[ 2 ];
        await designs.Workflows.ApplyAsync( "missing" );
        Assert.True( !BookDesignOrigin.IsAvailable( designs.Book ) && designs.Session.HistoryCount == steps, "An unknown design changed the book" );
        await designs.Workflows.ApplyAsync( design.Id );
        Assert.True( BookDesignOrigin.IsAvailable( designs.Book )
            && designs.Host.CandidateDesign == design.Id
            && designs.LastReport == FormattingText.BookThemeApplied, "Applying a design did not record the original styling" );
        await designs.Workflows.RestoreOriginalAsync();
        Assert.True( !BookDesignOrigin.IsAvailable( designs.Book )
            && designs.Host.CandidateDesign is null
            && designs.LastReport == FormattingText.OriginalBookDesignRestored, "The original styling was not restored" );
        await designs.Session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( BookDesignOrigin.IsAvailable( designs.Book ), "Undo did not bring the design back" );
    }
}
