namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private DesignRangeController DesignRanges => field ??= new( new DesignRangeHost( this ), Views, Events );

    private sealed class DesignRangeHost( StudioWindow window ) : IDesignRangeHost
    {
        public EditingSession Session => window.Session;

        public bool UsesCode => window.Selections.UsesCode;

        public void Report( string message ) => window.GlobalStatus.Text = message;

        public void ShowRange( SourceBuffer buffer, DocumentSelection selection, bool focus ) => window.ShowDesignRange( buffer, selection, focus );

        public void ResumeParagraph( SourceBuffer buffer ) => window.ResumeContentParagraph( buffer );

        public Task ExecuteAsync( string command ) => window.ExecuteAsync( command );

        public Task InsertBreakAsync( bool soft ) =>
            window.EditDesignRangeAsync( ( source, start, end, token ) => SourceParagraphKeys.Break( source, start, end, soft, token ) );

        public Task ReplaceAsync( string value ) =>
            window.EditDesignRangeAsync( ( source, start, end, token ) => SourceParagraphKeys.ReplaceAcrossBlocks( source, start, end, value, token ) );
    }

    private void ShowDesignRange( SourceBuffer buffer, DocumentSelection range, bool focus )
    {
        if ( range.Active.BlockIndex is { } index )
        {
            SelectParagraph( buffer, index, preserveSelection: true );
            if ( focus && Views[ buffer.Side ].TryGetDesignBlock( ( buffer.Path, index ), out var target ) &&
                EditableDesignParagraph.DisplayOf( target ) is { } display )
            {
                using ( _restoringLocations.Enter() )
                {
                    display.Focus();
                }
            }
        }
        Linked.HighlightDesignSelection( buffer, expandCaretElement: false );
        Linked.LinkDesignSelection( buffer, navigate: false );
        UpdateDocumentStatus();
    }

    private async Task EditDesignRangeAsync( Func<string, int, int, CancellationToken, SourceStructureResult> transform )
    {
        if ( DesignRanges.Current is null )
            return;
        if ( ContentEditingUnavailable() is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }
        var input = Selections.Capture();
        try
        {
            if ( await ContentEdits.TransformAsync( input, transform, DocumentSurfacesText.DesignRangeEdited ) )
            {
                ResumeContentParagraph( input.Source.Buffer );
            }
        }
        catch ( InvalidDataException error )
        {
            GlobalStatus.Text = error.Message;
        }
    }
}
