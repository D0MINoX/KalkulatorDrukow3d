using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace KalkulatorDrukow3D.ViewModels;

public sealed class SelectionOption : INotifyPropertyChanged
{
    public string Label { get; init; } = "";
    public decimal Diameter { get; init; }
    private bool isSelected;
    public bool IsSelected
    {
        get => isSelected;
        set
        {
            if (isSelected == value) return;
            isSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class MaterialGroup
{
    public string Title { get; init; } = "";
    public ObservableCollection<SelectionOption> Options { get; init; } = [];
}
