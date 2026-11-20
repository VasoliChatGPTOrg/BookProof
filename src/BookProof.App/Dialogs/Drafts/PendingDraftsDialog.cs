namespace BookProof.App.Dialogs.Drafts;

internal enum PendingDraftAction
{
    Open, ApplyAll
}

internal sealed record PendingDraftChoice( PendingDraftAction Action, string? Path = null );

internal sealed class PendingDraftsDialog : StudioDialog
{
    private sealed record DraftRow( SourceEditState State )
    {
        public override string ToString() => UiText.Format( UiText.PendingDraftRow, State.Path,
            State.SyntaxValid ? UiText.DraftWithoutSyntaxErrors : UiText.DraftWithSyntaxErrors, State.Line, State.Column );
    }

    internal PendingDraftsDialog( PendingChanges changes, string? activePath )
    {
        Classes.Add( "studio-pending-drafts-dialog" );
        Title = UiText.PendingDrafts;
        var rows = changes.Drafts
            .OrderBy( draft => draft.SyntaxValid )
            .ThenBy( draft => draft.Path, StringComparer.Ordinal )
            .Select( draft => new DraftRow( draft ) ).ToArray();
        var drafts = Register( "PendingDrafts",
            new ListBox
            {
                ItemsSource = rows,
                SelectedItem = rows.FirstOrDefault( row => row.State.Path == activePath ) ?? rows.FirstOrDefault(),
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
            IsDefault = true
        } );
        var apply = Register( "PendingDraftApply", new Button
        {
            Content = UiText.ApplyAllSourceDrafts,
            IsEnabled = rows.Length > 0 && changes.InvalidDrafts == 0,
            Classes = { "studio-primary" }
        } );
        open.Click += ( _, _ ) => Close( new PendingDraftChoice( PendingDraftAction.Open, ( drafts.SelectedItem as DraftRow )?.State.Path ) );
        apply.Click += ( _, _ ) => Close( new PendingDraftChoice( PendingDraftAction.ApplyAll ) );
        drafts.SelectionChanged += ( _, _ ) => ShowSelection();
        ShowSelection();
        Content = new StackPanel
        {
            Classes = { "studio-dialog-panel", "studio-dialog-panel-loose" },
            Children =
            {
                DialogTitle( UiText.PendingDrafts ),
                WrappedText( UiText.DraftAndProjectStateHelp ),
                WrappedText( UiText.Format( UiText.PendingDraftSummary, rows.Length, changes.InvalidDrafts ) ),
                WrappedText( changes.RequiresSave ? UiText.ProjectUnsavedHelp : UiText.ProjectSaved ),
                drafts,
                detail,
                StudioControls.Row( CancelButton(), open, apply )
            }
        };
        SizeToContent = SizeToContent.Height;

        void ShowSelection()
        {
            var selected = drafts.SelectedItem as DraftRow;
            open.IsEnabled = selected is not null;
            detail.Text = selected is null ? UiText.NoPendingDrafts : selected.State.Error ?? UiText.NoSyntaxErrorsDraftStillRequiresApply;
        }
    }
}
