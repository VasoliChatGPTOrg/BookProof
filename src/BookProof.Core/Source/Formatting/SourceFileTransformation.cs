namespace Vipl.BookProof.Core;

public sealed record SourceFileTransformation( string Path, string Before, string After, ImmutableArray<SourceCleanupPreview> Stages )
{
    public override string ToString() => Path;

    public void MapView( DocumentViewState view )
    {
        view.SelectionStart = MapOffset( view.SelectionStart );
        view.SelectionEnd = MapOffset( view.SelectionEnd );
        view.Position = Location( view.Position );
        if ( view.Selection is { } selection )
        {
            view.Selection = new( Location( selection.Anchor )!, Location( selection.Active )! );
        }
        view.Reading = MapReading( view.Reading );
        view.CodeReading = MapReading( view.CodeReading );
        view.DesignReading = MapReading( view.DesignReading );
    }

    private DocumentLocation? Location( DocumentLocation? location )
        => location is { Side: BookSide.Revision, SourceOffset: { } offset } && location.Path == Path
            ? location with
            {
                SourceOffset = MapOffset( offset )
            } : location;

    public ReadingPosition? MapReading( ReadingPosition? reading ) => reading is null ? null : reading with
    {
        Location = Location( reading.Location )!
    };

    public int MapOffset( int offset )
    {
        foreach ( var stage in Stages )
        {
            offset = stage.MapOffset( offset );
        }
        return Math.Clamp( offset, 0, After.Length );
    }
}
