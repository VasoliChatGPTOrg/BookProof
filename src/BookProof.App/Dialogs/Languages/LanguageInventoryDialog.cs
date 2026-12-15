namespace Vipl.BookProof.App.Dialogs.Languages;

internal sealed class LanguageInventoryDialog : StudioDialog
{
    internal LanguageInventoryDialog( IReadOnlyList<ContentLanguageUse> uses, IReadOnlyList<string> metadata, int excluded )
    {
        Title = UiText.RibbonBookLanguages;
        Classes.Add( StudioClasses.StyleUsageDialog );
        var languages = uses
            .GroupBy( use => string.IsNullOrWhiteSpace( use.Language ) ? ControlsText.NotSpecified : use.Language!, StringComparer.OrdinalIgnoreCase )
            .OrderBy( group => group.Key, StringComparer.CurrentCultureIgnoreCase )
            .Select( group => new ViewChoice<ContentLanguageUse[]>( [ .. group ], UiText.Format( UiText.LanguageInventoryCount, group.Key, group.Count() ) ) )
            .ToArray();
        var choose = new ComboBox
        {
            ItemsSource = languages
        };
        Describe( choose, ControlsText.Language );
        var locations = new ListBox();
        Describe( locations, ControlsText.StyleUsageLocations );
        var go = PrimaryButton( ControlsText.StyleUsageGoTo, () => ( locations.SelectedItem as ViewChoice<ContentLanguageUse> )?.Value );
        var meta = UiText.Format( UiText.LanguageInventoryPackage, metadata.Count == 0 ? ControlsText.NotSpecified : string.Join( ", ", metadata ) );
        var summary = uses.Select( use => use.Language ).Where( language => !string.IsNullOrWhiteSpace( language ) ).Distinct( StringComparer.OrdinalIgnoreCase ).Count() > 1
            ? UiText.LanguageInventoryMixed : UiText.LanguageInventoryContent;
        var fields = new StackPanel
        {
            Classes = { StudioClasses.DialogForm },
            Children = { WrappedText( meta ), WrappedText( summary ) }
        };
        if ( excluded > 0 )
        {
            fields.Children.Add( WrappedText( UiText.Format( UiText.LanguageInventoryExcluded, excluded ) ) );
        }
        fields.Children.Add( choose );
        fields.Children.Add( locations );

        choose.SelectionChanged += ( _, _ ) =>
        {
            var rows = ( choose.SelectedItem as ViewChoice<ContentLanguageUse[]> )?.Value ?? [];
            locations.ItemsSource = rows.Select( row => new ViewChoice<ContentLanguageUse>( row,
                UiText.Format( UiText.LanguageInventoryRange, row.Path, row.Offset, row.Length,
                    row.DeclaredOnElement ? UiText.LanguageInventoryDeclared : ControlsText.Inherited ) ) ).ToArray();
            locations.SelectedIndex = rows.Length == 0 ? - 1 : 0;
        };
        locations.SelectionChanged += ( _, _ ) => go.IsEnabled = locations.SelectedIndex >= 0;
        choose.SelectedIndex = 0;
        go.IsEnabled = locations.SelectedIndex >= 0;
        Content = ScrollingForm( [ DialogTitle( Title ) ], go, fields );
    }
}
