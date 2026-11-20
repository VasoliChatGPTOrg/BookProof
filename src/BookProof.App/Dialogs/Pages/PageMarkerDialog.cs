namespace BookProof.App.Dialogs.Pages;

internal sealed class PageMarkerDialog : StudioDialog
{
    internal PageMarkerDialog( SourcePageMarkerTarget target, bool canSet )
    {
        Classes.Add( "studio-page-marker-dialog" );
        Title = UiText.InsertOrEditPageMarker;
        SizeToContent = SizeToContent.Height;
        var label = TextField( "PageMarkerLabel", target.Label, UiText.PrintedPageLabel );
        var id = TextField( "PageMarkerId", target.Id, UiText.PageMarkerElementId );
        var apply = new Button
        {
            Content = UiText.ApplyPageMarker,
            Classes = { "studio-primary" },
            IsDefault = true,
            IsEnabled = canSet
        };
        apply.Click += ( _, _ ) => Close( new PageMarkerEdit( label.Text ?? "", id.Text ?? "" ) );
        Content = new StackPanel
        {
            Classes = { "studio-dialog-panel", "studio-dialog-panel-loose" },
            Children =
            {
                DialogTitle( UiText.InsertOrEditPageMarker ),
                WrappedText( canSet ? UiText.PageMarkerEditingHelp : UiText.ProfileDisallowsPageMarkerHelp ),
                new TextBlock
                {
                    Text = UiText.PrintedPageLabel
                },
                label,
                new TextBlock
                {
                    Text = UiText.PageMarkerElementId
                },
                id,
                StudioControls.Row( CancelButton(), apply )
            }
        };
    }
}
