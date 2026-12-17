using AngleSharp.Dom;
using Vipl.BookProof.StyleEngine.Localization;

namespace Vipl.BookProof.StyleEngine;

/// <summary>Removes only owned declarations whose absence preserves the complete supported computed appearance.</summary>
public static class GeneratedStyleCleanup
{
    public static void RemoveRedundantProperties( Book book, string path, ImmutableArray<int> ordinals, IReadOnlySet<string> properties, CancellationToken ct )
    {
        var layer = DirectStylesheet.Open( book, ct );
        var document = book.FindDocument( path ) ?? throw new InvalidDataException( StyleEngineErrors.SelectAnXHTMLParagraph );
        var body = document.Dom.Body ?? throw new InvalidDataException( StyleEngineErrors.SelectAnXHTMLParagraph );
        var elements = body.QuerySelectorAll( "*" ).Prepend( body ).ToArray();
        foreach ( var ordinal in ordinals )
        {
            ct.ThrowIfCancellationRequested();
            if ( ordinal < 0 || ordinal >= elements.Length )
            {
                throw new InvalidOperationException( StyleEngineErrors.StyleUpdateTargetChanged );
            }

            var element = elements[ ordinal ];
            var previous = element.GetAttribute( MarkupAttributes.Class );
            var trial = layer.Fork();
            var classes = trial.WithoutProperties( element.ClassList.ToArray(), properties );
            var replacement = classes.Count == 0 ? null : string.Join( ' ', classes );
            if ( previous == replacement )
                continue;
            var appearance = GeneratedStyleAppearance.Capture( book, path, ct );
            var css = book.Resources[ layer.Path ];
            document.Edit( _ => SetClass( element, replacement ) );
            trial.Save( book );
            if ( appearance.Matches( GeneratedStyleAppearance.Capture( book, path, ct ) ) )
            {
                layer = trial;
                continue;
            }

            // A declaration that merely has the same text is insufficient: inheritance and other selectors may differ.
            document.Edit( _ => SetClass( element, previous ) );
            book.Resources[ layer.Path ] = css;
        }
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
