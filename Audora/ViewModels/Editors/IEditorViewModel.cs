using Avalonia.Controls;

namespace Audora.ViewModels;

public interface IEditorViewModel
{
    Editor EditorType { get; }
    UserControl View { get; }
}