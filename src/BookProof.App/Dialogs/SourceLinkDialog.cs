namespace Vipl.BookProof.App.Dialogs;

internal sealed record LinkDialogRequest( SourceLinkTarget Target, IReadOnlyList<string> Targets, bool CanSet );

internal sealed class SourceLinkDialog : StudioDialog
{
    internal SourceLinkDialog( LinkDialogRequest request )
    {
        Classes.Add( "studio-source-link-dialog" );
        Title = UiText.InsertOrEditLink;
        SizeToContent = SizeToContent.Height;
        var href = Register( "LinkReference", new TextBox
        {
            Text = request.Target.Href,
            PlaceholderText = UiText.LinkReferencePlaceholder
        }, UiText.LinkReference );
        var targets = Register( "LinkTargets", new ComboBox
        {
            ItemsSource = request.Targets,
            PlaceholderText = UiText.ExistingLinkTargets
        }, UiText.ExistingLinkTargets );
        targets.SelectionChanged += ( _, _ ) =>
        {
            if ( targets.SelectedItem is string reference )
            {
                href.Text = reference;
            }
        };
        var apply = new Button
        {
            Content = UiText.ApplyToDrafts,
            IsDefault = true,
            Classes = { "studio-primary" },
            IsEnabled = request.CanSet
        };
        var remove = new Button
        {
            Content = UiText.RemoveLink,
            IsEnabled = request.Target.Existing
        };
        apply.Click += ( _, _ ) => Close( new LinkEdit( href.Text ?? "" ) );
        remove.Click += ( _, _ ) => Close( new LinkEdit( "", Remove: true ) );
        Content = ScrollingForm( [ DialogTitle( Title ), WrappedText( request.CanSet ? UiText.LinkEditingHelp : UiText.ProfileDisallowsLinksHelp ) ],
            apply,
            FormFields( StudioControls.Text( UiText.LinkReference ), href, targets ),
            remove );
        Opened += ( _, _ ) => href.Focus();
    }
}
