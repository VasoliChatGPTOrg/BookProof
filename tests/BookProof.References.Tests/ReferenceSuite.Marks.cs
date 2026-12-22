using Vipl.BookProof.DocumentModel;
using Xunit;

namespace Vipl.BookProof.References.Tests;

// #581 (TD-28). StudioWindow kept the labels of the open documents itself. They belong to the module now, and these checks hold
// what the drawing of Code and Design relies on (#686 "inline Design/Code markers").
public sealed partial class ReferenceSuite
{
    // #686. Drawing cannot wait. It gets no labels until the maps are built, one preparation serves every view that asked, and the
    // labels are drawn again after it. While they stand every view gets the same marks, so that nothing is laid out again.
    [ Fact( DisplayName = "Drawn labels are prepared once, redrawn when ready and handed out unchanged while they stand" ) ]
    public async Task DrawnMarks()
    {
        var session = await LocatorSession();
        CommandWorkspace workspace = new( session );
        ReferenceMarks marks = new( workspace );
        var chapter = session.Open( BookSide.Revision, LocatorChapterTwo );
        Assert.Empty( marks.In( chapter ) );
        marks.RedrawShown();
        await workspace.Events.WhenIdle();
        Assert.Empty( workspace.Shown() );

        Assert.Null( marks.Choose( session.Project, showStatus: false, showInline: true ) );
        Assert.Equal( [ "position", "marks" ], workspace.Shown() );
        HeldDrawing drawing = new();
        Assert.Empty( drawing.Draw( marks, chapter, session.Open( BookSide.Revision, LocatorChapterOne ) ) );
        Assert.Equal( ( 1, "marks" ), await drawing.CompleteAsync( workspace ) );
        var drawn = marks.In( chapter );
        Assert.Equal( 5, drawn.Count );
        Assert.Equal( ( KantA.Format( Label( "51" ) ), OffsetOf( chapter.Draft, "Vierter Absatz" ), false ),
            ( drawn[ 0 ].Label, drawn[ 0 ].Offset, drawn[ 0 ].Uncertain ) );
        Assert.True( drawn[ ^ 1 ].Uncertain );
        Assert.Same( drawn, marks.In( chapter ) );

        session.UpdateDraft( chapter, chapter.Draft.Replace( "Vierter", "Der vierte", StringComparison.Ordinal ) );
        Assert.Empty( marks.In( chapter ) );
        session.UpdateDraft( chapter, chapter.Baseline );
        Assert.Equal( drawn, marks.In( chapter ) );
        marks.RedrawShown();
        Assert.Equal( [ "marks" ], workspace.Shown() );
    }

    // #686 and #648. A replaced project must not draw the labels prepared for the previous one, nor must a closed workspace.
    [ Fact( DisplayName = "Labels prepared for a replaced project or a closed workspace are not drawn" ) ]
    public async Task RetiredMarks()
    {
        var session = await LocatorSession();
        CommandWorkspace workspace = new( session );
        ReferenceMarks marks = new( workspace );
        marks.Choose( session.Project, showStatus: false, showInline: true );
        workspace.Shown();
        var chapter = session.Open( BookSide.Revision, LocatorChapterOne );
        HeldDrawing drawing = new();
        Assert.Empty( drawing.Draw( marks, chapter ) );
        workspace.Session = new( session.Project );
        marks.Forget();
        var replaced = workspace.Session.Open( BookSide.Revision, LocatorChapterOne );
        Assert.Empty( drawing.Draw( marks, replaced ) );
        Assert.Equal( ( 2, "marks" ), await drawing.CompleteAsync( workspace ) );
        Assert.Equal( 6, marks.In( replaced ).Count );

        drawing = new();
        workspace.Session = new( session.Project );
        marks.Forget();
        Assert.Empty( drawing.Draw( marks, workspace.Session.Open( BookSide.Revision, LocatorChapterOne ) ) );
        workspace.Closed = true;
        Assert.Equal( ( 1, "" ), await drawing.CompleteAsync( workspace ) );
    }

    // #608 and #659. The status bar names the references of the committed revision at the caret, and only when the reader asked.
    [ Fact( DisplayName = "The status bar names canonical references for the revision and only when chosen" ) ]
    public async Task StatusLabels()
    {
        var session = await LocatorSession();
        CommandWorkspace workspace = new( session );
        ReferenceMarks marks = new( workspace );
        var source = session.Project.After!.GetDocumentSource( LocatorChapterOne );
        DocumentLocation caret = new( BookSide.Revision, LocatorChapterOne )
        {
            SourceOffset = OffsetOf( source, "Zweiter Absatz" )
        };
        Assert.Empty( await LabelsAsync( BookSide.Revision, caret ) );
        Assert.Null( marks.Choose( session.Project, showStatus: true, showInline: false ) );
        Assert.Equal( [ "position" ], workspace.Shown() );
        string[] expected = [ KantA.Format( Label( "20" ) ), KantB.Format( Label( "34" ) ), MeinerPages.Format( Label( "93" ) ) ];
        Assert.Equal( expected, await LabelsAsync( BookSide.Revision, caret ) );
        session.Open( BookSide.Revision, LocatorChapterOne );
        Assert.Equal( expected, await LabelsAsync( BookSide.Revision, caret ) );
        Assert.Empty( await LabelsAsync( BookSide.Original, caret ) );
        Assert.Empty( await LabelsAsync( BookSide.Revision, new( BookSide.Revision, LocatorChapterTwo ) ) );
        return;

        Task<ImmutableArray<string>> LabelsAsync( BookSide side, DocumentLocation location ) => marks.LabelsAsync( side, location.Path, location, TestContext.Current.CancellationToken );
    }

    /// <summary>Draws like a busy user interface: what the labels start while a view is drawn waits until the check resumes it.</summary>
    private sealed class HeldDrawing : SynchronizationContext
    {
        private readonly Queue<Action> _held = [];
        private bool _resumed;

        public override void Post( SendOrPostCallback callback, object? state )
        {
            if ( _resumed )
            {
                base.Post( callback, state );
            }
            else
            {
                _held.Enqueue( () => callback( state ) );
            }
        }

        public IReadOnlyList<SourceMark> Draw( ReferenceMarks marks, params SourceBuffer[] buffers )
        {
            var previous = Current;
            SetSynchronizationContext( this );
            try
            {
                return [ .. buffers.SelectMany( marks.In ) ];
            }
            finally
            {
                SetSynchronizationContext( previous );
            }
        }

        /// <summary>Lets the held work finish; returns how many preparations it was and what the workspace then showed.</summary>
        public async Task<( int Prepared, string Shown )> CompleteAsync( CommandWorkspace workspace )
        {
            _resumed = true;
            foreach ( var work in _held )
            {
                work();
            }
            await workspace.Events.WhenIdle();
            return ( _held.Count, string.Join( ", ", workspace.Shown() ) );
        }
    }
}
