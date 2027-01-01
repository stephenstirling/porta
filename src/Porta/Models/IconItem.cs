using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace Porta.Models;

/// <summary>Anything shown with an icon that loads in the background.</summary>
public abstract class IconItem : INotifyPropertyChanged
{
    private ImageSource? _icon, _smallIcon, _preview;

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

    /// <summary>A real preview of the file (a photo, a video frame), shown in the icon's place; null for files without one.</summary>
    public ImageSource? Preview
    {
        get => _preview;
        set
        {
            _preview = value;
            OnChanged(nameof(Preview));
            OnChanged(nameof(PreviewVisibility));
            OnChanged(nameof(PreviewOpacity));
            OnChanged(nameof(NoPreviewVisibility));
            OnChanged(nameof(InitialVisibility));
        }
    }

    /// <summary>The pixel size its preview was asked for at; 0 until then (or when previews are off).</summary>
    public int PreviewPixels { get; set; }

    public Visibility PreviewVisibility => _preview is null ? Visibility.Collapsed : Visibility.Visible;
    /// <summary>For a picture that fades in over its place.</summary>
    public double PreviewOpacity => _preview is null ? 0 : 1;
    public Visibility NoPreviewVisibility => _preview is null ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>The letter placeholder shows until the real icon (or a preview) arrives.</summary>
    public Visibility InitialVisibility => _icon is null && _preview is null ? Visibility.Visible : Visibility.Collapsed;

    public Visibility IconVisibility => _icon is null ? Visibility.Collapsed : Visibility.Visible;

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
