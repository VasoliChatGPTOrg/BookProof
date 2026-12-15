namespace Vipl.BookProof.RichContent;

public sealed class PageMarkerDialog : DialogView
{
    public PageMarkerDialog( SourcePageMarkerTarget target, bool canSet )
    {
        Classes.Add( StudioClasses.PageMarkerDialog );
        Title = RichContentText.InsertOrEditPageMarker;
        SizeToContent = SizeToContent.Height;
        var label = Forms.TextField( "PageMarkerLabel", target.Label, RichContentText.PrintedPageLabel );
        var id = Forms.TextField( "PageMarkerId", target.Id, RichContentText.PageMarkerElementId );
        var apply = new Button
        {
            Content = RichContentText.ApplyPageMarker,
            Classes = { StudioClasses.Primary },
            IsDefault = true,
            IsEnabled = canSet
        };
        apply.Click += ( _, _ ) => Close( new PageMarkerEdit( label.Text ?? "", id.Text ?? "" ) );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( canSet ? RichContentText.PageMarkerEditingHelp : RichContentText.ProfileDisallowsPageMarkerHelp ) ],
            apply,
            FormFields( Text( RichContentText.PrintedPageLabel ), label, Text( RichContentText.PageMarkerElementId ), id ) );
    }
}
