namespace Vipl.BookProof.RichContent;

public sealed record LinkDialogRequest( SourceLinkTarget Target, IReadOnlyList<string> Targets, bool CanSet );

public sealed class SourceLinkDialog : DialogView
{
    public SourceLinkDialog( LinkDialogRequest request )
    {
        CanResize = true;
        Classes.Add( StudioClasses.SourceLinkDialog );
        Title = RichContentText.InsertOrEditLink;
        SizeToContent = SizeToContent.Height;
        var href = Forms.Register( "LinkReference", new TextBox
        {
            Text = request.Target.Href,
            PlaceholderText = RichContentText.LinkReferencePlaceholder
        }, RichContentText.LinkReference );
        var targets = Forms.Register( "LinkTargets", new ComboBox
        {
            ItemsSource = request.Targets,
            PlaceholderText = RichContentText.ExistingLinkTargets
        }, RichContentText.ExistingLinkTargets );
        targets.SelectionChanged += ( _, _ ) =>
        {
            if ( targets.SelectedItem is string reference )
            {
                href.Text = reference;
            }
        };
        var apply = new Button
        {
            Content = ControlsText.ApplyToDrafts,
            IsDefault = true,
            Classes = { StudioClasses.Primary },
            IsEnabled = request.CanSet
        };
        var remove = new Button
        {
            Content = RichContentText.RemoveLink,
            IsEnabled = request.Target.Existing
        };
        apply.Click += ( _, _ ) => Close( new LinkEdit( href.Text ?? "" ) );
        remove.Click += ( _, _ ) => Close( new LinkEdit( "", Remove: true ) );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( request.CanSet ? RichContentText.LinkEditingHelp : RichContentText.ProfileDisallowsLinksHelp ) ],
            apply,
            FormFields( Text( RichContentText.LinkReference ), href, targets ),
            remove );
        Opened += ( _, _ ) => href.Focus();
    }
}
