namespace Vipl.BookProof.Proofing;

public sealed class RepeatedTextDialog : DialogView
{
    public RepeatedTextDialog( IReadOnlyList<RepeatedTextFinding> findings, string scope )
    {
        Title = ProofingText.RibbonRepeatedText;
        Classes.Add( StudioClasses.StyleUsageDialog );
        var remaining = findings.ToList();
        var list = new ListBox();
        Describe( list, ControlsText.StyleUsageLocations );
        var summary = Announced( Text( "" ) );
        var first = Forms.ActionButton( "RepeatedFirst", ProofingText.RepeatedTextGoToFirst, () => Close( Selected()?.First ) );
        var dismiss = Forms.ActionButton( "RepeatedDismiss", ProofingText.RepeatedTextDismiss, () =>
        {
            if ( Selected() is not { } finding )
                return;
            remaining.Remove( finding );
            Refresh();
        } );
        var go = Forms.PrimaryButton( ProofingText.RepeatedTextGoToRepeat, () => Selected()?.Repeated );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( scope ) ],
            go,
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children = { summary, list, Row( first, dismiss ) }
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
                ControlsText.Format( ProofingText.RepeatedTextFinding, finding.Preview, finding.First.Offset, finding.Repeated.Offset ) ) ).ToArray();
            list.SelectedIndex = remaining.Count == 0 ? - 1 : 0;
            summary.Text = remaining.Count == 0 ? ProofingText.RepeatedTextNone : ControlsText.Format( ProofingText.RepeatedTextCount, remaining.Count );
        }
    }
}
