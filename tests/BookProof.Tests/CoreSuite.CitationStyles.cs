using System.Text.Json.Nodes;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private const string ApaStyleId = "http://www.zotero.org/styles/apa";
    private const string ChicagoNotesStyleId = "http://www.zotero.org/styles/chicago-notes-bibliography";
    private const string IeeeStyleId = "http://www.zotero.org/styles/ieee";

    private static readonly BibliographicKey ZicRecord = new( "zotero", "personal", "ZIC" );
    private static readonly BibliographicKey NikolicRecord = new( "zotero", "personal", "NIKOLIC" );

    /// <summary>Two chapters whose citations the library lists out of reading order, with one citation whose anchor is gone.</summary>
    private static async Task<( EditingSession Session, CitationLibrary Library )> StyledCitationSession( Book? original = null )
    {
        var book = await ChapterBook( ( "a.xhtml", "<p id='a1'>Prvo (Žić 2024)</p><p id='a2'>Drugo (Nikolić 2020)</p>" ),
            ( "b.xhtml", "<p id='b1'>Треће (Жић 2024)</p>" ) ).ConfigureAwait( false );
        var session = new EditingSession( new ReviewProject
        {
            Before = original,
            After = book
        } );
        var library = new CitationLibrary
        {
            Items =
            [
                new( ZicRecord, new()
                {
                    Type = "book",
                    Title = "О читању",
                    Date = "2024",
                    Language = "sr-Cyrl",
                    Creators = [ new( "author", "Жић", "Ана" ) ]
                } ),
                new( NikolicRecord, new()
                {
                    Type = "book",
                    Title = "Tipografija",
                    Date = "2020",
                    Creators = [ new( "author", "Nikolić", "Nada" ) ]
                } )
            ],
            Occurrences =
            [
                Cited( "b.xhtml", "b1", "(Жић 2024)", 6, new( ZicRecord ) ),
                Cited( "a.xhtml", "a2", "(Nikolić 2020)", 6, new( NikolicRecord ) ),
                Cited( "a.xhtml", "a1", "(Žić 2024)", 5, new( ZicRecord, "page", "12" ) )
            ]
        };
        session.ChangeCitations( session.Project.Citations, library );
        return ( session, session.Project.Citations );

        CitationOccurrence Cited( string path, string id, string text, int start, CitationItem item ) =>
            new( Guid.NewGuid(), CitationOwnership.LinkedExisting, new( path, id, text, start ), [ item ] );
    }

    /// <summary>The library with one more citation whose anchor element was removed from the book after it was linked.</summary>
    private static CitationLibrary WithRemovedAnchor( CitationLibrary library ) => library with
    {
        Occurrences = library.Occurrences.Add( library.Occurrences[ 1 ] with
        {
            Id = Guid.NewGuid(),
            Anchor = new( "a.xhtml", "gone", "(Nikolić 2020)", 6 )
        } )
    };

    private static CitationStyleChoice BundledStyle( string id, string? locale = null ) =>
        new( CitationStyleCatalog.Bundled.Single( option => option.Id == id ), locale );

    private static byte[] CslFixtureBytes( string name )
    {
        using var stream = typeof( CoreSuite ).Assembly.GetManifestResourceStream( "BookProof.Tests.Csl." + name ) ?? throw new InvalidOperationException( name );
        using var memory = new MemoryStream();
        stream.CopyTo( memory );
        return memory.ToArray();
    }

    private static Dictionary<string, byte[]> ResourceBytes( Book book ) => book.Resources.ToDictionary( entry => entry.Key, entry => entry.Value.ToArray() );

    private static bool SameResources( Book book, Dictionary<string, byte[]> bytes ) =>
        book.Resources.Count == bytes.Count && book.Resources.All( entry => bytes.TryGetValue( entry.Key, out var saved ) && entry.Value.AsSpan().SequenceEqual( saved ) );

    private async Task CitationStyleChecks()
    {
        // Issue #392 (choose installed CSL styles; test APA/Chicago note/numeric variants): the bundled styles, including the
        // BookProof author-date default that Add citation (#388) renders with, must parse offline with their CSL IDs, versions and
        // citation formats, and render the book's citations in each kind of style.
        await Test( "Bundled APA, BookProof author-date, Chicago note, Chicago author-date and IEEE styles parse offline and render the book's citations in reading order",
            async () =>
            {
                var styles = CitationStyleCatalog.Bundled;
                SameTexts( styles.Select( option => option.Id ), ApaStyleId, CitationStyleCatalog.DefaultId, "http://www.zotero.org/styles/chicago-author-date", ChicagoNotesStyleId,
                    IeeeStyleId );
                Check( styles.All( option => option is { Origin: CitationStyleOrigin.Bundled, Source: null } && !string.IsNullOrEmpty( option.Style.Updated ) ),
                    "A bundled style has no version or carries its source into the project" );
                SameTexts( styles.Select( option => option.Style.CitationFormat ?? "" ), "author-date", "author-date", "author-date", "note", "numeric" );
                Check( styles.Count( option => option.Style.IsNoteStyle ) == 1 && BundledStyle( ChicagoNotesStyleId ).Option.Style.IsNoteStyle, "Only Chicago notes is a note style" );

                var ( session, library ) = await StyledCitationSession().ConfigureAwait( false );
                var scope = CitationScope.Collect( library, session.Project.After! );
                var apa = scope.Render( BundledStyle( ApaStyleId ) );
                SameTexts( apa.Citations.Select( citation => citation.Text ), "(Жић, 2024, p. 12)", "(Nikolić, 2020)", "(Жић, 2024)" );
                SameTexts( apa.Bibliography.Select( entry => entry.Text ), "Nikolić, N. (2020). Tipografija.", "Жић, А. (2024). О читању." );
                var ieee = scope.Render( BundledStyle( IeeeStyleId, "sr-Latn-RS" ) );
                Check( ieee.Language == "sr-Latn-RS", "The chosen locale was not used" );
                SameTexts( ieee.Citations.Select( citation => citation.Text ), "[1, str. 12]", "[2]", "[1]" );
                SameTexts( ieee.Bibliography.Select( entry => entry.Text ), "[1]А. Жић, О читању. 2024.", "[2]N. Nikolić, Tipografija. 2020." );
                var notes = scope.Render( BundledStyle( ChicagoNotesStyleId ) );
                SameTexts( notes.Citations.Select( citation => citation.Text ), "Ана Жић, О читању (2024), 12.", "Nada Nikolić, Tipografija (2020).", "Жић, О читању." );
            } ).ConfigureAwait( false );

        // Issue #392 (test APA/Chicago note/numeric variants): the bundled Chicago styles put their parts in a delimited group through
        // choose; CSL 1.0.2 applies the group's delimiter within the chosen branch, without which every Chicago citation runs together.
        await Test( "A group's delimiter separates the outputs of the branch a child choose selects, including nested choices",
            () =>
            {
                const string layout = """
                                      <group delimiter=", ">
                                        <choose><if variable="title"><text variable="title"/><choose><if type="book"><text variable="publisher"/><text value="tip"/></if></choose></if></choose>
                                        <choose><if variable="volume"><text variable="volume"/></if></choose>
                                        <text value="kraj"/>
                                      </group>
                                      """;
                var rendering = RenderCsl( CslStyle.Parse( CslStyleSource( layout ) ), [ CslClusterOf( "c1", new CslCite( "nikolic2020a" ) ) ] );
                SameText( rendering.Citations.Single().Text, "Tipografija, Clio, tip, kraj" );
                var undelimited = RenderCsl( CslStyle.Parse( CslStyleSource( "<choose><if variable='title'><text variable='title'/><text variable='publisher'/></if></choose>" ) ),
                    [ CslClusterOf( "c1", new CslCite( "nikolic2020a" ) ) ] );
                SameText( undelimited.Citations.Single().Text, "TipografijaClio" );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        // Issue #392 (switching style previews affected generated citations; queries/preview/cancel leave dirty/history unchanged;
        // persist project style ID/version and locale): previewing must not touch the book, and committing a style changes only the
        // project setting as one undoable step that survives saving and reopening.
        await Test( "Choosing a citation style previews without changes, then saves its ID, version and locale as one Undo step without touching the book",
            async () =>
            {
                var ( session, library ) = await StyledCitationSession().ConfigureAwait( false );
                var revision = session.Project.After!;
                var bytes = ResourceBytes( revision );
                var ( history, version ) = ( session.HistoryCount, session.ChangeVersion );
                var scope = CitationScope.Collect( library, revision );
                var choice = BundledStyle( ApaStyleId, "sr-Cyrl-RS" );
                var preview = CitationScope.Preview( scope, library, choice );
                Check( preview.Citations.Length == 3 && preview.Bibliography.Length == 2 && preview.Language == "sr-Cyrl-RS", "The preview did not render the cited records" );
                Check( session.HistoryCount == history && session.ChangeVersion == version && ReferenceEquals( session.Project.Citations, library ),
                    "Previewing a style changed the project" );

                session.ChangeCitations( library, CitationStyleCatalog.Choose( library, choice ) );
                var chosen = session.Project.Citations;
                Check( chosen.Style == ApaStyleId && chosen.StyleVersion == choice.Option.Style.Updated && chosen is { StyleLocale: "sr-Cyrl-RS", CustomStyle: null },
                    "The project did not save the style ID, version and locale" );
                Check( chosen.Items.SequenceEqual( library.Items ) && chosen.Occurrences.SequenceEqual( library.Occurrences ), "Choosing a style changed references or citations" );
                Check( session.HistoryCount == history + 1 && session.Dirty && SameResources( revision, bytes ), "Choosing a style was not one step or changed the book" );
                session.ChangeCitations( chosen, CitationStyleCatalog.Choose( chosen, choice ) );
                Check( session.HistoryCount == history + 1, "Choosing the current style again created a step" );

                var reopened = await SavedAndReopened( session.Project ).ConfigureAwait( false );
                var resolved = CitationStyleCatalog.Resolve( reopened.Citations );
                Check( resolved is { Problem: null, VersionChanged: false, Option.Id: ApaStyleId } && reopened.Citations.StyleLocale == "sr-Cyrl-RS",
                    "The reopened project did not resolve its saved style and locale" );
                Check( SameResources( reopened.After!, bytes ), "Saving the style setting changed the saved book" );

                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.Citations.Style is null && session.Project.Citations.StyleLocale is null && SameResources( revision, bytes ), "Undo did not restore the previous setting" );
            } ).ConfigureAwait( false );

        // Issue #392 (import valid local .csl style; validate dependent styles/parent availability; invalid file; offline reopen):
        // an imported style must render after reopening without its file, and unusable files must be refused with the processor's
        // reason instead of becoming the project style.
        await Test( "An imported CSL style is saved in the project and renders after reopening offline, while dependent, malformed and oversized files are refused",
            async () =>
            {
                var ( session, library ) = await StyledCitationSession().ConfigureAwait( false );
                var imported = CitationStyleCatalog.Import( CslFixtureBytes( "bookproof-author-date.csl" ) );
                Check( imported is { Origin: CitationStyleOrigin.Imported, Id: "urn:bookproof:test:author-date" } && imported.Source!.Contains( "BookProof test author-date", StringComparison.Ordinal ),
                    "The imported style lost its ID or source" );
                var choice = new CitationStyleChoice( imported, null );
                var expected = CitationScope.Collect( library, session.Project.After! ).Render( choice );
                session.ChangeCitations( library, CitationStyleCatalog.Choose( library, choice ) );
                Check( session.Project.Citations.CustomStyle == imported.Source, "The project did not keep the imported style's source" );

                var reopened = await SavedAndReopened( session.Project ).ConfigureAwait( false );
                var resolved = CitationStyleCatalog.Resolve( reopened.Citations );
                Check( resolved is { Problem: null, Option.Origin: CitationStyleOrigin.Imported }, "The reopened project could not read its imported style" );
                var rendered = CitationScope.Collect( reopened.Citations, reopened.After! ).Render( new( resolved.Option!, reopened.Citations.StyleLocale ) );
                SameTexts( rendered.Citations.Select( citation => citation.Text ), [ .. expected.Citations.Select( citation => citation.Text ) ] );
                SameTexts( rendered.Bibliography.Select( entry => entry.Xhtml ), [ .. expected.Bibliography.Select( entry => entry.Xhtml ) ] );

                const string dependent = """
                                         <style xmlns="http://purl.org/net/xbiblio/csl" version="1.0"><info><title>Journal of Tests</title><id>urn:test:journal</id>
                                         <link href="http://www.zotero.org/styles/apa" rel="independent-parent"/></info></style>
                                         """;
                CslRefused( () => CitationStyleCatalog.Import( Encoding.UTF8.GetBytes( dependent ) ), ErrorText.Format( ErrorText.CslStyleDependent, ApaStyleId ) );
                CslRefused( () => CitationStyleCatalog.Import( new byte[] { 0x3c, 0xff, 0xfe } ), ErrorText.CslStyleMalformed );
                CslRefused( () => CitationStyleCatalog.Import( Encoding.UTF8.GetBytes( "<style><citation>" ) ), ErrorText.CslStyleMalformed );
                CslRefused( () => CitationStyleCatalog.Import( new byte[ CslLimits.MaximumStyleCharacters * 3 + 1 ] ),
                    ErrorText.Format( ErrorText.CslStyleTooLarge, CslLimits.MaximumStyleCharacters ) );

                var anonymous = Encoding.UTF8.GetBytes( CslStyleSource( "<text variable='title'/>" ).Replace( "<id>urn:bookproof:test:fixture</id>", "", StringComparison.Ordinal ) );
                var derived = CitationStyleCatalog.Import( anonymous ).Id;
                Check( derived.StartsWith( "urn:bookproof:style:", StringComparison.Ordinal ) && derived == CitationStyleCatalog.Import( anonymous ).Id,
                    "A style without an ID did not receive a stable derived ID" );
                SourceRejected( () => session.ChangeCitations( session.Project.Citations, session.Project.Citations with
                {
                    Style = null
                } ) );
                SourceRejected( () => session.ChangeCitations( session.Project.Citations, session.Project.Citations with
                {
                    StyleLocale = " "
                } ) );
                SourceRejected( () => session.ChangeCitations( session.Project.Citations, session.Project.Citations with
                {
                    CustomStyle = new string( ' ', 2 ) + new string( 'x', CslLimits.MaximumStyleCharacters )
                } ) );
                Check( session.Project.Citations.CustomStyle == imported.Source, "A refused style setting replaced the saved one" );
            } ).ConfigureAwait( false );

        // Issue #392 (handle unavailable style without corrupting existing rendering; persist style ID/version; older projects load):
        // a saved style this BookProof cannot use must be reported, never silently replaced, and older project files still open.
        // A project without a setting resolves, through the one style seam that Add citation (#388) uses, to the bundled default.
        await Test( "An older project without style settings loads, and an unavailable, unreadable or updated saved style is reported without changing the setting",
            async () =>
            {
                var ( session, library ) = await StyledCitationSession().ConfigureAwait( false );
                session.ChangeCitations( library, library with
                {
                    Style = "chicago-author-date"
                } );
                var older = await SavedAndReopened( session.Project, RemoveStyleSettings ).ConfigureAwait( false );
                Check( older.Citations is { Style: "chicago-author-date", StyleVersion: null, StyleLocale: null, CustomStyle: null } &&
                       older.Citations.Occurrences.Length == library.Occurrences.Length, "The older project did not load its citation library" );
                var unavailable = CitationStyleCatalog.Resolve( older.Citations );
                Check( unavailable.Option is null && unavailable.Problem == ErrorText.Format( ErrorText.CitationStyleUnavailable, "chicago-author-date" ),
                    "An unavailable saved style was not reported" );

                var unreadable = CitationStyleCatalog.Resolve( library with
                {
                    Style = "urn:test:broken",
                    CustomStyle = "<style version='1.0'>"
                } );
                Check( unreadable.Option is null && unreadable.Problem == ErrorText.Format( ErrorText.CitationStyleUnreadable, "urn:test:broken", ErrorText.CslStyleMalformed ),
                    "An unreadable imported style was not reported" );
                var updated = CitationStyleCatalog.Resolve( library with
                {
                    Style = IeeeStyleId,
                    StyleVersion = "2001-01-01T00:00:00+00:00"
                } );
                Check( updated is { Problem: null, VersionChanged: true, Option.Id: IeeeStyleId }, "A changed bundled version was not reported" );
                Check( CitationStyleCatalog.Resolve( new CitationLibrary() ) is { Problem: null } resolved && resolved.Option == CitationStyleCatalog.Default &&
                       ReferenceEquals( CitationStyles.For( new CitationLibrary() ), CitationStyles.Bundled ),
                    "A project without a style did not resolve to the default style" );
                Check( ReferenceEquals( CitationStyles.For( library with
                {
                    Style = IeeeStyleId
                } ), BundledStyle( IeeeStyleId ).Option.Style ), "The style seam did not resolve the project's chosen style" );
            } ).ConfigureAwait( false );

        // Issue #392 (switching style previews affected generated citations) and #393 (CSL output over actual document citation scope):
        // the processor must see citations in reading order, cited records only, and no citation whose anchor is gone.
        await Test( "The citation scope follows spine, element and offset order, cites each record once and leaves unresolved citations out",
            async () =>
            {
                var ( session, library ) = await StyledCitationSession().ConfigureAwait( false );
                var scope = CitationScope.Collect( WithRemovedAnchor( library ), session.Project.After! );
                SameTexts( scope.Occurrences.Select( occurrence => occurrence.Anchor.ElementId ), "a1", "a2", "b1" );
                SameTexts( scope.Items.Select( item => item.Id ), CslItemData.IdOf( ZicRecord ), CslItemData.IdOf( NikolicRecord ) );
                Check( scope.Unresolved == 1, "The citation without an anchor was not counted" );
                using var canceled = new CancellationTokenSource();
                await canceled.CancelAsync().ConfigureAwait( false );
                Canceled( () => CitationScope.Collect( library, session.Project.After!, canceled.Token ) );

                var uncited = CitationScope.Preview( CitationScope.Collect( library with
                {
                    Occurrences = []
                }, session.Project.After! ), library, BundledStyle( IeeeStyleId ) );
                Check( uncited.Citations.IsEmpty && uncited.Bibliography.Length == 2, "Without citations the preview did not list the library records" );
            } ).ConfigureAwait( false );
    }

    /// <summary>The project saved to a temporary file, optionally rewritten there, and loaded again; the file is removed afterwards.</summary>
    private static async Task<ReviewProject> SavedAndReopened( ReviewProject project, Action<string>? rewrite = null )
    {
        var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ReviewProject.FileExtension );
        try
        {
            await project.SaveAsync( path ).ConfigureAwait( false );
            rewrite?.Invoke( path );
            return await ReviewProject.LoadAsync( path ).ConfigureAwait( false );
        }
        finally
        {
            File.Delete( path );
        }
    }

    /// <summary>Rewrites a saved project as an older BookProof wrote it: the citation library has a style ID and nothing else of the style.</summary>
    private static void RemoveStyleSettings( string path )
    {
        using var archive = ZipFile.Open( path, ZipArchiveMode.Update );
        var entry = archive.GetEntry( "project.json" )!;
        JsonObject manifest;
        using ( var reader = entry.Open() )
        {
            manifest = JsonNode.Parse( reader )!.AsObject();
        }
        var citations = manifest[ "Citations" ]!.AsObject();
        foreach ( var name in new[] { "StyleVersion", "StyleLocale", "CustomStyle" } )
        {
            citations.Remove( name );
        }
        entry.Delete();
        using var writer = archive.CreateEntry( "project.json" ).Open();
        writer.Write( Encoding.UTF8.GetBytes( manifest.ToJsonString() ) );
    }
}
