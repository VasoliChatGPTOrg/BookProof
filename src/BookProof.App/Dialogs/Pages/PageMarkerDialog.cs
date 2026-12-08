namespace Vipl.BookProof.App.Dialogs.Pages;

internal sealed class PageMarkerDialog : StudioDialog
{
    internal PageMarkerDialog( SourcePageMarkerTarget target, bool canSet )
    {
        Classes.Add( StudioClasses.PageMarkerDialog );
        Title = UiText.InsertOrEditPageMarker;
        SizeToContent = SizeToContent.Height;
        var label = TextField( "PageMarkerLabel", target.Label, UiText.PrintedPageLabel );
        var id = TextField( "PageMarkerId", target.Id, UiText.PageMarkerElementId );
        var apply = new Button
        {
            Content = UiText.ApplyPageMarker,
            Classes = { StudioClasses.Primary },
            IsDefault = true,
            IsEnabled = canSet
        };
        apply.Click += ( _, _ ) => Close( new PageMarkerEdit( label.Text ?? "", id.Text ?? "" ) );
        Content = ScrollingForm( [ DialogTitle( Title ), WrappedText( canSet ? UiText.PageMarkerEditingHelp : UiText.ProfileDisallowsPageMarkerHelp ) ],
            apply,
            FormFields( Text( UiText.PrintedPageLabel ), label, Text( UiText.PageMarkerElementId ), id ) );
    }
}
