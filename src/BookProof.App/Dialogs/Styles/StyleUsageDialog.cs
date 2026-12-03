namespace Vipl.BookProof.App.Dialogs;

/// <summary>Lists each style with its use count and the uses of the chosen style; Go to closes with the chosen use.</summary>
internal sealed class StyleUsageDialog : StudioDialog
{
    internal StyleUsageDialog( string title, IReadOnlyList<StyleUsageEntry> usage, string? selectedStyleId )
    {
        Title = title;
        Classes.Add( "studio-style-usage-dialog" );
        var styles = Register( "StyleUsageStyles",
            new ListBox
            {
                ItemsSource = usage.Select( entry => new DialogOption<StyleUsageEntry>( entry, UiText.Format( UiText.StyleUsageRow, BookStyles.DisplayName( entry.Style ), entry.Uses.Length ) ) ).ToArray(),
                Classes = { "studio-style-usage-styles" }
            },
            UiText.Styles );
        var uses = Register( "StyleUsageUses", new ListBox
        {
            Classes = { "studio-style-usage-uses" }
        }, UiText.StyleUsageLocations );
        var empty = StudioControls.Text( UiText.StyleUsageNone, "muted" );
        var go = PrimaryButton( UiText.StyleUsageGoTo, () => ( uses.SelectedItem as DialogOption<StyleUse> )?.Value );
        Register( "StyleUsageGoTo", go );
        styles.SelectionChanged += ( _, _ ) =>
        {
            var entry = ( styles.SelectedItem as DialogOption<StyleUsageEntry> )?.Value;
            uses.ItemsSource = entry?.Uses.Select( use => new DialogOption<StyleUse>( use, UiText.Format( UiText.StyleUseRow, use.Path, use.BlockIndex + 1, use.Tag, use.Excerpt ) ) ).ToArray() ?? [];
            uses.SelectedIndex = entry is { Uses.Length: > 0 } ? 0 : - 1;
            empty.IsVisible = entry is { Uses.Length: 0 };
        };
        uses.SelectionChanged += ( _, _ ) => go.IsEnabled = uses.SelectedItem is not null;
        uses.DoubleTapped += ( _, _ ) =>
        {
            if ( uses.SelectedItem is DialogOption<StyleUse> use )
            {
                Close( use.Value );
            }
        };
        styles.SelectedIndex = Math.Max( 0, usage.ToList().FindIndex( entry => entry.Style.Id == selectedStyleId ) );
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( UiText.StyleUsageHelp ) ], go,
            new StackPanel
            {
                Classes = { "studio-dialog-form" },
                Children = { styles, empty, uses }
            } );
    }
}
