using Vipl.BookProof.DocumentModel.Localization;
using Vipl.BookProof.SourceModel.Localization;
using Vipl.BookProof.StyleEngine.Localization;

namespace Vipl.BookProof.StyleEngine;

public static class DirectFormatting
{
    private sealed record PreparedFormatting( EditFindings Findings, DirectStylesheet Layer, DirectStyle Style,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> LegacyClasses );

    /// <summary>Whether a class name belongs to the generated direct-formatting layer.</summary>
    public static bool OwnsClass( string className ) => DirectStylesheet.OwnsClass( className );

    public static ImmutableSortedDictionary<string, string> ValidateProperties( IReadOnlyDictionary<string, string> properties )
    {
        if ( properties.Count == 0 || properties.Any( pair => string.IsNullOrEmpty( pair.Key ) || pair.Value is null ) )
        {
            throw new InvalidDataException( StyleEngineErrors.SelectDirectFormattingProperties );
        }

        var ordinary = properties.Where( pair => !IsImageLayout( pair ) ).ToDictionary( StringComparer.Ordinal );
        var probe = new NamedStyle( "direct", "direct", null, "direct", ordinary );
        return BookStyles.Validate( probe ).Properties.Concat( properties.Where( IsImageLayout ) ).ToImmutableSortedDictionary( StringComparer.Ordinal );
    }

    private static bool IsImageLayout( KeyValuePair<string, string> pair ) => pair.Key switch
    {
        CssProperties.Display => pair.Value == "block",
        CssProperties.MarginLeft or CssProperties.MarginRight => pair.Value == "auto",
        _ => false
    };

    public static SourceElement? ImageTarget( string source, int anchor, int active, CancellationToken ct ) =>
        SourceStructure.FindBodyElement( source, anchor, active, element => element.Local is HtmlTags.Image or HtmlTags.Figure, ct );

    public static async Task<SourceStructureResult> ImageAsync( Book book, string path, string source, int anchor, int active,
        string alignment, ValidationProfile profile, CancellationToken ct )
    {
        if ( book.GetDocumentSource( path ) != source )
        {
            throw new BookOperationRefusedException( StyleEngineErrors.ImageContextChanged );
        }
        var target = ImageTarget( source, anchor, active, ct )
                    ?? throw new InvalidDataException( StyleEngineErrors.PlaceImageCaretOrSelectImage );
        if ( alignment is not ( "left" or "center" or "right" ) )
        {
            throw new InvalidDataException( ErrorText.Format( StyleEngineErrors.UnsupportedValue, CssProperties.TextAlign, alignment ) );
        }
        var properties = new Dictionary<string, string>( StringComparer.Ordinal );
        if ( target.Local == HtmlTags.Figure )
        {
            properties.Add( CssProperties.TextAlign, alignment );
        }
        else
        {
            properties.Add( CssProperties.Display, "block" );
            properties.Add( CssProperties.MarginLeft, alignment == "left" ? "0" : "auto" );
            properties.Add( CssProperties.MarginRight, alignment == "right" ? "0" : "auto" );
        }
        var ( existing, layer, style, legacy ) = Prepare( book, properties, profile, ct );
        var classes = layer.RewriteClasses( GeneratedStyleNormalization.Tokens( target ), style, legacy );
        var change = SourceClassEditing.Replace( source, target, classes, SourceModelErrors.InlineFormattingChange );
        var preview = SourceCleanupPreview.Apply( source, change is null ? [] : [ change ], ct );
        var link = SourceStylesheetLink.Preview( path, preview.After, layer.Path, ct );
        await book.ReplaceDocumentSourceAsync( path, link.After, ct ).ConfigureAwait( false );
        layer.Save( book );
        DirectFormattingCascade.Image( book, path, link.After, Map( target.Start ), layer, style, ct );
        EditConformance.ThrowIfIntroduced( existing, book, profile, ct );
        return new( link.After, Map( anchor ), Map( active ) );
        int Map( int offset ) => link.MapOffset( preview.MapOffset( offset ) );
    }

    internal static async Task<SourceStructureResult> TextAsync( Book book, CharacterTarget target,
        IReadOnlyDictionary<string, string> properties, ValidationProfile profile, CancellationToken ct )
    {
        if ( book.GetDocumentSource( target.Path ) != target.Source )
        {
            throw new BookOperationRefusedException( StyleEngineErrors.TheTextChangedBeforeItsCharacterFormattingWasApplied );
        }

        var ( existing, layer, style, legacy ) = Prepare( book, properties, profile, ct );
        var classed = SourceInlineFormatting.ApplyClasses( target.Source, target.Anchor, target.Active, [ layer.Catalog.ScopeClass, style.ClassName ],
            classes => layer.RewriteClasses( classes, style, legacy ), ct );
        var linked = SourceStylesheetLink.EnsureLast( target.Path, classed, layer.Path, ct );
        await book.ReplaceDocumentSourceAsync( target.Path, linked.Text, ct ).ConfigureAwait( false );
        layer.Save( book );
        DirectFormattingCascade.Text( book, target.Path, layer, style, linked, ct );
        linked = await StyleOptimizer.NormalizeLocalAsync( book, target.Path, linked, layer, profile, ct ).ConfigureAwait( false );
        EditConformance.ThrowIfIntroduced( existing, book, profile, ct );
        return linked;
    }

    public static async Task ParagraphsAsync( Book book, string path, ImmutableArray<int> indices,
        IReadOnlyDictionary<string, string> properties, ValidationProfile profile, CancellationToken ct )
    {
        var ( existing, layer, style, legacy ) = Prepare( book, properties, profile, ct );
        var source = book.GetDocumentSource( path );
        using var model = new DesignDocument( source, book, path );
        var elements = SourceXml.Read( source, ct ).ToDictionary( element => element.Start );
        var changes = new List<SourceCleanupChange>();
        foreach ( var block in DesignDocument.RequireBlocks( model.Blocks, indices ) )
        {
            ct.ThrowIfCancellationRequested();
            if ( DesignDocument.SourceStart( block ) is not { } start || !elements.TryGetValue( start, out var written )
                || written.Namespace != XmlNamespaces.Xhtml || !written.InBody )
            {
                throw new InvalidDataException( DocumentModelErrors.TheSelectedParagraphNoLongerExists );
            }
            var classes = layer.RewriteClasses( block.ClassList.ToArray(), style, legacy );
            if ( SourceClassEditing.Replace( source, written, classes, SourceModelErrors.InlineFormattingChange ) is { } change )
            {
                changes.Add( change );
            }
        }
        var classed = SourceCleanupPreview.Apply( source, changes, ct );
        var linked = SourceStylesheetLink.EnsureLast( path, new( classed.After, 0, 0 ), layer.Path, ct );
        await book.ReplaceDocumentSourceAsync( path, linked.Text, ct ).ConfigureAwait( false );
        layer.Save( book );
        DirectFormattingCascade.Paragraphs( book, path, layer, style, indices, ct );
        await StyleOptimizer.NormalizeLocalAsync( book, path, linked, layer, profile, ct, indices.ToImmutableHashSet() ).ConfigureAwait( false );
        EditConformance.ThrowIfIntroduced( existing, book, profile, ct );
    }

    private static PreparedFormatting Prepare( Book book, IReadOnlyDictionary<string, string> properties, ValidationProfile profile, CancellationToken ct )
    {
        if ( !book.IsEpub )
        {
            throw new BookOperationRefusedException( StyleEngineErrors.DirectFormattingRequiresRevision );
        }

        var findings = EditConformance.Findings( book, profile, ct );
        var layer = DirectStylesheet.Open( book, ct );
        return new( findings, layer, layer.ForProperties( properties ), BookStyles.LegacyDirectClasses( book ) );
    }
}
