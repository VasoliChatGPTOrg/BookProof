using Avalonia.Controls;

namespace Vipl.BookProof.References;

/// <summary>
/// Chooses the project records that selected printed or OCR citation text refers to, with an optional shared locator. The text itself is
/// shown read-only; nothing is matched automatically, so similar editions stay a reader's explicit choice.
/// </summary>
public sealed class CitationLinkDialog : CitationDialog
{
    public CitationLinkDialog( string title, CitationLinkTarget target, IReadOnlyList<BibliographicItem> records )
    {
        Title = title;
        Classes.Add( StudioClasses.PresentationDialog );
        var rows = records.Select( record => new ViewChoice<BibliographicItem>( record, CitationRecordText.Describe( record ) ) ).ToArray();
        var filter = Forms.TextField( "CitationLinkFilter", "", ReferenceUiText.CitationLinkFilter );
        var list = Forms.Register( "CitationLinkRecords", new ListBox
        {
            SelectionMode = SelectionMode.Multiple,
            ItemsSource = rows,
            MaxHeight = StudioLayout.Number( "TypographyDialog.RulesHeight" )
        }, ReferenceUiText.CitationLinkRecords );
        var ( locatorType, locatorValue ) = LocatorFields( "CitationLink" );
        var link = Forms.Register( "CitationLinkApply", Forms.PrimaryButton( ReferenceUiText.LinkCitation, Result ) );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( ReferenceUiText.Format( ReferenceUiText.CitationLinkSelectedText, target.Text, target.Path ) ) ],
            link,
            FormFields( filter, list, locatorType, locatorValue ) );

        filter.TextChanged += ( _, _ ) =>
        {
            var selected = list.SelectedItems?.OfType<ViewChoice<BibliographicItem>>().ToArray() ?? [];
            var query = filter.Text?.Trim() ?? "";
            list.ItemsSource = rows.Where( row => row.Caption.Contains( query, StringComparison.CurrentCultureIgnoreCase ) || selected.Contains( row ) ).ToArray();
            foreach ( var row in selected )
            {
                list.SelectedItems?.Add( row );
            }
        };
        list.SelectionChanged += ( _, _ ) => Update();
        locatorType.SelectionChanged += ( _, _ ) => Update();
        locatorValue.TextChanged += ( _, _ ) => Update();
        Update();
        return;

        string? Locator() => LocatorOf( locatorType );

        void Update() => link.IsEnabled = list.SelectedItems?.Count > 0 && ( Locator() is null || !string.IsNullOrWhiteSpace( locatorValue.Text ) );

        CitationItem[]? Result()
        {
            var type = Locator();
            var value = type is null ? null : locatorValue.Text?.Trim();
            return list.SelectedItems?.OfType<ViewChoice<BibliographicItem>>()
                .Select( row => new CitationItem( row.Value.Key, type, value ) )
                .ToArray();
        }
    }
}
