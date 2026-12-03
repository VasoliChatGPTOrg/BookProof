namespace Vipl.BookProof.App.Dialogs.Pages;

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
        Content = ScrollingForm( [ DialogTitle( Title ), WrappedText( canSet ? UiText.PageMarkerEditingHelp : UiText.ProfileDisallowsPageMarkerHelp ) ],
            apply,
            FormFields( StudioControls.Text( UiText.PrintedPageLabel ), label, StudioControls.Text( UiText.PageMarkerElementId ), id ) );
    }
}
