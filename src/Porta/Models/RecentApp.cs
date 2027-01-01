namespace Porta.Models;

/// <summary>An app in the "Recent apps" row, with an icon made for that row's size.</summary>
public sealed class RecentApp(AppEntry app) : IconItem
{
    public AppEntry App { get; } = app;
    public string Name => App.Name;
    public string Initial => App.Initial;
}
