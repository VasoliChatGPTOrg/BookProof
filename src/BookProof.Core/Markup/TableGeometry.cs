namespace Vipl.BookProof.Core.Markup;

/// <summary>Shared column placement for tolerant rendering and exact structural table edits.</summary>
public static class TableGeometry
{
    public const int MaximumColumnSpan = 1000;
    public const int MaximumRowSpan = 65534;
    public const int MaximumRows = 10000;
    public const int MaximumGridSlots = 1000000;

    public static ImmutableArray<string> RowGroups { get; } = [ HtmlTags.TableHead, HtmlTags.TableBody, HtmlTags.TableFoot ];

    public static int FreeColumn( IReadOnlyList<int> takenUntil, int column, int width, int row )
    {
        while ( column < takenUntil.Count )
        {
            var occupied = - 1;
            for ( var slot = column; slot < Math.Min( column + width, takenUntil.Count ); slot ++ )
            {
                if ( takenUntil[ slot ] > row )
                {
                    occupied = slot;
                    break;
                }
            }
            if ( occupied < 0 )
                break;
            column = occupied + 1;
        }
        return column;
    }
}
