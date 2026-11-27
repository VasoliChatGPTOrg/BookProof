using static BookProof.Core.InspectionRow;
using System.Text.RegularExpressions;
using AngleSharp.Dom;

namespace BookProof.Core;

public static partial class Inspector
{
    private static readonly InspectionMessage WholeBook = new( nameof( ErrorText.InspectionWholeBookLocation ) );
    private static readonly InspectionMessage PackageMetadata = new( nameof( ErrorText.InspectionPackageMetadataLocation ) );

    private const int MaximumInspectionExcerpt = 180;

    public static List<InspectionRow> CompareSemantics( Book before, Book after, CancellationToken cancellationToken = default )
        => new SemanticComparison( before, after, cancellationToken ).Run();

    /// <summary>Compares page markers, footnotes and package metadata between the original and the revision.</summary>
    private sealed class SemanticComparison( Book before, Book after, CancellationToken cancellationToken )
    {
        private readonly List<InspectionRow> _rows = [];
        private readonly InspectionSourceIndex _beforeSource = new( before, BookSide.Original, cancellationToken );
        private readonly InspectionSourceIndex _afterSource = new( after, BookSide.Revision, cancellationToken );
        private readonly TextProjection _left = TextProjection.Build( before, new(), cancellationToken );
        private readonly TextProjection _right = TextProjection.Build( after, new(), cancellationToken );

        internal List<InspectionRow> Run()
        {
            ComparePages();
            CompareFootnotes();
            CompareMetadata();
            return _rows;
        }

        /// <summary>Matches each original page by key, then by an unused equal label, and reports removed, relabeled, moved and added pages.</summary>
        private void ComparePages()
        {
            var rightByKey = _right.Pages.GroupBy( page => page.Key ).ToDictionary( group => group.Key, group => new Queue<PageMarker>( group ) );
            var used = new HashSet<PageMarker>();
            foreach ( var page in _left.Pages )
            {
                cancellationToken.ThrowIfCancellationRequested();
                var match = rightByKey.TryGetValue( page.Key, out var matches ) && matches.TryDequeue( out var exact )
                    ? exact : _right.Pages.FirstOrDefault( candidate => candidate.Label == page.Label && !used.Contains( candidate ) );
                if ( match is null )
                {
                    _rows.Add( InspectionRow.ForRule( ChangeCategory, InspectionRule.PageMarkerRemoved, page.Label, page.Key, ErrorSeverity ) with
                    {
                        Source = _beforeSource.Page( page )
                    } );
                    continue;
                }
                used.Add( match );
                ComparePage( page, match );
            }
            foreach ( var page in _right.Pages.Where( page => !used.Contains( page ) ) )
            {
                _rows.Add( InspectionRow.ForRule( ChangeCategory, InspectionRule.PageMarkerAdded, page.Label, page.Key, WarningSeverity ) with
                {
                    Source = _afterSource.Page( page )
                } );
            }
        }

        private void ComparePage( PageMarker page, PageMarker match )
        {
            if ( match.Label != page.Label )
            {
                _rows.Add( InspectionRow.ForRule( ChangeCategory, InspectionRule.PageLabelChanged, $"{page.Label} → {match.Label}", page.Key, ErrorSeverity ) with
                {
                    Source = _afterSource.Page( match )
                } );
            }

            var beforeContext = Context( _left, page.Position );
            var afterContext = Context( _right, match.Position );
            if ( beforeContext == afterContext )
                return;
            var message = new InspectionMessage( nameof( ErrorText.InspectionPageContextHelp ), page.Label );
            _rows.Add( InspectionRow.ForRule( ChangeCategory, InspectionRule.PageContextChanged, message.Invariant(), page.Key,
                WarningSeverity, ContextText( beforeContext, afterContext ) ) with
            {
                Source = _afterSource.Page( match ),
                LocalizedValue = message.Localized()
            } );
        }

        /// <summary>Reports reference and body counts, then pairs references by location or order to compare labels, notes and anchors.</summary>
        private void CompareFootnotes()
        {
            var sourceRefs = FootnoteReferences( before );
            var resultRefs = FootnoteReferences( after );
            var beforeNotes = before.AllDocuments.Sum( document => document.Dom.All.Count( Semantics.IsNote ) );
            var afterNotes = after.AllDocuments.Sum( document => document.Dom.All.Count( Semantics.IsNote ) );
            _rows.Add( InspectionRow.ForRule( ChangeCategory, InspectionRule.FootnoteReferences, $"{sourceRefs.Count} → {resultRefs.Count}", WholeBook,
                sourceRefs.Count == resultRefs.Count ? InformationSeverity : ErrorSeverity ) );
            _rows.Add( InspectionRow.ForRule( ChangeCategory, InspectionRule.FootnoteBodies, $"{beforeNotes} → {afterNotes}", WholeBook, beforeNotes == afterNotes ? InformationSeverity : ErrorSeverity ) );
            var referencesByKey = resultRefs
                .GroupBy( reference => Semantics.Key( reference.Doc.Path, reference.Element ) )
                .ToDictionary( group => group.Key, group => group.First() );
            for ( var i = 0; i < Math.Min( sourceRefs.Count, resultRefs.Count ); i ++ )
            {
                cancellationToken.ThrowIfCancellationRequested();
                var original = sourceRefs[ i ];
                var location = Semantics.Key( original.Doc.Path, original.Element );
                CompareFootnote( original, referencesByKey.GetValueOrDefault( location, resultRefs[ i ] ), location );
            }
        }

        private void CompareFootnote( ( ContentDocument Doc, IElement Element ) original, ( ContentDocument Doc, IElement Element ) revised, string location )
        {
            var label = original.Element.TextContent.Trim();
            var revisedLabel = revised.Element.TextContent.Trim();
            var referenceSource = _afterSource.Element( revised.Doc, revised.Element );
            if ( label != revisedLabel )
            {
                _rows.Add( InspectionRow.ForRule( ChangeCategory, InspectionRule.FootnoteLabelChanged, $"{label} → {revisedLabel}", location, WarningSeverity ) with
                {
                    Source = referenceSource
                } );
            }

            var originalNote = Semantics.ResolveLink( before, original.Doc, original.Element.GetAttribute( MarkupAttributes.Href ) ?? "", out _ );
            var revisedNote = Semantics.ResolveLink( after, revised.Doc, revised.Element.GetAttribute( MarkupAttributes.Href ) ?? "", out _ );
            if ( Normalize( originalNote?.TextContent ?? "" ) != Normalize( revisedNote?.TextContent ?? "" ) )
            {
                _rows.Add( InspectionRow.ForRule( ChangeCategory,
                    InspectionRule.FootnoteTextAssociationChanged,
                    label,
                    location,
                    WarningSeverity,
                    new InspectionMessage( nameof( ErrorText.InspectionNoteContext ), originalNote?.TextContent, revisedNote?.TextContent ) ) with
                {
                    Source = referenceSource
                } );
            }

            if ( !_left.ReferencePositions.TryGetValue( location, out var originalPosition ) ||
                !_right.ReferencePositions.TryGetValue( Semantics.Key( revised.Doc.Path, revised.Element ), out var revisedPosition ) )
                return;
            var originalContext = Context( _left, originalPosition );
            var revisedContext = Context( _right, revisedPosition );
            if ( originalContext != revisedContext )
            {
                _rows.Add( InspectionRow.ForRule( ChangeCategory, InspectionRule.FootnoteAnchorContextChanged, label, location,
                    WarningSeverity, ContextText( originalContext, revisedContext ) ) with
                {
                    Source = referenceSource
                } );
            }
        }

        private void CompareMetadata()
        {
            foreach ( var key in before.Metadata.Select( item => item.Key ).Union( after.Metadata.Select( item => item.Key ) ) )
            {
                var original = MetadataText( before, key );
                var revised = MetadataText( after, key );
                if ( original == revised )
                    continue;
                var name = new InspectionMessage( nameof( ErrorText.InspectionMetadataChangedName ), key );
                var value = new InspectionMessage( nameof( ErrorText.InspectionMetadataChangedValue ) );
                var detail = ContextText( original, revised );
                _rows.Add( new InspectionRow( ChangeCategory, name.Invariant(), value.Invariant(), PackageMetadata.Invariant(), WarningSeverity, detail.Invariant() )
                {
                    LocalizedLocation = PackageMetadata.Localized(),
                    Source = after.PackagePath is { } package ? _afterSource.Resource( package ) : null,
                    LocalizedName = name.Localized(),
                    LocalizedValue = value.Localized(),
                    LocalizedDetail = detail.Localized()
                } );
            }
        }

        private static string MetadataText( Book book, string key ) => string.Join( "\n", book.Metadata.Where( item => item.Key == key ).Select( item => item.Value + " " + item.Attributes ) );
    }

    private static List<( ContentDocument Doc, IElement Element )> FootnoteReferences( Book book ) => book.AllDocuments
        .SelectMany( document => document.Dom.All.Where( Semantics.IsNoteRef ).Select( element => ( document, element ) ) )
        .ToList();

    private static InspectionMessage ContextText( string before, string after ) =>
        new( nameof( ErrorText.InspectionSideBySideContext ), before, after );

    private static string Context( TextProjection p, int position )
    {
        const int ContextTokens = 5;
        var low = 0;
        var high = p.Tokens.Count;
        while ( low < high )
        {
            var middle = low + ( high - low ) / 2;
            if ( p.Tokens[ middle ].End <= position )
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        // The words before and after the position are kept apart, so a marker that moves within the same words is a change.
        var start = Math.Max( 0, low - ContextTokens );
        return string.Join( " ", p.Tokens.Skip( start ).Take( low - start ).Select( token => token.Key ) ) + ContextSeparator
            + string.Join( " ", p.Tokens.Skip( low ).Take( ContextTokens ).Select( token => token.Key ) );
    }

    /// <summary>Stands for the compared position between the words before and after it.</summary>
    private const string ContextSeparator = " | ";

    private static string Clip( string value ) => Regex.Replace( value, @"\s+", " " ).Trim() is var t && t.Length > MaximumInspectionExcerpt
        ? t[ .. MaximumInspectionExcerpt ] + "…" : t;

    private static string Normalize( string value ) => Regex.Replace( value, @"\s+", " " ).Trim().Normalize();
}
