using Vipl.BookProof.Core;
using Xunit;

namespace Vipl.BookProof.Findings.Tests;

public sealed partial class FindingsSuite
{
    // #602 and #468 (27144522). The dialog and Review need one spine-ordered audit, including
    // valid drafts, explicit omissions and the exact range of the draft image.
    // #650 and #681. Keep the spine audit with its Findings owner after the Core split.
    [ Fact( DisplayName = "Accessibility uses live spine order and reports excluded drafts without reading auxiliary text" ) ]
    public async Task AuditSpine()
    {
        const string image = "<img src='draft.png'/>";
        var first = Chapter( "<h1>Start</h1>" );
        var draft = Chapter( "<h3>Final</h3>" + image );
        var book = await SpineBook( "audit.epub", [ ( "z.xhtml", first ), ( "middle.xhtml", Chapter( image ) ), ( "a.xhtml", first ) ], ( "notes.xhtml", Chapter( image ), null ) );
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, book );
        var invalid = session.Open( BookSide.Revision, "middle.xhtml" );
        session.UpdateDraft( invalid, "<html" );
        session.UpdateDraft( session.Open( BookSide.Revision, "a.xhtml" ), draft );
        var registry = new FindingsRegistry();
        var result = await registry.AuditAccessibilityAsync( session, () => true, ct: TestContext.Current.CancellationToken );
        Assert.True( result is { ExcludedDrafts: 1 } && registry.IsCurrent( session, result ) );
        var findings = result!.Findings.Cast<AccessibilityAuditFinding>().ToArray();
        Assert.True( findings.Select( finding => finding.Audit.Rule ).SequenceEqual( [ AccessibilityRule.MissingBookLanguage, AccessibilityRule.SkippedHeadingLevel, AccessibilityRule.ImageWithoutAlternative ] ) );
        Assert.True( findings[ 2 ].Anchor == new FindingAnchor( BookSide.Revision, "a.xhtml", OffsetOf( draft, image ), image.Length ) );
        Assert.True( invalid is { Draft: "<html", Error: not null } && book.GetDocumentSource( "a.xhtml" ) == first );
        return;
        static string Chapter( string body ) => $"<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Audit</title></head><body>{body}</body></html>";
    }

    // #602 (e50021ee). Losing the host or cancelling at the publication boundary must keep the last audit.
    [ Fact( DisplayName = "A retired or cancelled accessibility audit preserves the previous result" ) ]
    public async Task RetiredAudit()
    {
        var session = await RegistrySession();
        var registry = new FindingsRegistry();
        var previous = await registry.AuditAccessibilityAsync( session, () => true, ct: TestContext.Current.CancellationToken );
        Assert.True( previous is not null );
        var retired = await registry.AuditAccessibilityAsync( session, () => registry.RunState( session, FindingSource.Accessibility ) != FindingsRunState.Running, ct: TestContext.Current.CancellationToken );
        Assert.True( retired is null && registry.RunState( session, FindingSource.Accessibility ) == FindingsRunState.Cancelled );
        Assert.True( ReferenceEquals( previous, registry.Current( session, FindingSource.Accessibility ) ) );
        using var cancellation = new CancellationTokenSource();
        var pending = registry.AuditAccessibilityAsync( session, CancelBeforePublication, cancellation.Token );
        try
        {
            await pending;
        }
        catch ( OperationCanceledException ) when ( pending.IsCanceled )
        {
            Assert.True( registry.RunState( session, FindingSource.Accessibility ) == FindingsRunState.Cancelled );
        }

        Assert.True( pending.IsCanceled && ReferenceEquals( previous, registry.Current( session, FindingSource.Accessibility ) ) );
        return;
        bool CancelBeforePublication()
        {
            if ( registry.RunState( session, FindingSource.Accessibility ) == FindingsRunState.Running )
            {
                cancellation.Cancel();
            }

            return true;
        }
    }

    // #602 (e50021ee). A publication callback can replace the result before it reaches a dialog.
    [ Fact( DisplayName = "An audit replaced during publication cannot supply the dialog" ) ]
    public async Task ReplacedAudit()
    {
        var session = await RegistrySession();
        var registry = new FindingsRegistry();
        FindingsSnapshot? replacement = null;
        registry.Changed += ReplaceAudit;
        var result = await registry.AuditAccessibilityAsync( session, () => true, ct: TestContext.Current.CancellationToken );
        Assert.True( result is null && replacement is not null && registry.IsCurrent( session, replacement ) );
        return;
        void ReplaceAudit( EditingSession context, FindingSource source )
        {
            registry.Changed -= ReplaceAudit;
            Assert.True( ReferenceEquals( context, session ) && source == FindingSource.Accessibility );
            replacement = ImageAudit( registry, FindingsInput.Of( context ) ).Snapshot;
            Assert.True( registry.Publish( replacement ) );
        }
    }
}
