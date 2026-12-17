using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.TestFixtures;
using Xunit;

namespace Vipl.BookProof.PdfEvidence.Tests;

public sealed partial class PdfEvidenceSuite : BookFixtureSuite
{
    // #646, #471 and #632. The palette uses exact IDs and the existing shared router, independent of native PDF support.
    [ Fact( DisplayName = "The scan view routes exact page, fit, scale, retry and appearance actions" ) ]
    public async Task RoutesViewActions()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new PdfEvidenceModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        using Scan scan = new( factory );
        foreach ( var id in new[]
        {
            "pdf-next",
            "pdf-previous",
            "pdf-fit-page",
            "pdf-fit",
            "pdf-zoom-in",
            "pdf-zoom-out",
            "pdf-retry",
            "pdf-night-colors",
            "pdf-continuous"
        }

        )
        {
            Assert.True( scan.Router.HasHandler( id ) && !scan.Router.HasHandler( id + "-unknown" ) );
            Assert.True( await scan.Router.ExecuteAsync( id ) == "sr OpenAnOriginalPDFFirst" );
        }

        Assert.True( scan.Events.Count == 0 );
        scan.Load();
        var view = scan.Session.Workspace.PdfView;
        await scan.Run( "pdf-next", "pdf-previous", "pdf-fit-page" );
        Assert.True( view is { FitPage: true, FitWidth: false } );
        await scan.Run( "pdf-fit", "pdf-zoom-in", "pdf-zoom-out", "pdf-retry", "pdf-night-colors", "pdf-continuous" );
        Assert.True( view is { FitWidth: true, FitPage: false } );
        Assert.True( scan.Events is [ "page +1", "page -1", "fit", "fit", "in", "out", "retry", "night", "stack pages" ] );
    }

    // #646 and #657. Selected rows can be removed without a marker. Writes block calibration and removal alike.
    [ Fact( DisplayName = "Alignment validates marker identity and removes the selected anchor or every anchor for a marker" ) ]
    public async Task ValidatesAlignment()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new PdfEvidenceModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        using Scan scan = new( factory );
        scan.Load();
        var project = scan.Session.Project;
        Assert.True( await scan.Router.ExecuteAsync( "reset-anchors" ) == "sr NoExplicitAnchorsToReset" );
        Assert.True( await scan.Router.ExecuteAsync( "set-anchor" ) == "sr SelectAnUnambiguousOriginalPageMarkerFirst" );
        scan.Marker = new( "a#i", "i", "a", 0, 1 );
        Assert.True( await scan.Router.ExecuteAsync( "remove-anchor" ) == "sr ThisMarkerHasNoExplicitAnchor" );
        scan.Session.ShowPdfPage( 2 );
        await scan.Run( "set-anchor" );
        var anchor = project.PageMapping.Anchors.Single();
        Assert.True( anchor is { MarkerKey: "a#i", PdfPage: 2 } );
        scan.Selected = anchor;
        scan.Marker = null;
        scan.Writing = true;
        Assert.True( await scan.Router.ExecuteAsync( "remove-anchor" ) == "sr WaitForTheCurrentFileWriteToFinish" );
        Assert.True( project.PageMapping.Anchors.Single() == anchor );
        scan.Writing = false;
        await scan.Run( "remove-anchor" );
        Assert.True( project.PageMapping.Anchors.Count == 0 && scan.Selected is null );
        scan.Marker = new( "a#ii", "ii", "a", 3, 2 );
        await scan.Run( "set-anchor", "remove-anchor", "set-anchor", "reset-anchors" );
        Assert.True( project.PageMapping.Anchors.Count == 0 );
        Assert.True( scan.Events.SequenceEqual( Enumerable.Repeat( new[] { "cancel", "follow" }, 6 ).SelectMany( pair => pair ) ) );
    }

    // #646 and #657. A rectangle is distinct from a manual verification. Clearing an existing proof is still allowed.
    [ Fact( DisplayName = "Verification needs a committed change, the resolved page, a successful render and no revision draft" ) ]
    public async Task RequiresRenderedPage()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new PdfEvidenceModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        using Scan scan = new( factory );
        scan.Session.SetBook( BookSide.Revision, await ChapterBook( ( "a.xhtml", "<p>A</p>" ) ) );
        scan.Load();
        var state = scan.Session.Workspace;
        Assert.True( await scan.Router.ExecuteAsync( "verify-pdf" ) == "sr SelectACommittedChangeFirst" );
        scan.Change = true;
        Assert.True( await scan.Router.ExecuteAsync( "pdf-reference-region" ) == "sr ShowTheOriginalPDFInThreeWayCompareFirst" );
        state.ThreeWay = true;
        state.Mode = WorkMode.Compare;
        state.PdfView.Continuous = true;
        Assert.True( await scan.Router.ExecuteAsync( "pdf-clear-region" ) == "sr PdfRegionNeedsSinglePage" );
        state.PdfView.Continuous = false;
        Assert.True( await scan.Router.ExecuteAsync( "verify-pdf" ) == "sr WaitForTheSelectedPDFPageToRenderSuccessfully" );
        scan.Ready = true;
        await scan.Run( "pdf-reference-region", "pdf-clear-region" );
        Assert.True( await scan.Router.ExecuteAsync( "verify-pdf" ) == "sr ShowTheSelectedChangeSResolvedPhysicalPDFPage" );
        scan.Resolved = true;
        await scan.Run( "verify-pdf" );
        var buffer = scan.Session.Open( BookSide.Revision, "a.xhtml" );
        scan.Session.UpdateDraft( buffer, "<invalid" );
        Assert.True( await scan.Router.ExecuteAsync( "verify-pdf" ) == "sr ApplyOrDiscardRevisionDraftsBeforeRecordingPDFVerification" );
        scan.Verified = true;
        scan.Ready = false;
        await scan.Run( "verify-pdf" );
        Assert.True( scan.Events is [ "region", "clear", "verify", "verify" ] && buffer.Modified );
    }

    // #318 (58d0b0f2) and #648. A late choice belongs to the scan in the initiating view.
    [ Fact( DisplayName = "Detach checks the scan again after confirmation and releases the display before removing its bytes" ) ]
    public async Task RechecksDetach()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new PdfEvidenceModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        using Scan scan = new( factory );
        Assert.True( await scan.Router.ExecuteAsync( "remove-pdf-source" ) == "sr NoPDFLoaded2" );
        scan.Load();
        var state = scan.Session.Workspace;
        state.ThreeWay = state.OriginalReferenceHidden = state.PdfFocused = true;
        state.PdfView.NightColors = true;
        scan.Writing = true;
        Assert.True( await scan.Router.ExecuteAsync( "remove-pdf-source" ) == "sr WaitForTheCurrentFileWriteToFinish" );
        scan.Writing = false;
        await scan.Run( "remove-pdf-source" );
        Assert.True( scan.Events.Count == 0 && !scan.Session.Project.PdfContent.IsDefault );
        var first = scan.Session.Project.PdfContent;
        TaskCompletionSource<bool> response = new();
        scan.Confirm = () => response.Task;
        var pending = scan.Router.ExecuteAsync( "remove-pdf-source" );
        Assert.True( !pending.IsCompleted );
        scan.Load();
        response.SetResult( true );
        Assert.True( await pending is null && scan.Events.Count == 0 );
        Assert.True( scan.Session.Project.PdfContent != first && !scan.Session.Project.PdfContent.IsDefault );
        Assert.True( state is { ThreeWay: true, PdfView.NightColors: true } );
        await scan.Run( "remove-pdf-source" );
        Assert.True( scan.Events is [ "release", "refresh" ] && scan.Session.Project.PdfContent.IsDefault );
        Assert.True( state is { PdfFocused: false, ThreeWay: false, OriginalReferenceHidden: false, PdfView.NightColors: false } );
    }

    // #648. A dialog can outlive its view even when the successor adopts the same editing session.
    [ Fact( DisplayName = "A retired scan view ignores confirmation and refuses navigation" ) ]
    public async Task RetiresView()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new PdfEvidenceModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        using Scan scan = new( factory );
        scan.Load();
        scan.Confirm = () =>
        {
            scan.Dispose();
            return Task.FromResult( true );
        };
        await scan.Run( "remove-pdf-source" );
        Assert.True( scan.Events.Count == 0 && !scan.Session.Project.PdfContent.IsDefault );
        Assert.True( await scan.Router.ExecuteAsync( "pdf-next" ) == "sr OpenAnOriginalPDFFirst" );
    }

    private sealed class Scan : IDisposable
    {
        private readonly SessionScope<EditingSession> _scope;

        internal EditingSession Session { get; } = new();
        internal CommandRegistry<ICommandDeclaration> Router { get; } = new( () => null, () => [] );
        internal List<string> Events { get; } = [];
        internal Func<Task<bool>> Confirm { get; set; } = () => Task.FromResult( false );
        internal PageMarker? Marker { get; set; }
        internal PageCalibration? Selected { get; set; }
        internal bool Writing { get; set; }
        internal bool Ready { get; set; }
        internal bool Change { get; set; }
        internal bool Verified { get; set; }
        internal bool Resolved { get; set; }

        internal Scan( IServiceScopeFactory factory )
        {
            _scope = new( factory, Session );
            PdfCommands commands = new( () => _scope.Find<PdfEvidenceSession>(), () => Writing, key => "sr " + key );
            commands.Register( Router,
                new( delta => Record( delta == 1 ? "page +1" : "page -1" ),
                    () => Events.Add( "fit" ),
                    up => Events.Add( up ? "in" : "out" ),
                    () => Record( "retry" ),
                    () => Record( "night" ),
                    () => Record( "stack pages" ) ),
                new( () => Marker, () => Selected, () => Selected = null, () => Events.Add( "cancel" ), () => Record( "follow" ) ),
                new( name => name == "book.pdf" ? Confirm() : throw new CheckFailedException( nameof( name ) ), Release, Refresh ),
                new( () => Ready, () => Change, () => Verified, () => Resolved, clear => Record( clear ? "clear" : "region" ), () => Events.Add( "verify" ) ) );
        }

        internal void Load() => Session.ReplacePdf( [ 1, 2, 3 ], "book.pdf", 3, false );

        internal async Task Run( params string[] commands )
        {
            foreach ( var id in commands )
            {
                Assert.True( Router.HasHandler( id ) && !Router.HasHandler( id + "-unknown" ) );
                Assert.True( await Router.ExecuteAsync( id ) is null, id );
            }
        }

        private void Release()
        {
            Assert.True( !Session.Project.PdfContent.IsDefault );
            Events.Add( "release" );
        }

        private Task Refresh()
        {
            Assert.True( Session.Project.PdfContent.IsDefault );
            return Record( "refresh" );
        }

        private Task Record( string action )
        {
            Events.Add( action );
            return Task.CompletedTask;
        }

        public void Dispose() => _scope.Dispose();
    }
}
