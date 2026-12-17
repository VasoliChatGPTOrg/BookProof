using System.Globalization;

namespace Vipl.BookProof.RichContent;

public sealed class SourceTableDialog : DialogView
{
    private readonly ComboBox _operation;
    private readonly TextBox _rows, _columns, _caption;
    private readonly CheckBox _headers = new()
    {
        Content = RichContentText.TableFirstRowHeaders,
        IsChecked = true
    };
    private readonly TextBlock _status = new()
    {
        TextWrapping = TextWrapping.Wrap
    };

    public SourceTableDialog( SourceTableTarget target, TableOperation initial )
    {
        Classes.Add( StudioClasses.SourceTableDialog );
        Title = RichContentText.InsertOrEditTable;
        SizeToContent = SizeToContent.Height;
        var choices = TableCommands.Actions
            .Where( command => command.OfferedInDialog( target.Existing ) )
            .Select( command => new DialogOption<TableCommand>( command, command.Title ) )
            .ToArray();
        initial = TableCommands.InitialOperation( target.Existing, initial );
        _operation = Forms.Register( "TableOperation", new ComboBox
        {
            ItemsSource = choices,
            SelectedItem = choices.Single( choice => choice.Value.Operation == initial )
        }, RichContentText.TableOperation );
        _rows = Forms.TextField( "TableRows", "2", RichContentText.TableRows );
        _columns = Forms.TextField( "TableColumns", "2", RichContentText.TableColumns );
        _caption = Forms.TextField( "TableCaption", target.Caption, RichContentText.TableCaption );
        var size = Pair( RichContentText.TableRows, _rows, RichContentText.TableColumns, _columns );
        var caption = new StackPanel
        {
            Children =
            {
                new TextBlock
        {
            Text = RichContentText.TableCaption
        }, _caption
            }
        };
        _operation.SelectionChanged += ( _, _ ) => ShowFields();
        var apply = new Button
        {
            Content = ControlsText.ApplyToDrafts,
            IsDefault = true,
            Classes = { StudioClasses.Primary }
        };
        apply.Click += ( _, _ ) => Apply();
        Content = Forms.ScrollingForm( [
            DialogTitle( Title ),
            WrappedText( target.Existing ? ControlsText.Format( RichContentText.TableSelectionContext, target.Rows, target.Columns, target.Row + 1, target.Column + 1 ) : RichContentText.TableInsertionHelp ),
            WrappedText( RichContentText.TableEditingHelp )
            ],
            apply,
            FormFields( _operation, size, _headers, caption, _status ) );
        ShowFields();
        return;

        void ShowFields()
        {
            var operation = ( _operation.SelectedItem as DialogOption<TableCommand> )?.Value.Operation;
            size.IsVisible = _headers.IsVisible = operation == TableOperation.Insert;
            caption.IsVisible = operation is TableOperation.Insert or TableOperation.Caption;
        }
    }

    private void Apply()
    {
        if ( _operation.SelectedItem is not DialogOption<TableCommand> { Value: var action } )
            return;
        var rows = 2;
        var columns = 2;
        if ( action.Operation == TableOperation.Insert && ( !int.TryParse( _rows.Text, NumberStyles.None, CultureInfo.InvariantCulture, out rows ) ||
            !int.TryParse( _columns.Text, NumberStyles.None, CultureInfo.InvariantCulture, out columns ) || rows < 1 || columns < 1 ||
            rows > TableGeometry.MaximumRows || columns > TableGeometry.MaximumColumnSpan || ( long ) rows * columns > TableGeometry.MaximumGridSlots ) )
        {
            _status.Text = RichContentText.TableCreationRangeInvalid;
            return;
        }
        Close( new TableEdit( action.Operation, rows, columns, _caption.Text ?? "", _headers.IsChecked == true ) );
    }
}
