using System.Text.Json.Nodes;
using Vipl.BookProof.Core.Localization;
using Xunit;

namespace Vipl.BookProof.References.Tests;

public sealed partial class ReferenceSuite
{
    private static byte[] CslFixtureBytes( string name )
    {
        using var stream = typeof( ReferenceSuite ).Assembly.GetManifestResourceStream( "BookProof.Tests.Csl." + name ) ?? throw new InvalidOperationException( name );
        using var memory = new MemoryStream();
        stream.CopyTo( memory );
        return memory.ToArray();
    }

    // Issue #392 (choose installed CSL styles; test APA/Chicago note/numeric variants): the bundled styles, including the
    // BookProof author-date default that Add citation (#388) renders with, must parse offline with their CSL IDs, versions and
    // citation formats, and render the book's citations in each kind of style.
    [ Fact( DisplayName = "Bundled APA, BookProof author-date, Chicago note, Chicago author-date and IEEE styles parse offline and render the book's citations in reading order" ) ]
    public async Task BundledStyles()
    {
        var styles = CitationStyleCatalog.Bundled;
        SameTexts( styles.Select( option => option.Id ), ApaStyleId, CitationStyleCatalog.DefaultId, "http://www.zotero.org/styles/chicago-author-date", ChicagoNotesStyleId, IeeeStyleId );
        Assert.True( styles.All( option => option is { Origin: CitationStyleOrigin.Bundled, Source: null }
            && !string.IsNullOrEmpty( option.Style.Updated ) ), "A bundled style has no version or carries its source into the project" );
        SameTexts( styles.Select( option => option.Style.CitationFormat ?? "" ), "author-date", "author-date", "author-date", "note", "numeric" );
        Assert.True( styles.Count( option => option.Style.IsNoteStyle ) == 1
            && BundledStyle( ChicagoNotesStyleId ).Option.Style.IsNoteStyle, "Only Chicago notes is a note style" );
        var ( session, library ) = await StyledCitationSession();
        var scope = CitationScope.Collect( library, session.Project.After!, ct: TestContext.Current.CancellationToken );
        var apa = scope.Render( BundledStyle( ApaStyleId ), ct: TestContext.Current.CancellationToken );
        SameTexts( apa.Citations.Select( citation => citation.Text ), "(Жић, 2024, p. 12)", "(Nikolić, 2020)", "(Жић, 2024)" );
        SameTexts( apa.Bibliography.Select( entry => entry.Text ), "Nikolić, N. (2020). Tipografija.", "Жић, А. (2024). О читању." );
        var ieee = scope.Render( BundledStyle( IeeeStyleId, "sr-Latn-RS" ), ct: TestContext.Current.CancellationToken );
        Assert.True( ieee.Language == "sr-Latn-RS", "The chosen locale was not used" );
        SameTexts( ieee.Citations.Select( citation => citation.Text ), "[1, str. 12]", "[2]", "[1]" );
        SameTexts( ieee.Bibliography.Select( entry => entry.Text ), "[1]А. Жић, О читању. 2024.", "[2]N. Nikolić, Tipografija. 2020." );
        var notes = scope.Render( BundledStyle( ChicagoNotesStyleId ), ct: TestContext.Current.CancellationToken );
        SameTexts( notes.Citations.Select( citation => citation.Text ), "Ана Жић, О читању (2024), 12.", "Nada Nikolić, Tipografija (2020).", "Жић, О читању." );
    }

    // #687 ("Preserve official CSL attribution"). THIRD-PARTY-NOTICES.md promises that the files of the CSL project are shipped with their authors and rights, as CC BY-SA 3.0 asks.
    [ Fact( DisplayName = "Every style and locale of the CSL project in the package names its authors and its licence" ) ]
    public void BundledAttribution()
    {
        var assembly = typeof( CitationStyleCatalog ).Assembly;
        var names = assembly.GetManifestResourceNames().Where( name => name.StartsWith( "BookProof.Csl.", StringComparison.Ordinal ) && !name.EndsWith( ".bookproof-author-date.csl", StringComparison.Ordinal ) ).ToArray();
        Assert.Equal( 7, names.Length );
        foreach ( var name in names )
        {
            using var stream = assembly.GetManifestResourceStream( name )!;
            var elements = XDocument.Load( stream ).Descendants().ToArray();
            Assert.Contains( elements, element => element.Name.LocalName is "author" or "translator" );
            Assert.Contains( elements, element => element.Name.LocalName == "rights" && ( string? ) element.Attribute( "license" ) == "http://creativecommons.org/licenses/by-sa/3.0/" );
        }
    }

    // Issue #392 (test APA/Chicago note/numeric variants): the bundled Chicago styles put their parts in a delimited group through
    // choose; CSL 1.0.2 applies the group's delimiter within the chosen branch, without which every Chicago citation runs together.
    [ Fact( DisplayName = "A group's delimiter separates the outputs of the branch a child choose selects, including nested choices" ) ]
    public void GroupDelimiter()
    {
        const string layout = """
                                      <group delimiter=", ">
                                        <choose><if variable="title"><text variable="title"/><choose><if type="book"><text variable="publisher"/><text value="tip"/></if></choose></if></choose>
                                        <choose><if variable="volume"><text variable="volume"/></if></choose>
                                        <text value="kraj"/>
                                      </group>
                                      """;
        var rendering = RenderCsl( CslStyle.Parse( CslStyleSource( layout ), ct: TestContext.Current.CancellationToken ), [ CslClusterOf( "c1", new CslCite( "nikolic2020a" ) ) ] );
        SameText( rendering.Citations.Single().Text, "Tipografija, Clio, tip, kraj" );
        var undelimited = RenderCsl( CslStyle.Parse( CslStyleSource( "<choose><if variable='title'><text variable='title'/><text variable='publisher'/></if></choose>" ), ct: TestContext.Current.CancellationToken ), [ CslClusterOf( "c1", new CslCite( "nikolic2020a" ) ) ] );
        SameText( undelimited.Citations.Single().Text, "TipografijaClio" );
    }

    // Issue #392 (import valid local .csl style; validate dependent styles/parent availability; invalid file; offline reopen):
    // an imported style must render after reopening without its file, and unusable files must be refused with the processor's
    // reason instead of becoming the project style.
    [ Fact( DisplayName = "An imported CSL style is saved in the project and renders after reopening offline, while dependent, malformed and oversized files are refused" ) ]
    public async Task SavedStyle()
    {
        var ( session, library ) = await StyledCitationSession();
        var imported = CitationStyleCatalog.Import( CslFixtureBytes( "bookproof-author-date.csl" ), ct: TestContext.Current.CancellationToken );
        Assert.True( imported is { Origin: CitationStyleOrigin.Imported, Id: "urn:bookproof:test:author-date" }
            && imported.Source!.Contains( "BookProof test author-date", StringComparison.Ordinal ), "The imported style lost its ID or source" );
        var choice = new CitationStyleChoice( imported, null );
        var expected = CitationScope.Collect( library, session.Project.After!, ct: TestContext.Current.CancellationToken ).Render( choice, ct: TestContext.Current.CancellationToken );
        session.ChangeCitations( library, CitationStyleCatalog.Choose( library, choice ) );
        Assert.True( session.Project.Citations.CustomStyle == imported.Source, "The project did not keep the imported style's source" );
        var ( reopened, resolved ) = await ReopenStyleAsync( session.Project );
        Assert.True( resolved is { Problem: null, Option.Origin: CitationStyleOrigin.Imported }, "The reopened project could not read its imported style" );
        var rendered = CitationScope.Collect( reopened.Citations, reopened.After!, ct: TestContext.Current.CancellationToken ).Render( new( resolved.Option!, reopened.Citations.StyleLocale ), ct: TestContext.Current.CancellationToken );
        SameTexts( rendered.Citations.Select( citation => citation.Text ), [ .. expected.Citations.Select( citation => citation.Text ) ] );
        SameTexts( rendered.Bibliography.Select( entry => entry.Xhtml ), [ .. expected.Bibliography.Select( entry => entry.Xhtml ) ] );
        const string dependent = """
                                         <style xmlns="http://purl.org/net/xbiblio/csl" version="1.0"><info><title>Journal of Tests</title><id>urn:test:journal</id>
                                         <link href="http://www.zotero.org/styles/apa" rel="independent-parent"/></info></style>
                                         """;
        CslRefused( () => CitationStyleCatalog.Import( Encoding.UTF8.GetBytes( dependent ), ct: TestContext.Current.CancellationToken ), ErrorText.Format( ReferenceUiText.CslStyleDependent, ApaStyleId ) );
        CslRefused( () => CitationStyleCatalog.Import( new byte[] { 0x3c, 0xff, 0xfe }, ct: TestContext.Current.CancellationToken ), ReferenceUiText.CslStyleMalformed );
        CslRefused( () => CitationStyleCatalog.Import( "<style><citation>"u8.ToArray(), ct: TestContext.Current.CancellationToken ), ReferenceUiText.CslStyleMalformed );
        CslRefused( () => CitationStyleCatalog.Import( new byte[ CslLimits.MaximumStyleCharacters * 3 + 1 ], ct: TestContext.Current.CancellationToken ), ErrorText.Format( ReferenceUiText.CslStyleTooLarge, CslLimits.MaximumStyleCharacters ) );
        var anonymous = Encoding.UTF8.GetBytes( CslStyleSource( "<text variable='title'/>" ).Replace( "<id>urn:bookproof:test:fixture</id>", "", StringComparison.Ordinal ) );
        var derived = CitationStyleCatalog.Import( anonymous, ct: TestContext.Current.CancellationToken ).Id;
        Assert.True( derived.StartsWith( "urn:bookproof:style:", StringComparison.Ordinal )
            && derived == CitationStyleCatalog.Import( anonymous, ct: TestContext.Current.CancellationToken ).Id, "A style without an ID did not receive a stable derived ID" );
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
        Assert.True( session.Project.Citations.CustomStyle == imported.Source, "A refused style setting replaced the saved one" );
    }

    // Issue #392 (handle unavailable style without corrupting existing rendering; persist style ID/version; older projects load):
    // a saved style this BookProof cannot use must be reported, never silently replaced, and older project files still open.
    // A project without a setting resolves, through the one style seam that Add citation (#388) uses, to the bundled default.
    [ Fact( DisplayName = "An older project without style settings loads, and an unavailable, unreadable or updated saved style is reported without changing the setting" ) ]
    public async Task LegacyStyleDefaults()
    {
        var ( session, library ) = await StyledCitationSession();
        session.ChangeCitations( library, library with
        {
            Style = "chicago-author-date"
        } );
        var older = await SavedAndReopened( session.Project, RemoveStyleSettings );
        Assert.True( older.Citations is { Style: "chicago-author-date", StyleVersion: null, StyleLocale: null, CustomStyle: null }
            && older.Citations.Occurrences.Length == library.Occurrences.Length, "The older project did not load its citation library" );
        var unavailable = CitationStyleCatalog.Resolve( older.Citations, ct: TestContext.Current.CancellationToken );
        Assert.True( unavailable.Option is null
            && unavailable.Problem == ErrorText.Format( ReferenceUiText.CitationStyleUnavailable, "chicago-author-date" ), "An unavailable saved style was not reported" );
        var unreadable = CitationStyleCatalog.Resolve( library with
        {
            Style = "urn:test:broken",
            CustomStyle = "<style version='1.0'>"
        }, ct: TestContext.Current.CancellationToken );
        Assert.True( unreadable.Option is null
            && unreadable.Problem == ErrorText.Format( ReferenceUiText.CitationStyleUnreadable, "urn:test:broken", ReferenceUiText.CslStyleMalformed ), "An unreadable imported style was not reported" );
        var updated = CitationStyleCatalog.Resolve( library with
        {
            Style = IeeeStyleId,
            StyleVersion = "2001-01-01T00:00:00+00:00"
        }, ct: TestContext.Current.CancellationToken );
        Assert.True( updated is { Problem: null, VersionChanged: true, Option.Id: IeeeStyleId }, "A changed bundled version was not reported" );
        Assert.True( CitationStyleCatalog.Resolve( new CitationLibrary(), ct: TestContext.Current.CancellationToken ) is { Problem: null } resolved
            && resolved.Option == CitationStyleCatalog.Default
            && ReferenceEquals( CitationStyles.Choice( new CitationLibrary(), ct: TestContext.Current.CancellationToken ).Option.Style, CitationStyles.Bundled ),
            "A project without a style did not resolve to the default style" );
        Assert.True( ReferenceEquals( CitationStyles.Choice( library with
        {
            Style = IeeeStyleId
        }, ct: TestContext.Current.CancellationToken ).Option.Style, BundledStyle( IeeeStyleId ).Option.Style ), "The style seam did not resolve the project's chosen style" );
    }

    // Issue #392 (switching style previews affected generated citations) and #393 (CSL output over actual document citation scope):
    // the processor must see citations in reading order, cited records only, and no citation whose anchor is gone.
    [ Fact( DisplayName = "The citation scope follows spine, element and offset order, cites each record once and leaves unresolved citations out" ) ]
    public async Task CitationScopeOrder()
    {
        var ( session, library ) = await StyledCitationSession();
        var scope = CitationScope.Collect( WithRemovedAnchor( library ), session.Project.After!, ct: TestContext.Current.CancellationToken );
        SameTexts( scope.Occurrences.Select( occurrence => occurrence.Anchor.ElementId ), "a1", "a2", "b1" );
        SameTexts( scope.Items.Select( item => item.Id ), CslItemData.IdOf( ZicRecord ), CslItemData.IdOf( NikolicRecord ) );
        Assert.True( scope.Unresolved == 1, "The citation without an anchor was not counted" );
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        Canceled( () => CitationScope.Collect( library, session.Project.After!, canceled.Token ) );
    }

    /// <summary>Rewrites a saved project as an older BookProof wrote it: the citation library has a style ID and nothing else of the style.</summary>
    private static void RemoveStyleSettings( string path ) => RewriteProjectManifest( path,
        manifest =>
    {
        var citations = manifest[ "Citations" ]!.AsObject();
        foreach ( var name in new[] { "StyleVersion", "StyleLocale", "CustomStyle" }

        )
        {
            citations.Remove( name );
        }
    } );

    private static void RewriteProjectManifest( string path, Action<JsonObject> rewrite )
    {
        using var archive = ZipFile.Open( path, ZipArchiveMode.Update );
        var entry = archive.GetEntry( "project.json" )!;
        JsonObject manifest;
        using ( var reader = entry.Open() )
        {
            manifest = JsonNode.Parse( reader )!.AsObject();
        }

        rewrite( manifest );
        entry.Delete();
        using var writer = archive.CreateEntry( "project.json" ).Open();
        writer.Write( Encoding.UTF8.GetBytes( manifest.ToJsonString() ) );
    }
}
