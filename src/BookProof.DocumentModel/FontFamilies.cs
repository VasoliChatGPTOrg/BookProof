using System.Text;

namespace Vipl.BookProof.DocumentModel;

/// <summary>Parses CSS family lists shared by print and document display.</summary>
public static class FontFamilies
{
    /// <summary>The families of a CSS font-family value in priority order, unquoted, with an unquoted name's inner whitespace collapsed.</summary>
    public static ImmutableArray<string> Parse( string? value )
    {
        if ( string.IsNullOrWhiteSpace( value ) )
            return [];
        var families = ImmutableArray.CreateBuilder<string>();
        var name = new StringBuilder();
        char? quote = null;
        var quoted = false;
        foreach ( var character in value )
        {
            if ( quote is { } open )
            {
                if ( character == open )
                {
                    quote = null;
                }
                else
                {
                    name.Append( character );
                }
                continue;
            }
            switch ( character )
            {
                case '"' or '\'':
                    quote = character;
                    quoted = true;
                    break;
                case ',':
                    Add();
                    break;
                default:
                    name.Append( character );
                    break;
            }
        }
        Add();
        return families.ToImmutable();

        void Add()
        {
            var family = quoted ? name.ToString().Trim() : string.Join( ' ', name.ToString().Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ) );
            if ( family.Length > 0 )
            {
                families.Add( family );
            }
            name.Clear();
            quoted = false;
        }
    }
}
