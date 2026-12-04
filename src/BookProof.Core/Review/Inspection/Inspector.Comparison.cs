using static Vipl.BookProof.Core.InspectionRow;
using System.Text.RegularExpressions;
using AngleSharp.Dom;

namespace Vipl.BookProof.Core;

public static partial class Inspector
{
    private static readonly InspectionMessage WholeBook = new( nameof( ErrorText.InspectionWholeBookLocation ) );
    private static readonly InspectionMessage PackageMetadata = new( nameof( ErrorText.InspectionPackageMetadataLocation ) );

    private const int MaximumInspectionExcerpt = 180;

    public static List<InspectionRow> CompareSemantics( Book before, Book after, CancellationToken cancellationToken = default )
        => Audit( before, after, cancellationToken ).Rows;

    /// <summary>The semantic findings between two books, with the footnote pairs and the running-text projections they rest on.</summary>
    internal sealed record SemanticAudit( List<InspectionRow> Rows, IReadOnlyList<FootnotePair> Footnotes, TextProjection Before, TextProjection After,
        InspectionSourceIndex BeforeSource, InspectionSourceIndex AfterSource );

    internal static SemanticAudit Audit( Book before, Book after, CancellationToken cancellationToken = default )
        => new SemanticComparison( before, after, cancellationToken ).Run();

    /// <summary>Compares page markers, footnotes and package metadata between the original and the revision.</summary>
    private sealed class SemanticComparison( Book before, Book after, CancellationToken cancellationToken )
    {
        private readonly List<InspectionRow> _rows = [];
        private readonly InspectionSourceIndex _beforeSource = new( before, BookSide.Original, cancellationToken );
        private readonly InspectionSourceIndex _afterSource = new( after, BookSide.Revision, cancellationToken );
        private readonly TextProjection _left = TextProjection.Build( before, new(), cancellationToken );
        private readonly TextProjection _right = TextProjection.Build( after, new(), cancellationToken );

        internal SemanticAudit Run()
        {
            ComparePages();
            var footnotes = CompareFootnotes();
            CompareMetadata();
            return new( _rows, footnotes, _left, _right, _beforeSource, _afterSource );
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

        /// <summary>
        /// Reports reference and body counts, then each footnote pair once per change: a note moved within or between files or into or
        /// out of the running text, a renumbered or moved reference, a changed note text, and notes without a pair.
        /// </summary>
        private IReadOnlyList<FootnotePair> CompareFootnotes()
        {
            var sourceRefs = FootnoteReferences( before );
            var resultRefs = FootnoteReferences( after );
            var beforeNotes = before.AllDocuments.Sum( document => document.Dom.All.Count( Semantics.IsNote ) );
            var afterNotes = after.AllDocuments.Sum( document => document.Dom.All.Count( Semantics.IsNote ) );
            _rows.Add( InspectionRow.ForRule( ChangeCategory, InspectionRule.FootnoteReferences, $"{sourceRefs.Count} → {resultRefs.Count}", WholeBook,
                sourceRefs.Count == resultRefs.Count ? InformationSeverity : ErrorSeverity ) );
            _rows.Add( InspectionRow.ForRule( ChangeCategory, InspectionRule.FootnoteBodies, $"{beforeNotes} → {afterNotes}", WholeBook, beforeNotes == afterNotes ? InformationSeverity : ErrorSeverity ) );
            var pairs = FootnotePairing.Pair( _left, _right, cancellationToken );
            foreach ( var pair in pairs )
            {
                cancellationToken.ThrowIfCancellationRequested();
                ReportFootnote( pair );
            }

            return pairs;
        }

        private void ReportFootnote( FootnotePair pair )
        {
            var original = pair.Original is { } note ? _beforeSource.Element( note.Document, note.Body ) : null;
            var revised = pair.Revision is { } revision ? _afterSource.Element( revision.Document, revision.Body ) : null;
            var location = pair.Revision is { } located ? Semantics.Key( located.Document.Path, located.Body ) : Semantics.Key( pair.Original!.Document.Path, pair.Original.Body );
            var changes = pair.Changes;
            Report( FootnoteChange.Missing, InspectionRule.FootnoteRemoved, pair.Label, ErrorSeverity, original );
            Report( FootnoteChange.Added, InspectionRule.FootnoteAdded, pair.Label, WarningSeverity, revised );
            Report( FootnoteChange.Moved, InspectionRule.FootnoteMoved, pair.Label, WarningSeverity, revised,
                ContextText( pair.Original?.Document.Path ?? "", pair.Revision?.Document.Path ?? "" ) );
            Report( FootnoteChange.IntoText, InspectionRule.FootnoteMovedIntoText, pair.Label, WarningSeverity, original );
            Report( FootnoteChange.OutOfText, InspectionRule.FootnoteMovedOutOfText, pair.Label, WarningSeverity, revised );
            Report( FootnoteChange.Renumbered, InspectionRule.FootnoteLabelChanged, $"{pair.Original?.Label} → {pair.Revision?.Label}", WarningSeverity, revised );
            Report( FootnoteChange.ReferenceMoved,
                InspectionRule.FootnoteAnchorContextChanged,
                pair.Label,
                WarningSeverity,
                pair.Revision is { Reference: { } reference, ReferenceDocument: { } document } ? _afterSource.Element( document, reference ) : revised );
            Report( FootnoteChange.TextChanged, InspectionRule.FootnoteTextChanged, pair.Label, WarningSeverity, revised,
                new InspectionMessage( nameof( ErrorText.InspectionNoteContext ), pair.Original?.Text, pair.Revision?.Text ) );

            void Report( FootnoteChange change, InspectionRule rule, string value, string severity, InspectionSource? source, InspectionMessage? detail = null )
            {
                if ( !changes.HasFlag( change ) )
                    return;
                _rows.Add( InspectionRow.ForRule( ChangeCategory, rule, value, location, severity, detail ) with
                {
                    Source = source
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

    private static string Context( TextProjection p, int position ) => p.ContextAt( position );

    [ GeneratedRegex( @"\s+" ) ]
    private static partial Regex ExcerptWhitespace();

    private static string Clip( string value ) => ExcerptWhitespace().Replace( value, " " ).Trim() is var t && t.Length > MaximumInspectionExcerpt
        ? t[ .. MaximumInspectionExcerpt ] + "…" : t;

    private static string Normalize( string value ) => ExcerptWhitespace().Replace( value, " " ).Trim().Normalize();
}
