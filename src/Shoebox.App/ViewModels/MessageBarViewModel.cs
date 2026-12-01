using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Shoebox.App.ViewModels;

public sealed partial class MessageBarViewModel : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVisible))]
    private string? _text;

    [ObservableProperty]
    private bool _isError;

    public bool IsVisible => !string.IsNullOrEmpty(Text);

    public void Info(string text)
    {
        IsError = false;
        Text = text;
    }

    public void Error(string text)
    {
        IsError = true;
        Text = text;
    }

    [RelayCommand]
    public void Clear() => Text = null;
}
