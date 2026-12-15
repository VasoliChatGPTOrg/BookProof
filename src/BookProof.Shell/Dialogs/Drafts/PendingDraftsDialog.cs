using Vipl.BookProof.Core;

namespace Vipl.BookProof.Shell.Dialogs;

public enum PendingDraftAction
{
    Open, ApplyAll, ApplySelected
}

public sealed record PendingDraftChoice( PendingDraftAction Action, string? Path = null, IReadOnlySet<string>? SelectedPaths = null );

public sealed class PendingDraftsDialog : DialogView
{
    private sealed record DraftRow( SourceEditState State )
    {
        public override string ToString() => ControlsText.Format( ShellText.PendingDraftRow, State.Path,
            State.SyntaxValid ? ShellText.DraftWithoutSyntaxErrors : ShellText.DraftWithSyntaxErrors, State.Line, State.Column );
    }

    public PendingDraftsDialog( PendingChanges changes, string? activePath, bool selectSubset = false )
    {
        CanResize = true;
        Classes.Add( StudioClasses.PendingDraftsDialog );
        Title = selectSubset ? ShellText.RibbonApplySelectedDrafts : ShellText.PendingDrafts;
        var rows = changes.Drafts
            .OrderBy( draft => draft.SyntaxValid )
            .ThenBy( draft => draft.Path, StringComparer.Ordinal )
            .Select( draft => new DraftRow( draft ) ).ToArray();
        var drafts = Forms.Register( "PendingDrafts",
            new ListBox
            {
                ItemsSource = rows,
                SelectionMode = selectSubset ? SelectionMode.Multiple | SelectionMode.Toggle : SelectionMode.Single,
                SelectedItem = rows.FirstOrDefault( row => row.State.Path == activePath ) ?? ( selectSubset ? null : rows.FirstOrDefault() ),
                Classes = { StudioClasses.PendingDrafts }
            },
            ShellText.PendingDrafts );
        var detail = Forms.Register( "PendingDraftDetail", new TextBlock
        {
            TextWrapping = TextWrapping.Wrap
        } );
        var open = Forms.Register( "PendingDraftOpen", new Button
        {
            Content = ShellText.OpenSelectedDraft,
            IsDefault = !selectSubset,
            IsVisible = !selectSubset
        } );
        var apply = Forms.Register( "PendingDraftApply", new Button
        {
            Content = selectSubset ? ShellText.RibbonApplySelectedDrafts : ShellText.ApplyAllSourceDrafts,
            IsDefault = selectSubset,
            Classes = { StudioClasses.Primary }
        } );
        open.Click += ( _, _ ) => Close( new PendingDraftChoice( PendingDraftAction.Open, ( drafts.SelectedItem as DraftRow )?.State.Path ) );
        apply.Click += ( _, _ ) => Close( selectSubset
            ? new PendingDraftChoice( PendingDraftAction.ApplySelected, SelectedPaths: Selected().Select( row => row.State.Path ).ToHashSet( StringComparer.Ordinal ) )
            : new PendingDraftChoice( PendingDraftAction.ApplyAll ) );
        drafts.SelectionChanged += ( _, _ ) => ShowSelection();
        ShowSelection();
        Content = ChoiceForm(
            [
                DialogTitle( Title ),
                WrappedText( selectSubset ? ShellText.SelectDraftsToApply : ShellText.DraftAndProjectStateHelp ),
                WrappedText( ControlsText.Format( ShellText.PendingDraftSummary, rows.Length, changes.InvalidDrafts ) ),
                WrappedText( changes.RequiresSave ? ShellText.ProjectUnsavedHelp : ShellText.ProjectSaved )
            ],
            new DockPanel
            {
                Classes = { StudioClasses.DialogDetailList },
                Children = { Docked( detail, Dock.Bottom ), drafts }
            },
            Forms.CancelButton(),
            open,
            apply );
        SizeToContent = SizeToContent.Height;
        return;

        IEnumerable<DraftRow> Selected() => drafts.SelectedItems!.OfType<DraftRow>();

        void ShowSelection()
        {
            var selected = drafts.SelectedItem as DraftRow;
            open.IsEnabled = selected is not null;
            apply.IsEnabled = selectSubset ? Selected().Any() && Selected().All( row => row.State.SyntaxValid ) : rows.Length > 0 && changes.InvalidDrafts == 0;
            detail.Text = selected is null ? ShellText.NoPendingDrafts : selected.State.Error ?? ShellText.NoSyntaxErrorsDraftStillRequiresApply;
        }
    }
}
