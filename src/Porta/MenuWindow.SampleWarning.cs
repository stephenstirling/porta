#if DEBUG
// Only in test builds: releases are built with the Release configuration, which leaves this whole file out.
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Porta.Models;

namespace Porta;

/// <summary>
/// "Sample warning (test build only)" beside the weather settings: shows made-up warnings, each marked "Sample:", to look
/// at the row and card without waiting for bad weather. Asks nobody, is never saved, and is off again after a restart.
/// </summary>
public sealed partial class MenuWindow
{
    private static AlertCheck? _sampleWarning;
    private static int _sampleChoice;

    internal ComboBox SampleWarningPicker()
    {
        var picker = new ComboBox { MinWidth = 150 };
        AutomationProperties.SetName(picker, "Sample warning, test build only");
        foreach (var choice in new[] { "Off", "Warning", "Warning and a watch", "Advisory", "Check failed" }) picker.Items.Add(choice);
        picker.SelectedIndex = _sampleChoice; // still what it was when the settings window is opened again
        picker.SelectionChanged += (_, _) =>
        {
            _sampleChoice = picker.SelectedIndex;
            var now = DateTime.UtcNow;
            _sampleWarning = picker.SelectedIndex switch
            {
                1 => new([Sample("Tornado Warning", 1)], now, now),
                2 => new([Sample("Severe Storm Warning", 1), Sample("Flood Watch", 14)], now, now),
                3 => new([Sample("Winter Weather Advisory", 5)], now, now),
                4 => new([], null, now, FailingFor: AlertText.RowSaysFailedAfter * 2), // long enough for the row to say it too
                _ => null,
            };
            ApplyWeatherRow();
        };
        return picker;
    }

    private static WeatherAlert Sample(string name, int hours) =>
        new("Sample: " + name, AlertText.LevelFor(name, 1), 1, DateTimeOffset.Now.AddHours(hours), null);
}
#endif
