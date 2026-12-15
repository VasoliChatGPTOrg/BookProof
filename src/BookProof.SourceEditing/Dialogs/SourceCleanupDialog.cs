using Avalonia.Automation;
using Avalonia.Controls.Primitives;

namespace Vipl.BookProof.SourceEditing;

public sealed class SourceCleanupDialog : DialogView
{
    public SourceCleanupDialog( string source )
    {
        Classes.Add( StudioClasses.SourceCleanupDialog );
        Title = SourceEditingText.PreviewCleanHTML;
        var options = new SourceCleanupOptionsFields();
        var summary = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap
        };
        var changes = new ListBox
        {
            Classes = { StudioClasses.SourceCleanupEditList }
        };
        var before = Source( SourceEditingText.CurrentXhtmlSource, source );
        var after = Source( SourceEditingText.ProposedXhtmlSource, source );
        var columns = new Grid
        {
            ColumnDefinitions = new( "*,*" ),
            Classes = { StudioClasses.SourceCleanupColumns }
        };
        columns.Children.Add( before );
        Grid.SetColumn( after, 1 );
        columns.Children.Add( after );
        var apply = new Button
        {
            Content = SourceEditingText.UsePreviewAsDraft,
            IsDefault = true,
            Classes = { StudioClasses.Primary }
        };
        SourceCleanupPreview? proposed = null;
        options.Changed += ( _, _ ) => Refresh();
        apply.Click += ( _, _ ) => Close( proposed );
        // The proposed edits keep their own height; the two sources share what a resized dialog leaves.
        var preview = new Grid
        {
            RowDefinitions = new( "Auto,*" ),
            Classes = { StudioClasses.SourceCleanupPreview },
            Children = { changes }
        };
        Place( preview, columns, 1 );
        Content = Forms.PreviewForm( [ DialogTitle( SourceEditingText.CleanHTMLReviewBeforeChangingTheDraft ), options, summary ], apply, preview );
        Refresh();
        return;

        TextBox Source( string name, string value )
        {
            var box = new TextBox
            {
                Text = value,
                IsReadOnly = true,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.NoWrap,
                FontFamily = new FontFamily( "monospace" )
            };
            AutomationProperties.SetName( box, name );
            ScrollViewer.SetHorizontalScrollBarVisibility( box, ScrollBarVisibility.Auto );
            return box;
        }

        void Refresh()
        {
            proposed = SourceCleanup.Preview( source, options.Options );
            after.Text = proposed.After;
            changes.ItemsSource = proposed.Changes.Select( c => ControlsText.Format( ControlsText.CleanupChangeRow, c.Start, c.Description, c.Before, c.After ) ).ToArray();
            summary.Text = ControlsText.Format( SourceEditingText.ProposedEditsTextNodesUnchangedNoElementsRemovedOr, proposed.Changes.Count );
            apply.IsEnabled = proposed.Changes.Count > 0;
        }
    }
}
