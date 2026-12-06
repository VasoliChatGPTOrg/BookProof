namespace Vipl.BookProof.App.Dialogs.Proofing;

internal enum ProofingIgnoreAction
{
    Reveal, Remove, RemoveAll
}

internal sealed record ProofingIgnoreChoice( ProofingIgnoreAction Action, int Index );

internal sealed class ProofingIgnoreDialog : StudioDialog
{
    internal ProofingIgnoreDialog( string[] rows )
    {
        Title = UiText.RibbonManageIgnoreList;
        Classes.Add( "studio-style-usage-dialog" );
        var list = Register( "ProofingIgnoreList", new ListBox
        {
            Classes = { "studio-style-usage-uses" },
            ItemsSource = rows,
            SelectedIndex = rows.Length == 0 ? - 1 : 0
        }, Title );
        var reveal = PrimaryButton( UiText.StyleUsageGoTo, () => Choose( ProofingIgnoreAction.Reveal ) );
        var remove = ActionButton( "RemoveProofingIgnore", UiText.RemoveProofingIgnore, () => Close( Choose( ProofingIgnoreAction.Remove ) ) );
        var all = ActionButton( "RemoveAllProofingIgnores", UiText.RemoveAllProofingIgnores, () => Close( Choose( ProofingIgnoreAction.RemoveAll ) ) );
        all.IsEnabled = rows.Length > 0;
        list.SelectionChanged += ( _, _ ) => UpdateSelection();
        UpdateSelection();
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( rows.Length == 0 ? UiText.NoProofingIgnoreRules : UiText.ProofingIgnoreListHelp ) ],
            reveal,
            new StackPanel
            {
                Classes = { "studio-dialog-form" },
                Children = { list, StudioControls.Row( remove, all ) }
            } );
        return;

        ProofingIgnoreChoice Choose( ProofingIgnoreAction action ) => new( action, list.SelectedIndex );

        void UpdateSelection() => reveal.IsEnabled = remove.IsEnabled = list.SelectedIndex >= 0;
    }
}
