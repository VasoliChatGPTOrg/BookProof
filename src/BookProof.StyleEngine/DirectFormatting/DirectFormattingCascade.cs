using Vipl.BookProof.StyleEngine.Localization;
using AngleSharp.Css.Dom;
using AngleSharp.Dom;

namespace Vipl.BookProof.StyleEngine;

/// <summary>Verifies the selected generated declarations in a private Design model before content is adopted.</summary>
internal static class DirectFormattingCascade
{
    internal static void Text( Book book, string path, DirectStylesheet sheet, DirectStyle style, SourceStructureResult selection, CancellationToken ct )
    {
        using var model = new DesignDocument( selection.Text, book, path );
        var start = Math.Min( selection.Anchor, selection.Active );
        var end = Math.Max( selection.Anchor, selection.Active );
        var ranges = SourceXml.Read( selection.Text, ct )
            .Where( element => element.Start < end && element.End > start &&
                element.Attribute( MarkupAttributes.Class, "" )?.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ).Contains( style.ClassName, StringComparer.Ordinal ) == true )
            .Select( element => element.Start ).ToImmutableHashSet();
        var targets = model.Document.All.Where( element => element.ClassList.Contains( style.ClassName ) &&
            model.CurrentSourceOffset( element ) is { } offset && ranges.Contains( offset ) ).ToArray();
        Verify( model, targets, path, sheet.Path, style, ct );
    }

    internal static void Paragraphs( Book book, string path, DirectStylesheet sheet, DirectStyle style, ImmutableArray<int> indices, CancellationToken ct )
    {
        using var model = new DesignDocument( book.GetDocumentSource( path ), book, path );
        var blocks = new IElement[ indices.Length ];
        for ( var position = 0; position < indices.Length; position ++ )
        {
            blocks[ position ] = model.Blocks[ indices[ position ] ];
        }

        Verify( model, blocks, path, sheet.Path, style, ct );
    }

    internal static void Image( Book book, string path, string source, int offset, DirectStylesheet sheet, DirectStyle style, CancellationToken ct )
    {
        using var model = new DesignDocument( source, book, path );
        var target = model.Document.All.SingleOrDefault( element => element.ClassList.Contains( style.ClassName ) && model.CurrentSourceOffset( element ) == offset )
            ?? throw new BookOperationRefusedException( StyleEngineErrors.ImageContextChanged );
        Verify( model, [ target ], path, sheet.Path, style, ct );
    }

    private static void Verify( DesignDocument model, IReadOnlyList<IElement> targets, string path, string stylesheet, DirectStyle style, CancellationToken ct )
    {
        if ( targets.Count == 0 )
        {
            throw new InvalidOperationException( StyleEngineErrors.TheTextChangedBeforeItsCharacterFormattingWasApplied );
        }

        foreach ( var element in targets )
        {
            ct.ThrowIfCancellationRequested();
            var inspection = CssInspection.Inspect( model, element, path );
            foreach ( var ( property, value ) in style.Properties )
            {
                var inspected = inspection.FirstOrDefault( candidate => candidate.Property == property );
                var applied = inspected?.Declarations.FirstOrDefault( declaration => declaration.Applied );
                if ( applied is not null && ( applied.Origin != stylesheet || applied.Selector != style.Selector ) )
                {
                    throw new InvalidDataException( ErrorText.Format( StyleEngineErrors.DirectFormattingCascadeConflict, property, path, applied.Origin, applied.Selector ) );
                }

                var desired = DesiredValue( element, property, value );
                if ( applied is null || inspected is null || string.IsNullOrEmpty( desired ) || string.IsNullOrEmpty( inspected.Computed ) || inspected.Computed != desired )
                {
                    throw new InvalidDataException( ErrorText.Format( StyleEngineErrors.DirectFormattingUnresolvedValue, property, path ) );
                }
            }
        }
    }

    private static string? DesiredValue( IElement element, string property, string value )
    {
        var parent = element.Parent ?? throw new InvalidOperationException( StyleEngineErrors.TheTextChangedBeforeItsCharacterFormattingWasApplied );
        var probe = ( IElement ) element.Clone();
        // Important belongs only to this disposable probe: it computes the requested value in the same ancestry and position.
        // Persisted override declarations always keep normal priority.
        probe.GetStyle().SetProperty( property, value, "important" );
        parent.ReplaceChild( probe, element );
        try
        {
            return DesignDocument.ComputedValue( probe, property );
        }
        finally
        {
            parent.ReplaceChild( element, probe );
        }
    }
}
