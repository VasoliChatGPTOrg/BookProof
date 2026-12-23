using Vipl.BookProof.Modules.Localization;

namespace Vipl.BookProof.Modules;

/// <summary>Localized command information used by the palette, including dynamic commands.</summary>
public interface ISearchableCommand
{
    string Id { get; }

    string Title { get; }

    string Category { get; }
}

/// <summary>One localized command result and its current shortcut, state and availability.</summary>
public sealed record CommandMatch( string Id, string Title, string Category, string? Shortcut, string? DisabledReason, string? Icon = null )
{
    public bool? Checked { get; init; }
}

/// <summary>Ranks title prefixes first, then orders by localized category and title, preserving ties in catalog order.</summary>
public static class CommandSearch
{
    private const int MaximumResults = 60;
    private const int StackBufferSize = 256;

    private readonly record struct Term( string Text, string Compact );

    public static IEnumerable<T> Find<T>( string query, IEnumerable<T> commands ) where T : ISearchableCommand
    {
        var words = query.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries );
        var prefix = string.Join( ' ', words );
        var terms = words
            .Select( text => new Term( text, new( text.Where( char.IsLetterOrDigit ).ToArray() ) ) )
            .ToArray();
        var captions = InterfaceOrder.Captions;
        return commands
            .Where( command => Matches( command, terms ) )
            .OrderByDescending( command => command.Title.StartsWith( prefix, StringComparison.OrdinalIgnoreCase ) )
            .ThenBy( command => command.Category, captions )
            .ThenBy( command => command.Title, captions )
            .Take( MaximumResults );
    }

    private static bool Matches( ISearchableCommand command, ReadOnlySpan<Term> terms )
    {
        // A term contains no field separator. Only the compact fallback can cross from the title into the ID.
        foreach ( var term in terms )
        {
            if ( command.Title.Contains( term.Text, StringComparison.OrdinalIgnoreCase ) ||
                 command.Category.Contains( term.Text, StringComparison.OrdinalIgnoreCase ) ||
                 command.Id.Contains( term.Text, StringComparison.OrdinalIgnoreCase ) )
                continue;
            if ( term.Compact.Length == 0 || !MatchesCompact( command, term.Compact ) )
                return false;
        }
        return true;
    }

    private static bool MatchesCompact( ISearchableCommand command, string term )
    {
        var length = command.Title.Length + command.Id.Length;
        var buffer = length <= StackBufferSize ? stackalloc char[ length ] : new char[ length ];
        var written = CopyLettersAndDigits( command.Title, buffer );
        written += CopyLettersAndDigits( command.Id, buffer[ written .. ] );
        return buffer[ .. written ].Contains( term, StringComparison.OrdinalIgnoreCase );
    }

    private static int CopyLettersAndDigits( ReadOnlySpan<char> text, Span<char> destination )
    {
        var written = 0;
        foreach ( var character in text )
        {
            if ( char.IsLetterOrDigit( character ) )
            {
                destination[ written ++ ] = character;
            }
        }
        return written;
    }
}
