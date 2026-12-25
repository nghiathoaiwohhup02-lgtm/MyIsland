using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MyIsland;

public partial class CalendarView : UserControl
{
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

    private TaskStore? _store;
    private DateOnly _selected = DateOnly.FromDateTime(DateTime.Now);
    private DateOnly _month;

    public CalendarView()
    {
        InitializeComponent();
        _month = new DateOnly(_selected.Year, _selected.Month, 1);
        foreach (string name in (string[])["T2", "T3", "T4", "T5", "T6", "T7", "CN"])
        {
            WeekdayNames.Children.Add(new TextBlock
            {
                Text = name, FontSize = 11, TextAlignment = TextAlignment.Center,
                Foreground = (Brush)FindResource("SecondaryText"),
            });
        }
        IsVisibleChanged += (_, _) => Refresh();
    }

    public TaskStore? Store
    {
        get => _store;
        set
        {
            _store = value;
            if (_store is not null) _store.Changed += Refresh;
        }
    }

    private void Refresh()
    {
        if (_store is null || !IsVisible) return;
        DateOnly today = DateOnly.FromDateTime(DateTime.Now);
        MonthText.Content = $"Tháng {_month.Month}, {_month.Year}";

        var busyDays = _store.Items.Where(t => t is { Done: false, Day: not null }).Select(t => t.Day!.Value).ToHashSet();
        DateOnly first = _month.AddDays(-(((int)_month.DayOfWeek + 6) % 7));
        Days.Children.Clear();
        for (int i = 0; i < 42; i++) Days.Children.Add(CreateDay(first.AddDays(i), today, busyDays));

        SelectedText.Text = Capitalize(_selected.ToString("dddd, d/M/yyyy", Vietnamese));
        var tasks = _store.Items.Where(t => t.Day == _selected).OrderBy(t => t.Time ?? TimeOnly.MinValue).ToList();
        DayTasks.ItemsSource = tasks;
        EmptyText.Visibility = tasks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private Button CreateDay(DateOnly day, DateOnly today, HashSet<DateOnly> busyDays)
    {
        var button = new Button
        {
            Style = (Style)FindResource("PlainButton"),
            Padding = new Thickness(0),
            Margin = new Thickness(1),
            FontSize = 12,
            Content = busyDays.Contains(day) ? $"{day.Day} •" : day.Day.ToString(CultureInfo.InvariantCulture),
            Opacity = day.Month == _month.Month ? 1 : 0.4,
            FontWeight = day == today ? FontWeights.Bold : FontWeights.Normal,
        };
        if (day == _selected) button.Background = (Brush)FindResource("SelectedFill");
        else if (day == today) button.Background = (Brush)FindResource("HoverFill");
        button.Click += (_, _) => Select(day);
        return button;
    }

    private void Select(DateOnly day)
    {
        _selected = day;
        _month = new DateOnly(day.Year, day.Month, 1);
        Refresh();
    }

    private static string Capitalize(string text) => char.ToUpper(text[0], Vietnamese) + text[1..];

    private void OnPreviousMonth(object sender, RoutedEventArgs e) => MoveMonth(-1);
    private void OnNextMonth(object sender, RoutedEventArgs e) => MoveMonth(1);
    private void OnToday(object sender, RoutedEventArgs e) => Select(DateOnly.FromDateTime(DateTime.Now));

    private void MoveMonth(int months)
    {
        _month = _month.AddMonths(months);
        Refresh();
    }

    private void OnNewReminderKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || _store is null) return;
        e.Handled = true;
        _store.Add(NewReminder.Text, _selected);
        NewReminder.Clear();
    }
}
