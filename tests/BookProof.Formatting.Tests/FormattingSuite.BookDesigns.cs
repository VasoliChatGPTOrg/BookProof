using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.Formatting.Tests;

internal sealed partial class FormattingSuite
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

        public Task<BookTheme?> DefineDesignAsync( BookTheme initial, bool create ) => Task.FromResult( Scripted( Define )( initial, create ) );

        public Task<string?> RenameDesignAsync( BookTheme design ) => Task.FromResult( Scripted( Rename )( design ) );

        public Task<bool> ImportDesignAsync( BookDesignImport import ) => Task.FromResult( Scripted( Import )( import ) );

        public Task PreviewDesignAsync( BookTheme design )
        {
            Previewed.Add( design );
            return Task.CompletedTask;
        }

        public Task<BookDesignPalette?> CustomPaletteAsync( IReadOnlyList<string> initial, IReadOnlyCollection<string> takenNames ) =>
            Task.FromResult( Scripted( CustomPalette )( initial, takenNames ) );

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

    /// <summary>The text of the portable file a design is exported to.</summary>
    private static async Task<string> DesignFileAsync( BookTheme design )
    {
        var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + BookDesignFile.FileExtension );
        try
        {
            await BookDesignFile.WriteAsync( design, null, path, [] );
            return await File.ReadAllTextAsync( path );
        }
        finally
        {
            File.Delete( path );
        }
    }

    // #677 (step 3 of the extraction map in docs/design/MODULE-INVENTORY-644.md). The workflows of the book's designs and
    // colors moved from StudioWindow.DesignGallery and StudioWindow.BookColors to the module, so their rules are checked
    // here without a window. The GUI suite keeps the end-to-end checks of the same requirements through the real dialogs.
    private async Task BookDesignsAsync()
    {
        // #239 (8891740c): the design editor saves only a confirmed definition and the saved design becomes the gallery's
        // selection; a built-in design is edited as a named copy. #259 (f103001d): only a saved design is renamed, to a
        // name no built-in design shows, keeping its identity.
        await Test( "The book designs save a confirmed definition, edit a built-in design as a copy and rename only a saved design to a free name",
            async () =>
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
            Check( designs.Session.HistoryCount == steps && designs.Host.Reports.Count == 0 && designs.Host.CandidateDesign is null,
                "A cancelled or outdated definition changed the book" );

            designs.Session.UpdateDraft( buffer, source );
            steps = designs.Session.HistoryCount;
            designs.Dialogs.Define = ( initial, create ) =>
            {
                Check( create && initial.Name == FormattingText.NewBookTheme, "New did not offer a capture of the book under the default name" );
                return initial with
                {
                    Name = "House style"
                };
            };
            await designs.Workflows.EditAsync( BookDesignEdit.New );
            var saved = BookThemes.Catalog( designs.Book ).Single( theme => theme.Name == "House style" );
            Check( designs.Host.CandidateDesign == saved.Id && designs.Workflows.Current().Id == saved.Id && designs.Session.HistoryCount == steps + 1
                && designs.LastReport == FormattingText.BookThemeSaved,
                "The confirmed definition was not saved and selected in one step" );

            designs.Dialogs.Define = ( initial, create ) =>
            {
                Check( !create && initial.Id == saved.Id, "Modify did not offer the saved design itself" );
                return null;
            };
            await designs.Workflows.EditAsync( BookDesignEdit.Modify );
            var preset = BookThemes.Presets[ 0 ];
            designs.Host.CandidateDesign = preset.Id;
            designs.Dialogs.Define = ( initial, create ) =>
            {
                Check( create && initial.Id != preset.Id && initial.Name == FormattingText.Format( FormattingText.NamedStyleCopy, BookThemes.DisplayName( preset ) ),
                    "A built-in design was not offered as a named copy" );
                return null;
            };
            await designs.Workflows.EditAsync( BookDesignEdit.Modify );
            designs.Dialogs.Rename = _ => "Press style";
            await RefusedAsync( designs.Workflows.RenameAsync, ErrorText.BuiltinBookThemesAreReadOnly );

            designs.Host.CandidateDesign = saved.Id;
            designs.Dialogs.Rename = _ => " Press style ";
            await designs.Workflows.RenameAsync();
            Check( designs.Find( saved.Id ) is { Name: "Press style" } && designs.Host.CandidateDesign == saved.Id
                && designs.LastReport == FormattingText.Format( FormattingText.BookDesignRenamed, "Press style" ),
                "The saved design was not renamed: " + designs.LastReport );
            designs.Dialogs.Rename = _ => BookThemes.DisplayName( preset );
            await RefusedAsync( designs.Workflows.RenameAsync, ErrorText.BookThemeNameIsBuiltIn );
            Check( designs.Find( saved.Id ) is { Name: "Press style" }, "A built-in name was accepted" );

            await designs.Workflows.PreviewCurrentAsync();
            await designs.Workflows.DeleteCurrentAsync();
            Check( designs.Dialogs.Previewed is [ { Id: var previewed } ] && previewed == saved.Id && designs.Find( saved.Id ) is null
                && designs.Host.CandidateDesign is null && designs.LastReport == FormattingText.BookThemeDeleted,
                "The selected design was not previewed and deleted" );
        } );

        // #261: exporting the selected design writes a portable file and leaves the book as it is. #260: importing previews
        // the name the design will be saved under and saves it only after confirmation.
        await Test( "The book designs export the selected design without changing the book and import a colliding name only after confirmation",
            async () =>
        {
            var designs = await DesignsAsync();
            var steps = designs.Session.HistoryCount;
            var preset = BookThemes.Presets[ 0 ];
            await designs.Workflows.ExportAsync();
            Check( designs.Host.WrittenDesign is null && designs.Host.Reports.Count == 0, "A cancelled export wrote a design" );
            designs.Host.SavePath = () => DesignPath;
            await designs.Workflows.ExportAsync();
            Check( designs.Host.WrittenDesign is { Path: DesignPath } written && written.Design.Id == preset.Id && designs.Session.HistoryCount == steps
                && designs.LastReport == FormattingText.Format( FormattingText.BookDesignExported, BookThemes.DisplayName( preset ), "house.bpdesign" ),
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
            Check( offered is { CollidedName: not null } && designs.Session.HistoryCount == steps && designs.Host.CandidateDesign is null,
                "A cancelled import changed the book or showed no collision" );

            // Every reading of the file gives the design a fresh identity, so the confirmed preview names the saved one.
            designs.Dialogs.Import = import =>
            {
                offered = import;
                return true;
            };
            await designs.Workflows.ImportAsync();
            Check( offered is not null && designs.Find( offered.Design.Id ) is { } imported && imported.Name == offered.Design.Name && !BookThemes.IsPreset( imported )
                && designs.Host.CandidateDesign == imported.Id && designs.Session.HistoryCount == steps + 1
                && designs.LastReport == FormattingText.Format( FormattingText.BookDesignImported, imported.Name ),
                "The confirmed import was not saved and selected in one step" );
        } );

        // #255 (329e239b): a chosen palette becomes the book's own colors in one undoable step and cancelling changes
        // nothing. #257 (04eb1726): Use design colors removes the book's palette, and Undo restores it.
        await Test( "The book colors apply a chosen palette in one step, change nothing on cancel and return to the design's colors",
            async () =>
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
            Check( offered.Select( option => option.Key ).SequenceEqual( BookColorPresets.All.Select( preset => preset.Key ) ) && BookPalette.Read( designs.Book ) is null
                && designs.Session.HistoryCount == steps,
                "Cancelling applied a palette or the built-in palettes were not offered" );

            designs.Dialogs.ChoosePalette = options => options[ 1 ].Key;
            await designs.Workflows.ChooseColorsAsync();
            Check( BookPalette.Read( designs.Book ) is { } palette && palette.Name == offered[ 1 ].Name && palette.Colors.SequenceEqual( BookColorPresets.All[ 1 ].Colors )
                && designs.Session.HistoryCount == steps + 1 && designs.LastReport == FormattingText.Format( FormattingText.BookColorsApplied, offered[ 1 ].Name ),
                "The chosen palette was not applied in one step" );

            await designs.Workflows.UseDesignColorsAsync();
            Check( BookPalette.Read( designs.Book ) is null && designs.LastReport == FormattingText.BookUsesDesignColors, "The design's colors did not replace the palette" );
            await designs.Session.UndoAsync();
            Check( BookPalette.Read( designs.Book ) is not null, "Undo did not restore the palette" );
        } );

        // #256 (d3df3b68): a custom palette starts from the book's colors, may not take a name already offered, is saved
        // and applied in one step and is offered again for reuse.
        await Test( "The book colors save a named custom palette in one step, offer it for reuse and change nothing on cancel",
            async () =>
        {
            var designs = await DesignsAsync();
            var steps = designs.Session.HistoryCount;
            IReadOnlyList<string> start = [];
            IReadOnlyCollection<string> taken = [];
            await OfferedThenCancelledAsync();
            Check( start.SequenceEqual( BookColorPresets.All[ 0 ].Colors ) && taken.SequenceEqual( BookColorPresets.Names ) && designs.Session.HistoryCount == steps,
                "Cancelling changed the book, or the first palette and the taken names were not offered" );

            BookDesignPalette house = new( "House", [ "#ffffff", "#111111", "#222222", "#333333", "#444444" ] );
            designs.Dialogs.CustomPalette = ( _, _ ) => house;
            await designs.Workflows.SaveCustomColorsAsync();
            Check( BookPalette.Read( designs.Book ) is { Name: "House" } && designs.Session.HistoryCount == steps + 1
                && designs.LastReport == FormattingText.Format( FormattingText.BookColorsApplied, "House" ),
                "The custom palette was not saved and applied in one step" );

            await designs.Workflows.UseDesignColorsAsync();
            designs.Dialogs.ChoosePalette = options => options.Single( option => option.Name == "House" ).Key;
            await designs.Workflows.ChooseColorsAsync();
            await OfferedThenCancelledAsync();
            Check( BookPalette.Read( designs.Book ) is { Name: "House" } && start.SequenceEqual( house.Colors ) && taken.Contains( "House" ),
                "The saved palette was not offered for reuse or its name stayed free" );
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
        } );

        // #258 (5e9aa6df): Restore original design brings back the styling the book had before its first design and
        // clears the gallery's selection; Undo brings the design back.
        await Test( "The book designs apply a design, restore the styling the book had before it and undo the restoration",
            async () =>
        {
            var designs = await DesignsAsync();
            var steps = designs.Session.HistoryCount;
            var design = BookThemes.Presets[ 2 ];
            await designs.Workflows.ApplyAsync( "missing" );
            Check( !BookDesignOrigin.IsAvailable( designs.Book ) && designs.Session.HistoryCount == steps, "An unknown design changed the book" );

            await designs.Workflows.ApplyAsync( design.Id );
            Check( BookDesignOrigin.IsAvailable( designs.Book ) && designs.Host.CandidateDesign == design.Id && designs.LastReport == FormattingText.BookThemeApplied,
                "Applying a design did not record the original styling" );
            await designs.Workflows.RestoreOriginalAsync();
            Check( !BookDesignOrigin.IsAvailable( designs.Book ) && designs.Host.CandidateDesign is null && designs.LastReport == FormattingText.OriginalBookDesignRestored,
                "The original styling was not restored" );
            await designs.Session.UndoAsync();
            Check( BookDesignOrigin.IsAvailable( designs.Book ), "Undo did not bring the design back" );
        } );
    }
}
