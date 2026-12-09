using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SableSetup.Models;

namespace SableSetup.Steps;

public partial class ChatStep : UserControl
{
    readonly List<(string Role, string Content)> _history = [];
    bool _busy;

    public Func<string, IReadOnlyList<(string Role, string Content)>, CancellationToken, Task<string>>? Ask { get; set; }
    public Action<string>? Speak { get; set; }

    public ChatStep()
    {
        InitializeComponent();
        Add("Sable", "Ask the chat model. Enter sends. Shift+Enter adds a line.", false);
    }

    async void Send_Click(object sender, RoutedEventArgs e) => await SendAsync();

    async void Input_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers != ModifierKeys.Shift)
        {
            e.Handled = true;
            await SendAsync();
        }
    }

    async Task SendAsync()
    {
        var text = Input.Text.Trim();
        if (_busy || text.Length == 0 || Ask == null)
            return;
        _busy = true;
        Input.Clear();
        Add("You", text, true);
        _history.Add(("user", text));
        var pending = Add("Sable", "Thinking…", false);
        try
        {
            var reply = await Ask(text, _history, CancellationToken.None);
            pending.Text = reply;
            _history.Add(("assistant", reply));
            Speak?.Invoke(reply);
        }
        catch (Exception ex)
        {
            pending.Text = ex.Message;
            _history.RemoveAt(_history.Count - 1);
        }
        finally
        {
            _busy = false;
            Input.Focus();
        }
    }

    TextBlock Add(string who, string text, bool mine)
    {
        var block = new TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0xE2, 0xD6)),
            FontSize = 14
        };
        var card = new Border
        {
            Background = new SolidColorBrush(mine ? Color.FromRgb(0x24, 0x23, 0x1E) : Color.FromRgb(0x1A, 0x19, 0x16)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x38, 0x32)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(mine ? 48 : 0, 0, mine ? 0 : 48, 8),
            HorizontalAlignment = mine ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            Child = new StackPanel
            {
                Children =
                {
                    new TextBlock
                    {
                        Text = who,
                        FontSize = 11,
                        Foreground = new SolidColorBrush(Color.FromRgb(0x8C, 0x86, 0x7C)),
                        Margin = new Thickness(0, 0, 0, 4)
                    },
                    block
                }
            }
        };
        Thread.Children.Add(card);
        Scroll.ScrollToEnd();
        return block;
    }
}
