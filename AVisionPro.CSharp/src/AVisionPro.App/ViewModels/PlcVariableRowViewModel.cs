using CommunityToolkit.Mvvm.ComponentModel;
using AVisionPro.Core.Models;

namespace AVisionPro.App.ViewModels;

public partial class PlcVariableRowViewModel : ViewModelBase
{
    public PlcVariableRowViewModel(PlcVariableEntry entry, string currentValue = "")
    {
        Entry = entry;
        CurrentValue = currentValue;
    }

    public PlcVariableEntry Entry { get; private set; }

    public string Name => Entry.Name;
    public int DbNumber => Entry.DbNumber;
    public int Offset => Entry.Offset;
    public int ByteSize => Entry.ByteSize;
    public string TypeDisplay => PlcVariableEntry.DataTypeDisplayName(Entry.DataType);
    public string AddressText => Entry.AddressText;

    [ObservableProperty] private string _currentValue;

    public void UpdateEntry(PlcVariableEntry entry)
    {
        Entry = entry;
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(DbNumber));
        OnPropertyChanged(nameof(Offset));
        OnPropertyChanged(nameof(ByteSize));
        OnPropertyChanged(nameof(TypeDisplay));
        OnPropertyChanged(nameof(AddressText));
    }
}
