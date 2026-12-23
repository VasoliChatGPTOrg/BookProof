using Vipl.BookProof.Core;
using Xunit;

namespace Vipl.BookProof.WorkspaceModel.Tests;

// #439. ProjectSuite.ReadingInk covers the strokes of a project with their Undo steps; these checks cover what the reader sees of them.
public sealed class InkSuite
{
    private const string First = "<p>Kant <i>writes</i> &amp; reads.</p>";
    private const string Picture = "<img src=\"a.png\"/>";
    private const string Last = "<p>The sublime follows.</p>";
    private const string Source = First + Picture + Last;

    // #439 ("handle reflow, changed anchors, orphaned strokes explicitly"; "A list of orphaned strokes with a way to remove them").
    [ Fact( DisplayName = "The strokes of a block are one entry with its text and its place now, and ink whose text is lost is an entry of its own" ) ]
    public void InkByBlock()
    {
        var one = Draw( First );
        var picture = Draw( Picture );
        var last = Draw( Last );
        var again = Draw( First );
        var original = Draw( First ) with
        {
            Side = BookSide.Original
        };
        InkStroke[] strokes = [ one, picture, last, again, original ];
        var blocks = BlockInk.Read( strokes, ( _, path ) => path == "a.xhtml" ? Source : null );
        Assert.True( blocks is [ { Text: "Kant writes & reads.", Strokes.Length: 2 }, { Text: "" }, { Text: "The sublime follows." }, { Side: BookSide.Original, Text: "Kant writes & reads." } ] );
        Assert.True( blocks[ 0 ].Strokes.SequenceEqual( [ one, again ] ) && blocks.All( block => block is { Path: "a.xhtml", Place.State: BookmarkState.Exact } ) );

        // Ink drawn before and after a change of the text around it still belongs to one block. A changed block keeps its ink apart from the block at its place.
        var edited = $"<h1>Critique</h1>{Source.Replace( "sublime", "beautiful", StringComparison.Ordinal )}";
        var later = ReadingInk.Create( InkTool.Pen,
            "#000000",
            1,
            BookSide.Revision,
            "a.xhtml",
            edited,
            edited.IndexOf( First, StringComparison.Ordinal ),
            edited.IndexOf( Picture, StringComparison.Ordinal ),
            [ new( 0, 0 ) ],
            null );
        blocks = BlockInk.Read( [ .. strokes[ .. 4 ], later ], ( _, _ ) => edited );
        Assert.True( blocks is [ { Place.State: BookmarkState.Moved, Strokes.Length: 3 }, { Place.State: BookmarkState.Moved }, { Place.State: BookmarkState.Missing, Text: "The sublime follows." } ] );
        Assert.Equal( edited.IndexOf( First, StringComparison.Ordinal ), blocks[ 0 ].Place.Offset );
        Assert.All( BlockInk.Read( strokes, ( _, _ ) => null ), block => Assert.Equal( BookmarkState.Missing, block.Place.State ) );
    }

    // #439 ("brush presets/custom color/width").
    [ Fact( DisplayName = "Every drawing tool has its own brush, and a brush without a usable color or width is not valid" ) ]
    public void Brushes()
    {
        InkBrushes brushes = new();
        Assert.True( brushes.Valid );
        foreach ( var tool in Enum.GetValues<InkTool>() )
        {
            var changed = brushes.With( tool, new( "#123456", 3 ) );
            Assert.True( changed.Valid && Enum.GetValues<InkTool>().All( other => changed.For( other ) == ( other == tool ? new( "#123456", 3 ) : brushes.For( other ) ) ) );
            Assert.False( brushes.With( tool, new( "red", 3 ) ).Valid );
            Assert.False( brushes.With( tool, new( "#123456", ReadingInk.MaximumWidth + 1 ) ).Valid );
            Assert.False( brushes.With( tool, new( "#123456", 0 ) ).Valid );
        }
    }

    // #439 ("Store ink relative to semantic block/range and normalized local coordinates"; "restart"). A project saved before the place existed has none.
    [ Fact( DisplayName = "A stroke is restored with the place of its block in the text, and a place that cannot be is refused and left out" ) ]
    public void SavedPlace()
    {
        InkPlace place = new( 5, InkEdge.Left, - 1.5, - 1, 20, 1.2 );
        var placed = Draw( First, place );
        var plain = Draw( Last );
        InkPlace[] refused =
        [
            place with
            {
                TextOffset = - 1
            },
            place with
            {
                Edge = ( InkEdge ) 9
            },
            place with
            {
                X = double.NaN
            },
            place with
            {
                Width = 0
            },
            place with
            {
                Height = double.PositiveInfinity
            }
        ];
        Assert.All( refused, wrong => Assert.Throws<InvalidDataException>( () => Draw( First, wrong ) ) );
        WorkspaceState saved = new()
        {
            Ink =
            [
                placed, plain,
                .. refused.Select( wrong => Draw( First ) with
                {
                    Place = wrong
                } )
            ]
        };
        var ink = WorkspaceState.Restore( saved, null, null, false ).Ink;
        Assert.Equal( [ placed, plain ], ink );
        Assert.True( ink[ 0 ].Place == place && ink[ 1 ].Place is null );
    }

    private static InkStroke Draw( string block, InkPlace? place = null )
    {
        var start = Source.IndexOf( block, StringComparison.Ordinal );
        return ReadingInk.Create( InkTool.Pen, "#1A73E8", 2, BookSide.Revision, "a.xhtml", Source, start, start + block.Length, [ new( .1, .9 ) ], null, place );
    }
}
