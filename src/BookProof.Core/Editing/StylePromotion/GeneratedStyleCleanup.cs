using AngleSharp.Dom;

namespace BookProof.Core;

/// <summary>Removes only owned declarations whose absence preserves the complete supported computed appearance.</summary>
internal static class GeneratedStyleCleanup
{
    internal static void RemoveRedundantProperties( Book book, string path, ImmutableArray<int> ordinals, IReadOnlySet<string> properties, CancellationToken ct )
    {
        var layer = DirectStylesheet.Open( book, ct );
        var document = book.FindDocument( path ) ?? throw new InvalidDataException( ErrorText.SelectAnXHTMLParagraph );
        var body = document.Dom.Body ?? throw new InvalidDataException( ErrorText.SelectAnXHTMLParagraph );
        var elements = body.QuerySelectorAll( "*" ).Prepend( body ).ToArray();
        foreach ( var ordinal in ordinals )
        {
            ct.ThrowIfCancellationRequested();
            if ( ordinal < 0 || ordinal >= elements.Length )
            {
                throw new InvalidOperationException( ErrorText.StyleUpdateTargetChanged );
            }

            var element = elements[ ordinal ];
            var previous = element.GetAttribute( MarkupAttributes.Class );
            var trial = layer.Fork();
            var classes = trial.WithoutProperties( element.ClassList.ToArray(), properties );
            var replacement = classes.Count == 0 ? null : string.Join( ' ', classes );
            if ( previous == replacement )
                continue;
            var appearance = CaptureAppearance( book, path, ct );
            var css = book.Resources[ layer.Path ];
            document.Edit( _ => SetClass( element, replacement ) );
            trial.Save( book );
            if ( appearance.SequenceEqual( CaptureAppearance( book, path, ct ) ) )
            {
                layer = trial;
                continue;
            }

            // A declaration that merely has the same text is insufficient: inheritance and other selectors may differ.
            document.Edit( _ => SetClass( element, previous ) );
            book.Resources[ layer.Path ] = css;
        }
    }

    private static ImmutableArray<string> CaptureAppearance( Book book, string path, CancellationToken ct )
    {
        using var model = new DesignDocument( book.GetDocumentSource( path ), book, path );
        var body = model.Body ?? throw new InvalidDataException( ErrorText.SelectAnXHTMLParagraph );
        return body.QuerySelectorAll( "*" ).Prepend( body ).Select( element =>
        {
            ct.ThrowIfCancellationRequested();
            var computed = model.Formatting( element );
            if ( computed.Count == 0 )
            {
                throw new InvalidDataException( ErrorText.StyleUpdateAppearanceUnavailable );
            }

            return string.Concat( computed.OrderBy( pair => pair.Key, StringComparer.Ordinal )
                .Select( pair => pair.Key.Length + ":" + pair.Key + pair.Value.Length + ":" + pair.Value ) );
        } ).ToImmutableArray();
    }

    private static void SetClass( IElement element, string? value )
    {
        if ( value is null )
        {
            element.RemoveAttribute( MarkupAttributes.Class );
        }
        else
        {
            element.SetAttribute( MarkupAttributes.Class, value );
        }
    }
}
