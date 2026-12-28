using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.App.Startup;
using Vipl.BookProof.Core;
using Vipl.BookProof.DocumentNavigation;
using Vipl.BookProof.DocumentSurfaces;
using Vipl.BookProof.EpubNavigation;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Reading.Localization;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Shell;
using Vipl.BookProof.Shell.Localization;
using Vipl.BookProof.Shell.Preferences;
using Vipl.BookProof.Shell.Routing;
using Vipl.BookProof.TestFixtures;
using Vipl.BookProof.UI.Localization;

namespace Vipl.BookProof.Reading.Contracts;

internal abstract class ReadingContractSuite : BookFixtureSuite
{
    private static ServiceProvider OpenReader( EditionText text )
    {
        var registrations = new ServiceCollection();
        ReadingStudioModules.Manifest.RegisterPreferences( registrations, "profiles" );
        registrations.AddSingleton( new RibbonCatalog( text.Lookup, () => new HashSet<string> { "document-view-preferences" },
            tab => tab.ToString(), id => id, id => id ) );
        return ModuleComposition.Build( registrations, ReadingStudioModules.Modules );
    }

    private static WorkspaceDescriptor CheckComposition( IServiceProvider services, EditionText text )
    {
        var manifest = ReadingStudioModules.Manifest;
        // #651 and #671. Resolving the real Shell preferences must never point Reading at the full edition's profile.
        Check( services.GetRequiredService<StudioAppearance>().SettingsPath == manifest.SettingsPath( "profiles" ) );
        Check( services.GetRequiredService<InterfaceLanguageSetting>().SettingsPath == Path.Combine( "profiles", "BookProof.Reading", "interface-language.json" ) );
        Check( manifest.StartWorkspace == WorkspaceKind.Reading && !string.IsNullOrEmpty( manifest.Version ) );
        Check( manifest.SettingsPath( "profiles" ) == Path.Combine( "profiles", "BookProof.Reading", "appearance.json" ) );
        // #651 and #671. EditionBoundaryTests checks the exact set. Generated registrations must also be unique.
        Check( manifest.Packages.Length == manifest.Packages.Select( entry => entry.Id ).Distinct().Count() );
        // #647 and #671. Build the actual ribbon and menu. A reader has no contextual editor or comparison pages.
        var ribbon = services.GetRequiredService<RibbonContributions>();
        Check( ribbon.ContextTabs.IsEmpty );
        Check( ribbon.Pages.Select( page => page.Tab ).ToHashSet().SetEquals( [ StudioRibbonTab.Reading, StudioRibbonTab.Annotations, StudioRibbonTab.View ] ) );
        // #671 and #649. Resolve deferred titles and buttons without the App, Navigation, Proofing or PDF catalogs.
        foreach ( var page in ribbon.Pages )
        {
            Check( !string.IsNullOrWhiteSpace( page.Title() ) );
            foreach ( var section in ribbon.Sections( page.Tab ) )
            {
                var group = section.Create();
                Check( !group.Items.IsEmpty && !string.IsNullOrWhiteSpace( group.Caption ), section.Id );
            }
        }
        // #647, #671 and #709. The standalone View tab shares Full's section order while supplying its own controls.
        Check( ribbon.Sections( StudioRibbonTab.View ).Select( section => section.Id ).SequenceEqual( [ "document", "panels", "display", "appearance" ] ) );
        Check( ribbon.Sections( StudioRibbonTab.Reading ).All( section => section.Id != "dictionaries" ) );
        var settings = services.GetRequiredService<ApplicationMenuLayout>().Commands( ApplicationMenuLayout.Settings );
        Check( settings.Single().Command == "document-view-preferences" );
        // #647 and #671. Only Shell and Reading supply panels here. Omitted editors contribute no panel commands.
        var panels = services.GetServices<PanelDefinition>().Select( panel => panel.Id ).Order( StringComparer.Ordinal );
        Check( panels.SequenceEqual( [ "annotations", "bookmarks", "history" ] ) );
        Check( !services.GetServices<PanelPlacement>().Any() );
        // #647 and #671. The shared settings survive without Code and Compare. Absent owners contribute no actions.
        var menu = services.GetServices<MenuPlacement>().Select( entry => entry.Command ).ToArray();
        Check( menu.Contains( "document-view-preferences" ) && !menu.Contains( "source-view-preferences" ) );
        Check( services.GetServices<MenuPlacementFactory>().Select( create => create( text.Lookup ) ).All( entry => entry.Command != "mode-compare" ) );
        var registry = new WorkspaceRegistry( services.GetServices<WorkspaceDescriptor>(), kind => kind.ToString(), manifest.StartWorkspace );
        Check( registry.Choices.Single().Kind == WorkspaceKind.Reading );
        var saved = new WorkspaceState
        {
            Workspace = WorkspaceKind.Print
        };
        var layout = registry.Current( saved );
        Check( saved.Workspace == WorkspaceKind.Print );
        Check( layout is { Kind: WorkspaceKind.Reading, First: StudioRibbonTab.Reading } );
        Check( layout.Arrangement == EditingArrangement.Reading && layout.Offers( StudioRibbonTab.Annotations ) );
        return layout;
    }

    internal static async Task ReadAsync()
    {
        var text = new EditionText( () => ReadingStudioModules.Modules );
        await using var services = OpenReader( text );
        var layout = CheckComposition( services, text );
        const string chapter = "chapter.xhtml";
        const BookSide side = BookSide.Revision;
        var book = await ChapterBook( ( chapter, "<p>One <em>passage</em> to mark.</p>" ) );
        var session = new EditingSession();
        session.SetBook( side, book );
        using var view = new SessionScope<EditingSession>( services.GetRequiredService<IServiceScopeFactory>(), session );
        var shell = view.Find<ShellSession>()!;
        Check( shell.Unavailable( layout.Kind, text.Lookup ) is null );
        var transition = shell.Prepare( layout )!;
        Check( transition.TryEnter( session.Workspace.ActiveWorkspace, new(), out _ ) );
        Check( session.Workspace.ActiveWorkspace == WorkspaceKind.Reading );
        Check( view.Find<DocumentSurfacesSession>()?.Active?.Path == chapter );
        Check( view.Find<AnnotationSession>() is not null );
        // #655 and #671. Persist a rendered reading position without importing the editor package.
        var reading = new ReadingPosition( new( side, chapter, TextOffset: 4 ), 0.25 );
        Check( DocumentViewport.Store( session.Workspace, reading, EditorView.Design, true ) );
        Check( DocumentViewport.Restore( session.Workspace, side, book, chapter, EditorView.Design ) == reading );
        // #646 and #671. Both installed providers must bind through the generated edition after trimming.
        var registry = new CommandRouter( () => null, () => [] );
        var paper = session.Workspace.PresentationFor( side );
        var presentation = new PresentationHost( () => paper, () => null, () => Task.CompletedTask,
            ( _, _ ) => Task.FromResult<ReadingPreferences?>( null ) );
        foreach ( var provider in services.GetServices<IPresentationCommands>() )
        {
            provider.Register( registry, presentation );
        }
        Check( registry.HasHandler( "reading-fit-width" ) && registry.HasHandler( "reading-settings" ) );
        Check( registry.HasHandler( "reading-sepia" ) && registry.HasHandler( "reading-book" ) );
        await CheckNavigationAsync( session, text );
        // #655 and #671. Parse the chapter through the same read-only view used for reflow without EditorSurfaces.
        using var content = ReadingChapter.Open( session, new( side, chapter ) );
        Check( content is { IsCurrent: true, BlockCount: 1 } );
        var search = await RenderedBookSearch.FindAsync( session, side, "One passage" );
        var match = search!.Result.Matches.Single();
        Check( match.Document.ReadOnly && search.SelectionFor( session, match ) is not null );
        var buffer = session.Open( side, chapter );
        var bookmarks = view.Find<BookmarkSession>()!;
        var mark = bookmarks.Add( buffer, buffer.Draft, match.Offset, match.Offset + match.Length );
        Check( mark is not null && session.Workspace.Bookmarks.Single() == mark );
        Check( !buffer.Modified && session.Project.After == book );
    }

    internal static async Task RoundTripAsync()
    {
        const string chapter = "desk.xhtml";
        const string module = "optional";
        const string attachment = "sample.bin";
        const string passage = "Marked passage";
        ImmutableArray<byte> bytes = [ 4, 0, 255 ];
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var archive = Path.Combine( folder.FullName, "desk.bookproof" );
            var book = await ChapterBook( ( chapter, $"<p>{passage}</p>" ) );
            var full = new ReviewProject
            {
                After = book,
                Workspace =
                {
                    Mode = WorkMode.Edit,
                    Workspace = WorkspaceKind.Print,
                    Surfaces =
                    {
                        [ WorkspaceKind.Print ] = new()
                        {
                            Layout = WorkspaceLayoutKind.Edit,
                            Preset = new()
                            {
                                NavigatorPinned = true
                            }
                        }
                    }
                }
            };
            var data = JsonElement.Parse( """{"label":"Штампа","pages":[1,2]}""" );
            var attachments = ImmutableDictionary<string, ImmutableArray<byte>>.Empty.Add( attachment, bytes );
            Check( full.TryWriteModule( module, 0, new( 2, data ), attachments ) );
            await full.SaveAsync( archive );

            await using var reader = OpenReader( new( () => ReadingStudioModules.Modules ) );
            var registry = new WorkspaceRegistry( reader.GetServices<WorkspaceDescriptor>(), kind => kind.ToString(), ReadingStudioModules.Manifest.StartWorkspace );
            var project = await ReviewProject.LoadAsync( archive );
            Check( registry.Current( project.Workspace ).Kind == WorkspaceKind.Reading && !registry.Contains( WorkspaceKind.Print ) );
            Check( !project.TryReadModule( module, 1, out _ ) && !project.TryWriteModule( module, 2, new( 1, data ) ) );
            EditingSession session = new( project );
            using var scope = new SessionScope<EditingSession>( reader.GetRequiredService<IServiceScopeFactory>(), session );
            var source = session.Open( BookSide.Revision, chapter );
            var start = OffsetOf( source.Draft, passage );
            var mark = scope.Find<BookmarkSession>()!.Add( source, source.Draft, start, start + passage.Length );
            Check( mark is not null );
            // #655 and #671. The reduced edition owns these changes even when the saved Print workspace is unavailable.
            var annotations = scope.Find<AnnotationSession>()!;
            var note = await annotations.AddAsync( AnnotationKind.Note, source, source.Draft, start + passage.Length, start,
                _ => Task.FromResult<AnnotationNoteChoice?>( new( "Белешка", "blue" ) ) );
            Check( note is { Excerpt: passage, Note: "Белешка", Color: "blue" } );
            Check( annotations.ChangeDisplay( display => display with
            {
                Margin = AnnotationMargin.Left
            } ) );
            var paper = session.Workspace.PresentationFor( source.Side );
            paper.Font = ReadingFont.SansSerif;
            paper.Columns = 2;
            var position = new ReadingPosition( new( source.Side, chapter, TextOffset: 3 ), 0.5 );
            Check( DocumentViewport.Store( session.Workspace, position, EditorView.Design, true ) );
            Check( !session.HasDrafts );
            await project.SaveAsync( archive );

            var reopened = await ReviewProject.LoadAsync( archive );
            Check( reopened.Workspace.Bookmarks.Single().Id == mark!.Id );
            Check( reopened.Workspace.Annotations.Single() == note );
            Check( reopened.Workspace.AnnotationDisplay.Margin == AnnotationMargin.Left );
            Check( reopened.Workspace.PresentationFor( source.Side ) is { Font: ReadingFont.SansSerif, Columns: 2 } );
            Check( DocumentViewport.Restore( reopened.Workspace, source.Side, reopened.After!, chapter, EditorView.Design ) == position );
            Check( new EditingSession( reopened ).Open( source.Side, chapter ).Draft == source.Draft );
            Check( reopened.Workspace.Workspace == WorkspaceKind.Print );
            Check( reopened.Workspace.Surfaces[ WorkspaceKind.Print ].Preset is { NavigatorPinned: true } );
            Check( reopened.TryReadModule( module, 2, out var restored ) && restored is { Version: 2 } && JsonElement.DeepEquals( data, restored.Data ) );
            Check( reopened.ReadModuleAttachment( module, attachment ).SequenceEqual( bytes ) );
        }
        finally
        {
            folder.Delete( true );
        }
    }

    private static CommandRouter ReaderRouter( EditionText text, ImmutableArray<( string Id, string TitleKey, string Icon )> entries,
        Action<CommandRouter> register )
    {
        var definitions = entries.Select( entry =>
            new CommandDefinition( entry.Id, text.Lookup( entry.TitleKey ), ReadingText.RibbonReading, Icon: entry.Icon ) ).ToArray();
        var router = new CommandRouter( () => null, () => definitions );
        router.RegisterContentGroup( () => register( router ) );
        router.VerifyCatalog( definitions.Select( command => command.Id ).ToArray() );
        return router;
    }

    // #646, #649 and #671. The standalone reader must resolve both captions and end-of-book messages without App.
    private static async Task CheckNavigationAsync( EditingSession session, EditionText text )
    {
        var commands = new ReadingNavigationCommands( () => session, text.Lookup );
        string? status = null;
        var clean = false;
        ReadingActions actions = new( () => throw new InvalidOperationException(),
            () => throw new InvalidOperationException(),
            () => ReadingText.ReadingBreaksNeedColumns,
            _ => throw new InvalidOperationException(),
            ( _, _ ) => throw new InvalidOperationException(),
            ( _, _ ) => ScreenTurn.NotReading,
            message => status = message,
            () => clean = !clean );
        var router = ReaderRouter( text, ReadingNavigationCommands.Definitions, registry => commands.Register( registry, actions ) );
        // #434 and #655. An independent reader can enter clean view without installing the editor.
        Check( await router.ExecuteAsync( "reading-clean" ) is null && clean );
        Check( await router.ExecuteAsync( "read-previous-chapter" ) is null && status == ReadingText.ReadAtFirstChapter );
        Check( await router.ExecuteAsync( "read-next-chapter" ) is null && status == ReadingText.ReadAtLastChapter );
        Check( await router.ExecuteAsync( "read-next-screen" ) is null && status == ReadingText.ReadOpenDesignFirst );
        // #414. The reason why source pages cannot break the columns has to be readable in every language of the standalone reader as well.
        Check( await router.ExecuteAsync( ReadingNavigationCommands.BreakAtPages ) == ReadingText.ReadingBreaksNeedColumns );
        var titles = BookmarkCommands.Definitions
            .Select( command => command.TitleKey )
            .Concat( AnnotationCommands.Creation.Select( command => command.TitleKey ) )
            .Concat( AnnotationCommands.Selection.Select( command => command.TitleKey ) )
            .Concat( AnnotationDisplayCommands.Margins.Select( command => command.TitleKey ) )
            .Concat( AnnotationDisplayCommands.Visibility.Select( command => command.TitleKey ) )
            .Concat( SourcePageCommands.Definitions.Select( command => command.TitleKey ) )
            .Concat( InkCommands.Definitions.Select( command => command.TitleKey ) )
            .Concat( InkBrushCommands.Definitions.Select( command => command.TitleKey ) )
            .Concat( DocumentFlowCommands.Layout.Select( command => command.TitleKey ) );
        foreach ( var key in titles )
        {
            Check( !string.IsNullOrWhiteSpace( text.Lookup( key ) ), key );
        }
    }

    internal static async Task FollowNoteAsync()
    {
        const string chapter = "chapter.xhtml";
        const string notes = "notes.xhtml";
        var book = await ChapterBook(
            ( chapter, "<p>Chapter<a id='ref' role='doc-noteref' href='notes.xhtml#note'>1</a></p>" ),
            ( notes, "<aside id='note' role='doc-endnote'><p>Endnote text</p></aside>" ) );
        var session = new EditingSession();
        session.SetBook( BookSide.Original, book );
        var note = BookNotes.Read( book ).Single();
        Check( note is { ReferencePath: chapter, ReferenceId: "ref", NotePath: notes, NoteId: "note", Kind: NoteKind.Endnote, Problem: NoteProblem.None } );
        var buffer = session.Open( BookSide.Original, note.NotePath! );
        Check( buffer is { ReadOnly: true, Modified: false } && buffer.Draft.Contains( note.Text, StringComparison.Ordinal ) );
        Check( session is { HasDrafts: false, CanUndo: false } );
    }

    internal static async Task FollowPageAsync()
    {
        const string chapter = "chapter.xhtml";
        const string second = "second.xhtml";
        var book = await ChapterBook(
            ( chapter, "<p>Opening <span id='first' role='doc-pagebreak' aria-label='1'></span>word</p>" ),
            ( second, "<p>Again <span id='second' role='doc-pagebreak' aria-label='1'></span>end</p>" ) );
        var session = new EditingSession();
        session.SetBook( BookSide.Original, book );
        session.Open( BookSide.Original, chapter );
        var version = session.ChangeVersion;
        var text = new EditionText( () => ReadingStudioModules.Modules );
        string? status = null;
        List<DocumentLocation> opened = [];
        var pages = new SourcePageCommands( () => session, () => ( session.ActiveBuffer!, 0 ), _ => Task.FromResult<int?>( 0 ), OpenAsync, message => status = message );
        var router = ReaderRouter( text, SourcePageCommands.Definitions, registry => pages.Register( registry, () => null ) );

        // #435. A shared viewport offset and identical labels must not lose the exact marker or wrap at the end.
        Check( await router.ExecuteAsync( "source-page-go" ) is null && opened is [ { Path: chapter, ElementId: "first" } ] );
        Check( await router.ExecuteAsync( "source-page-next" ) is null && opened is [ _, { Path: second, ElementId: "second" } ] );
        Check( await router.ExecuteAsync( "source-page-next" ) is null && status == ReadingText.NoNextSourcePage && opened.Count == 2 );
        Check( await router.ExecuteAsync( "source-page-previous" ) is null && opened is [ _, _, { Path: chapter, ElementId: "first" } ] );
        Check( session.ChangeVersion == version && !session.HasDrafts && session.Buffers.All( buffer => buffer.ReadOnly ) );
        return;

        Task OpenAsync( DocumentLocation location, Func<bool> current )
        {
            Check( current() );
            session.Open( location.Side, location.Path );
            session.Workspace.ActivePath = location.Path;
            opened.Add( location );
            return Task.CompletedTask;
        }
    }

    internal static Task CheckTranslations()
    {
        var latin = CultureInfo.GetCultureInfo( "sr-Latn" );
        var cyrillic = CultureInfo.GetCultureInfo( "sr-Cyrl" );
        Check( ReadingText.Resources.GetString( nameof( ReadingText.RibbonBookmarks ), latin ) == "Obeleživači" );
        Check( ReadingText.Resources.GetString( nameof( ReadingText.RibbonBookmarks ), cyrillic ) == "Обележивачи" );
        Check( ControlsText.Resources.GetString( nameof( ControlsText.Cancel ), latin ) == "Otkaži" );
        Check( ControlsText.Resources.GetString( nameof( ControlsText.Cancel ), cyrillic ) == "Откажи" );
        return Task.CompletedTask;
    }

    internal static Task CheckOutput()
    {
        var files = Directory.EnumerateFiles( AppContext.BaseDirectory, "*", SearchOption.AllDirectories )
            .Select( Path.GetFileName ).ToHashSet( StringComparer.OrdinalIgnoreCase );
        // #660 and #671. Include transitive implementation assemblies, even if the code never loads them.
        var expected = ReadingStudioModules.Manifest.Packages.Select( package => package.Id == "BookProof.Module.Composition"
            ? "BookProof.Modules.dll" : package.Id.Replace( "BookProof.Module.", "BookProof.", StringComparison.Ordinal ) + ".dll" )
            .ToHashSet( StringComparer.OrdinalIgnoreCase );
        expected.Add( "BookProof.Reading.Contracts.dll" );
        expected.Add( "BookProof.TestFixtures.dll" );
        // #675. BookFixtureSuite inherits PortableBookFixtures from the shared document test assembly.
        expected.Add( "BookProof.Document.TestFixtures.dll" );
        var delivered = files.OfType<string>().Where( file => file.StartsWith( "BookProof.", StringComparison.OrdinalIgnoreCase ) &&
            file.EndsWith( ".dll", StringComparison.OrdinalIgnoreCase ) && !file.EndsWith( ".resources.dll", StringComparison.OrdinalIgnoreCase ) ).ToArray();
        expected.SymmetricExceptWith( delivered );
        Check( expected.Count == 0, string.Join( ", ", expected ) );
        Check( !files.Contains( "BookProof.dll" ) );
        Check( files.Contains( "BookProof.Reading.dll" ) && files.Contains( "BookProof.Workspaces.Reading.dll" ) );
        foreach ( var excluded in new[]
            {
                "BookProof.App", "BookProof.EditorSurfaces", "BookProof.SourceEditing", "BookProof.BlockEditing", "BookProof.Review", "BookProof.ReviewEngine",
                "BookProof.StyleEngine", "BookProof.Print", "BookProof.PrintModel", "BookProof.PrintSetup", "BookProof.PdfEvidence",
                "BookProof.Zotero", "BookProof.Zotero.Desktop", "AvaloniaEdit", "PDFtoImage", "PeachPDF"
            } )
        {
            Check( !files.Contains( excluded + ".dll" ), excluded );
        }
        Check( files.All( file => file?.Contains( "pdfium", StringComparison.OrdinalIgnoreCase ) != true ) );
        return Task.CompletedTask;
    }

    /// <summary>Beside the .NET runtime of a self-contained output, a reader delivers only the libraries that shape and draw text.</summary>
    internal static Task CheckNativeLibraries()
    {
        // #671 and #675. Portable test builds omit the RID. A published reader must match its native host.
        var manifest = ReadingStudioModules.Manifest;
        Check( manifest.TargetFramework == "net11.0", manifest.TargetFramework );
        Check( manifest.RuntimeIdentifier.Length == 0 || manifest.RuntimeIdentifier == RuntimeInformation.RuntimeIdentifier, manifest.RuntimeIdentifier );
        string[] drawing = [ "libHarfBuzzSharp", "libSkiaSharp" ];
        string[] runtime = [ "libSystem.", "libclr", "libcoreclr", "libhostfxr", "libhostpolicy", "libmscor" ];
        var native = Path.DirectorySeparatorChar + "native" + Path.DirectorySeparatorChar;
        var delivered = Directory.EnumerateFiles( AppContext.BaseDirectory, "*", SearchOption.AllDirectories )
            .Where( file => Path.GetExtension( file ) is ".so" or ".dylib" || file.Contains( native, StringComparison.Ordinal ) )
            .Select( file => Path.GetFileNameWithoutExtension( file ) )
            .Distinct( StringComparer.Ordinal )
            .ToArray();
        Check( delivered.Contains( drawing[ 0 ] ) );
        string[] others = [ .. delivered.Except( drawing ).Where( name => !runtime.Any( prefix => name.StartsWith( prefix, StringComparison.Ordinal ) ) ) ];
        Check( others.Length == 0, string.Join( ", ", others ) );
        return Task.CompletedTask;
    }

    /// <summary>Reads each font through the index of the Avalonia resources: its length, the TrueType version and the table that maps characters.</summary>
    internal static Task CheckFonts()
    {
        const int indexVersion = 2;
        const int directoryLength = 512;
        using var reader = new BinaryReader( typeof( ControlsText ).Assembly.GetManifestResourceStream( "!AvaloniaResources" )! );
        var content = reader.ReadInt32() + sizeof( int );
        Check( reader.ReadInt32() == indexVersion );
        var entries = Enumerable.Range( 0, reader.ReadInt32() )
            .Select( _ => ( Path: reader.ReadString(), Offset: reader.ReadInt32(), Size: reader.ReadInt32() ) )
            .ToDictionary( entry => entry.Path );
        string[] fonts = [ "DejaVuSerif", "DejaVuSerif-Bold", "DejaVuSerif-Italic", "DejaVuSerif-BoldItalic", "DejaVuSansMono" ];
        foreach ( var font in fonts )
        {
            var entry = entries[ $"/Assets/Fonts/{font}.ttf" ];
            Check( entry.Size > directoryLength, font );
            reader.BaseStream.Position = content + entry.Offset;
            var directory = reader.ReadBytes( directoryLength ).AsSpan();
            Check( directory.StartsWith( "\0\u0001\0\0"u8 ) && directory.IndexOf( "cmap"u8 ) > 0, font );
        }
        return Task.CompletedTask;
    }
}
