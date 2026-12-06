namespace Vipl.BookProof.App.Dialogs.Typography;

internal sealed class RepeatedTextDialog : StudioDialog
{
    internal RepeatedTextDialog( IReadOnlyList<RepeatedTextFinding> findings, string scope )
    {
        Title = UiText.RibbonRepeatedText;
        Classes.Add( "studio-style-usage-dialog" );
        var remaining = findings.ToList();
        var list = new ListBox
        {
            Classes = { "studio-style-usage-uses" }
        };
        StudioControls.Describe( list, UiText.StyleUsageLocations );
        var summary = StudioControls.Text( "" );
        var first = ActionButton( "RepeatedFirst", UiText.RepeatedTextGoToFirst, () => Close( Selected()?.First ) );
        var dismiss = ActionButton( "RepeatedDismiss", UiText.RepeatedTextDismiss, () =>
        {
            if ( Selected() is { } finding )
            {
                remaining.Remove( finding );
                Refresh();
            }
        } );
        var go = PrimaryButton( UiText.RepeatedTextGoToRepeat, () => Selected()?.Repeated );
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( scope ) ],
            go,
            new StackPanel
            {
                Classes = { "studio-dialog-form" },
                Children = { summary, list, StudioControls.Row( first, dismiss ) }
            } );
        list.SelectionChanged += ( _, _ ) => UpdateActions();
        Refresh();
        UpdateActions();
        return;

        RepeatedTextFinding? Selected() => ( list.SelectedItem as ViewChoice<RepeatedTextFinding> )?.Value;

        void UpdateActions() => first.IsEnabled = dismiss.IsEnabled = go.IsEnabled = Selected() is not null;

        void Refresh()
        {
            list.ItemsSource = remaining.Select( finding => new ViewChoice<RepeatedTextFinding>( finding,
                UiText.Format( UiText.RepeatedTextFinding, finding.Preview, finding.First.Offset, finding.Repeated.Offset ) ) ).ToArray();
            list.SelectedIndex = remaining.Count == 0 ? - 1 : 0;
            summary.Text = remaining.Count == 0 ? UiText.RepeatedTextNone : UiText.Format( UiText.RepeatedTextCount, remaining.Count );
        }
    }
}
