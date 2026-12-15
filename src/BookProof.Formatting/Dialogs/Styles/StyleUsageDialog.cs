namespace Vipl.BookProof.Formatting;

/// <summary>Lists each style with its use count and the uses of the chosen style; Go to closes with the chosen use.</summary>
public sealed class StyleUsageDialog : DialogView
{
    public StyleUsageDialog( string title, IReadOnlyList<StyleUsageEntry> usage, string? selectedStyleId )
    {
        Title = title;
        Classes.Add( StudioClasses.StyleUsageDialog );
        var styles = Forms.Register( "StyleUsageStyles",
            new ListBox
            {
                ItemsSource = usage.Select( entry => new DialogOption<StyleUsageEntry>( entry, FormattingText.Format( FormattingText.StyleUsageRow, BookStyles.DisplayName( entry.Style ), entry.Uses.Length ) ) ).ToArray()
            },
            FormattingText.Styles );
        var uses = Forms.Register( "StyleUsageUses", new ListBox(), ControlsText.StyleUsageLocations );
        var empty = Text( FormattingText.StyleUsageNone, StudioClasses.Muted );
        var go = Forms.PrimaryButton( ControlsText.StyleUsageGoTo, () => ( uses.SelectedItem as DialogOption<StyleUse> )?.Value );
        Forms.Register( "StyleUsageGoTo", go );
        styles.SelectionChanged += ( _, _ ) =>
        {
            var entry = ( styles.SelectedItem as DialogOption<StyleUsageEntry> )?.Value;
            uses.ItemsSource = entry?.Uses.Select( use => new DialogOption<StyleUse>( use, FormattingText.Format( FormattingText.StyleUseRow, use.Path, use.BlockIndex + 1, use.Tag, use.Excerpt ) ) ).ToArray() ?? [];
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
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( FormattingText.StyleUsageHelp ) ], go,
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children = { styles, empty, uses }
            } );
    }
}
