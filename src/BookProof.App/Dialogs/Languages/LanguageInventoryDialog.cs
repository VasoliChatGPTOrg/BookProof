namespace Vipl.BookProof.App.Dialogs.Languages;

internal sealed class LanguageInventoryDialog : StudioDialog
{
    internal LanguageInventoryDialog( IReadOnlyList<ContentLanguageUse> uses, IReadOnlyList<string> metadata, int excluded )
    {
        Title = UiText.RibbonBookLanguages;
        Classes.Add( "studio-style-usage-dialog" );
        var languages = uses
            .GroupBy( use => string.IsNullOrWhiteSpace( use.Language ) ? UiText.NotSpecified : use.Language!, StringComparer.OrdinalIgnoreCase )
            .OrderBy( group => group.Key, StringComparer.CurrentCultureIgnoreCase )
            .Select( group => new ViewChoice<ContentLanguageUse[]>( group.ToArray(), UiText.Format( UiText.LanguageInventoryCount, group.Key, group.Count() ) ) )
            .ToArray();
        var choose = new ComboBox
        {
            ItemsSource = languages
        };
        StudioControls.Describe( choose, UiText.Language );
        var locations = new ListBox
        {
            Classes = { "studio-style-usage-uses" }
        };
        StudioControls.Describe( locations, UiText.StyleUsageLocations );
        var go = PrimaryButton( UiText.StyleUsageGoTo, () => ( locations.SelectedItem as ViewChoice<ContentLanguageUse> )?.Value );
        var meta = UiText.Format( UiText.LanguageInventoryPackage, metadata.Count == 0 ? UiText.NotSpecified : string.Join( ", ", metadata ) );
        var summary = uses.Select( use => use.Language ).Where( language => !string.IsNullOrWhiteSpace( language ) ).Distinct( StringComparer.OrdinalIgnoreCase ).Count() > 1
            ? UiText.LanguageInventoryMixed : UiText.LanguageInventoryContent;
        var fields = new StackPanel
        {
            Classes = { "studio-dialog-form" },
            Children = { StudioControls.WrappedText( meta ), StudioControls.WrappedText( summary ) }
        };
        if ( excluded > 0 )
        {
            fields.Children.Add( StudioControls.WrappedText( UiText.Format( UiText.LanguageInventoryExcluded, excluded ) ) );
        }
        fields.Children.Add( choose );
        fields.Children.Add( locations );

        choose.SelectionChanged += ( _, _ ) =>
        {
            var rows = ( choose.SelectedItem as ViewChoice<ContentLanguageUse[]> )?.Value ?? [];
            locations.ItemsSource = rows.Select( row => new ViewChoice<ContentLanguageUse>( row,
                UiText.Format( UiText.LanguageInventoryRange, row.Path, row.Offset, row.Length,
                    row.DeclaredOnElement ? UiText.LanguageInventoryDeclared : UiText.Inherited ) ) ).ToArray();
            locations.SelectedIndex = rows.Length == 0 ? - 1 : 0;
        };
        locations.SelectionChanged += ( _, _ ) => go.IsEnabled = locations.SelectedIndex >= 0;
        choose.SelectedIndex = 0;
        go.IsEnabled = locations.SelectedIndex >= 0;
        Content = ScrollingForm( [ DialogTitle( Title ) ], go, fields );
    }
}
