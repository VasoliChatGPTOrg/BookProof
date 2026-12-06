namespace Vipl.BookProof.App.Dialogs.Drafts;

internal enum PendingDraftAction
{
    Open, ApplyAll, ApplySelected
}

internal sealed record PendingDraftChoice( PendingDraftAction Action, string? Path = null, IReadOnlySet<string>? SelectedPaths = null );

internal sealed class PendingDraftsDialog : StudioDialog
{
    private sealed record DraftRow( SourceEditState State )
    {
        public override string ToString() => UiText.Format( UiText.PendingDraftRow, State.Path,
            State.SyntaxValid ? UiText.DraftWithoutSyntaxErrors : UiText.DraftWithSyntaxErrors, State.Line, State.Column );
    }

    internal PendingDraftsDialog( PendingChanges changes, string? activePath, bool selectSubset = false )
    {
        Classes.Add( "studio-pending-drafts-dialog" );
        Title = selectSubset ? UiText.RibbonApplySelectedDrafts : UiText.PendingDrafts;
        var rows = changes.Drafts
            .OrderBy( draft => draft.SyntaxValid )
            .ThenBy( draft => draft.Path, StringComparer.Ordinal )
            .Select( draft => new DraftRow( draft ) ).ToArray();
        var drafts = Register( "PendingDrafts",
            new ListBox
            {
                ItemsSource = rows,
                SelectionMode = selectSubset ? SelectionMode.Multiple | SelectionMode.Toggle : SelectionMode.Single,
                SelectedItem = rows.FirstOrDefault( row => row.State.Path == activePath ) ?? ( selectSubset ? null : rows.FirstOrDefault() ),
                Classes = { "studio-pending-drafts" }
            },
            UiText.PendingDrafts );
        var detail = Register( "PendingDraftDetail", new TextBlock
        {
            TextWrapping = TextWrapping.Wrap
        } );
        var open = Register( "PendingDraftOpen", new Button
        {
            Content = UiText.OpenSelectedDraft,
            IsDefault = !selectSubset,
            IsVisible = !selectSubset
        } );
        var apply = Register( "PendingDraftApply", new Button
        {
            Content = selectSubset ? UiText.RibbonApplySelectedDrafts : UiText.ApplyAllSourceDrafts,
            IsDefault = selectSubset,
            Classes = { "studio-primary" }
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
                WrappedText( selectSubset ? UiText.SelectDraftsToApply : UiText.DraftAndProjectStateHelp ),
                WrappedText( UiText.Format( UiText.PendingDraftSummary, rows.Length, changes.InvalidDrafts ) ),
                WrappedText( changes.RequiresSave ? UiText.ProjectUnsavedHelp : UiText.ProjectSaved )
            ],
            new DockPanel
            {
                Classes = { "studio-dialog-detail-list" },
                Children = { Docked( detail, Avalonia.Controls.Dock.Bottom ), drafts }
            },
            CancelButton(),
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
            detail.Text = selected is null ? UiText.NoPendingDrafts : selected.State.Error ?? UiText.NoSyntaxErrorsDraftStillRequiresApply;
        }
    }
}
