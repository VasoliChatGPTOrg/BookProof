using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Xunit;

namespace Vipl.BookProof.EditorSurfaces.Tests;

public sealed partial class EditorSurfacesSuite
{
    // #654. A backwards range copies in reading order. A clipboard write can outlive the draft it captured.
    [ Theory ]
    [ InlineData( true ) ]
    [ InlineData( false ) ]
    public async Task CutRespectsTheOriginalDraft( bool changed )
    {
        var session = RevisionSession( await ChapterBook( ( First.Path, "<p>Alpha</p><p>Beta</p>" ) ) );
        var buffer = session.Open( Side, First.Path );
        var view = session.Workspace.ViewFor( Side, First.Path );
        view.Selection = new( First with
        {
            BlockIndex = 1,
            TextOffset = 2
        }, First with
        {
            BlockIndex = 0,
            TextOffset = 1
        } );
        var host = new RangeHost( session );
        DocumentViews views = new();
        DesignRangeController ranges = new( host, views, new( error => throw error ) );
        string? copied = null;
        EditorClipboard clipboard = new( host,
            views,
            ranges,
            _ => false,
            () => null,
            key => key,
            ( source, value, start, end ) =>
        {
            copied = value;
            Assert.Same( buffer, source );
            Assert.True( start < end );
            if ( changed )
            {
                session.UpdateDraft( buffer, buffer.Draft.Replace( "Alpha", "Other", StringComparison.Ordinal ) );
            }
            return Task.CompletedTask;
        } );
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        clipboard.Register( router );
        try
        {
            await router.ExecuteAsync( "cut" );
            Assert.Equal( "lpha" + Environment.NewLine + "Be", copied );
            Assert.Equal( changed ? null : string.Empty, host.Replacement );
        }
        finally
        {
            views[ Side ].Retire();
        }
    }

    private sealed class RangeHost( EditingSession session ) : IDesignRangeHost
    {
        public EditingSession Session => session;

        public LinkedEditors Linked => throw new InvalidOperationException();

        public SuppressionScope Restoring => throw new InvalidOperationException();

        public bool UsesCode { get; set; }

        internal string? Replacement { get; private set; }

        /// <summary>The paragraph edits that the keys asked for.</summary>
        internal List<string> Edits { get; } = [];

        public Task ReplaceRangeAsync( string value )
        {
            Replacement = value;
            return Task.CompletedTask;
        }

        public Task BreakAsync( bool soft )
        {
            Edits.Add( soft ? "soft break" : "break" );
            return Task.CompletedTask;
        }

        public Task MergeAsync( int opening, bool backward )
        {
            Edits.Add( ( backward ? "join before " : "join after " ) + opening );
            return Task.CompletedTask;
        }

        public void Report( string message ) => throw new InvalidOperationException();

        public void SelectParagraph( SourceBuffer buffer, int index ) => throw new InvalidOperationException();

        public void UpdateDocumentStatus() => throw new InvalidOperationException();

        public Task ExecuteAsync( string command ) => throw new InvalidOperationException();

        public Task BreakRangeAsync( bool soft ) => throw new InvalidOperationException();
    }
}
