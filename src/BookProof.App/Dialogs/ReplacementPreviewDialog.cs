using Avalonia.Automation;
using Avalonia.Layout;

namespace Vipl.BookProof.App.Dialogs;

/// <summary>Shows each document's draft before and after a planned replacement; closing with true applies the plan.</summary>
internal sealed class ReplacementPreviewDialog : Window
{
    internal ReplacementPreviewDialog( DraftReplacementPlan plan )
    {
        Name = "StudioReplacementPreview";
        Title = UiText.PreviewReplacement;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Classes.AddRange( [ "studio", "studio-replace-preview-dialog" ] );
        var names = new NameScope();
        NameScope.SetNameScope( this, names );
        var pages = new TabControl();
        foreach ( var edit in plan.Edits )
        {
            pages.Items.Add( new TabItem
            {
                Header = edit.Path + $" · {edit.Matches}",
                Content = EditPage( edit )
            } );
        }
        var apply = Choice( names, "StudioConfirmReplacement", UiText.ApplyToDrafts, true );
        apply.IsDefault = true;
        var cancel = Choice( names, "StudioCancelReplacement", UiText.Cancel, false );
        cancel.IsCancel = true;
        var layout = new Grid
        {
            RowDefinitions = new( "Auto,*,Auto" ),
            Classes = { "studio-replace-preview-layout" }
        };
        layout.Children.Add( new TextBlock
        {
            Text = UiText.Format( UiText.MatchesFilesBeforeAfterLiteralReplacementTextNoRegex, plan.Matches, plan.Edits.Count ),
            TextWrapping = TextWrapping.Wrap,
            Classes = { "studio-replace-preview-summary" }
        } );
        Place( layout, pages, 1 );
        Place( layout, new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Classes = { "studio-replace-preview-buttons" },
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { cancel, apply }
        }, 2 );
        Content = layout;
    }

    private Button Choice( NameScope names, string name, string caption, bool result )
    {
        var button = new Button
        {
            Name = name,
            Content = caption
        };
        names.Register( name, button );
        button.Click += ( _, _ ) => Close( result );
        return button;
    }

    /// <summary>Read-only before and after drafts with both carets at the first difference.</summary>
    private static Grid EditPage( DraftReplacementEdit edit )
    {
        var first = 0;
        while ( first < edit.Before.Length && first < edit.After.Length && edit.Before[ first ] == edit.After[ first ] )
        {
            first ++;
        }

        var grid = new Grid
        {
            ColumnDefinitions = new( "*,*" ),
            Classes = { "studio-replace-preview-page" }
        };
        Place( grid, Draft( edit.Before, UiText.Before, UiText.Format( UiText.Before2, edit.Path ), "studio-replace-preview-before", first ), 0 );
        Place( grid, Draft( edit.After, UiText.After, UiText.Format( UiText.After2, edit.Path ), "studio-replace-preview-after", first ), 0, 1 );
        return grid;
    }

    private static TextBox Draft( string text, string placeholder, string name, string style, int caret )
    {
        var box = new TextBox
        {
            Text = text,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            PlaceholderText = placeholder,
            Classes = { style }
        };
        AutomationProperties.SetName( box, name );
        box.CaretIndex = Math.Min( caret, text.Length );
        return box;
    }
}
