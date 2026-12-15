using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Dialogs;

/// <summary>Lists each style with its use count and the uses of the chosen style; Go to closes with the chosen use.</summary>
internal sealed class StyleUsageDialog : StudioDialog
{
    internal StyleUsageDialog( string title, IReadOnlyList<StyleUsageEntry> usage, string? selectedStyleId )
    {
        Title = title;
        Classes.Add( StudioClasses.StyleUsageDialog );
        var styles = Register( "StyleUsageStyles",
            new ListBox
            {
                ItemsSource = usage.Select( entry => new DialogOption<StyleUsageEntry>( entry, UiText.Format( FormattingText.StyleUsageRow, BookStyles.DisplayName( entry.Style ), entry.Uses.Length ) ) ).ToArray()
            },
            UiText.Styles );
        var uses = Register( "StyleUsageUses", new ListBox(), UiText.StyleUsageLocations );
        var empty = Text( FormattingText.StyleUsageNone, StudioClasses.Muted );
        var go = PrimaryButton( UiText.StyleUsageGoTo, () => ( uses.SelectedItem as DialogOption<StyleUse> )?.Value );
        Register( "StyleUsageGoTo", go );
        styles.SelectionChanged += ( _, _ ) =>
        {
            var entry = ( styles.SelectedItem as DialogOption<StyleUsageEntry> )?.Value;
            uses.ItemsSource = entry?.Uses.Select( use => new DialogOption<StyleUse>( use, UiText.Format( FormattingText.StyleUseRow, use.Path, use.BlockIndex + 1, use.Tag, use.Excerpt ) ) ).ToArray() ?? [];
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
        Content = ScrollingForm( [ DialogTitle( Title ), WrappedText( FormattingText.StyleUsageHelp ) ], go,
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children = { styles, empty, uses }
            } );
    }
}
