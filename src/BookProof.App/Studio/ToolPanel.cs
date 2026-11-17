using Avalonia.Controls;

namespace BookProof.App;

internal abstract class ToolPanel( NameScope names ):Grid
{
    protected T Named<T>( string name, T control ) where T:Control
    {
        control.Name = name;
        names.Register( name, control );
        return control;
    }
}
