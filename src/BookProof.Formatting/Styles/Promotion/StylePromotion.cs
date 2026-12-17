using AngleSharp.Dom;
using Vipl.BookProof.StyleEngine.Localization;

namespace Vipl.BookProof.Formatting;

internal static class StylePromotion
{
    private sealed record SelectedContent( SourceTextRun[] AllRuns, SourceTextRun[] Runs,
        IElement[] Elements, Dictionary<int, IElement> ByOffset, HashSet<int> Starts, SourceSpan? Range );

    internal static StyleUpdateInputs Preview( Book book, string source, ParagraphSelection paragraph, DocumentSelection? selection,
        NamedStyle style, CancellationToken ct )
    {
        using var model = new DesignDocument( source, book, paragraph.Path );
        var content = SelectContent( model, source, paragraph, selection, style, ct );
        var layer = DirectFormattingLayer.Read( book, ct );
        var offered = OfferedProperties( model, content, layer, paragraph.Path );
        if ( offered.Length == 0 )
        {
            throw new InvalidDataException( FormattingText.NoLocalStyleChangesToPromote );
        }

        return new( paragraph.Path,
            source,
            style.Id,
            style.Name,
            BookStyles.DisplayName( style ),
            style.Tag,
            style.ClassName,
            style.Selector,
            style.Properties.ToImmutableSortedDictionary( StringComparer.Ordinal ),
            CleanupElements( model, content, layer ),
            offered );
    }

    private static SelectedContent SelectContent( DesignDocument model, string source, ParagraphSelection paragraph,
        DocumentSelection? selection, NamedStyle style, CancellationToken ct )
    {
        var indices = model.SelectedBlockIndices( selection, paragraph.Index );
        if ( indices.Length == 0 || indices.Any( index => !model.Blocks[ index ].ClassList.Contains( style.ClassName ) ||
            style.Tag is not null && model.Blocks[ index ].LocalName != style.Tag ) )
        {
            throw new InvalidDataException( FormattingText.StyleUpdateRequiresMatchingParagraphs );
        }

        var blockStarts = indices.Select( index => model.CurrentSourceOffset( model.Blocks[ index ] ) ).ToHashSet();
        var allRuns = SourceTextRuns.Scan( source, ct ).Where( run => run.Supported &&
            !string.IsNullOrWhiteSpace( source[ run.Start .. run.End ] ) ).ToArray();
        var anchor = selection is null ? null : model.SourceOffsetAtLocation( selection.Anchor );
        var active = selection is null ? null : model.SourceOffsetAtLocation( selection.Active );
        SourceSpan? range = anchor is { } first && active is { } last && first != last ? new( Math.Min( first, last ), Math.Abs( last - first ) ) : null;
        var runs = allRuns.Where( run => run.Ancestors.Any( ancestor => blockStarts.Contains( ancestor.Start ) ) &&
            ( range is null || run.Start < range.Offset + range.Length && run.End > range.Offset ) ).ToArray();
        var body = model.Body ?? throw new InvalidDataException( StyleEngineErrors.SelectAnXHTMLParagraph );
        var elements = body.QuerySelectorAll( "*" ).Prepend( body ).ToArray();
        var byOffset = new Dictionary<int, IElement>();
        foreach ( var element in elements )
        {
            if ( model.CurrentSourceOffset( element ) is { } offset )
            {
                byOffset.Add( offset, element );
            }
        }

        return new( allRuns, runs, elements, byOffset, [ .. runs.SelectMany( run => run.Ancestors ).Select( element => element.Start ) ], range );
    }

    private static ImmutableArray<StyleUpdateProperty> OfferedProperties( DesignDocument model, SelectedContent content, DirectFormattingLayer layer, string path )
    {
        var localProperties = content.Elements
            .Where( element => model.CurrentSourceOffset( element ) is { } offset && content.Starts.Contains( offset ) )
            .SelectMany( element => layer.PropertiesFor( element.ClassList.ToArray() ).Keys )
            .Distinct( StringComparer.Ordinal )
            .Order( StringComparer.Ordinal );
        var inspections = content.Runs.Select( run => CssInspection.Inspect( model, content.ByOffset[ run.Ancestors[ ^ 1 ].Start ], path ) ).ToArray();
        return [ .. localProperties.Select( property => new StyleUpdateProperty( property,
            [ .. inspections.Select( inspection =>
        {
            var winner = inspection.FirstOrDefault( value => value.Property == property )?.Declarations.FirstOrDefault( declaration => declaration.Applied );
            return winner is not null && winner.Origin == layer.Path ? winner.Value : null;
        } ).Distinct( StringComparer.Ordinal ).Order( StringComparer.Ordinal ) ] ) ) ];
    }

    private static ImmutableArray<int> CleanupElements( DesignDocument model, SelectedContent content, DirectFormattingLayer layer ) =>
    [
        .. content.Elements
            .Select( ( element, ordinal ) => ( Element: element, Ordinal: ordinal, Offset: model.CurrentSourceOffset( element ) ) )
            .Where( item => item.Offset is { } offset && content.Starts.Contains( offset ) &&
            layer.PropertiesFor( item.Element.ClassList.ToArray() ).Count > 0 &&
            content.AllRuns.Where( run => run.Ancestors.Any( ancestor => ancestor.Start == offset ) ).All( run => content.Runs.Contains( run ) &&
                ( content.Range is not { } range || run.Start >= range.Offset && run.End <= range.Offset + range.Length ) ) )
            .Select( item => item.Ordinal )
    ];

    internal static Task ApplyAsync( Book book, StyleUpdateInputs inputs, ImmutableSortedDictionary<string, string> changes,
        ValidationProfile profile, CancellationToken ct )
    {
        if ( book.GetDocumentSource( inputs.Path ) != inputs.Source )
        {
            throw new BookOperationRefusedException( StyleEngineErrors.StyleUpdateTargetChanged );
        }

        var findings = EditConformance.Findings( book, profile, ct );
        var properties = inputs.Definition.SetItems( changes );
        var style = new NamedStyle( inputs.StyleId, inputs.Name, inputs.Tag, inputs.ClassName, properties.ToDictionary( StringComparer.Ordinal ) );
        var stylesheet = BookStyles.Save( book, style );
        VerifyConsumers( book, style, [ .. changes.Keys ], stylesheet, ct );
        GeneratedStyleCleanup.RemoveRedundantProperties( book, inputs.Path, inputs.Elements, changes.Keys.ToImmutableHashSet( StringComparer.Ordinal ), ct );
        EditConformance.ThrowIfIntroduced( findings, book, profile, ct );
        return Task.CompletedTask;
    }

    /// <summary>Checks every changed property on every element the style selects, so the properties arrive materialized.</summary>
    private static void VerifyConsumers( Book book, NamedStyle style, ImmutableArray<string> properties, string stylesheet, CancellationToken ct )
    {
        var direct = DirectFormattingLayer.Read( book, ct ).Path;
        foreach ( var document in book.AllDocuments )
        {
            ct.ThrowIfCancellationRequested();
            using var model = new DesignDocument( document.Serialize(), book, document.Path );
            foreach ( var element in model.Body?.QuerySelectorAll( style.Selector ).ToArray() ?? [] )
            {
                var inspection = CssInspection.Inspect( model, element, document.Path );
                if ( properties.FirstOrDefault( Conflicts ) is { } conflict )
                {
                    throw new InvalidDataException( ErrorText.Format( FormattingText.StyleUpdateCascadeConflict, conflict, document.Path ) );
                }

                continue;

                bool Conflicts( string property )
                {
                    var winner = inspection.FirstOrDefault( value => value.Property == property )?.Declarations.FirstOrDefault( declaration => declaration.Applied );
                    return winner is null || winner.Origin != direct && ( winner.Origin != stylesheet || winner.Selector != style.Selector );
                }
            }
        }
    }
}
