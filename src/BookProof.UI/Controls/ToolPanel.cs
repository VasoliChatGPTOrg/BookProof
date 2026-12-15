namespace Vipl.BookProof.UI.Controls;

public abstract class ToolPanel( NameScope names ) : Grid
{
    protected T Named<T>( string name, T control ) where T : Control
    {
        control.Name = name;
        names.Register( name, control );
        return control;
    }
}
