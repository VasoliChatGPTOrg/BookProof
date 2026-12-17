namespace Vipl.BookProof.SourceModel;

public sealed record SourceFileTransformation( string Path, string Before, string After, ImmutableArray<SourceCleanupPreview> Stages )
{
    public override string ToString() => Path;

    public DocumentLocation? MapLocation( DocumentLocation? location )
        => location is { Side: BookSide.Revision, SourceOffset: { } offset } && location.Path == Path
            ? location with
            {
                SourceOffset = MapOffset( offset )
            } : location;

    public ReadingPosition? MapReading( ReadingPosition? reading ) => reading is null ? null : reading with
    {
        Location = MapLocation( reading.Location )!
    };

    public int MapOffset( int offset ) =>
        Math.Clamp( Stages.Aggregate( offset, ( mapped, stage ) => stage.MapOffset( mapped ) ), 0, After.Length );
}
