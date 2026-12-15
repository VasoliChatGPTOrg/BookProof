namespace Vipl.BookProof.Proofing;

public enum ProofingIgnoreAction
{
    Reveal, Remove, RemoveAll
}

public sealed record ProofingIgnoreChoice( ProofingIgnoreAction Action, int Index );

public sealed class ProofingIgnoreDialog : DialogView
{
    public ProofingIgnoreDialog( string[] rows )
    {
        Title = ProofingText.RibbonManageIgnoreList;
        Classes.Add( StudioClasses.StyleUsageDialog );
        var list = Forms.Register( "ProofingIgnoreList", new ListBox
        {
            ItemsSource = rows,
            SelectedIndex = rows.Length == 0 ? - 1 : 0
        }, Title );
        var reveal = Forms.PrimaryButton( ControlsText.StyleUsageGoTo, () => Choose( ProofingIgnoreAction.Reveal ) );
        var remove = Forms.ActionButton( "RemoveProofingIgnore", ProofingText.RemoveProofingIgnore, () => Close( Choose( ProofingIgnoreAction.Remove ) ) );
        var all = Forms.ActionButton( "RemoveAllProofingIgnores", ProofingText.RemoveAllProofingIgnores, () => Close( Choose( ProofingIgnoreAction.RemoveAll ) ) );
        all.IsEnabled = rows.Length > 0;
        list.SelectionChanged += ( _, _ ) => UpdateSelection();
        UpdateSelection();
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( rows.Length == 0 ? ProofingText.NoProofingIgnoreRules : ProofingText.ProofingIgnoreListHelp ) ],
            reveal,
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children = { list, Row( remove, all ) }
            } );
        return;

        ProofingIgnoreChoice Choose( ProofingIgnoreAction action ) => new( action, list.SelectedIndex );

        void UpdateSelection() => reveal.IsEnabled = remove.IsEnabled = list.SelectedIndex >= 0;
    }
}
