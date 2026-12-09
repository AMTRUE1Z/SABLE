using System.Windows;
using System.Windows.Controls;
using SableSetup.Models;

namespace SableSetup.Steps;

public partial class PluginsStep : UserControl
{
    bool _suppress;

    public event EventHandler? Changed;

    public PluginsStep()
    {
        InitializeComponent();
        CodingBox.Checked += OnChanged;
        CodingBox.Unchecked += OnChanged;
        PcBox.Checked += OnChanged;
        PcBox.Unchecked += OnChanged;
        GamesBox.Checked += OnChanged;
        GamesBox.Unchecked += OnChanged;
    }

    public PluginsConfig Plugins => new()
    {
        Coding = CodingBox.IsChecked == true,
        Pc = PcBox.IsChecked == true,
        Games = GamesBox.IsChecked == true
    };

    public void Apply(PluginsConfig plugins)
    {
        _suppress = true;
        CodingBox.IsChecked = plugins.Coding;
        PcBox.IsChecked = plugins.Pc;
        GamesBox.IsChecked = plugins.Games;
        _suppress = false;
    }

    void OnChanged(object sender, RoutedEventArgs e)
    {
        if (!_suppress)
            Changed?.Invoke(this, EventArgs.Empty);
    }
}
