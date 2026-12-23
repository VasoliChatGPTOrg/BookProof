namespace Vipl.BookProof.WorkspaceModel;

/// <summary>What a tool draws with: a color as #RRGGBB and a width in device-independent pixels at normal zoom.</summary>
public sealed record InkBrush( string Color, double Width )
{
    public bool Valid => ReadingInk.IsColor( Color ) && Width is >= ReadingInk.MinimumWidth and <= ReadingInk.MaximumWidth;
}

/// <summary>The reader's brushes (#439). Every tool keeps its own color and width.</summary>
public sealed record InkBrushes
{
    public InkBrush Pen { get; init; } = new( "#1A73E8", 2 );

    public InkBrush Pencil { get; init; } = new( "#777777", 1.5 );

    public InkBrush Marker { get; init; } = new( "#FFD54F", 14 );

    public bool Valid => Enum.GetValues<InkTool>().All( tool => For( tool ) is { Valid: true } );

    public InkBrush For( InkTool tool ) => tool switch
    {
        InkTool.Pencil => Pencil,
        InkTool.Marker => Marker,
        _ => Pen
    };

    public InkBrushes With( InkTool tool, InkBrush brush ) => tool switch
    {
        InkTool.Pencil => this with
        {
            Pencil = brush
        },
        InkTool.Marker => this with
        {
            Marker = brush
        },
        _ => this with
        {
            Pen = brush
        }
    };
}
