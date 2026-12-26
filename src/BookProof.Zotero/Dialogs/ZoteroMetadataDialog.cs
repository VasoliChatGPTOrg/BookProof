namespace Vipl.BookProof.Zotero;

/// <summary>
/// Shows how each of the project's Zotero records compares with what Zotero holds now (#687, from #394): changed with the fields that
/// differ, unchanged, no longer in its library, or not read because its library could not be read. Nothing changes until the dialog is
/// confirmed; confirming returns true, and Update is offered only when some record changed. Missing and unread records keep their
/// saved snapshots.
/// </summary>
public sealed class ZoteroMetadataDialog : DialogView
{
    public ZoteroMetadataDialog( string title, ReferenceMetadataRefresh refresh )
    {
        Title = title;
        Classes.Add( StudioClasses.PresentationDialog );
        var changed = refresh.Count( ReferenceMetadataStatus.Changed );
        var summary = Forms.Register( "ZoteroMetadataSummary",
            WrappedText( ErrorText.Format( ZoteroUiText.ZoteroMetadataSummary, changed,
                refresh.Count( ReferenceMetadataStatus.Unchanged ), refresh.Count( ReferenceMetadataStatus.Missing ), refresh.Count( ReferenceMetadataStatus.Unavailable ) ) ) );
        var records = Forms.WrappedList( "ZoteroMetadataRecords", ZoteroUiText.ZoteroMetadataRecords );
        records.ItemsSource = refresh.Changes.Select( Describe ).ToArray();
        var update = Forms.Register( "ZoteroMetadataUpdate", Forms.PrimaryButton( changed > 0 ? ErrorText.Format( ZoteroUiText.ZoteroMetadataUpdateCount, changed )
            : ZoteroUiText.ZoteroMetadataUpdate, () => true ) );
        update.IsEnabled = changed > 0;
        Content = Forms.PreviewForm( [ DialogTitle( Title ), summary ], update, records );
    }

    /// <summary>The record as the project cites it now, then what Zotero holds for it.</summary>
    public static string Describe( ReferenceMetadataChange change ) => ErrorText.Format( ControlsText.TwoPartDetail,
        CitationRecordText.Describe( change.Saved ),
        change.Status switch
        {
            ReferenceMetadataStatus.Changed => ErrorText.Format( ZoteroUiText.ZoteroMetadataChanged, string.Join( ", ", change.Fields.Select( FieldName ) ) ),
            ReferenceMetadataStatus.Missing => ZoteroUiText.ZoteroMetadataMissing,
            ReferenceMetadataStatus.Unavailable => ZoteroUiText.ZoteroMetadataUnavailable,
            _ => ZoteroUiText.ZoteroMetadataUnchanged
        } );

    private static string FieldName( string field ) => field switch
    {
        nameof( BibliographicMetadata.Type ) => ZoteroUiText.ZoteroFieldType,
        nameof( BibliographicMetadata.Title ) => ZoteroUiText.ZoteroFieldTitle,
        nameof( BibliographicMetadata.Date ) => ZoteroUiText.ZoteroFieldDate,
        nameof( BibliographicMetadata.Edition ) => ZoteroUiText.ZoteroFieldEdition,
        nameof( BibliographicMetadata.Doi ) => "DOI",
        nameof( BibliographicMetadata.Isbn ) => "ISBN",
        nameof( BibliographicMetadata.Issn ) => "ISSN",
        nameof( BibliographicMetadata.Language ) => ZoteroUiText.ZoteroFieldLanguage,
        nameof( BibliographicMetadata.Container ) => ZoteroUiText.ZoteroFieldContainer,
        nameof( BibliographicMetadata.Publisher ) => ZoteroUiText.ZoteroFieldPublisher,
        nameof( BibliographicMetadata.PublisherPlace ) => ZoteroUiText.ZoteroFieldPublisherPlace,
        nameof( BibliographicMetadata.Volume ) => ZoteroUiText.ZoteroFieldVolume,
        nameof( BibliographicMetadata.Issue ) => ZoteroUiText.ZoteroFieldIssue,
        nameof( BibliographicMetadata.Pages ) => ZoteroUiText.ZoteroFieldPages,
        nameof( BibliographicMetadata.Series ) => ZoteroUiText.ZoteroFieldSeries,
        nameof( BibliographicMetadata.SeriesNumber ) => ZoteroUiText.ZoteroFieldSeriesNumber,
        nameof( BibliographicMetadata.Url ) => "URL",
        nameof( BibliographicMetadata.AccessDate ) => ZoteroUiText.ZoteroFieldAccessDate,
        nameof( BibliographicMetadata.Creators ) => ZoteroUiText.ZoteroFieldCreators,
        _ => ZoteroUiText.ZoteroFieldVersion
    };
}
