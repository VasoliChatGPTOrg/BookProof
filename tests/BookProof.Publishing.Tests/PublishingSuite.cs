using Vipl.BookProof.Publishing.Localization;
using Vipl.BookProof.TestFixtures;
using Vipl.BookProof.UI.Localization;
using Xunit;

namespace Vipl.BookProof.Publishing.Tests;

// The publication dashboard of a revision: metadata, cover, contents, drafts and validation as export readiness (#465).
public sealed class PublishingSuite : BookFixtureSuite
{
    // #667. Start each readiness scenario with a fresh complete publication and clean validation.
    private static async Task<( Book Book, ValidationProfile Profile, ValidationCheck Clean )> ReadyPublicationAsync()
    {
        const string complete = "<dc:title>Zapisi</dc:title><dc:language>sr</dc:language><dc:identifier id='id'>urn:isbn:9780000000002</dc:identifier><dc:creator>Ana Anić</dc:creator>";
        var profile = new ValidationProfile();
        var clean = new ValidationCheck( version: 1 );
        var book = await PublicationBook( complete, cover: true, navigation: true );
        return ( book, profile, clean );
    }

    // #683, #465 and #600. Missing output and validation providers leave no action and never alter the book.
    [ Fact( DisplayName = "Publishing resolves only installed targets and corrections without touching the revision" ) ]
    public async Task ResolvesInstalledTargets()
    {
        var book = await PublicationBook( "<dc:title>Proof</dc:title>", cover: false, navigation: false );
        var before = ResourceBytes( book );
        var report = PublicationReadiness.Read( book, new( new(), true, false, false, 0, 0 ), new() );
        var validation = report[ PublicationCheckKind.Validation ];
        HashSet<string> installed = [ "export" ];
        PublicationTargets targets = new( installed.Contains );
        Assert.True( targets is { Epub: "export", Print: null } && targets.Settle( validation ) is null );
        Assert.True( validation.Finding == PublicationFinding.ValidationNotRun && report.CanExport );
        installed.Remove( "export" );
        installed.Add( "workspace-print" );
        installed.Add( "validation" );
        Assert.True( targets is { Epub: null, Print: "workspace-print" } && targets.Settle( validation ) == "validation" );
        Assert.True( targets.Settle( report[ PublicationCheckKind.Format ] ) is null );
        installed.Clear();
        Assert.True( targets is { Epub: null, Print: null } && report.Checks.All( check => targets.Settle( check ) is null ) );
        Assert.True( SameResources( book, before ) );
    }

    private static Task<Book> PublicationBook( string metadata, bool cover, bool navigation )
    {
        var files = new Dictionary<string, string>
        {
            [ "package.opf" ] = "<package xmlns='http://www.idpf.org/2007/opf' xmlns:dc='http://purl.org/dc/elements/1.1/' version='3.0' unique-identifier='id'><metadata>" + metadata + "</metadata><manifest>" + "<item id='a' href='a.xhtml' media-type='application/xhtml+xml'/>" + ( cover ? "<item id='c' href='cover.svg' media-type='image/svg+xml' properties='cover-image'/>" : "" ) + ( navigation ? "<item id='nav' href='nav.xhtml' media-type='application/xhtml+xml' properties='nav'/>" : "" ) + "</manifest><spine><itemref idref='a'/></spine></package>",
            [ "a.xhtml" ] = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title></head><body><h1>A</h1></body></html>"
        };
        if ( cover )
        {
            files[ "cover.svg" ] = "<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'/>";
        }

        if ( navigation )
        {
            files[ "nav.xhtml" ] = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Contents</title></head><body><nav epub:type='toc'><ol><li><a href='a.xhtml'>A</a></li></ol></nav></body></html>";
        }

        return EpubBook( "publication.epub", "package.opf", files );
    }

    // Issue #465 ("Publication dashboard, metadata/cover and export readiness"; "do not export an invalid state
    // without warning"): a complete publication with a current clean validation is ready, each incomplete part is
    // named as its own check, and a missing part asks for attention without pretending the export would refuse.
    [ Fact( DisplayName = "Publication readiness names the title, language, identifier, creator, cover and contents of a revision and lists what is missing as attention" ) ]
    public async Task ReportsPublicationMetadata()
    {
        var ( book, profile, clean ) = await ReadyPublicationAsync();
        var before = ResourceBytes( book );
        var ready = PublicationReadiness.Read( book, State( clean ), profile );
        Assert.True( ready is { CanExport: true, Blocking: 0, Attention: 0 } && ready.Checks.Select( check => check.Kind ).SequenceEqual( Enum.GetValues<PublicationCheckKind>() ),
            "A complete publication is not ready, or its checks are not in dashboard order: " + string.Join( ",", ready.Checks.Select( check => $"{check.Kind}:{check.Level}:{check.Finding}" ) ) );
        Assert.True( ready[ PublicationCheckKind.Title ].Value == "Zapisi" && ready[ PublicationCheckKind.Language ].Value == "sr" && ready[ PublicationCheckKind.Identifier ].Value == "urn:isbn:9780000000002" && ready[ PublicationCheckKind.Creator ].Value == "Ana Anić" && ready[ PublicationCheckKind.Cover ].Value == "cover.svg" && ready[ PublicationCheckKind.Format ].Value == "publication.epub",
            "The dashboard does not state the values it found" );
        Assert.True( SameResources( book, before ), "Reading the readiness changed the book" );
        var bare = PublicationReadiness.Read( await PublicationBook( "<dc:title>  </dc:title><dc:language>sr</dc:language>", cover: false, navigation: false ), State( clean ), profile );
        PublicationCheckKind[] missing = [ PublicationCheckKind.Title, PublicationCheckKind.Identifier, PublicationCheckKind.Creator, PublicationCheckKind.Cover, PublicationCheckKind.Contents ];
        Assert.True( bare is { CanExport: true, Attention: 5 } && missing.All( kind => bare[ kind ] is { Level: PublicationCheckLevel.Attention, Finding: PublicationFinding.Missing, Value: null } ) && bare[ PublicationCheckKind.Language ] is { Level: PublicationCheckLevel.Ready, Value: "sr" },
            "Missing or blank metadata, cover and contents are not each listed as attention: " + string.Join( ",", bare.Checks.Select( check => $"{check.Kind}:{check.Level}" ) ) );
        var none = PublicationReadiness.Read( null, new( new(), false, false, false, 0, 0 ), profile );
        Assert.True( none is { CanExport: false, Checks: [ { Kind: PublicationCheckKind.Format, Level: PublicationCheckLevel.Blocking, Finding: PublicationFinding.NotAnEpub } ] }, "A missing revision is not the one blocking check" );
    }

    // Issue #465 ("export readiness", "do not export an invalid state without warning"): a check is blocking exactly
    // where the EPUB export refuses (invalid drafts; a failed validation or blocking errors while no draft is pending,
    // FileCommandRules), and every other unsettled validation state is attention.
    [ Fact( DisplayName = "Publication readiness blocks exactly where the export refuses and marks pending drafts and unsettled validation as attention" ) ]
    public async Task RefusesBlockedExport()
    {
        var ( book, profile, clean ) = await ReadyPublicationAsync();
        var errors = new ValidationCheck( version: 1, findings: [ Finding( InspectionRow.ErrorSeverity ), Finding( InspectionRow.ErrorSeverity ), Finding( InspectionRow.WarningSeverity ) ] );
        var warnings = new ValidationCheck( version: 1, findings: [ Finding( InspectionRow.WarningSeverity ) ] );
        var failed = new ValidationCheck( version: 1, failure: "epubcheck stopped" );
        Assert.True( Read( State( errors ) ) is { CanExport: false } blocked && blocked[ PublicationCheckKind.Validation ] is { Level: PublicationCheckLevel.Blocking, Finding: PublicationFinding.ValidationBlocksExport, Count: 2 },
            "Blocking validation errors do not block the readiness" );
        Assert.True( Read( State( errors ), profile with
        {
            BlockExportOnErrors = false
        } ) is { CanExport: true } allowed && allowed[ PublicationCheckKind.Validation ] is { Level: PublicationCheckLevel.Attention, Finding: PublicationFinding.ValidationErrors, Count: 2 },
            "Errors that the profile lets through are not attention" );
        Assert.True( Read( State( failed ) ) is { CanExport: false } stopped && stopped[ PublicationCheckKind.Validation ] is { Finding: PublicationFinding.ValidationFailed, Value: "epubcheck stopped" }, "A failed validation does not block with its reason" );
        Assert.True( Read( State( warnings ) )[ PublicationCheckKind.Validation ] is { Level: PublicationCheckLevel.Attention, Finding: PublicationFinding.ValidationWarnings, Count: 1 } && Read( State( new() ) )[ PublicationCheckKind.Validation ] is { Level: PublicationCheckLevel.Attention, Finding: PublicationFinding.ValidationNotRun } && Read( State( clean, changed: true ) )[ PublicationCheckKind.Validation ] is { Level: PublicationCheckLevel.Attention, Finding: PublicationFinding.ValidationStale },
            "Warnings, a validation that was not run and a stale one are not attention" );
        var drafts = Read( State( errors, drafts: 2 ) );
        Assert.True( drafts is { CanExport: true } && drafts[ PublicationCheckKind.Drafts ] is { Level: PublicationCheckLevel.Attention, Finding: PublicationFinding.PendingDrafts, Count: 2 } && drafts[ PublicationCheckKind.Validation ] is { Level: PublicationCheckLevel.Attention, Finding: PublicationFinding.ValidationAwaitsDrafts },
            "Pending drafts do not replace the committed results, which the export does not consult then" );
        var invalid = Read( State( clean, drafts: 2, invalid: 1 ) );
        Assert.True( invalid is { CanExport: false, Blocking: 1 } && invalid[ PublicationCheckKind.Drafts ] is { Level: PublicationCheckLevel.Blocking, Finding: PublicationFinding.InvalidDrafts, Count: 1 }, "An invalid draft does not block the readiness" );
        return;
        PublicationReadiness Read( ValidationState state, ValidationProfile? used = null ) => PublicationReadiness.Read( book, state, used ?? profile );
    }

    // #759: "Show errors separately from warnings." A publisher sees both counts and starts with what blocks the export.
    [ Theory( DisplayName = "Validation errors and warnings are counted apart and the blocking check comes first" ) ]
    [ InlineData( true, PublicationCheckKind.Validation ) ]
    [ InlineData( false, PublicationCheckKind.Creator ) ]
    public async Task CountsErrorsAndWarningsApart( bool blocks, PublicationCheckKind first )
    {
        var book = await PublicationBook( "<dc:title>Proof</dc:title><dc:language>en</dc:language><dc:identifier id='id'>proof</dc:identifier>", cover: false, navigation: true );
        ValidationCheck mixed = new( version: 1, findings: [ Finding( InspectionRow.ErrorSeverity ), Finding( InspectionRow.WarningSeverity ), Finding( InspectionRow.WarningSeverity ) ] );
        var readiness = PublicationReadiness.Read( book, State( mixed ), new()
        {
            BlockExportOnErrors = blocks
        } );
        var check = readiness[ PublicationCheckKind.Validation ];
        Assert.Equal( ( 1, 2 ), ( check.Count, check.Warnings ) );
        Assert.EndsWith( ControlsText.Format( PublishingText.PublicationFindingBesideWarnings,
            ControlsText.Format( blocks ? PublishingText.PublicationFindingValidationBlocks : PublishingText.PublicationFindingValidationErrors, 1 ), 2 ), PublicationReadinessText.Row( check ), StringComparison.Ordinal );
        Assert.Equal( first, readiness.Checks[ readiness.FirstUnsettled ].Kind );
    }

    private static InspectionRow Finding( string severity ) => new( InspectionRow.IssueCategory, "rule", "value", "a.xhtml", severity );

    private static ValidationState State( ValidationCheck check, int drafts = 0, int invalid = 0, bool changed = false ) => new( check, true, changed, false, drafts, invalid );
}
