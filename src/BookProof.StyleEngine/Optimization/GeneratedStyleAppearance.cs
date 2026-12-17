using System.Text;
using AngleSharp.Dom;
using Vipl.BookProof.StyleEngine.Localization;

namespace Vipl.BookProof.StyleEngine;

/// <summary>One computed-appearance proof serves promotion, local cleanup and explicit style optimization.</summary>
internal static class GeneratedStyleAppearance
{
    internal sealed record TextRun( string Text, string Formatting );

    internal sealed record Snapshot( ImmutableArray<string> Elements, ImmutableArray<TextRun> Text )
    {
        internal bool Matches( Snapshot other ) => Elements.SequenceEqual( other.Elements ) && Text.SequenceEqual( other.Text );
    }

    internal static Snapshot Capture( Book book, string path, CancellationToken ct )
    {
        using var model = new DesignDocument( book.GetDocumentSource( path ), book, path );
        return Capture( model, null, null, ct );
    }

    internal static Snapshot Capture( DesignDocument model, IReadOnlySet<int>? blocks, IReadOnlySet<int>? excluded, CancellationToken ct )
    {
        var body = model.Body ?? throw new InvalidDataException( StyleEngineErrors.SelectAnXHTMLParagraph );
        IElement[] roots = blocks is null ? [ body ] : [ .. blocks.Order().Select( index => model.Blocks[ index ] ) ];
        var elements = roots.SelectMany( root => root.QuerySelectorAll( "*" ).Prepend( root ) ).Distinct();
        var appearance = ImmutableArray.CreateBuilder<string>();
        var computedStyles = new Dictionary<IElement, IReadOnlyDictionary<string, string>>();
        foreach ( var element in elements )
        {
            ct.ThrowIfCancellationRequested();
            if ( element.SourceReference?.Position.Index is { } position && excluded?.Contains( position ) == true )
                continue;
            var computed = Formatting( element );
            if ( computed.Count == 0 )
            {
                throw new InvalidDataException( StyleEngineErrors.StyleUpdateAppearanceUnavailable );
            }
            appearance.Add( CssRules.PropertyIdentity( computed ) );
        }
        var runs = new List<TextRun>();
        var pending = new StringBuilder();
        string? pendingFormatting = null;
        foreach ( var text in roots.SelectMany( DocumentBlocks.TextNodes ) )
        {
            ct.ThrowIfCancellationRequested();
            if ( text.ParentElement is not { } parent || text.Data.Length == 0 )
                continue;
            var computed = Formatting( parent );
            var formatting = CssRules.PropertyIdentity( StyleOptimizationSafety.TextProperties.ToDictionary(
                property => property, property => TextValue( computed, property ), StringComparer.Ordinal ) );
            if ( pendingFormatting is not null && pendingFormatting != formatting )
            {
                runs.Add( new( pending.ToString(), pendingFormatting ) );
                pending.Clear();
            }
            pendingFormatting = formatting;
            pending.Append( text.Data );
        }
        if ( pendingFormatting is not null )
        {
            runs.Add( new( pending.ToString(), pendingFormatting ) );
        }
        return new( appearance.ToImmutable(), [ .. runs ] );

        IReadOnlyDictionary<string, string> Formatting( IElement element )
        {
            if ( !computedStyles.TryGetValue( element, out var computed ) )
            {
                computedStyles[ element ] = computed = DesignDocument.Formatting( element );
            }
            return computed;
        }
    }

    private static string TextValue( IReadOnlyDictionary<string, string> computed, string property )
    {
        var value = computed.GetValueOrDefault( property ) ?? "";
        return property == CssProperties.FontWeight ? value switch
        {
            "700" => "bold",
            "400" => "normal",
            _ => value
        } : value;
    }
}
