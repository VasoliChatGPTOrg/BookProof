using static BookProof.Core.InspectionRow;
using System.Text.RegularExpressions;

namespace BookProof.Core;

public static partial class Inspector
{
    public static List<InspectionRow> CompareSemantics( Book before, Book after, CancellationToken cancellationToken = default )
    {
        var rows = new List<InspectionRow>();
        var beforeSource = new InspectionSourceIndex( before, BookSide.Original, cancellationToken );
        var afterSource = new InspectionSourceIndex( after, BookSide.Revision, cancellationToken );
        var left = TextProjection.Build( before, new(), cancellationToken );
        var right = TextProjection.Build( after, new(), cancellationToken );
        var rightByKey = right.Pages.GroupBy( x => x.Key ).ToDictionary( x => x.Key, x => new Queue<PageMarker>( x ) );
        var used = new HashSet<PageMarker>();
        foreach ( var page in left.Pages )
        {
            cancellationToken.ThrowIfCancellationRequested();
            var match = rightByKey.TryGetValue( page.Key, out var matches ) && matches.TryDequeue( out var exact )
                ? exact : right.Pages.FirstOrDefault( p => p.Label == page.Label && !used.Contains( p ) );
            if ( match is null )
            {
                rows.Add( InspectionRow.ForRule( ChangeCategory, InspectionRule.PageMarkerRemoved, page.Label, page.Key, ErrorSeverity ) with
                {
                    Source = beforeSource.Page( page )
                } );
            }
            else
            {
                used.Add( match );
                if ( match.Label != page.Label )
                {
                    rows.Add( InspectionRow.ForRule( ChangeCategory, InspectionRule.PageLabelChanged, $"{page.Label} → {match.Label}", page.Key, ErrorSeverity ) with
                    {
                        Source = afterSource.Page( match )
                    } );
                }

                var beforeContext = Context( left, page.Position );
                var afterContext = Context( right, match.Position );
                if ( beforeContext != afterContext )
                {
                    var message = new InspectionMessage( nameof( ErrorText.InspectionPageContextHelp ), page.Label );
                    rows.Add( InspectionRow.ForRule( ChangeCategory, InspectionRule.PageContextChanged, message.Invariant(), page.Key,
                        WarningSeverity, ContextText( beforeContext, afterContext ) ) with
                    {
                        Source = afterSource.Page( match ),
                        LocalizedValue = message.Localized()
                    } );
                }
            }
        }
        foreach ( var page in right.Pages.Where( x => !used.Contains( x ) ) )
        {
            rows.Add( InspectionRow.ForRule( ChangeCategory, InspectionRule.PageMarkerAdded, page.Label, page.Key, WarningSeverity ) with
            {
                Source = afterSource.Page( page )
            } );
        }

        var beforeRefs = before.AllDocuments.Sum( d => d.Dom.All.Count( Semantics.IsNoteRef ) );
        var afterRefs = after.AllDocuments.Sum( d => d.Dom.All.Count( Semantics.IsNoteRef ) );
        var beforeNotes = before.AllDocuments.Sum( d => d.Dom.All.Count( Semantics.IsNote ) );
        var afterNotes = after.AllDocuments.Sum( d => d.Dom.All.Count( Semantics.IsNote ) );
        rows.Add( InspectionRow.ForRule( ChangeCategory, InspectionRule.FootnoteReferences, $"{beforeRefs} → {afterRefs}", "Whole book", beforeRefs == afterRefs ? InformationSeverity : ErrorSeverity ) );
        rows.Add( InspectionRow.ForRule( ChangeCategory, InspectionRule.FootnoteBodies, $"{beforeNotes} → {afterNotes}", "Whole book", beforeNotes == afterNotes ? InformationSeverity : ErrorSeverity ) );
        var sourceRefs = before.AllDocuments.SelectMany( d => d.Dom.All.Where( Semantics.IsNoteRef ).Select( e => ( Doc: d, Element: e ) ) ).ToList();
        var resultRefs = after.AllDocuments.SelectMany( d => d.Dom.All.Where( Semantics.IsNoteRef ).Select( e => ( Doc: d, Element: e ) ) ).ToList();
        var referencesByKey = resultRefs.GroupBy( reference => Semantics.Key( reference.Doc.Path, reference.Element ) )
            .ToDictionary( group => group.Key, group => group.First() );
        for ( var i = 0; i < Math.Min( sourceRefs.Count, resultRefs.Count ); i ++ )
        {
            cancellationToken.ThrowIfCancellationRequested();
            var a = sourceRefs[ i ];
            var location = Semantics.Key( a.Doc.Path, a.Element );
            var b = referencesByKey.GetValueOrDefault( location, resultRefs[ i ] );
            var referenceSource = afterSource.Element( b.Doc, b.Element );
            if ( a.Element.TextContent.Trim() != b.Element.TextContent.Trim() )
            {
                rows.Add( InspectionRow.ForRule( ChangeCategory, InspectionRule.FootnoteLabelChanged, $"{a.Element.TextContent.Trim()} → {b.Element.TextContent.Trim()}", location, WarningSeverity ) with
                {
                    Source = referenceSource
                } );
            }

            var aNote = Semantics.ResolveLink( before, a.Doc, a.Element.GetAttribute( MarkupAttributes.Href ) ?? "", out _ );
            var bNote = Semantics.ResolveLink( after, b.Doc, b.Element.GetAttribute( MarkupAttributes.Href ) ?? "", out _ );
            if ( Normalize( aNote?.TextContent ?? "" ) != Normalize( bNote?.TextContent ?? "" ) )
            {
                rows.Add( InspectionRow.ForRule( ChangeCategory,
                    InspectionRule.FootnoteTextAssociationChanged,
                    a.Element.TextContent.Trim(),
                    location,
                    WarningSeverity,
                    new InspectionMessage( nameof( ErrorText.InspectionNoteContext ), aNote?.TextContent, bNote?.TextContent ).Invariant() ) with
                {
                    Source = referenceSource
                } );
            }

            if ( left.ReferencePositions.TryGetValue( location, out var aPos ) && right.ReferencePositions.TryGetValue( Semantics.Key( b.Doc.Path, b.Element ), out var bPos ) && Context( left, aPos ) != Context( right, bPos ) )
            {
                rows.Add( InspectionRow.ForRule( ChangeCategory, InspectionRule.FootnoteAnchorContextChanged, a.Element.TextContent.Trim(), location, WarningSeverity, ContextText( Context( left, aPos ), Context( right, bPos ) ) ) with
                {
                    Source = referenceSource
                } );
            }
        }
        foreach ( var key in before.Metadata.Select( x => x.Key ).Union( after.Metadata.Select( x => x.Key ) ) )
        {
            var a = string.Join( "\n", before.Metadata.Where( x => x.Key == key ).Select( x => x.Value + " " + x.Attributes ) );
            var b = string.Join( "\n", after.Metadata.Where( x => x.Key == key ).Select( x => x.Value + " " + x.Attributes ) );
            if ( a != b )
            {
                var name = new InspectionMessage( nameof( ErrorText.InspectionMetadataChangedName ), key );
                var value = new InspectionMessage( nameof( ErrorText.InspectionMetadataChangedValue ) );
                rows.Add( new InspectionRow( ChangeCategory, name.Invariant(), value.Invariant(), "Package metadata", WarningSeverity, ContextText( a, b ) )
                {
                    Source = after.PackagePath is { } package ? afterSource.Resource( package ) : null,
                    LocalizedName = name.Localized(),
                    LocalizedValue = value.Localized()
                } );
            }
        }
        return rows;
    }

    private static string ContextText( string before, string after ) =>
        new InspectionMessage( nameof( ErrorText.InspectionSideBySideContext ), before, after ).Invariant();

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

        return string.Join( " ", p.Tokens.Skip( Math.Max( 0, low - ContextTokens ) ).Take( ContextTokens * 2 ).Select( token => token.Key ) );
    }

    private static string Clip( string value ) => Regex.Replace( value, @"\s+", " " ).Trim() is var t && t.Length > 180 ? t[ .. 180 ] + "…" : t;

    private static string Normalize( string value ) => Regex.Replace( value, @"\s+", " " ).Trim().Normalize();
}
