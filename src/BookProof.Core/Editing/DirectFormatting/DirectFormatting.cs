namespace BookProof.Core;

public static class DirectFormatting
{
    private sealed record PreparedFormatting( EditFindings Findings, DirectStylesheet Layer, DirectStyle Style,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> LegacyClasses );

    public static ImmutableSortedDictionary<string, string> ValidateProperties( IReadOnlyDictionary<string, string> properties )
    {
        if ( properties.Count == 0 || properties.Any( pair => string.IsNullOrEmpty( pair.Key ) || pair.Value is null ) )
        {
            throw new InvalidDataException( ErrorText.SelectDirectFormattingProperties );
        }

        var probe = new NamedStyle( "direct", "direct", null, "direct", properties.ToDictionary( StringComparer.Ordinal ) );
        return BookStyles.Validate( probe ).Properties.ToImmutableSortedDictionary( StringComparer.Ordinal );
    }

    internal static async Task<SourceStructureResult> TextAsync( Book book, CharacterTarget target,
        IReadOnlyDictionary<string, string> properties, ValidationProfile profile, CancellationToken ct )
    {
        if ( book.GetDocumentSource( target.Path ) != target.Source )
        {
            throw new BookOperationRefusedException( ErrorText.TheTextChangedBeforeItsCharacterFormattingWasApplied );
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

    internal static async Task ParagraphsAsync( Book book, string path, ImmutableArray<int> indices,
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
                throw new InvalidDataException( ErrorText.TheSelectedParagraphNoLongerExists );
            }
            var classes = layer.RewriteClasses( block.ClassList.ToArray(), style, legacy );
            if ( SourceClassEditing.Replace( source, written, classes, ErrorText.InlineFormattingChange ) is { } change )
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
            throw new BookOperationRefusedException( ErrorText.DirectFormattingRequiresRevision );
        }

        var findings = EditConformance.Findings( book, profile, ct );
        var layer = DirectStylesheet.Open( book, ct );
        return new( findings, layer, layer.ForProperties( properties ), BookStyles.LegacyDirectClasses( book ) );
    }
}
