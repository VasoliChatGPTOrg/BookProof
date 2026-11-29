using System.Globalization;

namespace BookProof.App.Dialogs.Tables;

internal sealed class SourceTableDialog : StudioDialog
{
    private readonly ComboBox _operation;
    private readonly TextBox _rows, _columns, _caption;
    private readonly CheckBox _headers = new()
    {
        Content = UiText.TableFirstRowHeaders,
        IsChecked = true
    };
    private readonly TextBlock _status = new()
    {
        TextWrapping = TextWrapping.Wrap
    };

    internal SourceTableDialog( SourceTableTarget target, TableOperation initial )
    {
        Classes.Add( "studio-source-table-dialog" );
        Title = UiText.InsertOrEditTable;
        SizeToContent = SizeToContent.Height;
        var choices = TableEditingCommands.Actions.Where( action => target.Existing ? action.Operation is not ( TableOperation.Insert or TableOperation.MergeCells ) : action.Operation == TableOperation.Insert ).ToArray();
        if ( target.Existing && initial == TableOperation.Insert )
        {
            initial = TableOperation.RowBelow;
        }
        _operation = Register( "TableOperation", new ComboBox
        {
            ItemsSource = choices,
            SelectedItem = choices.Single( choice => choice.Operation == initial )
        }, UiText.TableOperation );
        _rows = TextField( "TableRows", "2", UiText.TableRows );
        _columns = TextField( "TableColumns", "2", UiText.TableColumns );
        _caption = TextField( "TableCaption", target.Caption, UiText.TableCaption );
        var size = Pair( UiText.TableRows, _rows, UiText.TableColumns, _columns );
        var caption = new StackPanel
        {
            Children =
            {
                new TextBlock
        {
            Text = UiText.TableCaption
        }, _caption
            }
        };
        void ShowFields()
        {
            var operation = ( _operation.SelectedItem as TableAction )?.Operation;
            size.IsVisible = _headers.IsVisible = operation == TableOperation.Insert;
            caption.IsVisible = operation is TableOperation.Insert or TableOperation.Caption;
        }
        _operation.SelectionChanged += ( _, _ ) => ShowFields();
        var apply = new Button
        {
            Content = UiText.ApplyToDrafts,
            IsDefault = true,
            Classes = { "studio-primary" }
        };
        apply.Click += ( _, _ ) => Apply();
        Content = new StackPanel
        {
            Classes = { "studio-dialog-panel", "studio-dialog-panel-loose" },
            Children =
            {
                DialogTitle( UiText.InsertOrEditTable ),
                WrappedText( target.Existing ? UiText.Format( UiText.TableSelectionContext, target.Rows, target.Columns, target.Row + 1, target.Column + 1 ) : UiText.TableInsertionHelp ),
                WrappedText( UiText.TableEditingHelp ),
                _operation,
                size,
                _headers,
                caption,
                _status,
                StudioControls.Row( CancelButton(), apply )
            }
        };
        ShowFields();
    }

    private void Apply()
    {
        if ( _operation.SelectedItem is not TableAction action )
            return;
        var rows = 2;
        var columns = 2;
        if ( action.Operation == TableOperation.Insert && ( !int.TryParse( _rows.Text, NumberStyles.None, CultureInfo.InvariantCulture, out rows ) ||
            !int.TryParse( _columns.Text, NumberStyles.None, CultureInfo.InvariantCulture, out columns ) || rows < 1 || columns < 1 ||
            rows > TableGeometry.MaximumRows || columns > TableGeometry.MaximumColumnSpan || ( long ) rows * columns > TableGeometry.MaximumGridSlots ) )
        {
            _status.Text = BookProof.Core.Localization.ErrorText.TableCreationRangeInvalid;
            return;
        }
        Close( new TableEdit( action.Operation, rows, columns, _caption.Text ?? "", _headers.IsChecked == true ) );
    }
}
