namespace MyIsland;

public sealed class TaskItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Text { get; set; } = "";
    public DateOnly? Day { get; set; }
    public TimeOnly? Time { get; set; }
    public bool Done { get; set; }
    public bool Reminded { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsOverdue => !Done && Day is { } day
        && day.ToDateTime(Time ?? TimeOnly.MaxValue) < DateTime.Now;

    [System.Text.Json.Serialization.JsonIgnore]
    public string DueText
    {
        get
        {
            if (Day is not { } day) return "";
            int days = day.DayNumber - DateOnly.FromDateTime(DateTime.Now).DayNumber;
            string text = days switch { 0 => "Hôm nay", 1 => "Ngày mai", -1 => "Hôm qua", _ => day.ToString("dd/MM") };
            return Time is { } time ? $"{text} {time:HH:mm}" : text;
        }
    }
}

/// <summary>Danh sách việc và lời nhắc, dùng chung cho tab Việc và tab Lịch.</summary>
public sealed class TaskStore
{
    private const string FileName = "tasks";
    private readonly List<TaskItem> _items = Storage.Load<List<TaskItem>>(FileName);

    public event Action? Changed;

    public IReadOnlyList<TaskItem> Items => _items;

    /// <summary>Thêm việc từ câu gõ tự nhiên; <paramref name="defaultDay"/> dùng khi câu không nói ngày.</summary>
    public void Add(string input, DateOnly? defaultDay = null)
    {
        if (string.IsNullOrWhiteSpace(input)) return;
        QuickDate parsed = QuickDate.Parse(input, DateTime.Now);
        _items.Add(new TaskItem { Text = parsed.Text, Day = parsed.Day ?? defaultDay, Time = parsed.Time });
        Save();
    }

    public void SetDone(TaskItem item, bool done)
    {
        item.Done = done;
        Save();
    }

    public void Remove(TaskItem item)
    {
        _items.Remove(item);
        Save();
    }

    /// <summary>Các việc vừa tới giờ nhắc; mỗi việc chỉ trả về một lần.</summary>
    public List<TaskItem> TakeDueReminders()
    {
        var due = _items.Where(t => t is { Done: false, Reminded: false, Day: not null, Time: not null }
            && t.Day.Value.ToDateTime(t.Time.Value) <= DateTime.Now).ToList();
        if (due.Count == 0) return due;
        foreach (TaskItem item in due) item.Reminded = true;
        Save();
        return due;
    }

    private void Save()
    {
        Storage.TrySave(FileName, _items);
        Changed?.Invoke();
    }
}
