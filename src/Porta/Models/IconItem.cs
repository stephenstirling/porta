using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace Porta.Models;

/// <summary>Anything shown with an icon that loads in the background.</summary>
public abstract class IconItem : INotifyPropertyChanged
{
    private ImageSource? _icon, _smallIcon;

    public ImageSource? Icon
    {
        get => _icon;
        set
        {
            _icon = value;
            OnChanged(nameof(Icon));
            OnChanged(nameof(SmallIcon));
            OnChanged(nameof(InitialVisibility));
            OnChanged(nameof(IconVisibility));
        }
    }

    /// <summary>The same icon made for a smaller size (an app's row in All apps and search); the main icon until it arrives.</summary>
    public ImageSource? SmallIcon
    {
        get => _smallIcon ?? _icon;
        set
        {
            _smallIcon = value;
            OnChanged(nameof(SmallIcon));
        }
    }

    /// <summary>The letter placeholder shows until the real icon arrives.</summary>
    public Visibility InitialVisibility => _icon is null ? Visibility.Visible : Visibility.Collapsed;

    public Visibility IconVisibility => _icon is null ? Visibility.Collapsed : Visibility.Visible;

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
